using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        static readonly string[][] CommonerRoutines =
        {
            new[] { "Farm", "Market", "Plaza" }, new[] { "Market", "Forge", "Grave" },
            new[] { "Grave", "Plaza", "Library" }, new[] { "Market", "Inn", "Farm" },
            new[] { "Camp", "Plaza", "Warrior" }, new[] { "Plaza", "GuildHall", "Market" },
            new[] { "Farm", "Forge", "Library" }, new[] { "Library", "Grave", "Market" },
            new[] { "Market", "Gate", "Inn" }, new[] { "Plaza", "Archer", "Market" },
            new[] { "Farm", "Mage", "Plaza" }, new[] { "Market", "Chapel", "Grave" }
        };

        static readonly string[][] NobleRoutines =
        {
            new[] { "Plaza", "Library", "Market" }, new[] { "Market", "GuildHall", "Inn" },
            new[] { "Camp", "Plaza", "Market" }, new[] { "GuildHall", "Forge", "Gate" },
            new[] { "Library", "Chapel", "Plaza" }
        };

        static readonly string[] CommonerArt = { "Morador1", "Morador8", "Morador4", "Morador10", "Morador6", "Morador9",
            "Morador3", "Morador11", "Morador12", "Morador13", "Morador14", "Morador18" };
        static readonly string[] NobleArt = { "Morador5", "Morador15", "Morador7", "Morador16", "Morador2" };
        // Catalog numbers are stable, including the retired civilian numbers now used by guards.
        static readonly int[] PopulationOrder = { 1, 7, 12, 13, 2, 3, 14, 15, 4, 5, 6, 11, 16, 17, 19, 20 };
        static readonly int[] PopulationSize = { 4, 8, 16 };
        static readonly string[] HeroArt = { "Guardiao", "Batedor", "Feiticeiro", "Sacerdote", "Escudeiro" };
        static readonly string[] Cottages = { "CottageWest", "CottageRear", "Cottage" };
        const string SouthExit = "SouthExit", EastExit = "EastExit", Market = "Market", Camp = "Camp";

        readonly List<CitizenRoutine> cityCitizens = new();
        readonly List<CityWalker> cityWalkers = new();
        readonly CityHero[] cityHeroes = new CityHero[GuildCampaign.Classes.Length];
        readonly Dictionary<string, Vector2> trafficStops = new();
        VisualElement peopleLayer;
        CityHeroSkin warriorSkin, clericSkin;
        CityRoads cityRoads;
        CityWalker merchant;
        System.Random merchantRandom;
        Vector2 trafficSize;
        string merchantExit;
        bool trafficDirty, merchantAway, merchantReturning;

        sealed class CitizenRoutine
        {
            public CityWalker Walker;
            public string Home;
            public string Inside;
            public string[] Stops;
            public int Index;
        }

        enum HeroRoute { Home, ToCamp, Training, Muster, Post, Departing, Expedition, Returning, ToInn, Resting }

        sealed class CityHero
        {
            public CityWalker Walker;
            public Expedition Trip;
            public string Hall;
            public HeroRoute Route;
        }

        void SetupCityResidents()
        {
            warriorSkin = Resources.Load<CityHeroSkin>("CityMotion/WarriorTown");
            clericSkin = Resources.Load<CityHeroSkin>("CityMotion/ClericTown");
            peopleLayer = new VisualElement { name = "pessoas-da-cidade", pickingMode = PickingMode.Ignore };
            peopleLayer.AddToClassList("map-layer");
            districts.Add(peopleLayer);
            foreach (var road in roads)
                road.RegisterCallback<GeometryChangedEvent>(_ => trafficDirty = true);
            cityInterior.RegisterCallback<GeometryChangedEvent>(_ => trafficDirty = true);
            merchantRandom = new System.Random();
            trafficDirty = true;
        }

        void UpdateCityResidents(float delta)
        {
            if (peopleLayer == null) return;
            if (trafficDirty) RefreshTrafficRoads();
            if (cityRoads == null) return;
            if (merchant == null) StartCityResidents();
            ExpandPopulation();

            float dt = Mathf.Min(delta, .1f);
            foreach (var citizen in cityCitizens)
                if (citizen != roadSmith || workOnRoad == 0 && game.renovationStartMs == 0) UpdateCitizen(citizen, dt);
            UpdateMerchant(dt);
            UpdateGuards(dt);
            UpdateResearcher(dt);
            long now = GuildCampaign.Now;
            for (int i = 0; i < cityHeroes.Length; i++)
                if (game.HasHero(i)) UpdateCityHero(i, now, dt);
        }

        void RefreshTrafficRoads()
        {
            Vector2 size = districts.layout.size;
            var streets = new List<Rect>();
            foreach (var road in roads)
            {
                if (road.resolvedStyle.display == DisplayStyle.None || road.layout.width <= 0 || road.layout.height <= 0) continue;
                streets.Add(new Rect(road.ChangeCoordinatesTo(districts, Vector2.zero), road.layout.size));
            }
            if (streets.Count < mainStreets.Count || !(size.x > 0 && size.y > 0)) return;
            foreach (var access in siteAccess.Values)
                if (access.Door == Vector2.zero) return;

            trafficDirty = false;
            cityRoads = new CityRoads(streets.ToArray());
            foreach (var access in siteAccess)
                trafficStops[access.Key] = cityInterior.ChangeCoordinatesTo(districts, access.Value.Door);
            var plaza = districts.Q("plaza-walk-forecourt");
            trafficStops["Plaza"] = plaza.ChangeCoordinatesTo(districts, plaza.contentRect.center);
            var south = districts.Q("south-gateway-road");
            var east = districts.Q("east-gateway-road");
            trafficStops[SouthExit] = south.ChangeCoordinatesTo(districts, new Vector2(south.layout.width * .5f, south.layout.height - 2));
            trafficStops[EastExit] = east.ChangeCoordinatesTo(districts, new Vector2(east.layout.width - 2, east.layout.height * .5f));
            SetPatrolStops();
            var ritualPath = districts.Q("ritual-approach");
            trafficStops["Ritual"] = ritualPath.ChangeCoordinatesTo(districts, new Vector2(ritualPath.layout.width * .5f, 2));
            if (trafficSize.x > 0)
            {
                Vector2 scale = new Vector2(size.x / trafficSize.x, size.y / trafficSize.y);
                foreach (var walker in cityWalkers)
                {
                    walker.Place(cityRoads.OnRoad(Vector2.Scale(walker.Feet, scale)));
                    if (walker.Destination != null) Go(walker, walker.Destination);
                }
            }
            trafficSize = size;
            roadPlanDirty = true;
        }

        CityWalker AddWalker(string name, string art, string home, float speed, bool hero = false, bool hasSack = false)
        {
            var walker = new CityWalker(name, peopleLayer, art, speed, hero, hasSack,
                (picture, frames) => Animate(frames, "Resident", frame => picture.style.backgroundImage = new StyleBackground(frame), picture.name),
                citySprites, art == HeroArt[0] ? warriorSkin : art == HeroArt[3] ? clericSkin : null);
            cityWalkers.Add(walker);
            walker.Place(cityRoads.OnRoad(trafficStops[home]));
            return walker;
        }

        void StartCityResidents()
        {
            merchant = AddWalker("mercador", "Morador17", Market, 44, hasSack: true);
            merchant.Wait = 3;
            merchant.Show(false);
            for (int i = 0; i < cityHeroes.Length; i++)
                if (game.HasHero(i)) SpawnCityHero(i, ActiveTrip(i, GuildCampaign.Now));
        }

        void ExpandPopulation()
        {
            int target = PopulationSize[game.renovatedLevel - 1];
            while (cityCitizens.Count < target)
            {
                int index = PopulationOrder[cityCitizens.Count] - 1;
                if (index < CommonerArt.Length)
                    AddCitizen(index, Cottages[index % Cottages.Length], CommonerArt[index], CommonerRoutines[index]);
                else if (index < CommonerArt.Length + NobleArt.Length)
                {
                    int noble = index - CommonerArt.Length;
                    AddCitizen(index, "Nobles", NobleArt[noble], NobleRoutines[noble]);
                }
                else if (index == 18)
                    AddCitizen(index, "CottageRear", "Morador19", new[] { "Grave", "Farm", "Market" });
                else
                    AddCitizen(index, "Nobles", "Morador20", new[] { "Library", "Market", "Plaza" });
            }
        }

        void AddCitizen(int i, string home, string art, string[] stops)
        {
            var walker = AddWalker($"morador-{i+1}", art, home, 40 + (i * 7 % 14));
            var citizen = new CitizenRoutine { Walker = walker, Home = home, Stops = stops };
            cityCitizens.Add(citizen);
            if (art == "Morador18") roadSmith = citizen;
            // Spread the first legs through the map so houses don't release everyone at once.
            UpdateCitizen(citizen, 0);
            string stop = walker.Destination;
            if (walker.Move(1.5f + (i * 13 % 84) / 10f)) ArriveCitizen(citizen, stop);
            if (!walker.Moving) walker.Wait = 1.5f + (i % 4) * .7f;
        }

        bool Go(CityWalker walker, string destination)
        {
            if (!cityRoads.Route(walker.Feet, trafficStops[destination], walker.Path)) return false;
            walker.Begin(destination);
            return true;
        }

        void UpdateCitizen(CitizenRoutine citizen, float dt)
        {
            var walker = citizen.Walker;
            string stop = walker.Destination;
            if (walker.Move(dt)) ArriveCitizen(citizen, stop);
            if (walker.Moving || !walker.Ready(dt)) return;

            string next = citizen.Index == citizen.Stops.Length ? citizen.Home : citizen.Stops[citizen.Index];
            // Only visit class halls once the building has opened.
            if (game.Building(next) == 0)
            {
                citizen.Index++;
                return;
            }
            if (citizen.Inside != null) walker.Place(cityRoads.OnRoad(trafficStops[citizen.Inside]));
            if (Go(walker, next))
            {
                walker.Show(true);
                citizen.Inside = null;
                citizen.Index = (citizen.Index + 1) % (citizen.Stops.Length + 1);
            }
            else walker.Wait = 1;
        }

        static void ArriveCitizen(CitizenRoutine citizen, string stop)
        {
            citizen.Walker.Wait = 2.2f + (citizen.Index * 3 + citizen.Walker.Speed) % 5;
            if (stop is "Plaza" or "Grave") return;
            citizen.Inside = stop;
            citizen.Walker.Show(false);
        }

        void UpdateMerchant(float dt)
        {
            if (merchant.Move(dt))
            {
                if (merchantReturning)
                {
                    merchantReturning = false;
                    merchant.CarrySack(true);
                    merchant.Show(false);
                    merchant.Wait = 6 + merchantRandom.Next(9);
                }
                else
                {
                    merchantAway = true;
                    merchant.Show(false);
                    merchant.Wait = 8 + merchantRandom.Next(10);
                }
            }
            if (merchant.Moving || !merchant.Ready(dt)) return;
            if (merchantAway)
            {
                if (!Go(merchant, Market)) { merchant.Wait = 1; return; }
                merchantAway = false;
                merchantReturning = true;
                merchant.CarrySack(false);
                merchant.Show(true);
            }
            else
            {
                merchantExit = merchantRandom.Next(2) == 0 ? SouthExit : EastExit;
                if (Go(merchant, merchantExit)) merchant.Show(true);
                else merchant.Wait = 1;
            }
        }

        Expedition ActiveTrip(int hero, long now)
        {
            foreach (var trip in game.expeditions)
                if (trip.HoldsHeroInTravel(now) && (trip.team & (1 << hero)) != 0) return trip;
            return null;
        }

        CityHero SpawnCityHero(int index, Expedition existingTrip)
        {
            string hall = GuildCampaign.Sites[2 + GuildCampaign.HeroClass(index)];
            long recovery = game.recoverAtMs[index];
            bool inInn = recovery > 0 || (existingTrip?.restBooked == true && recovery == 0);
            bool atGate = !inInn && existingTrip != null &&
                (!existingTrip.departing || (existingTrip.exitedHeroes & (1 << index)) != 0);
            atGate |= (game.returningToHall & (1 << index)) != 0 && !inInn;
            var walker = AddWalker($"heroi-{index}", HeroArt[index], inInn ? "Inn" : atGate ? EastExit : hall,
                84 + index * 3, hero: true);
            walker.Show(false);
            walker.Wait = existingTrip == null ? 5 + index * 3 : 1 + index * .2f;
            HeroRoute route = inInn ? HeroRoute.Resting : atGate ? HeroRoute.Expedition :
                existingTrip != null ? HeroRoute.Muster : HeroRoute.Home;
            var hero = new CityHero { Walker = walker, Hall = hall, Trip = existingTrip, Route = route };
            cityHeroes[index] = hero;
            return hero;
        }

        void UpdateCityHero(int index, long now, float dt)
        {
            var trip = ActiveTrip(index, now);
            var hero = cityHeroes[index] ?? SpawnCityHero(index, trip);
            var walker = hero.Walker;
            long recovery = game.recoverAtMs[index];
            bool returning = (game.returningToHall & (1 << index)) != 0;
            if (recovery < 0 && hero.Route != HeroRoute.ToInn)
            {
                if (!SendHero(hero, HeroRoute.ToInn, "Inn")) return;
            }
            else if (recovery == 0 && trip?.resting != true)
            {
                if (returning)
                {
                    if (hero.Route != HeroRoute.Returning && !SendHero(hero, HeroRoute.Returning, hero.Hall)) return;
                }
                else if (trip?.departing == true && hero.Route == HeroRoute.Resting)
                {
                    if (!SendHero(hero, HeroRoute.Post, "Gate")) return;
                }
                else if (trip != hero.Trip)
                {
                    if (!SendHero(hero, trip != null ? HeroRoute.Muster : HeroRoute.Returning, hero.Hall)) return;
                }
            }
            hero.Trip = trip;
            if (walker.Move(dt))
            {
                switch (hero.Route)
                {
                    case HeroRoute.Muster:
                        walker.Show(false);
                        walker.Wait = .7f + index * .2f;
                        break;
                    case HeroRoute.ToCamp:
                        hero.Route = HeroRoute.Training;
                        walker.Wait = 5 + index;
                        walker.Train();
                        break;
                    case HeroRoute.ToInn:
                        hero.Route = HeroRoute.Resting;
                        walker.Show(false);
                        game.ArriveAtInn(index, ForestJourney.Clock);
                        GuildSession.Save();
                        Refresh();
                        break;
                    case HeroRoute.Departing:
                        hero.Route = HeroRoute.Expedition;
                        walker.Show(false);
                        if (trip != null && ForestJourney.HeroExited(game, trip, index, ForestJourney.Clock))
                        {
                            GuildSession.Save();
                            Refresh();
                        }
                        break;
                    case HeroRoute.Returning:
                        if (returning)
                        {
                            game.HealInTown(index, ForestJourney.Clock);
                            GuildSession.Save();
                            Refresh();
                        }
                        hero.Route = trip?.departing == true ? HeroRoute.Muster : HeroRoute.Home;
                        walker.Show(false);
                        walker.Wait = trip?.departing == true ? 1 : 20 + index * 4;
                        break;
                }
            }
            if (walker.Moving || !walker.Ready(dt)) return;
            switch (hero.Route)
            {
                case HeroRoute.Home: SendHero(hero, HeroRoute.ToCamp, Camp); break;
                case HeroRoute.Training: SendHero(hero, HeroRoute.Returning, hero.Hall); break;
                case HeroRoute.Resting:
                    if (trip == null && game.recoverAtMs[index] == 0) SendHero(hero, HeroRoute.Returning, hero.Hall);
                    break;
                case HeroRoute.Muster: SendHero(hero, HeroRoute.Post, "Gate"); break;
                case HeroRoute.Post: SendHero(hero, HeroRoute.Departing, EastExit); break;
            }
        }

        bool SendHero(CityHero hero, HeroRoute next, string site)
        {
            if (!Go(hero.Walker, site)) return false;
            hero.Route = next;
            hero.Walker.Wait = 0;
            hero.Walker.Show(true);
            return true;
        }
    }
}
