using System;
using UnityEngine;

namespace GuildManager
{
    public sealed partial class GuildCampaign
    {
        public static readonly string[] Sites = { "GuildHall", "Gate", "Warrior", "Archer", "Mage", "Chapel", "Camp", "Inn", "Forge", "Market", "Library" };
        public static readonly string[] Classes = { "Guerreiro", "Arqueiro", "Mago", "Clérigo", "Escudeiro" };
        public static int HeroClass(int hero) => hero == 4 ? 0 : hero;
        public static readonly string[] Goods = { "Arma", "Armadura", "Amuleto" };
        public static readonly string[] Routes = { "Orla da mata", "Bosque antigo", "Clareira profunda" };
        public int[] buildings, experience, morale, skills, loadouts, stock, trainingSeconds;
        // The save format uses the original field name for this meter.
        public int[] Fatigue => morale;
        public int team, tripTeam, route, tripRoute, research, farthest;
        public bool dispatchResearch, repeatDispatch;
        public long trainedAt, buffUntil;

        public void PrepareCity()
        {
            if (recoverAtMs == null || recoverAtMs.Length != Classes.Length)
                Array.Resize(ref recoverAtMs, Classes.Length);
            if (buildings != null && buildings.Length == Sites.Length)
            {
                if (experience.Length < Classes.Length)
                {
                    Array.Resize(ref experience, Classes.Length);
                    Array.Resize(ref morale, Classes.Length);
                    Array.Resize(ref skills, Classes.Length);
                    Array.Resize(ref loadouts, Classes.Length);
                    Array.Resize(ref trainingSeconds, Classes.Length);
                    morale[4] = 100;
                }
                PrepareExpeditions();
                PrepareTownProjects();
                PrepareHeroStatus();
                PrepareRouteProgress();
                return;
            }
            buildings = new[] { Mathf.Clamp(hallLevel,1,3),1,1,restored & 1,(restored >> 1) & 1,(restored >> 2) & 1,1,1,1,1,1 };
            hallLevel = buildings[0];
            experience = new[] { (heroLevel-1)*40,0,0,0,0 };
            morale = new[] { fatigued ? 0 : 100,100,100,100,100 };
            skills = new int[Classes.Length]; loadouts = new int[Classes.Length]; stock = new int[3]; trainingSeconds = new int[Classes.Length];
            if (equipment > 0) { loadouts[0] = 1; stock[0] = equipment-1; }
            team = 1;
            trainedAt = Now;
            PrepareExpeditions();
            PrepareTownProjects();
            PrepareHeroStatus();
            PrepareRouteProgress();
        }
        public int Roster => 1 | (recruits << 1) | (veteranRecruited ? 16 : 0);
        public static int CountTeam(int mask) => (mask & 1) + ((mask >> 1) & 1) + ((mask >> 2) & 1) +
            ((mask >> 3) & 1) + ((mask >> 4) & 1);
        public int CityLevel
        {
            get
            {
                int level = 3;
                foreach (int building in buildings) level = Math.Min(level, building);
                return Math.Max(1, level);
            }
        }
        public int Building(string key)
        {
            if (key == "Wall") return CityLevel;
            int index = Array.IndexOf(Sites, key);
            return index < 0 ? 1 : buildings[index];
        }
        public int HeroLevel(int i) => 1 + experience[i] / 40;
        internal bool CanAfford(int timber, int coins) => GuildSession.DebugMode || (wood >= timber && gold >= coins);
        internal bool TrySpend(int timber, int coins)
        {
            if (GuildSession.DebugMode) return true;
            if (!CanAfford(timber, coins)) return false;
            wood -= timber;
            gold -= coins;
            return true;
        }

        internal bool CanUseItem(int item) => GuildSession.DebugMode || stock[item] > 0;
        internal bool TryUseItem(int item)
        {
            if (GuildSession.DebugMode) return true;
            if (!CanUseItem(item)) return false;
            stock[item]--;
            return true;
        }

        public int MaterialCost(string key) => Math.Max(4, (Building(key)+1)*7 - research*2);
        public bool CanBuild(string key)
        {
            int index = Array.IndexOf(Sites, key);
            if (index < 0 || constructionEndsMs[index] != 0) return false;
            int level = Building(key);
            return level < 3 && (key == "GuildHall" || level < hallLevel) && CanAfford(MaterialCost(key), 0);
        }
        public bool Build(string key) => BeginConstruction(key, ForestJourney.Clock);

        internal bool BeginConstruction(string key, long nowMs)
        {
            if (!CanBuild(key) || !TrySpend(MaterialCost(key), 0)) return false;
            int i = Array.IndexOf(Sites,key);
            constructionEndsMs[i] = nowMs + ConstructionDurationMs;
            return true;
        }
        public bool Idle(int hero) => (UnavailableHeroes & (1<<hero)) == 0;
        public bool HasHero(int hero) => (Roster & (1<<hero)) != 0;
        public void TrainUntil(long now)
        {
            if (now <= trainedAt) return;
            int interval = 60 / Building("Camp");
            for (int i=0; i<Classes.Length; i++)
            {
                if (!HasHero(i)) continue;
                if (recoverAtMs[i] < 0 || (returningToHall & (1 << i)) != 0) continue;
                long start = trainedAt;
                if (recoverAtMs[i] > 0) start = Math.Max(start, (recoverAtMs[i] + 999) / 1000);
                foreach (var trip in expeditions)
                    if ((trip.team & (1<<i)) != 0)
                        start = Math.Max(start, trip.Waiting || trip.repeat || trip.IsBoss ? now : trip.returnsAt);
                long seconds = Math.Max(0,now-start) + trainingSeconds[i];
                experience[i] = (int)Math.Min(40000000,experience[i]+seconds/interval);
                trainingSeconds[i] = (int)(seconds%interval);
            }
            heroLevel = HeroLevel(0); trainedAt = now;
        }
        public int TeamPower(int party, long now)
        {
            int sum=0;
            for (int i=0; i<Classes.Length; i++)
                if ((party & (1<<i))!=0)
                {
                    int basePower = 8+2*(HeroLevel(i)-1)+2*(skills[i]&1)+5*((skills[i]>>1)&1)+3*(loadouts[i]&1);
                    sum += Mathf.Max(1,Mathf.RoundToInt(basePower*(0.65f+0.0035f*Fatigue[i])));
                }
            return Math.Max(1,sum + (buffUntil>now ? 2*Building("Library") : 0));
        }
        public void FinishTrip(Expedition trip, long now)
        {
            TrainUntil(now);
            for(int i=0;i<Classes.Length;i++)
            {
                if ((trip.team & (1<<i))==0) continue;
                if(Fatigue[i]>0) experience[i]+=10*(trip.route+1)+((loadouts[i]&4)!=0?5:0);
                Fatigue[i]=Math.Max(0,Fatigue[i]-((loadouts[i]&2)!=0?20:35));
            }
            heroLevel=HeroLevel(0); fatigued=Fatigue[0]<100;
            if (!trip.IsBoss) farthest=Math.Max(farthest,trip.route+1);
        }
    }
}
