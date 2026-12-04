using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        static readonly string[][] GuardRoutes =
        {
            new[] { "NobleWest", "Post:Nobles", "NobleSide", "NobleEast", "Post:Nobles", "NobleWest", "Post:CottageWest" },
            new[] { "Post:Guard", "Post:Forge", "Post:Cottage", "Post:Storehouse", "Post:Market" },
            new[] { "Post:GuildHall", "Post:Library", "Post:Farm", "Post:Inn" },
            new[] { "Post:Warrior", "Post:Gate", "Post:Archer", "Post:Camp" },
            new[] { "Post:Mage", "Post:Chapel", "Post:Warrior", "Post:Gate" },
            new[] { "Post:Guard", "Post:Camp", "Post:Inn", "Post:Market", "Post:CottageRear" }
        };
        static readonly string[] GuardArt = { "Morador13", "Morador11", "Morador12", "Patrulheiro", "Sentinela", "Vigia" };
        readonly CityWalker[] guards = new CityWalker[GuardRoutes.Length];
        readonly int[] guardStop = new int[GuardRoutes.Length];

        void SetPatrolStops()
        {
            // Stand by the left edge of the paved doorstep.
            foreach (string site in siteAccess.Keys)
                trafficStops["Post:" + site] = cityRoads.OnRoad(trafficStops[site] + Vector2.left * 5);
            var north = cityInterior.Q("street-north");
            trafficStops["NobleWest"] = north.ChangeCoordinatesTo(districts, new Vector2(north.layout.width * .38f, north.layout.height * .5f));
            trafficStops["NobleEast"] = north.ChangeCoordinatesTo(districts, new Vector2(north.layout.width * .584f, north.layout.height * .5f));
            var link = cityInterior.Q("guard-side-access");
            trafficStops["NobleSide"] = link.ChangeCoordinatesTo(districts, link.contentRect.center);
        }

        void UpdateGuards(float delta)
        {
            int count = game.CityLevel * 2;
            for (int i = 0; i < count; i++)
            {
                var walker = guards[i];
                if (walker == null)
                {
                    walker = AddWalker("guarda-" + (i + 1), GuardArt[i], i == 0 ? "NobleWest" : "Post:Guard", 43 + i * 2);
                    guards[i] = walker;
                    walker.Wait = .4f + i * .75f;
                }
                walker.Show(true);
                string current = walker.Destination;
                if (walker.Move(delta))
                {
                    walker.Wait = current.StartsWith("Post:Cottage") ? 1 : current.StartsWith("Post:") ? 2.8f : .2f;
                    continue;
                }
                if (walker.Moving || !walker.Ready(delta)) continue;
                var itinerary = GuardRoutes[i];
                string stop = itinerary[guardStop[i]];
                if (!stop.StartsWith("Post:") || game.Building(stop.Substring(5)) > 0)
                {
                    if (!Go(walker, stop)) { walker.Wait = .5f; continue; }
                }
                guardStop[i] = (guardStop[i] + 1) % itinerary.Length;
            }
            for (int i = count; i < guards.Length; i++) guards[i]?.Show(false);
        }
    }
}
