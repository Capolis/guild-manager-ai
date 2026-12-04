using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GuildManager
{
    [Serializable]
    public sealed partial class GuildCampaign
    {
        public int version;
        public int wood, gold, trips, recruits, restored, equipment;
        public int heroLevel = 1;
        public int hallLevel = 1;
        public bool fatigued;
        // Version 1 stored a single trip directly on the campaign.
        public long returnsAt;
        public int cargo;
        public long trailStartMs;
        public int trailPower, trailLoot;

        public List<Expedition> expeditions;
        public int dispatchUpgrades;
        public bool veteranRecruited;
        public const int MaxDispatchSlots = 5;
        public int DispatchSlots => 1 + Mathf.Clamp(dispatchUpgrades, 0, MaxDispatchSlots - 1);
        public int BusyHeroes
        {
            get
            {
                int mask = 0;
                foreach (var trip in expeditions) mask |= trip.team;
                return mask;
            }
        }
        public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        void PrepareExpeditions()
        {
            if (expeditions != null && returnsAt == 0) return;
            expeditions ??= new List<Expedition>();
            if (returnsAt <= 0) return;
            expeditions.Add(new Expedition
            {
                slot = 1, team = tripTeam != 0 ? tripTeam : Roster, route = tripRoute,
                startMs = trailStartMs, power = trailPower, loot = trailLoot, cargo = cargo,
                returnsAt = returnsAt, repeat = dispatchResearch && repeatDispatch
            });
            returnsAt = trailStartMs = 0;
            tripTeam = tripRoute = trailPower = trailLoot = cargo = 0;
        }

        public bool ValidExpeditions()
        {
            if (expeditions.Count > DispatchSlots) return false;
            int assigned = 0, slots = 0;
            foreach (var trip in expeditions)
            {
                if (trip == null || trip.slot < 1 || trip.slot > DispatchSlots || trip.team == 0 ||
                    (trip.team & ~Roster) != 0 || (trip.team & assigned) != 0 ||
                    trip.route < 0 || (!trip.isTrail && trip.route >= Routes.Length) ||
                    (slots & (1 << trip.slot)) != 0) return false;
                if (trip.Waiting)
                {
                    if (trip.startMs != 0 || trip.returnsAt != 0 || trip.cargo != 0) return false;
                    if (trip.resting && (trip.departing || trip.exitedHeroes != 0 || !autoRestResearch)) return false;
                    if (trip.departing && ((trip.exitedHeroes & ~trip.team) != 0 || trip.exitedHeroes == trip.team)) return false;
                }
                else if (trip.returnsAt <= 0 || (!trip.isTrail && trip.cargo <= 0)) return false;
                if (trip.isTrail && (trip.areaTier < 1 || trip.areaTier > ExpeditionRoutes.Areas.Length ||
                    trip.route >= ExpeditionRoutes.Areas[trip.areaTier - 1].Trails.Length ||
                    trip.bossTier < 0 || trip.bossTier > ExpeditionRoutes.Areas.Length || trip.cargo < 0 ||
                    trip.goldCargo < 0 || trip.oreCargo < 0 || trip.watchedMs < 0 || trip.watchedMs > trip.durationMs)) return false;
                if (trip.IsBoss && (!trip.isTrail || trip.repeat || trip.resting || trip.bossTier != trip.areaTier)) return false;
                if (trip.HasBattle)
                {
                    if (trip.Waiting) return false;
                    int previousMark = -1;
                    foreach (var mark in trip.battle)
                    {
                        if (mark == null || mark.time < previousMark || mark.phaseSince < 0 || mark.phaseSince > mark.time ||
                            mark.wave is < 0 or >= ForestJourney.Waves || mark.phase is < 0 or > 4 ||
                            (trip.isTrail && (mark.encounter < 0 || mark.encounter >= ExpeditionRoutes.EncounterCount(trip))) ||
                            mark.health?.Length != Classes.Length || (mark.alive & ~trip.team) != 0) return false;
                        previousMark = mark.time;
                    }
                }
                if (trip.restBooked && !trip.resting) return false;
                assigned |= trip.team;
                slots |= 1 << trip.slot;
            }
            return true;
        }
    }

    public static class GuildSession
    {
        public const string SaveKey = "GuildManager.Campaign.v1";
        public const string NamesKey = "GuildManager.Options.Names";
        public const string VolumeKey = "GuildManager.Options.Volume";
        public static GuildCampaign Current { get; private set; }
        public static bool Labels => PlayerPrefs.GetInt(NamesKey, 1) != 0;
        public static float Volume => PlayerPrefs.GetFloat(VolumeKey, 0.8f);
        public static bool DebugMode { get; internal set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession()
        {
            Current = null;
            DebugMode = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyOptions() => AudioListener.volume = Volume;

        public static bool TryRead(out GuildCampaign save)
        {
            save = null;
            if (!PlayerPrefs.HasKey(SaveKey)) return false;
            try
            {
                var data = JsonUtility.FromJson<GuildCampaign>(PlayerPrefs.GetString(SaveKey));
                if (data == null || data.version != 1 || data.heroLevel < 1 || data.hallLevel < 1 ||
                    data.wood < 0 || data.gold < 0 || data.ore < 0 || data.trips < 0 || data.equipment < 0 ||
                    data.restored < 0 || data.restored > 7 || (data.recruits & ~data.restored) != 0 ||
                    data.returnsAt < 0 || data.cargo < 0 || (data.returnsAt > 0) != (data.cargo > 0)) return false;
                data.PrepareCity();
                if (!data.ValidExpeditions() || !data.ValidTimedWork()) return false;
                save = data;
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        public static GuildCampaign EnterTown()
        {
            if (Current == null)
                Current = TryRead(out var saved) ? saved : new GuildCampaign { version = 1 };
            Current.PrepareCity();
            return Current;
        }

        public static bool Launch(bool load)
        {
            if (load)
            {
                if (!TryRead(out var data)) return false;
                Current = data;
            }
            else
            {
                Current = new GuildCampaign { version = 1 };
                Save();
            }
            SceneManager.LoadScene("Cidade");
            return true;
        }

        public static void Save()
        {
            if (Current == null) return;
            Current.PrepareCity();
            Current.TrainUntil(GuildCampaign.Now);
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(Current));
            PlayerPrefs.Save();
        }
    }
}
