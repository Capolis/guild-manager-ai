using System;
using UnityEngine;

namespace GuildManager
{
    internal readonly struct HeroStats
    {
        internal readonly float Attack, Intelligence, Agility, Vitality, Luck, Damage, Armor, Ward,
            Dodge, Resistance, Accuracy, Speed, Tenacity, Penetration, Critical, CriticalDamage;
        internal readonly int MaxHealth;
        internal readonly bool Magical;

        // The GDD tables define level-one values and growth. Derived bonuses use growth above that baseline.
        static readonly float[][] Bases =
        {
            new float[] { 10, 2, 4, 10, 3, 150, 10, 15, 5, 2, 5, 90, .8f, 0, 5, 150 },
            new float[] { 6, 4, 10, 5, 6, 100, 8, 8, 8, 5, 2, 95, 1.2f, 0, 10, 150 },
            new float[] { 2, 10, 4, 3, 4, 70, 12, 4, 15, 2, 3, 90, .6f, 0, 5, 150 },
            new float[] { 0, 20, 8, 15, 0, 125, 14, 9, 12, 2, 4, 92, .7f, 0, 5, 150 }
        };

        static readonly float[][] Growth =
        {
            new float[] { 3, .5f, 1, 3, .5f, 15, 5, 3, .5f, .1f, 1, .5f, .01f, .5f, .2f, 2 },
            new float[] { 1.5f, 1, 3, 1, 1.5f, 8, 3, 1.5f, 1.5f, 1.2f, .2f, 1.5f, .05f, .8f, 1, 5 },
            new float[] { .5f, 3, 1, .5f, 1, 5, 5, .5f, 3, .3f, .5f, 1, .02f, 1, .5f, 3 },
            new float[] { 0, 5, 2, 1.5f, 0, 9, 3, 1, 2, .3f, .5f, 1, .03f, .7f, .3f, 2 }
        };

        internal HeroStats(GuildCampaign game, int hero, long nowMs)
        {
            int role = GuildCampaign.HeroClass(hero);
            int levels = game.HeroLevel(hero) - 1;
            var start = Bases[role];
            var growth = Growth[role];
            float Stat(int i) => start[i] + growth[i] * levels;
            float vit = growth[3] * levels, agi = growth[2] * levels, intel = growth[1] * levels, luck = growth[4] * levels;
            int kit = game.loadouts[hero], skills = game.skills[hero];
            float armor = (kit & 2) != 0 ? 4f : 0f;
            float weapon = (kit & 1) != 0 ? 3f : 0f;
            float doctrine = game.buffUntil > nowMs / 1000 ? game.Building("Library") * 2f : 0f;
            Attack = Stat(0);
            Intelligence = Stat(1);
            Agility = Stat(2);
            Vitality = Stat(3);
            Luck = Stat(4);
            MaxHealth = Mathf.RoundToInt(Stat(5) + vit * 10f);
            int main = role == 0 ? 0 : role == 1 ? 2 : 1;
            Damage = Stat(6) + growth[main] * levels * 2.5f + weapon + doctrine + 2 * (skills & 1) + 5 * ((skills >> 1) & 1);
            Armor = Stat(7) + armor + vit * 1.5f;
            Ward = Stat(8) + armor + intel;
            Dodge = Mathf.Min(75, Stat(9) + agi * .2f);
            Resistance = Mathf.Min(80, Stat(10));
            Accuracy = Mathf.Min(130, Stat(11) + agi * .15f + weapon);
            Speed = Mathf.Min(5, Stat(12) + agi * .02f);
            Tenacity = Mathf.Min(75, (role == 0 ? 5 : 0) + vit * .35f + levels * (role == 0 ? 1f : .35f));
            Penetration = Mathf.Min(75, Stat(13) + growth[main] * levels * .08f);
            Critical = Mathf.Min(75, Stat(14) + luck * .5f + agi * .08f + weapon * .5f);
            CriticalDamage = Stat(15) + luck * .5f;
            Magical = role >= 2;
        }
    }

    public sealed partial class GuildCampaign
    {
        public int[] heroHealth;
        public long[] cityHealingSince;
        public int returningToHall, defeats, seenFoes;
        public int[] draftTeams, draftRoutes;

        internal HeroStats Stats(int hero, long nowMs) => new HeroStats(this, hero, nowMs);

        void PrepareHeroStatus()
        {
            int previous = heroHealth?.Length ?? 0;
            if (previous != Classes.Length)
            {
                Array.Resize(ref heroHealth, Classes.Length);
                for (int i = previous; i < Classes.Length; i++) heroHealth[i] = Stats(i, ForestJourney.Clock).MaxHealth;
                if (previous == 0 && trips > 0)
                    seenFoes |= (1 << (Math.Clamp(farthest, 0, Routes.Length) * ForestJourney.Waves)) - 1;
            }
            if (cityHealingSince == null || cityHealingSince.Length != Classes.Length)
            {
                Array.Resize(ref cityHealingSince, Classes.Length);
                for (int i = 0; i < Classes.Length; i++)
                    if ((BusyHeroes & (1 << i)) == 0) cityHealingSince[i] = ForestJourney.Clock;
            }
            if (draftTeams == null || draftTeams.Length != MaxDispatchSlots)
            {
                draftTeams = new int[MaxDispatchSlots];
                draftTeams[0] = team & Roster;
            }
            if (draftRoutes == null || draftRoutes.Length != MaxDispatchSlots)
            {
                draftRoutes = new int[MaxDispatchSlots];
                draftRoutes[0] = route;
            }
        }

        internal int HealthAt(int hero, long nowMs)
        {
            foreach (var trip in expeditions)
                if ((trip.team & (1 << hero)) != 0 && !trip.Waiting && !trip.battleSettled && trip.HasBattle)
                    return ForestJourney.At(trip, nowMs).partyHealth[hero];
            return TownHealthAt(hero, nowMs);
        }

        int TownHealthAt(int hero, long nowMs)
        {
            int full = Stats(hero, nowMs).MaxHealth;
            long since = cityHealingSince[hero];
            long elapsed = since > 0 ? Math.Clamp(nowMs - since, 0L, 25000L) : 0L;
            return (int)Math.Clamp(heroHealth[hero] + full * elapsed / 25000, 0L, full);
        }

        internal int FreezeCityHealth(int hero, long nowMs)
        {
            heroHealth[hero] = TownHealthAt(hero, nowMs);
            cityHealingSince[hero] = 0;
            return heroHealth[hero];
        }

        internal void HealInTown(int hero, long nowMs)
        {
            int bit = 1 << hero;
            returningToHall &= ~bit;
            if (cityHealingSince[hero] == 0) cityHealingSince[hero] = nowMs;
        }

        internal void ReturnFromForest(Expedition trip, ForestJourney.Frame frame, bool returnToHall)
        {
            bool applyHealth = frame.partyHealth != null && !trip.battleSettled;
            for (int hero = 0; hero < Classes.Length; hero++)
            {
                int bit = 1 << hero;
                if ((trip.team & bit) == 0) continue;
                if (applyHealth) heroHealth[hero] = frame.partyHealth[hero];
                if (!returnToHall) continue;
                // During departure only the heroes who crossed the gate have actually left town.
                if (trip.departing && (trip.exitedHeroes & bit) == 0) continue;
                cityHealingSince[hero] = 0;
                returningToHall |= bit;
            }
        }
    }
}
