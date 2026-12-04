using System;
using System.Collections.Generic;
using UnityEngine;

namespace GuildManager
{
    internal readonly struct ForestEnemy
    {
        internal readonly string Name;
        internal readonly int Health, Attack, Armor, Ward, Accuracy, Dodge, Pace;
        internal readonly bool Magical;

        internal ForestEnemy(string name, int health, int attack, int armor, int ward, int accuracy, int dodge, int pace, bool magical)
        {
            Name = name;
            Health = health;
            Attack = attack;
            Armor = armor;
            Ward = ward;
            Accuracy = accuracy;
            Dodge = dodge;
            Pace = pace;
            Magical = magical;
        }
    }

    [Serializable]
    public sealed class BattleMark
    {
        public int time, phaseSince, wave, phase, enemyHealth, loot, alive, encounter, node;
        public int[] health;
    }

    internal static class ForestBattle
    {
        internal static ForestEnemy Enemy(int wave, int route) => wave switch
        {
            0 => new ForestEnemy("Batedor orc", 18 + route * 12, 20 + route * 7, 2 + route, 1 + route, 90, 5, 1120, false),
            1 => new ForestEnemy("Xamã do bosque", 24 + route * 12, 19 + route * 7, 2 + route, 4 + route, 92, 4, 1470, true),
            _ => new ForestEnemy("Sentinela orc", 32 + route * 12, 27 + route * 8, 4 + route, 2 + route, 94, 3, 1280, false)
        };

        internal static void Plan(GuildCampaign game, Expedition trip, long startMs)
        {
            var random = new System.Random(unchecked((int)startMs ^ (trip.team << 10) ^ trip.route));
            int count = GuildCampaign.Classes.Length;
            var stats = new HeroStats[count];
            var health = new int[count];
            var turns = new int[count];
            var strength = new float[count];
            for (int i = 0; i < count; i++)
            {
                if ((trip.team & (1 << i)) == 0) continue;
                stats[i] = game.Stats(i, startMs);
                health[i] = game.FreezeCityHealth(i, startMs);
                strength[i] = .65f + .0035f * game.Fatigue[i];
            }
            trip.battle = new List<BattleMark>();
            trip.defeated = false;
            trip.battleSettled = false;
            int now = 0, phaseAt = 0, loot = 0, alive = 0, encounter = 0, node = 0;
            for (int i = 0; i < health.Length; i++)
                if (health[i] > 0) alive |= 1 << i;

            void Mark(int wave, int phase, int hp)
            {
                trip.battle.Add(new BattleMark
                {
                    time = now, phaseSince = phaseAt, wave = wave, phase = phase, enemyHealth = hp, loot = loot,
                    encounter = encounter, node = node,
                    alive = alive, health = (int[])health.Clone()
                });
            }

            int encounters = ExpeditionRoutes.EncounterCount(trip);
            for (encounter = 0; encounter < encounters; encounter++)
            {
                int wave = trip.isTrail ? encounter / 2 : encounter;
                bool resource = trip.isTrail && !trip.IsBoss && encounter % 2 == 1;
                node = 0;
                var foe = ExpeditionRoutes.Enemy(trip, wave);
                int remaining = foe.Health;
                phaseAt = now;
                Mark(wave, 0, resource ? 0 : remaining);
                now += ExpeditionRoutes.WalkMs(trip);
                phaseAt = now;
                if (resource)
                {
                    if (random.Next(100) < 85)
                    {
                        node |= 1;
                        loot |= 1 << (ExpeditionRoutes.FirstWood + wave);
                    }
                    if (random.Next(100) < 40 + trip.route * 10)
                    {
                        node |= 2;
                        loot |= 1 << (ExpeditionRoutes.FirstOre + wave);
                    }
                    Mark(wave, 4, 0);
                    now += 2800;
                    continue;
                }
                Mark(wave, 1, remaining);
                int nextEnemy = now + 620;
                for (int hero = 0; hero < count; hero++)
                    turns[hero] = now + (int)(600f / Mathf.Max(.3f, stats[hero].Speed));

                while (alive != 0 && remaining > 0)
                {
                    int attacker = -1;
                    now = nextEnemy;
                    for (int hero = 0; hero < count; hero++)
                    {
                        if ((alive & (1 << hero)) == 0 || turns[hero] >= now) continue;
                        now = turns[hero];
                        attacker = hero;
                    }
                    if (attacker >= 0)
                    {
                        var actor = stats[attacker];
                        turns[attacker] += (int)(1000f / actor.Speed);
                        if (!Hit(random, actor.Accuracy, foe.Dodge)) continue;
                        float defense = (actor.Magical ? foe.Ward : foe.Armor) * (1 - actor.Penetration / 100);
                        float critical = random.NextDouble() * 100 < actor.Critical ? actor.CriticalDamage / 100 : 1;
                        remaining = Mathf.Max(0, remaining - Mathf.Max(1, Mathf.RoundToInt((actor.Damage * strength[attacker] - defense) * critical)));
                    }
                    else
                    {
                        nextEnemy += foe.Pace;
                        int target = 0;
                        while ((alive & (1 << target)) == 0) target++;
                        var guard = stats[target];
                        if (!Hit(random, foe.Accuracy, guard.Dodge)) continue;
                        float defense = foe.Magical ? guard.Ward : guard.Armor;
                        int damage = Mathf.Max(0, Mathf.RoundToInt((foe.Attack - defense) * (1 - guard.Resistance / 100)));
                        if (damage == 0) continue;
                        health[target] = Mathf.Max(0, health[target] - damage);
                        if (health[target] == 0) alive &= ~(1 << target);
                    }
                    if (alive != 0 && remaining > 0) Mark(wave, 1, remaining);
                }
                phaseAt = now;
                if (alive == 0)
                {
                    trip.defeated = true;
                    loot = 0;
                    Mark(wave, 3, remaining);
                    now += ForestJourney.AfterFightMs;
                    break;
                }
                loot |= 1 << wave;
                Mark(wave, 2, 0);
                now += ForestJourney.AfterFightMs;
                if (encounter == encounters - 1)
                {
                    phaseAt = now;
                    Mark(wave, 3, 0);
                }
            }
            trip.durationMs = now;
            trip.returnsAt = (startMs + now + 999) / 1000;
        }

        static bool Hit(System.Random random, float precision, float dodge) =>
            random.NextDouble() * 100 < Mathf.Clamp(precision - dodge, 10f, 100f);
    }
}
