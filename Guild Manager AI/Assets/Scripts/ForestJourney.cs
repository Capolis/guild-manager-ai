using System;
using System.Collections.Generic;
using UnityEngine;

namespace GuildManager
{
    [Serializable]
    public sealed class Expedition
    {
        public int slot, team, route, power, loot, cargo;
        public long startMs, returnsAt;
        public bool repeat;
        public bool departing;
        public bool resting, restBooked;
        public bool defeated, battleSettled;
        public bool isTrail;
        public int areaTier, bossTier, goldCargo, oreCargo, woodBonus, durationMs, watchedMs;
        public List<BattleMark> battle;
        public int exitedHeroes;

        public bool IsBoss => bossTier > 0;
        public int SecondsLeft => IsBoss ? Mathf.Max(0, (durationMs - watchedMs + 999) / 1000) :
            (int)Math.Max(0, returnsAt - GuildCampaign.Now);
        public bool Waiting => departing || resting;
        public bool HasBattle => battle is { Count: > 0 };
        public bool Ready => !Waiting && !defeated && SecondsLeft == 0;
        public bool HoldsHeroInTravel(long now) => Waiting || repeat || (!battleSettled && (HasBattle || returnsAt > now));
        public string RouteName => IsBoss ? ExpeditionRoutes.Boss(bossTier).Boss :
            isTrail ? ExpeditionRoutes.Areas[areaTier - 1].Trails[route] : GuildCampaign.Routes[route];
        public string Status => resting ? restBooked ? "Pausa para descanso" : "Descanso em espera · falta ouro" :
            departing ? $"Saindo da cidade · {GuildCampaign.CountTeam(exitedHeroes)}/{GuildCampaign.CountTeam(team)}" :
            Ready ? "Carga pronta" : $"{SecondsLeft} s";
    }

    // The dispatch snapshots attack power. A resumed expedition uses the same encounters and drops.
    internal static class ForestJourney
    {
        public const int Waves = 3;
        public const int ApproachMs = 1800;
        public const int StrikeMs = 1100;
        public const int AfterFightMs = 2400;
        static readonly int[] Vitality = { 18, 24, 32 };
        public static long Clock => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        const long CatchUpMs = 8 * 60 * 60 * 1000L;

        public static Expedition Dispatch(GuildCampaign game, long nowMs, int slot, int team, int route, bool boss = false)
        {
            int tier = ExpeditionRoutes.Tier(game, nowMs);
            int routes = ExpeditionRoutes.Areas[tier - 1].Trails.Length;
            if (slot < 1 || slot > game.DispatchSlots || game.expeditions.Exists(trip => trip.slot == slot) ||
                team == 0 || (team & ~game.Roster) != 0 || (team & game.UnavailableHeroes) != 0 ||
                GuildCampaign.CountTeam(team) > 1 + game.Building("Gate") || route < 0 ||
                route >= routes || (!boss && route > game.farthest) ||
                (boss && (game.BossProgress(tier) < routes || game.expeditions.Exists(item => item.IsBoss)))) return null;
            for (int hero = 0; hero < GuildCampaign.Classes.Length; hero++)
                if ((team & (1 << hero)) != 0 && game.HealthAt(hero, nowMs) <= 0) return null;
            var expedition = new Expedition
            {
                slot = slot, team = team, route = route, repeat = !boss && game.dispatchResearch && game.repeatDispatch,
                departing = true, isTrail = true, areaTier = tier, bossTier = boss ? tier : 0
            };
            game.TrainUntil(nowMs / 1000);
            game.expeditions.Add(expedition);
            game.expeditions.Sort((a, b) => a.slot.CompareTo(b.slot));
            return expedition;
        }

        public static bool HeroExited(GuildCampaign game, Expedition trip, int hero, long nowMs)
        {
            int bit = 1 << hero;
            if (!trip.departing || (trip.team & bit) == 0 || (trip.exitedHeroes & bit) != 0 ||
                !game.expeditions.Contains(trip)) return false;
            trip.exitedHeroes |= bit;
            game.FreezeCityHealth(hero, nowMs);
            if (trip.exitedHeroes == trip.team) Start(game, trip, nowMs);
            return true;
        }

