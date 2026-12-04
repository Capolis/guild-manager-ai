using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GuildManager
{
    internal sealed class CityViews : IDisposable
    {
        internal sealed class Facade
        {
            public readonly Texture2D Normal;
            Texture2D outline;

            public Facade(Texture2D texture) => Normal = texture;

            public bool IsSolid(int x, int y) => Normal.GetPixel(x, y).a >= 0.5f;

            public float BottomAt(float horizontal, float clearance)
            {
                int first = Mathf.Max(0, Mathf.FloorToInt((horizontal - clearance) * Normal.width));
                int last = Mathf.Min(Normal.width - 1, Mathf.CeilToInt((horizontal + clearance) * Normal.width));
                for (int y = 0; y < Normal.height; y++)
                for (int x = first; x <= last; x++)
                    if (IsSolid(x, y)) return 1 - y / (float)Normal.height;
                return 0;
            }

            public Texture2D Display(bool highlight)
            {
                if (!highlight) return Normal;
                if (outline != null) return outline;
                int w = Normal.width, h = Normal.height;
                var input = Normal.GetPixels32();
                var output = (Color32[])input.Clone();
                int stroke = Mathf.Clamp(w / 100, 2, 8);
                int diagonal = Mathf.RoundToInt(stroke * 0.7071f);
                int[] offsets = { -stroke, stroke, -w*stroke, w*stroke,
                    -(w+1)*diagonal, -(w-1)*diagonal, (w-1)*diagonal, (w+1)*diagonal };
                for (int y = stroke; y < h-stroke; y++)
                for (int x = stroke; x < w-stroke; x++)
                {
                    int i = y*w+x;
                    if (input[i].a >= 128) continue;
                    foreach (int offset in offsets)
                        if (input[i+offset].a >= 128) { output[i] = Color.white; break; }
                }
                return outline = MakeTexture(w, h, output, false);
            }

            public void Dispose()
            {
                UnityEngine.Object.Destroy(Normal);
                if (outline != null) UnityEngine.Object.Destroy(outline);
            }
        }

        struct Placement
        {
            public int sheet, flip;
            public RectInt source, target;
        }

        readonly Dictionary<string, Facade> facades = new Dictionary<string, Facade>();

        static Texture2D MakeTexture(int width, int height, Color32[] pixels, bool readable)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, !readable);
            return texture;
        }

        public Facade Get(string site, int level)
        {
            string key = site + level;
            if (facades.TryGetValue(key, out var result)) return result;
            var layout = Resources.Load<TextAsset>("CityViews/Fronts/" + key);
            using var reader = new BinaryReader(new MemoryStream(layout.bytes));
            int width = reader.ReadInt32(), height = reader.ReadInt32();
            var sheets = new Texture2D[reader.ReadInt32()];
            try
            {
                for (int i = 0; i < sheets.Length; i++)
                {
                    var file = Resources.Load<TextAsset>("CityViews/Sources/" + reader.ReadString());
                    sheets[i] = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    ImageConversion.LoadImage(sheets[i], file.bytes);
                    Resources.UnloadAsset(file);
                }

                var placements = new Placement[reader.ReadInt32()];
                int scale = 3;
                for (int i = 0; i < placements.Length; i++)
                {
                    ref var part = ref placements[i];
                    part.sheet = reader.ReadInt16();
                    part.source = ReadRect(reader);
                    part.target = ReadRect(reader);
                    part.flip = reader.ReadInt16();
                    scale = Math.Max(scale, Mathf.CeilToInt(Math.Max(part.source.width/(float)part.target.width,
                        part.source.height/(float)part.target.height)));
                }

                // Full-map composites share this cache with normal facades.
                // Keep an oversized tile's native ratio from scaling the whole map.
                scale = Math.Min(scale, Math.Max(1, 2048 / Math.Max(width, height)));
                int w = width * scale, h = height * scale;
                var pixels = new Color32[w*h];
                foreach (var part in placements) Draw(sheets[part.sheet], part, pixels, w, h, scale);
                result = new Facade(MakeTexture(w, h, pixels, true));
                facades.Add(key, result);
                return result;
            }
            finally
            {
                foreach (var sheet in sheets) if (sheet != null) UnityEngine.Object.Destroy(sheet);
                Resources.UnloadAsset(layout);
            }
        }

        static RectInt ReadRect(BinaryReader r) =>
            new RectInt(r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());

        // Reconstruct diagonal edges on the original pixel grid before sizing the
        // part. Transparent samples are premultiplied to avoid dark edge fringes.
        static Color[] ExpandEdges(Color[] original, int w, int h)
        {
            var expanded = new Color[4*w*h];
            for (int i = 0; i < original.Length; i++)
            {
                Color c = original[i];
                original[i] = new Color(c.r*c.a, c.g*c.a, c.b*c.a, c.a);
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y*w+x, j = 2*y*(2*w)+2*x;
                Color c = original[i];
                Color left = original[x>0 ? i-1 : i], right = original[x+1<w ? i+1 : i];
                Color below = original[y>0 ? i-w : i], above = original[y+1<h ? i+w : i];
                bool corner = left != right && below != above;
                expanded[j] = corner && left == below ? left : c;
                expanded[j+1] = corner && right == below ? right : c;
                expanded[j+2*w] = corner && left == above ? left : c;
                expanded[j+2*w+1] = corner && right == above ? right : c;
            }
            return expanded;
        }

        // Some atlas rectangles also enclose loose tools from the neighboring
        // sprite. Flagged placements select the connected object at the center.
        static void SelectIsland(Color[] pixels, int w, int h)
        {
            var keep = new bool[pixels.Length];
            var pending = new Queue<int>();
            void Visit(int x,int y)
            {
                if (x<0 || x>=w || y<0 || y>=h) return;
                int i = y*w+x;
                if (keep[i] || pixels[i].a<=0) return;
                keep[i] = true;
                pending.Enqueue(i);
            }
            Visit(w/2,h/2);
            if (pending.Count==0) return;
            while (pending.Count>0)
            {
                int i = pending.Dequeue();
                for (int y=i/w-1;y<=i/w+1;y++)
                for (int x=i%w-1;x<=i%w+1;x++) Visit(x,y);
            }
            for (int i=0;i<pixels.Length;i++) if (!keep[i]) pixels[i]=Color.clear;
        }

        static void Draw(Texture2D sheet, Placement part, Color32[] output, int w, int h, int scale)
        {
            var s = part.source;
            var t = part.target;
            var rgba = sheet.GetPixels(s.x, sheet.height-s.yMax, s.width, s.height);
            if ((part.flip & 8) != 0) SelectIsland(rgba, s.width, s.height);
            var samples = ExpandEdges(rgba, s.width, s.height);
            int sw = s.width*2, sh = s.height*2;
            int dw = t.width*scale, dh = t.height*scale;
            int left = t.x*scale, bottom = h-t.yMax*scale;
            for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                int tx = left+x, ty = bottom+y;
                if (tx<0 || tx>=w || ty<0 || ty>=h) continue;
                float u = (x+0.5f)/dw, v = (y+0.5f)/dh;
                if ((part.flip&1)!=0) (u,v) = (1-v,1-u);
                if ((part.flip&4)!=0) u = 1-u;
                if ((part.flip&2)!=0) v = 1-v;
                float sx = Mathf.Clamp(u*sw-0.5f,0,sw-1), sy = Mathf.Clamp(v*sh-0.5f,0,sh-1);
                int x0 = (int)sx, y0 = (int)sy, x1 = Math.Min(x0+1,sw-1), y1 = Math.Min(y0+1,sh-1);
                Color lower = Color.LerpUnclamped(samples[y0*sw+x0], samples[y0*sw+x1], sx-x0);
                Color upper = Color.LerpUnclamped(samples[y1*sw+x0], samples[y1*sw+x1], sx-x0);
                Color c = Color.LerpUnclamped(lower, upper, sy-y0);
                if (c.a <= 0) continue;
                int index = ty*w+tx;
                if (c.a < 1)
                {
                    Color back = output[index];
                    float remaining = back.a*(1-c.a);
                    float alpha = c.a+remaining;
                    c = (c + back*remaining)/alpha;
                    c.a = alpha;
                }
                output[index] = c;
            }
        }

        public void Dispose()
        {
            foreach (var facade in facades.Values) facade.Dispose();
            facades.Clear();
        }
    }
}
