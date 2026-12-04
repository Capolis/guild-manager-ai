using System;
using UnityEngine;

namespace GuildManager
{
    internal static class ExpeditionRoutes
    {
        internal const int TrailEncounters = 5;
        internal const int TrailApproachMs = 2300;
        internal const int BossApproachMs = 5200;
        internal const int DropSlots = 7;
        internal const int FirstWood = 3;
        internal const int FirstOre = 5;

        internal readonly struct WallRoutes
        {
            public readonly string Boss;
            public readonly int Scenery;
            public readonly ForestEnemy Enemy;
            public readonly string[] Trails;
            public readonly int FirstTrailScenery;
            public readonly string BossPortrait, BossController;
            public readonly float BossScale;

            public WallRoutes(string[] trails, int firstTrailScenery, string boss, int scenery, ForestEnemy enemy,
                string portrait, string controller, float scale)
            {
                Boss = boss;
                Scenery = scenery;
                Enemy = enemy;
                Trails = trails;
                FirstTrailScenery = firstTrailScenery;
                BossPortrait = portrait;
                BossController = controller;
                BossScale = scale;
            }
        }

        // A later wall tier can have its own roster, scenery and boss configuration.
        internal static readonly WallRoutes[] Areas =
        {
            new WallRoutes(GuildCampaign.Routes, 0, "Ogro do Bosque Sombrio", 3,
                new ForestEnemy("Ogro do Bosque Sombrio", 155, 40, 8, 5, 93, 4, 1550, false),
                "ExpeditionArt/Ogre/Idle0", "ExpeditionArt/Ogre/ForestOgre", 1.32f)
        };

        internal static int Tier(GuildCampaign game, long nowMs) => Mathf.Min(game.WallLevel(nowMs), Areas.Length);
        internal static WallRoutes Boss(int tier) => Areas[tier - 1];
        internal static int EncounterCount(Expedition trip) => trip.IsBoss ? 1 : trip.isTrail ? TrailEncounters : ForestJourney.Waves;
        internal static int WalkMs(Expedition trip) => trip.IsBoss ? BossApproachMs : trip.isTrail ? TrailApproachMs : ForestJourney.ApproachMs;
        internal static ForestEnemy Enemy(Expedition trip, int wave) => trip.IsBoss ? Boss(trip.bossTier).Enemy : ForestBattle.Enemy(wave, trip.route);
        internal static int Scenery(Expedition trip) => trip.IsBoss ? Boss(trip.bossTier).Scenery :
            trip.isTrail ? Areas[trip.areaTier - 1].FirstTrailScenery + trip.route : trip.route;
        internal static int Wood(int route) => 5 + 2 * route;
        internal static int Ore(int route) => 1 + route / 2;
        internal static int Gold(Expedition trip, int drop) => trip.IsBoss ? 20 : 2 + trip.route + drop;
    }

    public sealed partial class GuildCampaign
    {
        public int ore, bossSeen, bossesDefeated;
        public int[] bossRoutesCleared;
        public long[] bossCycleStartedMs;

        void PrepareRouteProgress()
        {
            if (bossRoutesCleared == null || bossRoutesCleared.Length != ExpeditionRoutes.Areas.Length)
                Array.Resize(ref bossRoutesCleared, ExpeditionRoutes.Areas.Length);
            if (bossCycleStartedMs == null || bossCycleStartedMs.Length != ExpeditionRoutes.Areas.Length)
                Array.Resize(ref bossCycleStartedMs, ExpeditionRoutes.Areas.Length);
        }

        internal int BossProgress(int tier)
        {
            int routes = ExpeditionRoutes.Areas[tier - 1].Trails.Length;
            int count = 0;
            for (int i = 0; i < routes; i++)
                if ((bossRoutesCleared[tier - 1] & (1 << i)) != 0) count++;
            return count;
        }

        internal void RecordRouteVictory(Expedition trip)
        {
            farthest = Math.Max(farthest, trip.route + 1);
            if (!trip.isTrail || trip.IsBoss) return;
            int tier = trip.areaTier;
            if (trip.startMs < bossCycleStartedMs[tier - 1] || expeditions.Exists(item => item.bossTier == tier)) return;
            bossRoutesCleared[tier - 1] |= 1 << trip.route;
        }

        internal bool CanForge(int woodCost, int oreCost) => CanAfford(woodCost, 0) && (GuildSession.DebugMode || ore >= oreCost);

        internal bool Forge(int item, int woodCost, int oreCost)
        {
            if (!CanForge(woodCost, oreCost) || !TrySpend(woodCost, 0)) return false;
            if (!GuildSession.DebugMode) ore -= oreCost;
            stock[item]++;
            return true;
        }
    }
}
