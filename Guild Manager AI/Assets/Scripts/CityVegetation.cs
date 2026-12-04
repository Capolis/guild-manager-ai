using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        readonly List<(VisualElement Art, Rect Lot)> vegetation = new();
        IVisualElementScheduledItem vegetationLayout;

        void TrackVegetation(VisualElement art)
        {
            if (art.name is "noble-yard-tree" or "farm-tree") vegetation.Insert(0, (art, Rect.zero));
            else vegetation.Add((art, Rect.zero));
            art.RegisterCallback<GeometryChangedEvent>(FirstVegetationLayout);
        }

        void FirstVegetationLayout(GeometryChangedEvent change)
        {
            if (change.newRect.width <= 0 || change.newRect.height <= 0) return;
            var art = (VisualElement)change.target;
            art.UnregisterCallback<GeometryChangedEvent>(FirstVegetationLayout);
            QueueVegetationLayout();
        }

        void QueueVegetationLayout()
        {
            if (vegetationLayout == null) vegetationLayout = cityInterior.schedule.Execute(LayoutVegetation);
            else vegetationLayout.ExecuteLater(0);
        }

        void LayoutVegetation()
        {
            Vector2 area = cityInterior.layout.size;
            if (!(area.x > 0 && area.y > 0)) return;

            var occupied = new List<Rect>();
            foreach (var road in roads)
            {
                if (road.resolvedStyle.display == DisplayStyle.None || road.layout.width <= 0 || road.layout.height <= 0) continue;
                Vector2 position = road.ChangeCoordinatesTo(cityInterior, Vector2.zero);
                occupied.Add(new Rect(position - Vector2.one * 3, road.layout.size + Vector2.one * 6));
            }
            foreach (string name in new[] { "cottage-dirt", "farm-wheat", "farm-greens", "circulo-de-invocacao" })
            {
                var plot = cityInterior.Q(name);
                occupied.Add(new Rect(plot.ChangeCoordinatesTo(cityInterior, Vector2.zero), plot.layout.size));
            }
            foreach (var site in cityInterior.Children())
            {
                if (!site.ClassListContains("site")) continue;
                var art = site.Q(className: "building");
                Rect picture = CitySiteButton.FitPicture(art.contentRect, 144, 120);
                // The facades include transparent margins around the artwork.
                Vector2 padding = picture.size * .12f;
                occupied.Add(new Rect(art.ChangeCoordinatesTo(cityInterior, picture.min + padding), picture.size - 2 * padding));
            }

            for (int i = 0; i < vegetation.Count; i++)
            {
                var (art, lot) = vegetation[i];
                if (art.resolvedStyle.display == DisplayStyle.None) continue;
                // The positions authored in UXML are available after the first layout.
                if (lot.width == 0)
                {
                    Rect bounds = art.layout;
                    if (!(bounds.width > 0 && bounds.height > 0)) continue;
                    lot = new Rect(bounds.x / area.x, bounds.y / area.y, bounds.width / area.x, bounds.height / area.y);
                    vegetation[i] = (art, lot);
                }
                Rect position = FitVegetation(lot, area, occupied);
                art.style.visibility = position.width > 0 ? Visibility.Visible : Visibility.Hidden;
                if (position.width <= 0) continue;
                art.style.left = Length.Percent(position.x / area.x * 100);
                art.style.top = Length.Percent(position.y / area.y * 100);
                art.style.width = Length.Percent(position.width / area.x * 100);
                art.style.height = Length.Percent(position.height / area.y * 100);
                occupied.Add(position);
            }
        }

        static Rect FitVegetation(Rect lot, Vector2 area, List<Rect> occupied)
        {
            Vector2 original = Vector2.Scale(lot.size, area);
            Vector2 center = Vector2.Scale(lot.center, area);
            float step = Mathf.Max(4, area.y * .0125f);
            // Keep a tree in its district even if the available spot needs a smaller canopy.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                Vector2 size = original * (1 - attempt * .15f);
                float range = attempt < 3 ? area.y * .22f : area.x + area.y;
                Rect result = FindVegetationSpace(center - size * .5f, size, area, occupied, step, Mathf.CeilToInt(range / step));
                if (result.width > 0) return result;
            }
            return Rect.zero;
        }

        static Rect FindVegetationSpace(Vector2 desired, Vector2 size, Vector2 area, List<Rect> occupied, float step, int reach)
        {
            Vector2 limit = Vector2.Max(Vector2.zero, area - size);
            Vector2 origin = new Vector2(Mathf.Clamp(desired.x, 0, limit.x), Mathf.Clamp(desired.y, 0, limit.y));
            if (IsClear(origin)) return new Rect(origin, size);

            for (int distance = 1; distance <= reach; distance++)
            {
                // Try above the starting point first, then progressively farther to either side.
                for (int dy = -distance; dy <= distance; dy++)
                {
                    int dx = distance - Mathf.Abs(dy);
                    Vector2 offset = new Vector2(dx, dy) * step;
                    Vector2 candidate = origin + offset;
                    if (IsClear(candidate)) return new Rect(candidate, size);
                    candidate.x -= 2 * offset.x;
                    if (dx != 0 && IsClear(candidate)) return new Rect(candidate, size);
                }
            }
            return Rect.zero;

            bool IsClear(Vector2 position)
            {
                if (position.x < 0 || position.y < 0 || position.x > limit.x || position.y > limit.y) return false;
                var candidate = new Rect(position, size);
                foreach (var obstacle in occupied)
                    if (candidate.Overlaps(obstacle)) return false;
                return true;
            }
        }
    }
}