        static void Start(GuildCampaign game, Expedition trip, long startMs)
        {
            long start = startMs / 1000;
            game.TrainUntil(start);
            if (!trip.isTrail)
            {
                // Let a saved expedition finish with its original rewards, then use the new trail.
                trip.isTrail = true;
                trip.areaTier = ExpeditionRoutes.Tier(game, startMs);
            }
            trip.startMs = startMs;
            trip.power = game.TeamPower(trip.team, start);
            trip.loot = 0;
            trip.goldCargo = trip.oreCargo = trip.watchedMs = trip.cargo = trip.woodBonus = 0;
            for (int hero = 0; hero < GuildCampaign.Classes.Length; hero++)
                if ((trip.team & (1 << hero)) != 0 && (game.skills[hero] & 4) != 0) trip.woodBonus += 2;
            ForestBattle.Plan(game, trip, startMs);
            trip.departing = false;
            trip.exitedHeroes = 0;
            Discover(game, trip, startMs);
        }

        public static bool AdvanceRepeats(GuildCampaign game, long nowMs)
        {
            bool changed = false;
            while (true)
            {
                Expedition first = null;
                foreach (var trip in game.expeditions)
                    if (!trip.IsBoss && !trip.Waiting && (!trip.battleSettled || trip.repeat) && trip.returnsAt * 1000 <= nowMs &&
                        (first == null || trip.returnsAt < first.returnsAt))
                        first = trip;
                if (first == null) break;
                long nextStart = Math.Max(first.returnsAt * 1000, nowMs - CatchUpMs);
                if (SettleBattle(game, first, nextStart) && first.repeat) Repeat(game, first, nextStart);
                changed = true;
            }
            for (int i = game.expeditions.Count - 1; i >= 0; i--)
            {
                var trip = game.expeditions[i];
                if (trip.resting) changed |= AdvanceRest(game, trip, nowMs);
                else if (!trip.departing && !trip.IsBoss)
                {
                    changed |= Discover(game, trip, nowMs);
                    if (trip.repeat) TakeAvailable(trip, nowMs);
                }
            }
            return changed;
        }

        internal static bool AdvanceBoss(GuildCampaign game, Expedition trip, int milliseconds, long nowMs)
        {
            if (!trip.IsBoss || trip.Waiting || !game.expeditions.Contains(trip)) return false;
            trip.watchedMs = Mathf.Min(trip.durationMs, trip.watchedMs + milliseconds);
            bool discovered = Discover(game, trip, nowMs);
            if (trip.watchedMs < trip.durationMs) return discovered;
            game.bossRoutesCleared[trip.bossTier - 1] = 0;
            game.bossCycleStartedMs[trip.bossTier - 1] = nowMs;
            if (SettleBattle(game, trip, nowMs))
            {
                TakeAvailable(trip, nowMs);
                Award(game, trip, nowMs / 1000);
                game.bossesDefeated++;
                game.expeditions.Remove(trip);
            }
            return true;
        }

        public static void Repeat(GuildCampaign game, Expedition trip, long nextStart, bool restartInTown = false)
        {
            if (!SettleBattle(game, trip, nextStart)) return;
            TakeAvailable(trip, nextStart);
            Award(game, trip, nextStart / 1000);
            if (PauseForRest(game, trip, nextStart)) return;
            if (trip.team != At(trip, nextStart).alive)
            {
                game.ReturnFromForest(trip, At(trip, nextStart), true);
                game.expeditions.Remove(trip);
            }
            else if (restartInTown) PrepareDeparture(trip);
            else Start(game, trip, nextStart);
        }

        static bool SettleBattle(GuildCampaign game, Expedition trip, long end)
        {
            if (trip.battleSettled) return !trip.defeated;
            Discover(game, trip, end);
            game.ReturnFromForest(trip, At(trip, end), !trip.repeat || trip.defeated);
            trip.battleSettled = true;
            if (!trip.defeated)
            {
                if (!trip.IsBoss) game.RecordRouteVictory(trip);
                return true;
            }
            trip.loot = trip.cargo = trip.goldCargo = trip.oreCargo = 0;
            game.defeats++;
            game.expeditions.Remove(trip);
            return false;
        }

