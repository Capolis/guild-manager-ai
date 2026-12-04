using System.Collections.Generic;
using UnityEngine;

namespace GuildManager
{
    internal sealed class CityRoads
    {
        readonly Rect[] roads;
        readonly List<int>[] junctions;
        readonly List<Vector2> points = new();
        readonly List<List<(int Point, float Distance)>> links = new();

        internal CityRoads(Rect[] roads)
        {
            this.roads = roads;
            junctions = new List<int>[roads.Length];
            for (int i = 0; i < roads.Length; i++) junctions[i] = new List<int>();
            for (int i = 0; i < roads.Length; i++)
            for (int j = i + 1; j < roads.Length; j++)
            {
                Rect a = roads[i], b = roads[j];
                Vector2 near = Vector2.Max(a.min, b.min), far = Vector2.Min(a.max, b.max);
                if (far.x - near.x < .2f || far.y - near.y < .2f) continue;
                int crossing = points.Count;
                points.Add((near + far) * .5f);
                links.Add(new List<(int, float)>());
                AddCrossing(i, crossing);
                AddCrossing(j, crossing);
            }
        }

        void AddCrossing(int road, int crossing)
        {
            foreach (int other in junctions[road])
            {
                float distance = Vector2.Distance(points[other], points[crossing]);
                links[crossing].Add((other, distance));
                links[other].Add((crossing, distance));
            }
            junctions[road].Add(crossing);
        }

        internal Vector2 OnRoad(Vector2 position)
        {
            int road = Nearest(position);
            return road >= 0 ? Within(roads[road], position) : position;
        }

        internal bool Route(Vector2 from, Vector2 to, List<Vector2> route)
        {
            route.Clear();
            int startRoad = Nearest(from), endRoad = Nearest(to);
            if (startRoad < 0 || endRoad < 0) return false;
            Vector2 start = Within(roads[startRoad], from), end = Within(roads[endRoad], to);
            if (startRoad == endRoad) { route.Add(end); return true; }

            int count = points.Count;
            var distance = new float[count];
            var previous = new int[count];
            var visited = new bool[count];
            for (int i = 0; i < count; i++) { distance[i] = float.PositiveInfinity; previous[i] = -1; }
            foreach (int node in junctions[startRoad]) distance[node] = Vector2.Distance(start, points[node]);
            int last = -1;
            float best = float.PositiveInfinity;
            while (true)
            {
                int next = -1;
                float shortest = best;
                for (int i = 0; i < count; i++)
                    if (!visited[i] && distance[i] < shortest) { next = i; shortest = distance[i]; }
                if (next < 0) break;
                visited[next] = true;
                if (junctions[endRoad].Contains(next))
                {
                    float total = shortest + Vector2.Distance(points[next], end);
                    if (total < best) { last = next; best = total; }
                }
                foreach (var link in links[next])
                {
                    float through = shortest + link.Distance;
                    if (through >= distance[link.Point]) continue;
                    distance[link.Point] = through;
                    previous[link.Point] = next;
                }
            }
            if (last < 0) return false;
            route.Add(end);
            for (int node = last; node >= 0; node = previous[node]) route.Add(points[node]);
            route.Reverse();
            return true;
        }

        int Nearest(Vector2 position)
        {
            int road = -1;
            float best = float.PositiveInfinity;
            bool onRoad = false;
            for (int i = 0; i < roads.Length; i++)
            {
                bool inside = roads[i].Contains(position);
                if (onRoad && !inside) continue;
                if (inside && !onRoad) { onRoad = true; best = float.PositiveInfinity; }
                float distance = (Within(roads[i], position) - position).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                road = i;
            }
            return road;
        }

        static Vector2 Within(Rect street, Vector2 position)
        {
            float xInset = Mathf.Min(street.width / 3, 2), yInset = Mathf.Min(street.height / 3, 2);
            return new Vector2(Mathf.Clamp(position.x, street.xMin + xInset, street.xMax - xInset),
                Mathf.Clamp(position.y, street.yMin + yInset, street.yMax - yInset));
        }
    }
}
