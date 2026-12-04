using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    internal sealed class TownMapNavigation
    {
        const float MaxZoom = 3f;
        readonly VisualElement viewport, map, tools;
        readonly Button minus, plus, fit;
        readonly Label readout;
        float zoom = 1f;
        Vector2 offset, dragOrigin, startOffset;
        int pointer = -1;
        bool panning;

        public TownMapNavigation(VisualElement root)
        {
            viewport = root.Q("map-viewport");
            map = root.Q("districts");
            tools = root.Q("map-tools");
            minus = root.Q<Button>("zoom-out");
            plus = root.Q<Button>("zoom-in");
            fit = root.Q<Button>("zoom-fit");
            readout = root.Q<Label>("zoom-level");
            plus.clicked += () => Zoom(zoom * 1.35f, viewport.contentRect.center);
            minus.clicked += () => Zoom(zoom / 1.35f, viewport.contentRect.center);
            fit.clicked += () => Zoom(1f, Vector2.zero);
            viewport.RegisterCallback<WheelEvent>(Wheel, TrickleDown.TrickleDown);
            viewport.RegisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
            viewport.RegisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
            viewport.RegisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
            viewport.RegisterCallback<PointerCancelEvent>(e => End(e.pointerId));
            viewport.RegisterCallback<PointerCaptureOutEvent>(e => { if (e.target == viewport) End(e.pointerId); });
            viewport.RegisterCallback<GeometryChangedEvent>(e => Apply());
            viewport.RegisterCallback<KeyDownEvent>(Key);
            Apply();
        }

        void Wheel(WheelEvent e)
        {
            if (e.delta.y == 0) return;
            Zoom(zoom * (e.delta.y < 0 ? 1.2f : 1f / 1.2f), viewport.WorldToLocal(e.mousePosition));
            e.StopPropagation();
        }

        void Zoom(float next, Vector2 anchor)
        {
            next = Mathf.Clamp(next, 1f, MaxZoom);
            offset = anchor - (anchor - offset) * (next / zoom);
            zoom = next;
            Apply();
        }

        void Apply(bool centerNearEdge = false)
        {
            Vector2 extent = viewport.contentRect.size * (zoom - 1f);
            if (float.IsNaN(extent.x) || float.IsNaN(extent.y)) extent = Vector2.zero;
            Vector2 margin = centerNearEdge ? viewport.contentRect.size * .5f : Vector2.zero;
            offset.x = Mathf.Clamp(offset.x, -extent.x - margin.x, margin.x);
            offset.y = Mathf.Clamp(offset.y, -extent.y - margin.y, margin.y);
            map.style.scale = new Scale(new Vector3(zoom, zoom, 1));
            map.style.translate = new Translate(offset.x, offset.y);
            readout.text = Mathf.RoundToInt(zoom * 100) + "%";
            minus.SetEnabled(zoom > 1.001f);
            fit.SetEnabled(zoom > 1.001f);
            plus.SetEnabled(zoom < MaxZoom - 0.001f);
        }

        public void Reveal(VisualElement target)
        {
            if(zoom<=1f || viewport.worldBound.Contains(target.worldBound.center)) return;
            offset += viewport.contentRect.center-viewport.WorldToLocal(target.worldBound.center);
            Apply();
        }

        public void Center(VisualElement target)
        {
            if (zoom <= 1f) return;
            offset += viewport.contentRect.center - viewport.WorldToLocal(target.worldBound.center);
            Apply(centerNearEdge: true);
        }

        void Down(PointerDownEvent e)
        {
            if (zoom <= 1f || pointer >= 0 || (e.button != 0 && e.button != 2) ||
                (e.target is VisualElement hit && (hit == tools || tools.Contains(hit)))) return;
            pointer = e.pointerId;
            dragOrigin = (Vector2)e.position;
            startOffset = offset;
            panning = false;
        }

        void Move(PointerMoveEvent e)
        {
            if (e.pointerId != pointer) return;
            if (e.pressedButtons == 0) { End(pointer); return; }
            Vector2 distance = (Vector2)e.position - dragOrigin;
            if (!panning && distance.sqrMagnitude < 25f) return;
            if (!panning) { panning = true; viewport.CapturePointer(pointer); }
            offset = startOffset + distance;
            Apply();
            e.StopPropagation();
        }

        void Up(PointerUpEvent e)
        {
            if (pointer != e.pointerId) return;
            if (panning) e.StopPropagation();
            End(pointer);
        }

        void End(int id)
        {
            if (pointer != id) return;
            pointer = -1;
            panning = false;
            if (viewport.HasPointerCapture(id)) viewport.ReleasePointer(id);
        }

        void Key(KeyDownEvent e)
        {
            Vector2 shift;
            switch (e.keyCode)
            {
                case KeyCode.LeftArrow: shift = Vector2.right; break;
                case KeyCode.RightArrow: shift = Vector2.left; break;
                case KeyCode.UpArrow: shift = Vector2.up; break;
                case KeyCode.DownArrow: shift = Vector2.down; break;
                case KeyCode.Home: Zoom(1, Vector2.zero); e.StopPropagation(); return;
                default: return;
            }
            if (zoom <= 1f) return;
            offset += shift * 65;
            Apply();
            e.StopPropagation();
        }
    }
}