        internal static bool Discover(GuildCampaign game, Expedition trip, long nowMs)
        {
            if (trip.Waiting || trip.startMs <= 0) return false;
            var frame = At(trip, nowMs);
            if (trip.IsBoss)
            {
                int bit = 1 << (trip.bossTier - 1);
                if (frame.phase == 0 || (game.bossSeen & bit) != 0) return false;
                game.bossSeen |= bit;
                return true;
            }
            int wave = frame.wave;
            int previous = game.seenFoes;
            game.seenFoes |= ((1 << (wave + 1)) - 1) << (trip.route * Waves);
            return previous != game.seenFoes;
        }

        static void ClearBattle(Expedition trip)
        {
            trip.startMs = trip.returnsAt = 0;
            trip.cargo = trip.loot = trip.power = trip.exitedHeroes = 0;
            trip.durationMs = trip.watchedMs = trip.goldCargo = trip.oreCargo = 0;
            trip.battle = null;
            trip.battleSettled = trip.defeated = false;
        }

        static void PrepareDeparture(Expedition trip)
        {
            ClearBattle(trip);
            trip.resting = trip.restBooked = false;
            trip.departing = true;
        }

        static bool PauseForRest(GuildCampaign game, Expedition trip, long nowMs)
        {
            if (!game.autoRestResearch) return false;
            for (int hero = 0; hero < GuildCampaign.Classes.Length; hero++)
                if ((trip.team & (1 << hero)) != 0 && game.Fatigue[hero] > 0) return false;
            trip.resting = true;
            ClearBattle(trip);
            game.ReservePartyRest(trip, nowMs);
            return true;
        }

        static bool AdvanceRest(GuildCampaign game, Expedition trip, long nowMs)
        {
            if (!trip.restBooked) return game.ReservePartyRest(trip, nowMs);
            for (int hero = 0; hero < GuildCampaign.Classes.Length; hero++)
                if ((trip.team & (1 << hero)) != 0 && game.recoverAtMs[hero] != 0) return false;
            if (trip.repeat)
            {
                for (int hero = 0; hero < GuildCampaign.Classes.Length; hero++)
                    if ((trip.team & (1 << hero)) != 0 && game.HealthAt(hero, nowMs) <= 0) return false;
                PrepareDeparture(trip);
            }
            else game.expeditions.Remove(trip);
            return true;
        }

        static void TakeAvailable(Expedition trip, long nowMs)
        {
            int items = At(trip, nowMs).available;
            for (int i = 0; i < ExpeditionRoutes.DropSlots; i++)
                if ((items & (1 << i)) != 0) AddLoot(trip, i);
        }

        public static void Deposit(GuildCampaign game, Expedition trip, bool end = false)
        {
            if (trip.IsBoss || !trip.Ready || !game.expeditions.Contains(trip)) return;
            long now = Clock;
            if (!SettleBattle(game, trip, now)) return;
            Award(game, trip, now / 1000);
            trip.repeat = false;
            if (!PauseForRest(game, trip, now) || end) game.expeditions.Remove(trip);
        }

        public static void Cancel(GuildCampaign game, Expedition trip, long nowMs)
        {
            if (trip.IsBoss || !game.expeditions.Contains(trip)) return;
            if (!trip.Waiting && trip.defeated && At(trip, nowMs).alive == 0)
            {
                SettleBattle(game, trip, nowMs);
                return;
            }
            if (!trip.restBooked)
            {
                Discover(game, trip, nowMs);
                game.ReturnFromForest(trip, At(trip, nowMs), true);
            }
            game.expeditions.Remove(trip);
        }

        static void Award(GuildCampaign game, Expedition trip, long completed)
        {
            game.wood += trip.cargo;
            game.gold += Gold(trip);
            game.ore += trip.oreCargo;
            game.FinishTrip(trip, completed);
            game.trips++;
        }

        static int FightMs(int wave, int power, int route) => Mathf.CeilToInt((Vitality[wave]+route*12) / (float)Math.Max(1, power)) * StrikeMs;

