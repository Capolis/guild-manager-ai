using System;
using System.Collections.Generic;
using UnityEngine;

namespace GuildManager
{
    [RequireComponent(typeof(Animator))]
    public sealed class CityMotion : MonoBehaviour
    {
        // The Animator writes this value from a looping Animation Clip.
        [SerializeField] float picture;
        Sprite[] frames;
        Action<Sprite> present;
        int displayed = -1;
        Animator animator;
        static readonly int Active = Animator.StringToHash("Ativo");
        static readonly int ActionId = Animator.StringToHash("Acao");

        internal void Bind(RuntimeAnimatorController controller, Sprite[] pictures, Action<Sprite> draw, float phase)
        {
            frames = pictures;
            present = draw;
            OnDidApplyAnimationProperties();
            animator = GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.runtimeAnimatorController = controller;
            animator.Play("Base Layer.Ciclo", 0, phase);
        }

        internal void SetActive(bool active) => animator.SetBool(Active, active);
        internal void SetAction(int action) => animator.SetInteger(ActionId, action);

        internal void Seek(float position)
        {
            picture = Mathf.Clamp(Mathf.FloorToInt(position * frames.Length), 0, frames.Length - 1);
            displayed = -1;
            OnDidApplyAnimationProperties();
            animator.Play("Base Layer.Ciclo", 0, position);
        }

        internal void UseFrames(Sprite[] pictures)
        {
            if (frames == pictures) return;
            frames = pictures;
            displayed = -1;
            OnDidApplyAnimationProperties();
        }

        void OnDidApplyAnimationProperties()
        {
            if (frames == null) return;
            int index = Mathf.Clamp(Mathf.RoundToInt(picture), 0, frames.Length - 1);
            if (displayed == index) return;
            displayed = index;
            present(frames[index]);
        }
    }

    internal sealed class CitySpriteBank : IDisposable
    {
        [Serializable] sealed class Catalog { public Entry[] entries; }
        [Serializable] sealed class Entry
        {
            public string key, sheet;
            public string[] frameSources;
            public int x, y, width, height, stepX, stepY, columns, count;
        }

        readonly Catalog catalog;
        readonly Dictionary<string, Texture2D> sheets = new();
        readonly Dictionary<string, Sprite[]> sequences = new();

        public CitySpriteBank()
        {
            var json = Resources.Load<TextAsset>("CityViews/CityMotionBank");
            catalog = JsonUtility.FromJson<Catalog>(json.text);
            Resources.UnloadAsset(json);
        }

        public Sprite[] Get(string key)
        {
            if (sequences.TryGetValue(key, out var result)) return result;
            if (key == "WorkCloud") return sequences[key] = BuildCloud();
            var entry = Array.Find(catalog.entries, row => row.key == key);
            var frames = new Sprite[entry.count];
            for (int frame = 0; frame < frames.Length; frame++)
            {
                if (entry.frameSources?.Length > 0)
                {
                    frames[frame] = LoadCharacterFrame(entry, frame);
                    continue;
                }
                var texture = LoadSheet(entry.sheet);
                int column = entry.columns > 0 ? frame % entry.columns : frame;
                int row = entry.columns > 0 ? frame / entry.columns : frame;
                int x = entry.x + entry.stepX * column;
                int y = texture.height - entry.y - entry.stepY * row - entry.height;
                frames[frame] = Sprite.Create(texture, new Rect(x, y, entry.width, entry.height), Vector2.one * .5f,
                    100, 0, SpriteMeshType.FullRect);
                frames[frame].name = key + "-" + (frame + 1);
            }
            sequences.Add(key, frames);
            return frames;
        }

        Sprite[] BuildCloud()
        {
            const int width = 96, height = 76, count = 8;
            var frames = new Sprite[count];
            var lobes = new[] { new Vector4(45, 34, 39, 29), new Vector4(22, 26, 21, 20),
                new Vector4(71, 29, 22, 21), new Vector4(31, 51, 24, 25), new Vector4(60, 51, 23, 22),
                new Vector4(47, 14, 34, 13), new Vector4(16, 46, 12, 12), new Vector4(82, 47, 13, 14),
                new Vector4(7, 22, 6, 8), new Vector4(85, 65, 8, 7), new Vector4(13, 65, 7, 6) };
            for (int frame = 0; frame < count; frame++)
            {
                var pixels = new Color32[width * height];
                float phase = frame * (2 * Mathf.PI / count);
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float air = 1, volume = 0, total = 0;
                    for (int i = 0; i < lobes.Length; i++)
                    {
                        var lobe = lobes[i];
                        float dx = (x - lobe.x - Mathf.Sin(phase + i * 2) * (2 + i * .24f)) / lobe.z;
                        float dy = (y - lobe.y - Mathf.Cos(phase + i) * (2 + i * .17f)) / lobe.w;
                        float radius = dx * dx + dy * dy;
                        float density = Mathf.Clamp01((1 - radius) * 2.6f);
                        if (density <= 0) continue;
                        air *= 1 - density * (i < 6 ? .90f : .65f);
                        volume += density * Mathf.Clamp01(.53f + dy * .37f - dx * .26f + (1 - radius) * .11f);
                        total += density;
                    }
                    if (total <= 0) continue;
                    float grain = Mathf.Sin(x * .4f + y * .3f + phase) * .042f;
                    float tone = Mathf.Round(Mathf.Clamp01(volume / total + grain) * 7) / 7;
                    Color32 pixel = Color.Lerp(new Color32(137, 132, 124, 255), new Color32(236, 227, 210, 255), tone);
                    pixel.a = (byte)(Mathf.Clamp01(1 - air) * 255);
                    pixels[y * width + x] = pixel;
                }
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                    { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                sheets.Add("work-cloud-" + frame, texture);
                frames[frame] = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
            }
            return frames;
        }

        Texture2D LoadSheet(string key)
        {
            if (sheets.TryGetValue(key, out var texture)) return texture;
            texture = ReadSheet(key);
            sheets.Add(key, texture);
            return texture;
        }

        static Texture2D ReadSheet(string key)
        {
            var source = Resources.Load<TextAsset>("CityViews/Sources/" + key);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = key };
            ImageConversion.LoadImage(texture, source.bytes);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            Resources.UnloadAsset(source);
            return texture;
        }

        Sprite LoadCharacterFrame(Entry entry, int index)
        {
            string key = entry.frameSources[index];
            var original = ReadSheet(key);
            var source = original.GetPixels32();
            int height = 48, width = Mathf.Max(1, Mathf.RoundToInt(entry.width * height / (float)entry.height));
            var pixels = new Color32[width * height];
            int bottom = original.height - entry.y - entry.height;
            for (int y = 0; y < height; y++)
            {
                int row = (bottom + y * entry.height / height) * original.width + entry.x;
                for (int x = 0; x < width; x++) pixels[y * width + x] = source[row + x * entry.width / width];
            }
            UnityEngine.Object.Destroy(original);
            var frame = new Texture2D(width, height, TextureFormat.RGBA32, false)
                { name = key, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            frame.SetPixels32(pixels);
            frame.Apply(false, true);
            sheets.Add(key, frame);
            return Sprite.Create(frame, new Rect(0, 0, width, height), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
        }

        public void Dispose()
        {
            foreach (var frames in sequences.Values)
                foreach (var frame in frames) UnityEngine.Object.Destroy(frame);
            foreach (var texture in sheets.Values) UnityEngine.Object.Destroy(texture);
        }
    }
}
