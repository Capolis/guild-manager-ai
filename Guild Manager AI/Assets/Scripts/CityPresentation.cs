using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        readonly struct BuildingMotion
        {
            public readonly VisualElement Art;
            public readonly CityMotion Animation;
            public readonly int FirstLevel, LastLevel;
            public BuildingMotion(VisualElement art, CityMotion animation, int firstLevel, int lastLevel)
            {
                Art = art;
                Animation = animation;
                FirstLevel = firstLevel;
                LastLevel = lastLevel;
            }
        }
        readonly Dictionary<string, List<BuildingMotion>> buildingMotion = new();
        readonly Dictionary<string, RuntimeAnimatorController> cityControllers = new();
        readonly List<VisualElement> roads = new();
        readonly List<(CityMotion Animation, string Regular)> orchardTrees = new();
        readonly List<(VisualElement Art, int Level, CityMotion Animation)> cityDecorations = new();
        readonly Dictionary<string, (VisualElement Art, float Left, float Rise)> doorLights = new();
        CitySpriteBank citySprites;
        Transform motionRoot;
        int motionCount, shownCityLevel;

        void SetupCityPresentation()
        {
            citySprites = new CitySpriteBank();
            motionRoot = new GameObject("Animações da cidade").transform;
            motionRoot.SetParent(transform, false);
            var interior = districts.Q("district-interior");
            roads.Add(districts.Q("south-gateway-road"));
            roads.Add(districts.Q("east-gateway-road"));
            string[] treeTypes = { "Oak", "YoungOak", "Elm", "Oak", "YoungOak", "Elm" };
            int tree = 0, flower = 0;
            foreach (var prop in interior.Children())
            {
                if (prop.ClassListContains("road")) roads.Add(prop);
                bool shrub = prop.ClassListContains("art-Shrub");
                if (prop.ClassListContains("art-Bluebells") || prop.ClassListContains("art-Wildflower") || shrub)
                    cityDecorations.Add((prop, ++flower % 3 == 0 ? 3 : 2, null));
                bool tall = prop.ClassListContains("art-Tree") || prop.ClassListContains("art-Pine");
                if (shrub || tall) TrackVegetation(prop);
                if (!tall) continue;
                string type = treeTypes[tree++ % treeTypes.Length];
                var animation = Animate(prop, type, "Tree");
                if (tree % 3 == 2) orchardTrees.Add((animation, type));
            }

            SetupPlaza(interior);
            SetupAccess(interior);
            SetupNeighborhoods(interior);
            SetupRitual(interior);
            interior.Q("noble-yard-tree").BringToFront();

            BuildingEffect("Forge", "Smoke", "Smoke", new Rect(87, -14, 37, 42), first: 1, last: 1).style.opacity = .78f;
            BuildingEffect("Forge", "Smoke", "Smoke", new Rect(90, -24, 40, 43), first: 2).style.opacity = .78f;
            BuildingEffect("Farm", "Sails", "Sails", new Rect(0, 33, 68, 68));
            BuildingEffect("GuildHall", "Banner", "Banner", new Rect(24, 72, 16, 32), first: 3);
            BuildingEffect("GuildHall", "Banner", "Banner", new Rect(104, 72, 16, 32), first: 3);
            BuildingEffect("Market", "Pennant", "Pennant", new Rect(26, 5, 14, 30));
            BuildingEffect("Market", "Pennant", "Pennant", new Rect(102, 5, 14, 30));
            BuildingEffect("Gate", "Pennant", "Pennant", new Rect(21, 53, 15, 31), first: 2);
            BuildingEffect("Camp", "Pennant", "Pennant", new Rect(89, 16, 14, 28));

            BuildingFlame("GuildHall", 18, 23);
            BuildingFlame("Gate", 16, 20);
            BuildingFlame("Forge", 12, 19);
            BuildingFlame("Cottage", 13, 21);
            BuildingFlame("Storehouse", 34, 22);
            BuildingFlame("Nobles", 16, 25);
            BuildingFlame("Guard", 17, 22);
            BuildingFlame("Warrior", 15, 23);
            BuildingFlame("Archer", 15, 22);
            BuildingFlame("Mage", 13, 24);
            BuildingFlame("Chapel", 16, 23);
            BuildingFlame("Library", 15, 23);
            BuildingFlame("Inn", 18, 21);
        }

        CityMotion Animate(VisualElement element, string sequence, string controller) =>
            Animate(sequence, controller, sprite => element.style.backgroundImage = new StyleBackground(sprite), element.name);

        CityMotion Animate(string sequence, string controller, System.Action<Sprite> present, string label)
            => Animate(citySprites.Get(sequence), controller, present, string.IsNullOrEmpty(label) ? sequence : label);

        CityMotion Animate(Sprite[] frames, string controller, System.Action<Sprite> present, string label)
        {
            if (!cityControllers.TryGetValue(controller, out var graph))
            {
                graph = Resources.Load<RuntimeAnimatorController>("CityMotion/" + controller);
                cityControllers.Add(controller, graph);
            }
            var actor = new GameObject(label, typeof(CityMotion));
            actor.transform.SetParent(motionRoot, false);
            var motion = actor.GetComponent<CityMotion>();
            motion.Bind(graph, frames, present, Mathf.Repeat(++motionCount * .381966f, 1));
            return motion;
        }

        VisualElement BuildingEffect(string key, string sequence, string controller, Rect rect, int first = 1, int last = 3)
        {
            var art = districts.Q("site-" + key).Q(className: "building");
            var layer = art.Q("facade-effects");
            if (layer == null)
            {
                layer = new VisualElement { name = "facade-effects", pickingMode = PickingMode.Ignore };
                layer.AddToClassList("city-prop");
                art.Add(layer);
                var effects = layer;
                void PositionEffects()
                {
                    Rect fit = CitySiteButton.FitPicture(art.contentRect, 144, 120);
                    if (fit.width > 0) Place(effects, fit.position, fit.size);
                }
                art.RegisterCallback<GeometryChangedEvent>(_ => PositionEffects());
                PositionEffects();
            }
            var effect = PropBox(layer, sequence, new Rect(rect.x / 144, rect.y / 120, rect.width / 144, rect.height / 120));
            var animation = Animate(effect, sequence, controller);
            animation.name = key + " " + sequence;
            if (!buildingMotion.TryGetValue(key, out var displays))
                buildingMotion.Add(key, displays = new List<BuildingMotion>());
            displays.Add(new BuildingMotion(effect, animation, first, last));
            return effect;
        }

        void BuildingFlame(string key, float left, float rise)
        {
            var flame = BuildingEffect(key, "Flame", "Flame", new Rect(0, 0, 18, 18));
            flame.name = "door-flame-" + key;
            flame.style.opacity = .84f;
            doorLights.Add(key, (flame, left, rise));
            PositionDoorLight(key, game.Building(key));
        }

        void PositionDoorLight(string key, int level)
        {
            if (!doorLights.TryGetValue(key, out var light)) return;
            Vector2 door = siteAccess[key].Thresholds[level];
            light.Art.style.left = Length.Percent((door.x - light.Left - 9) * 100 / 144);
            light.Art.style.top = Length.Percent((door.y - light.Rise - 9) * 100 / 120);
        }

        void UpdateBuildingMotion(string key, int level)
        {
            PositionDoorLight(key, level);
            if (!buildingMotion.TryGetValue(key, out var effects)) return;
            foreach (var effect in effects)
            {
                bool visible = level >= effect.FirstLevel && level <= effect.LastLevel;
                effect.Art.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                effect.Animation.SetActive(visible);
            }
        }

        static VisualElement PropBox(VisualElement parent, string sequence, Rect rect)
        {
            var item = new VisualElement { name = "motion-" + sequence, pickingMode = PickingMode.Ignore };
            item.AddToClassList("city-prop");
            item.style.left = Length.Percent(rect.x * 100);
            item.style.top = Length.Percent(rect.y * 100);
            item.style.width = Length.Percent(rect.width * 100);
            item.style.height = Length.Percent(rect.height * 100);
            parent.Add(item);
            return item;
        }

        void AddProp(VisualElement parent, string sequence, Rect rect, string controller = null, int fromLevel = 1)
        {
            var item = PropBox(parent, sequence, rect);
            CityMotion animation = null;
            if (controller == null) item.style.backgroundImage = new StyleBackground(citySprites.Get(sequence)[0]);
            else animation = Animate(item, sequence, controller);
            if (fromLevel > 1) cityDecorations.Add((item, fromLevel, animation));
        }

        void ApplyCityLevel()
        {
            int level = game.CityLevel;
            if (level == shownCityLevel) return;
            shownCityLevel = level;
            foreach (var tree in orchardTrees)
                tree.Animation.UseFrames(citySprites.Get(level >= 2 ? "Orchard" : tree.Regular));
            foreach (var prop in cityDecorations)
            {
                bool visible = level >= prop.Level;
                prop.Art.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (prop.Animation != null) prop.Animation.SetActive(visible);
            }
            LayoutAllAccess();
        }

        void UpdateEastGateway(int level)
        {
            var gate = districts.Q("east-gateway");
            gate.style.display = level < 2 ? DisplayStyle.None : DisplayStyle.Flex;
            if (level > 1) gate.style.backgroundImage = new StyleBackground(cityViews.Get("EastGate", level).Normal);
        }

        void SetupPlaza(VisualElement interior)
        {
            var park = interior.Q("plaza-park");
            var fountain = park.Q("site-Plaza");
            var footpaths = new VisualElement { name = "plaza-paths", pickingMode = PickingMode.Ignore };
            footpaths.AddToClassList("map-layer");
            park.Insert(0, footpaths);
            PlazaWalk(footpaths, "entry", new Rect(.47f, .08f, .09f, .70f));
            PlazaWalk(footpaths, "forecourt", new Rect(.47f, .704f, .365f, .11f));
            PlazaWalk(footpaths, "exit", new Rect(.47f, .752f, .09f, .263f));

            AddProp(park, "CrystalTree", new Rect(.06f, .20f, .43f, .47f), "CrystalTree");
            AddProp(park, "Goddess", new Rect(.54f, .21f, .32f, .34f));
            foreach (float x in new[] { -.125f, .895f })
            {
                AddProp(park, "Bench", new Rect(x-.01f, .58f, .24f, .16f), fromLevel: 2);
                AddProp(park, "BlueFlowers", new Rect(x, .02f, .16f, .13f), fromLevel: 2);
                AddProp(park, "GoldFlowers", new Rect(x+.06f, .79f, .13f, .12f), fromLevel: 2);
                AddProp(park, "RedFlowers", new Rect(x+.02f, .86f, .11f, .095f), fromLevel: 3);
            }
            foreach (float x in new[] { .11f, .81f })
            {
                AddProp(park, "Planter", new Rect(x, -.025f, .08f, .105f), fromLevel: 3);
                AddProp(park, "Planter", new Rect(x, .89f, .08f, .105f), fromLevel: 3);
                AddProp(park, "Lantern", new Rect(x, .07f, .09f, .14f), "Lantern", 2);
                AddProp(park, "Lantern", new Rect(x, .77f, .09f, .14f), "Lantern", 3);
            }
            fountain.BringToFront();
            Animate(fountain.Q(className: "building"), "Fountain", "Fountain");
            interior.RegisterCallback<GeometryChangedEvent>(e => PositionPlaza(park, e.newRect.size));
            PositionPlaza(park, interior.contentRect.size);
        }

        void PlazaWalk(VisualElement parent, string part, Rect area)
        {
            var road = AddRoad(parent, "plaza-walk-" + part);
            road.style.left = Length.Percent(area.x * 100);
            road.style.top = Length.Percent(area.y * 100);
            road.style.width = Length.Percent(area.width * 100);
            road.style.height = Length.Percent(area.height * 100);
        }

        static void PositionPlaza(VisualElement park, Vector2 size)
        {
            float diameter = Mathf.Min(size.x * .174f, size.y * .346f);
            if (!(diameter > 0)) return;
            park.style.width = park.style.height = diameter;
            park.style.left = size.x * .449f - diameter * .5f;
            park.style.top = size.y * .409f - diameter * .5f;
        }

        void DisposeCityPresentation()
        {
            if (motionRoot != null)
            {
                motionRoot.gameObject.SetActive(false);
                Destroy(motionRoot.gameObject);
            }
            citySprites?.Dispose();
        }
    }
}