        public readonly struct Frame
        {
            public readonly int wave, phase, hp, maximum, available;
            public readonly float phaseSeconds;
            public readonly int alive;
            public readonly int encounter, node;
            public readonly int[] partyHealth;
            public Frame(int wave, int phase, int hp, int maximum, int available, float phaseSeconds, int alive,
                int[] partyHealth = null, int encounter = -1, int node = 0)
            {
                this.wave = wave; this.phase = phase; this.hp = hp; this.maximum = maximum;
                this.available = available; this.phaseSeconds = phaseSeconds;
                this.alive = alive; this.partyHealth = partyHealth;
                this.encounter = encounter < 0 ? wave : encounter;
                this.node = node;
            }
        }

        public static Frame At(Expedition trip, long now)
        {
            if (trip.Waiting || trip.startMs <= 0) return new Frame(0, 3, 0, 1, 0, 0, trip.team);
            long elapsed = trip.IsBoss ? trip.watchedMs : Math.Max(0, now - trip.startMs);
            if (trip.HasBattle)
            {
                int first = 0, last = trip.battle.Count - 1;
                while (first < last)
                {
                    int middle = (first + last + 1) / 2;
                    if (trip.battle[middle].time <= elapsed) first = middle;
                    else last = middle - 1;
                }
                var mark = trip.battle[first];
                return new Frame(mark.wave, mark.phase, mark.enemyHealth, ExpeditionRoutes.Enemy(trip, mark.wave).Health,
                    mark.loot & ~trip.loot, (elapsed - mark.phaseSince) / 1000f, mark.alive, mark.health,
                    trip.isTrail ? mark.encounter : mark.wave, mark.node);
            }
            int available = 0;
            for (int i = 0; i < Waves; i++)
            {
                int fight = FightMs(i, trip.power,trip.route);
                long battle = elapsed - ApproachMs;
                if (battle >= fight) available |= 1 << i;
                int length = ApproachMs + fight + AfterFightMs;
                if (elapsed < length)
                {
                    int phase = battle < 0 ? 0 : battle < fight ? 1 : 2;
                    int hits = (int)Math.Max(0, battle / StrikeMs);
                    int maximum = Vitality[i]+trip.route*12;
                    int hp = Math.Max(0, maximum - hits * trip.power);
                    long since = phase == 0 ? elapsed : phase == 1 ? battle : battle - fight;
                    return new Frame(i, phase, hp, maximum, available & ~trip.loot, since / 1000f, trip.team);
                }
                elapsed -= length;
            }
            return new Frame(Waves - 1, 3, 0, Vitality[Waves - 1], available & ~trip.loot, 0, trip.team);
        }

        public static bool PickUp(Expedition trip, int index)
        {
            if (index < 0 || index >= ExpeditionRoutes.DropSlots || (At(trip, Clock).available & (1 << index)) == 0) return false;
            AddLoot(trip, index);
            GuildSession.Save();
            return true;
        }

        static void AddLoot(Expedition trip, int index)
        {
            int wood = WoodDrop(trip);
            trip.loot |= 1 << index;
            if (!trip.isTrail)
            {
                if (index != 1) trip.cargo += 2;
                return;
            }
            if (index < ExpeditionRoutes.FirstWood) trip.goldCargo += ExpeditionRoutes.Gold(trip, index);
            else if (index < ExpeditionRoutes.FirstOre) trip.cargo += wood;
            else trip.oreCargo += ExpeditionRoutes.Ore(trip.route);
        }

        public static int Gold(Expedition trip) => trip.isTrail ? trip.goldCargo : 2 + ((trip.loot & 2) != 0 ? 3 : 0);
        static int WoodDrop(Expedition trip) => ExpeditionRoutes.Wood(trip.route) +
            ((trip.loot & (3 << ExpeditionRoutes.FirstWood)) == 0 ? trip.woodBonus : 0);
        public static string Item(Expedition trip, int i) => !trip.isTrail ? i == 1 ? "Bolsa · 3 de ouro" : "Lenha · 2 madeiras" :
            i < ExpeditionRoutes.FirstWood ? $"{ExpeditionRoutes.Gold(trip, i)} ouro" : i < ExpeditionRoutes.FirstOre ?
                $"{WoodDrop(trip)} madeira" : $"{ExpeditionRoutes.Ore(trip.route)} minério";
    }
}
