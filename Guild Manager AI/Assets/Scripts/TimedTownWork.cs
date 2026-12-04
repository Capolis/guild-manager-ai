using System;

namespace GuildManager
{
    public enum TownResearch { None, Capacity, Repetition, Engineering, Doctrine, AutoRest }
    public enum RitualStage { None, ToCircle, Invoking, ToCenter }

    public sealed partial class GuildCampaign
    {
        const int ResearchDurationMs = 5000;
        const int RestDurationMs = 6000;
        internal const int ConstructionDurationMs = 5000;
        internal const int RoadWorkDurationMs = 24000;
        public TownResearch currentResearch;
        public RitualStage ritualStage;
        public long researchEndsMs;
        public int researchRank;
        public bool autoRestResearch;
        public long[] constructionEndsMs;
        public int renovatedLevel;
        public long renovationStartMs;
        // A negative time means the hero has booked the room and is still walking to the inn.
        public long[] recoverAtMs;

        internal void PrepareTownProjects()
        {
            if (constructionEndsMs == null || constructionEndsMs.Length != Sites.Length)
                Array.Resize(ref constructionEndsMs, Sites.Length);
            if (renovatedLevel == 0) renovatedLevel = CityLevel;
            if (currentResearch != TownResearch.None && ritualStage == RitualStage.None)
                ritualStage = researchEndsMs > 0 ? RitualStage.Invoking : RitualStage.ToCircle;
        }

        internal long ConstructionDeadline(string site)
        {
            int index = Array.IndexOf(Sites, site);
            return index < 0 ? 0 : constructionEndsMs[index];
        }

        internal int WallLevel(long nowMs) => renovationStartMs > 0 && nowMs >= renovationStartMs + ConstructionDurationMs ?
            renovatedLevel + 1 : renovatedLevel;

        public int UnavailableHeroes
        {
            get
            {
                int unavailable = BusyHeroes | returningToHall;
                for (int i = 0; i < recoverAtMs.Length; i++)
                    if (recoverAtMs[i] != 0) unavailable |= 1 << i;
                return unavailable;
            }
        }

        internal static int RemainingSeconds(long until, long now) => (int)Math.Max(0, (until - now + 999) / 1000);

        internal (int Wood, int Gold) ResearchCost(TownResearch kind) => kind switch
        {
            TownResearch.Capacity => (8 + dispatchUpgrades * 4, 0),
            TownResearch.Repetition => (6, 0),
            TownResearch.Engineering => (5 + research * 3, 0),
            TownResearch.Doctrine => (0, 2),
            TownResearch.AutoRest => (8, 0),
            _ => (0, 0)
        };

        internal bool CanResearch(TownResearch kind, long nowMs)
        {
            if (currentResearch != TownResearch.None) return false;
            var cost = ResearchCost(kind);
            if (!CanAfford(cost.Wood, cost.Gold)) return false;
            int level = Building("Library");
            return kind switch
            {
                TownResearch.Capacity => DispatchSlots < MaxDispatchSlots,
                TownResearch.Repetition => !dispatchResearch,
                TownResearch.Engineering => research < level,
                TownResearch.Doctrine => buffUntil <= nowMs / 1000,
                TownResearch.AutoRest => !autoRestResearch,
                _ => false
            };
        }

        internal bool BeginResearch(TownResearch kind, long nowMs)
        {
            if (!CanResearch(kind, nowMs)) return false;
            var cost = ResearchCost(kind);
            if (!TrySpend(cost.Wood, cost.Gold)) return false;
            currentResearch = kind;
            researchRank = Building("Library");
            ritualStage = RitualStage.ToCircle;
            return true;
        }

        internal bool BeginInvocation(long nowMs)
        {
            if (ritualStage != RitualStage.ToCircle) return false;
            ritualStage = RitualStage.Invoking;
            researchEndsMs = nowMs + ResearchDurationMs;
            return true;
        }

        internal bool FinishResearch(long nowMs)
        {
            if (ritualStage != RitualStage.ToCenter) return false;
            switch (currentResearch)
            {
                case TownResearch.Capacity: dispatchUpgrades++; break;
                case TownResearch.Repetition: dispatchResearch = true; break;
                case TownResearch.Engineering: research++; break;
                case TownResearch.Doctrine: buffUntil = nowMs / 1000 + researchRank * 120; break;
                case TownResearch.AutoRest: autoRestResearch = true; break;
            }
            currentResearch = TownResearch.None;
            ritualStage = RitualStage.None;
            researchRank = 0;
            return true;
        }

