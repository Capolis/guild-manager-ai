using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        void SetupNeighborhoods(VisualElement interior)
        {
            var ground = new VisualElement { name = "neighborhood-ground", pickingMode = PickingMode.Ignore };
            ground.AddToClassList("map-layer");
            interior.Insert(0, ground);
            var cottageYard = Plot(ground, "cottage-dirt", "FarmyardSoil", new Rect(.005f, .367f, .146f, .181f));
            cottageYard.AddToClassList("terrain-patch");
            Plot(ground, "farm-wheat", "FarmWheat", new Rect(.220f, .887f, .092f, .110f));
            Plot(ground, "farm-greens", "FarmGreens", new Rect(.324f, .890f, .092f, .110f));

            var estates = new VisualElement { name = "estate-enclosures", pickingMode = PickingMode.Ignore };
            estates.AddToClassList("map-layer");
            interior.Insert(interior.IndexOf(interior.Q("site-Nobles")), estates);

            EstateEdge(estates, "noble-fence-rear", "EstateIron", new Rect(.354f, .010f, .199f, .035f));
            EstateEdge(estates, "noble-fence-west", "EstateIronSide", new Rect(.354f, .023f, .009f, .229f), true);
            EstateEdge(estates, "noble-fence-east-rear", "EstateIronSide", new Rect(.550f, .023f, .009f, .114f), true);
            EstateEdge(estates, "noble-fence-east-front", "EstateIronSide", new Rect(.550f, .180f, .009f, .072f), true);
            EstateEdge(estates, "noble-fence-front-left", "EstateIron", new Rect(.354f, .230f, .089f, .035f));
            EstateEdge(estates, "noble-fence-front-right", "EstateIron", new Rect(.473f, .230f, .085f, .035f));

            EstateEdge(estates, "guard-wall-rear", "GuardStone", new Rect(.560f, .012f, .117f, .032f));
            EstateEdge(estates, "guard-wall-east", "GuardStoneSide", new Rect(.668f, .021f, .011f, .237f), true);
            EstateEdge(estates, "guard-wall-west-rear", "GuardStoneSide", new Rect(.559f, .021f, .011f, .116f), true);
            EstateEdge(estates, "guard-wall-west-front", "GuardStoneSide", new Rect(.559f, .180f, .011f, .078f), true);
            EstateEdge(estates, "guard-wall-front-left", "GuardStone", new Rect(.559f, .232f, .044f, .034f));
            EstateEdge(estates, "guard-wall-front-right", "GuardStone", new Rect(.639f, .232f, .040f, .034f));

            // Join the side opening to the courtyards on both sides of the fence.
            DistrictRoad("estate-link-nobles", new Rect(.452f, .214f, .064f, .021f));
            DistrictRoad("estate-link-west-bend", new Rect(.503f, .149f, .012f, .081f));
            DistrictRoad("guard-side-access", new Rect(.503f, .148f, .088f, .021f));
            DistrictRoad("estate-link-east-bend", new Rect(.579f, .148f, .012f, .080f));
            DistrictRoad("estate-link-guard", new Rect(.581f, .209f, .055f, .021f));
            DistrictRoad("farm-field-access", new Rect(.311f, .850f, .012f, .140f));
            DistrictRoad("ritual-approach", new Rect(.326f, .800f, .012f, .058f));
        }

        VisualElement Plot(VisualElement parent, string name, string asset, Rect area)
        {
            var element = PropBox(parent, asset, area);
            element.name = name;
            element.style.backgroundImage = new StyleBackground(cityViews.Get(asset, 1).Normal);
            return element;
        }

        void EstateEdge(VisualElement parent, string name, string asset, Rect area, bool vertical = false)
        {
            var edge = Plot(parent, name, asset, area);
            edge.AddToClassList(vertical ? "estate-edge-vertical" : "estate-edge-horizontal");
            edge.style.backgroundRepeat = new BackgroundRepeat(vertical ? Repeat.NoRepeat : Repeat.Repeat,
                vertical ? Repeat.Repeat : Repeat.NoRepeat);
        }

        void DistrictRoad(string name, Rect area)
        {
            var road = AddRoad(entranceRoads, name);
            road.style.left = Length.Percent(area.x * 100);
            road.style.top = Length.Percent(area.y * 100);
            road.style.width = Length.Percent(area.width * 100);
            road.style.height = Length.Percent(area.height * 100);
        }
    }
}
