using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        sealed class SiteAccess
        {
            public VisualElement Artwork, Street;
            public VisualElement[] Approach, Yard;
            public Vector2[] Thresholds;
            public string FacadeKey;
            public Vector2 Door;
            public bool SideStreet;
        }

        readonly Dictionary<string, SiteAccess> siteAccess = new();
        readonly List<VisualElement> mainStreets = new();
        VisualElement cityInterior, entranceRoads, entranceYards;

        void SetupAccess(VisualElement interior)
        {
            cityInterior = interior;
            foreach (var street in interior.Children())
                if (street.ClassListContains("road")) mainStreets.Add(street);
            entranceRoads = new VisualElement { name = "entrance-roads", pickingMode = PickingMode.Ignore };
            entranceRoads.AddToClassList("map-layer");
            interior.Insert(0, entranceRoads);
            entranceYards = new VisualElement { name = "entrance-yards", pickingMode = PickingMode.Ignore };
            entranceYards.AddToClassList("map-layer");
            interior.Insert(interior.IndexOf(interior.Q("site-Grave")), entranceYards);

            AddAccess("GuildHall", "south", 72, 115, yard: "Bench");
            AddAccess("Gate", "center", 73, 110, afterUpgrade: new Vector2(99, 109), finalThreshold: new Vector2(79, 111));
            AddAccess("Warrior", "east", 70, 109, sideStreet: true, yard: "YardCrate");
            AddAccess("Archer", "center", 72, 108, yard: "YardCrate");
            AddAccess("Mage", "hall-west", 74, 113, yard: "YardBarrel");
            AddAccess("Chapel", "clerics", 73, 115, yard: "Bench");
            AddAccess("Camp", "north", 69, 108, yard: "YardCrate");
            AddAccess("Inn", "center", 71, 106, yard: "YardBarrel");
            AddAccess("Forge", "north", 43, 114, yard: "YardBarrel", afterUpgrade: new Vector2(38,114));
            AddAccess("Market", "center", 67, 114, yard: "YardCrate");
            AddAccess("Library", "south", 71, 115, yard: "Bench");
            AddAccess("Grave", "north", 70, 115);
            AddAccess("Cottage", "center", 113, 112);
            AddAccess("CottageWest", "center", 26, 84, artworkKey: "Cottage");
            AddAccess("CottageRear", "center", 73, 66, artworkKey: "Cottage");
            AddAccess("Nobles", "north", 73, 114);
            AddAccess("Guard", "north", 71, 114);
            AddAccess("Storehouse", "west", 71, 113, sideStreet: true);
            AddAccess("Farm", "farm-lane", 100, 113, sideStreet: true);

            interior.RegisterCallback<GeometryChangedEvent>(_ => interior.schedule.Execute(LayoutAllAccess));
            LayoutAllAccess();
        }

        void AddAccess(string key, string street, float x, float y, bool sideStreet = false,
            string yard = null, Vector2? afterUpgrade = null, Vector2? finalThreshold = null, string artworkKey = null)
        {
            Vector2 threshold = new Vector2(x, y);
            var access = new SiteAccess
            {
                Artwork = districts.Q("site-" + (artworkKey ?? key)).Q(className: "building"),
                FacadeKey = artworkKey ?? key,
                Street = cityInterior.Q("street-" + street),
                Thresholds = new[] { new Vector2(68, 101), threshold, afterUpgrade ?? threshold, finalThreshold ?? afterUpgrade ?? threshold },
                SideStreet = sideStreet,
                Approach = new VisualElement[3]
            };
            for (int i = 0; i < access.Approach.Length; i++)
                access.Approach[i] = AddRoad(entranceRoads, $"access-{key}-{i}");

            if (yard != null)
            {
                access.Yard = new[] {
                    YardProp(key, 1, yard == "YardCrate" ? "YardBarrel" : "YardCrate"),
                    YardProp(key, 2, yard),
                    YardProp(key, 3, "Lantern", "Lantern"),
                    YardProp(key, 4, "Planter"),
                    YardProp(key, 5, "GoldFlowers")
                };
            }
            siteAccess.Add(key, access);
            access.Artwork.RegisterCallback<GeometryChangedEvent>(_ => LayoutAccess(key));
        }

        VisualElement YardProp(string key, int index, string asset, string controller = null)
        {
            var item = PropBox(entranceYards, asset, Rect.zero);
            item.name = $"yard-{key}-{index}";
            if (controller == null) item.style.backgroundImage = new StyleBackground(citySprites.Get(asset)[0]);
            else
            {
                var motion = Animate(item, asset, controller);
                item.userData = motion;
            }
            return item;
        }

        VisualElement AddRoad(VisualElement parent, string name)
        {
            var node = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            node.AddToClassList("road");
            parent.Add(node);
            roads.Add(node);
            return node;
        }

        void LayoutAllAccess()
        {
            foreach (string key in siteAccess.Keys) LayoutAccess(key);
        }

        void LayoutAccess(string key)
        {
            if (!siteAccess.TryGetValue(key, out var access)) return;
            Rect artwork = CitySiteButton.FitPicture(access.Artwork.contentRect, 144, 120);
            Rect street = access.Street.layout;
            if (!(artwork.width > 0 && street.width > 0 && cityInterior.layout.height > 0)) return;

            int level = game.Building(key);
            Vector2 marker = access.Thresholds[level];
            Vector2 anchor = new Vector2(marker.x / 144, marker.y / 120);
            float width = Mathf.Clamp(cityInterior.layout.height * .025f, 8, 17);
            var facade = cityViews.Get(access.FacadeKey, level);
            float floor = facade.BottomAt(anchor.x, (width * .5f) / artwork.width);
            Vector2 threshold = artwork.min + Vector2.Scale(artwork.size, anchor);
            threshold.y = Mathf.Max(threshold.y, artwork.y + floor * artwork.height + width * .5f + 1);
            Vector2 door = access.Artwork.ChangeCoordinatesTo(cityInterior, threshold);
            access.Door = door;
            float landing = door.y + (access.SideStreet ? width * 1.1f : 0);
            // Keep the farm branch on the street even at shorter window sizes.
            if (access.SideStreet) landing = Mathf.Min(landing, street.yMax - width * .2f);
            Vector2 elbow = new Vector2(door.x, landing);
            float joinX = access.SideStreet ? street.center.x : door.x;
            Vector2 corner = new Vector2(joinX, landing);
            Vector2 join = new Vector2(joinX, access.SideStreet ? landing : street.center.y);
            PlaceRoad(access.Approach[0], door, elbow, width, true);
            PlaceRoad(access.Approach[1], elbow, corner, width, false);
            PlaceRoad(access.Approach[2], corner, join, width, true);
            QueueVegetationLayout();

            if (access.Yard == null) return;
            PlaceYard(access.Yard[0], door, new Vector2(-1.25f, .1f), new Vector2(.86f, .86f), width, level >= 1);
            PlaceYard(access.Yard[1], door, new Vector2(1.65f, .28f), new Vector2(1.35f, .93f), width, level >= 2);
            PlaceYard(access.Yard[2], door, new Vector2(-2.05f, .26f), new Vector2(.85f, 1.38f), width, level >= 3);
            PlaceYard(access.Yard[3], door, new Vector2(2.55f, .45f), new Vector2(.8f, .95f), width, level >= 3 && game.CityLevel >= 2);
            PlaceYard(access.Yard[4], door, new Vector2(-2.63f, .62f), new Vector2(.93f, .86f), width, level >= 2 && game.CityLevel >= 2);
        }

        static void PlaceRoad(VisualElement road, Vector2 a, Vector2 b, float width, bool vertical)
        {
            float length = vertical ? Mathf.Abs(a.y - b.y) : Mathf.Abs(a.x - b.x);
            road.style.display = length > .2f ? DisplayStyle.Flex : DisplayStyle.None;
            if (length <= .2f) return;
            float half = width * .5f;
            var position = new Vector2(Mathf.Min(a.x, b.x) - half, Mathf.Min(a.y, b.y) - half);
            Vector2 size = vertical ? new Vector2(width, length + width) : new Vector2(length + width, width);
            Place(road, position, size);
        }

        void PlaceYard(VisualElement art, Vector2 door, Vector2 placement, Vector2 dimensions, float width, bool visible)
        {
            art.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (art.userData is CityMotion animation) animation.SetActive(visible);
            if (!visible) return;
            Vector2 size = dimensions * width;
            var bounds = new Rect(door + placement * width - size * .5f, size);
            foreach (var street in mainStreets)
            {
                Rect road = street.layout;
                if (!bounds.Overlaps(road)) continue;
                if (road.width > road.height)
                {
                    float above = road.yMin - size.y - 2;
                    bounds.y = above + size.y * .5f >= door.y - width * .2f ? above : road.yMax + 2;
                }
                else bounds.x = bounds.center.x < road.center.x ? road.xMin - size.x - 2 : road.xMax + 2;
            }
            Place(art, bounds.position, size);
        }

        static void Place(VisualElement element, Vector2 position, Vector2 size)
        {
            element.style.left = position.x;
            element.style.top = position.y;
            element.style.width = size.x;
            element.style.height = size.y;
        }
    }
}