        internal int RestPrice => 4 - Building("Inn");

        internal bool ReserveRest(int hero, long nowMs)
        {
            if (!HasHero(hero) || !Idle(hero) || Fatigue[hero] >= 100 || !TrySpend(0, RestPrice)) return false;
            TrainUntil(nowMs / 1000);
            recoverAtMs[hero] = -1;
            return true;
        }

        internal bool ReservePartyRest(Expedition trip, long nowMs)
        {
            if (!TrySpend(0, RestPrice * CountTeam(trip.team))) return false;
            TrainUntil(nowMs / 1000);
            for (int hero = 0; hero < recoverAtMs.Length; hero++)
                if ((trip.team & (1 << hero)) != 0) recoverAtMs[hero] = -1;
            trip.restBooked = true;
            return true;
        }

        internal void ArriveAtInn(int hero, long nowMs)
        {
            if (recoverAtMs[hero] >= 0) return;
            recoverAtMs[hero] = nowMs + RestDurationMs;
            HealInTown(hero, nowMs);
        }

        internal bool AdvanceTimedWork(long nowMs)
        {
            bool changed = AdvanceConstruction(nowMs);
            if (ritualStage == RitualStage.Invoking && nowMs >= researchEndsMs)
            {
                ritualStage = RitualStage.ToCenter;
                researchEndsMs = 0;
                changed = true;
            }
            for (int hero = 0; hero < recoverAtMs.Length; hero++)
            {
                if (recoverAtMs[hero] <= 0 || nowMs < recoverAtMs[hero]) continue;
                TrainUntil(nowMs / 1000);
                recoverAtMs[hero] = 0;
                Fatigue[hero] = 100;
                fatigued = Fatigue[0] < 100;
                changed = true;
            }
            return changed;
        }

        bool AdvanceConstruction(long nowMs)
        {
            bool changed = false;
            while (true)
            {
                int first = -1;
                long deadline = long.MaxValue;
                for (int i = 0; i < constructionEndsMs.Length; i++)
                {
                    long time = constructionEndsMs[i];
                    if (time == 0 || time > nowMs || time >= deadline) continue;
                    first = i;
                    deadline = time;
                }
                if (first < 0) break;
                TrainUntil(deadline / 1000);
                constructionEndsMs[first] = 0;
                buildings[first]++;
                if (first == 0) hallLevel = buildings[0];
                if (first is >= 3 and <= 5) restored |= 1 << (first - 3);
                if (renovationStartMs == 0 && renovatedLevel < CityLevel) renovationStartMs = deadline;
                changed = true;
            }
            while (renovationStartMs > 0 && nowMs >= renovationStartMs + RoadWorkDurationMs)
            {
                renovatedLevel++;
                renovationStartMs = renovatedLevel < CityLevel ? renovationStartMs + RoadWorkDurationMs : 0;
                changed = true;
            }
            if (renovationStartMs == 0 && renovatedLevel < CityLevel)
            {
                renovationStartMs = nowMs;
                changed = true;
            }
            return changed;
        }

        internal bool ValidTimedWork()
        {
            if (!Enum.IsDefined(typeof(TownResearch), currentResearch)) return false;
            if (currentResearch == TownResearch.None)
            {
                if (researchEndsMs != 0 || ritualStage != RitualStage.None) return false;
            }
            else if (ritualStage is < RitualStage.ToCircle or > RitualStage.ToCenter ||
                ((researchEndsMs > 0) != (ritualStage == RitualStage.Invoking)) ||
                researchEndsMs < 0 || researchRank is < 1 or > 3) return false;
            if (renovatedLevel < 1 || renovatedLevel > CityLevel || renovationStartMs < 0 ||
                (renovationStartMs > 0 && renovatedLevel >= CityLevel)) return false;
            for (int i = 0; i < constructionEndsMs.Length; i++)
                if (constructionEndsMs[i] < 0 || (constructionEndsMs[i] > 0 && buildings[i] >= 3)) return false;
            for (int i = 0; i < recoverAtMs.Length; i++)
            {
                if (recoverAtMs[i] < -1 || (recoverAtMs[i] != 0 && !HasHero(i))) return false;
                if (recoverAtMs[i] == 0) continue;
                int hero = 1 << i;
                if (expeditions.Exists(trip => (trip.team & hero) != 0 && !trip.restBooked)) return false;
            }
            return true;
        }
    }
}
