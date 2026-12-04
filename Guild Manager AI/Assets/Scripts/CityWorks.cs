using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        readonly Dictionary<string, VisualElement> constructionClouds = new();
        readonly List<(VisualElement Art, float RevealAt)> roadSections = new();
        readonly List<Vector2> repairPath = new();
        readonly List<float> repairDistances = new();
        VisualElement worksLayer, wallClouds, roadCloud;
        CitizenRoutine roadSmith;
        long workOnRoad;
        int paintedWall, paintedRoad;
        bool roadPlanDirty;

        void PaintInfrastructure(long now)
        {
            if (paintedRoad != game.renovatedLevel)
            {
                paintedRoad = game.renovatedLevel;
                foreach (var road in roads) PaintRoad(road, paintedRoad);
            }
            int wall = game.WallLevel(now);
            if (paintedWall == wall) return;
            paintedWall = wall;
            districts.Q("site-Wall").Q(className: "building").style.backgroundImage = new StyleBackground(cityViews.Get("Wall", wall).Normal);
        }

        void PaintRoad(VisualElement road, int level)
        {
            road.style.backgroundImage = new StyleBackground(cityViews.Get("CityRoad", level).Normal);
            Color ground = level switch
            {
                1 => new Color32(157, 110, 73, 255),
                2 => new Color32(173, 144, 112, 255),
                _ => new Color32(100, 117, 132, 255)
            };
            road.style.backgroundColor = ground;
            road.style.unityBackgroundImageTintColor = level == 3 ? new Color(.81f, .94f, 1) : Color.white;
        }

        void PresentTownWorks(long now)
        {
            if (peopleLayer == null || districts.layout.width <= 0) return;
            PaintInfrastructure(now);
            foreach (string key in GuildCampaign.Sites)
            {
                bool active = game.ConstructionDeadline(key) > 0;
                if (!constructionClouds.TryGetValue(key, out var cloud))
                {
                    if (!active) continue;
                    cloud = MakeCloud("fumaca-da-obra-" + key, WorkLayer(), Rect.zero);
                    constructionClouds.Add(key, cloud);
                }
                ShowCloud(cloud, active);
                if (!active) continue;
                var art = siteAccess[key].Artwork;
                Rect picture = CitySiteButton.FitPicture(art.contentRect, 144, 120);
                Vector2 start = art.ChangeCoordinatesTo(districts, picture.position - picture.size * .22f);
                Place(cloud, start, picture.size * 1.44f);
            }

            bool rebuildingWall = game.renovationStartMs > 0 && now < game.renovationStartMs + GuildCampaign.ConstructionDurationMs;
            if (rebuildingWall && wallClouds == null) CreateWallClouds();
            if (wallClouds != null)
            {
                wallClouds.style.display = rebuildingWall ? DisplayStyle.Flex : DisplayStyle.None;
                foreach (var cloud in wallClouds.Children()) ShowCloud(cloud, rebuildingWall);
            }
            PresentRoadWork(now);
        }

        VisualElement WorkLayer()
        {
            if (worksLayer != null) return worksLayer;
            worksLayer = new VisualElement { name = "obras-da-cidade", pickingMode = PickingMode.Ignore };
            worksLayer.AddToClassList("map-layer");
            districts.Insert(districts.IndexOf(peopleLayer), worksLayer);
            return worksLayer;
        }

        VisualElement MakeCloud(string name, VisualElement parent, Rect area)
        {
            var cloud = PropBox(parent, "WorkCloud", area);
            cloud.name = name;
            cloud.AddToClassList("work-cloud");
            cloud.userData = Animate(cloud, "WorkCloud", "WorkCloud");
            return cloud;
        }

        static void ShowCloud(VisualElement cloud, bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (cloud.style.display.value == display) return;
            cloud.style.display = display;
            ((CityMotion)cloud.userData).SetActive(visible);
        }

        void CreateWallClouds()
        {
            wallClouds = new VisualElement { name = "fumaca-da-muralha", pickingMode = PickingMode.Ignore };
            wallClouds.AddToClassList("map-layer");
            WorkLayer().Add(wallClouds);
            for (int i = 0; i < 11; i++)
            {
                float x = i * .09f - .025f;
                MakeCloud("muralha-norte-" + i, wallClouds, new Rect(x, -.024f + (i % 3) * .008f, .14f, .117f));
                MakeCloud("muralha-sul-" + i, wallClouds, new Rect(x, .91f - (i % 3) * .008f, .14f, .117f));
            }
            for (int i = 0; i < 7; i++)
            {
                float y = .085f + i * .121f;
                MakeCloud("muralha-oeste-" + i, wallClouds, new Rect(-.024f + (i % 2) * .008f, y, .078f, .16f));
                MakeCloud("muralha-leste-" + i, wallClouds, new Rect(.952f - (i % 2) * .008f, y, .078f, .16f));
            }
        }

        void PresentRoadWork(long now)
        {
            if (roadSmith == null) return;
            long started = game.renovationStartMs;
            if (started == 0)
            {
                if (workOnRoad == 0) return;
                ClearRoadSections();
                if (roadCloud != null) ShowCloud(roadCloud, false);
                roadSmith.Walker.ClearRoute();
                workOnRoad = 0;
                return;
            }

            if (workOnRoad != started || roadPlanDirty)
            {
                if (workOnRoad != started)
                {
                    roadSmith.Inside = null;
                    roadSmith.Walker.ClearRoute();
                    roadSmith.Walker.Show(true);
                }
                workOnRoad = started;
                RebuildRepairPath();
            }
            if (repairDistances.Count < 2) return;
            roadCloud ??= MakeCloud("po-da-estrada", WorkLayer(), Rect.zero);
            float progress = Mathf.Clamp01((now - started) / (float)GuildCampaign.RoadWorkDurationMs);
            float segment = progress * 11;
            float cycle = segment - Mathf.Floor(segment);
            float travel = (Mathf.Floor(segment) + Mathf.Min(1, cycle / .73f)) / 11;
            Vector2 at = RepairPoint(travel);
            if (cycle < .73f) roadSmith.Walker.WalkTowards(at);
            else roadSmith.Walker.StandAt(at);
            ShowCloud(roadCloud, true);
            roadCloud.style.opacity = cycle < .73f ? .76f : 1;
            Place(roadCloud, at - new Vector2(28, 26), new Vector2(57, 37));
            foreach (var section in roadSections)
            {
                float opacity = Mathf.Clamp01((travel - section.RevealAt) * 80 + .05f);
                section.Art.style.opacity = opacity;
            }
        }

        void ClearRoadSections()
        {
            foreach (var section in roadSections) section.Art.RemoveFromHierarchy();
            roadSections.Clear();
        }

        void RebuildRepairPath()
        {
            roadPlanDirty = false;
            ClearRoadSections();
            repairPath.Clear();
            repairDistances.Clear();
            if (cityRoads == null) return;

            Vector2 RoadPoint(string name, float x, float y)
            {
                var road = cityInterior.Q(name);
                return road.ChangeCoordinatesTo(districts, Vector2.Scale(road.layout.size, new Vector2(x, y)));
            }

            var points = new[]
            {
                RoadPoint("street-north", .004f, .5f), RoadPoint("street-north", .993f, .5f),
                RoadPoint("street-clerics", .03f, .5f), trafficStops[EastExit],
                RoadPoint("street-center", .01f, .5f), RoadPoint("street-south", .02f, .5f),
                RoadPoint("street-farm-lane", .5f, .97f), trafficStops[SouthExit]
            };
            var leg = new List<Vector2>();
            Vector2 position = cityRoads.OnRoad(points[0]);
            repairPath.Add(position);
            repairDistances.Add(0);
            foreach (var destination in points)
            {
                if (!cityRoads.Route(position, destination, leg)) continue;
                foreach (var next in leg)
                {
                    float length = Vector2.Distance(position, next);
                    if (length < .02f) continue;
                    repairPath.Add(next);
                    repairDistances.Add(repairDistances[^1] + length);
                    position = next;
                }
            }
            if (repairDistances.Count < 2) return;

            foreach (var road in roads)
            {
                Vector2 size = road.layout.size;
                if (road.resolvedStyle.display == DisplayStyle.None || !(size.x > 0 && size.y > 0)) continue;
                bool horizontal = size.x >= size.y;
                int count = Mathf.Max(1, Mathf.CeilToInt((horizontal ? size.x : size.y) / 25));
                Vector2 piece = horizontal ? new Vector2(size.x / count, size.y) : new Vector2(size.x, size.y / count);
                road.style.overflow = Overflow.Hidden;
                for (int i = 0; i < count; i++)
                {
                    Vector2 start = horizontal ? new Vector2(piece.x * i, 0) : new Vector2(0, piece.y * i);
                    Vector2 center = road.ChangeCoordinatesTo(districts, start + piece * .5f);
                    var section = new VisualElement { pickingMode = PickingMode.Ignore };
                    section.AddToClassList("road-resurfaced");
                    road.Add(section);
                    Place(section, start, piece + Vector2.one * .25f);
                    PaintRoad(section, game.renovatedLevel + 1);
                    roadSections.Add((section, Mathf.Min(.985f, RepairProgressNear(center))));
                }
            }
        }

        Vector2 RepairPoint(float progress)
        {
            float wanted = repairDistances[^1] * progress;
            for (int i = 1; i < repairPath.Count; i++)
            {
                if (repairDistances[i] < wanted) continue;
                return Vector2.Lerp(repairPath[i - 1], repairPath[i],
                    Mathf.InverseLerp(repairDistances[i - 1], repairDistances[i], wanted));
            }
            return repairPath[^1];
        }

        float RepairProgressNear(Vector2 point)
        {
            float best = float.MaxValue, travel = 0;
            for (int i = 1; i < repairPath.Count; i++)
            {
                Vector2 start = repairPath[i - 1], span = repairPath[i] - start;
                float along = Mathf.Clamp01(Vector2.Dot(point - start, span) / span.sqrMagnitude);
                float distance = (point - (start + span * along)).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                travel = Mathf.Lerp(repairDistances[i - 1], repairDistances[i], along);
            }
            return travel / repairDistances[^1];
        }
    }
}
