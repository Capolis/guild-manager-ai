using System.Collections.Generic;
using UnityEngine;

namespace GuildManager
{
    public sealed class ForestStage : MonoBehaviour
    {
        public Animator hero;
        public Transform scenery;
        public Animator[] opponents;
        public GameObject[] loot;
        static readonly int Phase = Animator.StringToHash("Fase");
        readonly Animator[] party = new Animator[GuildCampaign.Classes.Length];
        readonly SpriteRenderer[] finds = new SpriteRenderer[ExpeditionRoutes.DropSlots];
        readonly Dictionary<int, Sprite[]> landscapes = new();
        readonly List<SpriteRenderer[]> layers = new();
        Transform march, foeApproach, panorama;
        Animator ogre;
        Sprite stump;
        Expedition trip;
        int lastEncounter = -1, lastPhase = -1, deployedTeam, landscape = -1, bossActorTier;

        void Awake()
        {
            march = new GameObject("Formação").transform;
            march.SetParent(transform, false);
            hero.transform.SetParent(march, false);
            foeApproach = new GameObject("Aproximação inimiga").transform;
            foeApproach.SetParent(transform, false);
            foreach (var opponent in opponents) opponent.transform.SetParent(foeApproach, false);
            panorama = new GameObject("Paralaxe").transform;
            panorama.SetParent(transform, false);
        }

        void OnEnable() { lastEncounter = -1; lastPhase = -1; }

        internal void SetParty(Expedition expedition)
        {
            trip = expedition;
            int mask = expedition.team;
            deployedTeam = mask;
            party[0] = hero;
            int position = 0;
            for (int i = 0; i < party.Length; i++)
            {
                bool deployed = (mask & (1 << i)) != 0;
                if (i > 0 && deployed && party[i] == null)
                {
                    var anchor = new GameObject(GuildCampaign.Classes[i]);
                    anchor.transform.SetParent(march, false);
                    party[i] = Instantiate(hero.gameObject, anchor.transform).GetComponent<Animator>();
                }
                if (party[i] == null) continue;
                party[i].gameObject.SetActive(deployed);
                if (!deployed) continue;
                int heroClass = GuildCampaign.HeroClass(i);
                var controller = Resources.Load<RuntimeAnimatorController>("ExpeditionArt/Walk" + heroClass);
                if (controller == null && heroClass != 0)
                    controller = Resources.Load<RuntimeAnimatorController>("Party/Member" + heroClass);
                if (controller != null) party[i].runtimeAnimatorController = controller;
                if (i > 0)
                {
                    party[i].transform.parent.localPosition = new Vector3(-1.05f * position, .26f * (position % 2), 0);
                    party[i].GetComponent<SpriteRenderer>().sortingOrder = 5 - position;
                }
                position++;
            }
            SetupLandscape(ExpeditionRoutes.Scenery(expedition));
            if (expedition.IsBoss && bossActorTier != expedition.bossTier)
            {
                if (ogre != null)
                {
                    ogre.gameObject.SetActive(false);
                    Destroy(ogre.gameObject);
                }
                var boss = ExpeditionRoutes.Boss(expedition.bossTier);
                var art = Object(boss.Boss, transform, Resources.Load<Sprite>(boss.BossPortrait), 6);
                art.transform.localPosition = new Vector3(2.42f, -1.15f);
                art.transform.localScale = Vector3.one * boss.BossScale;
                art.flipX = true;
                ogre = art.gameObject.AddComponent<Animator>();
                ogre.runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>(boss.BossController);
                ogre.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                bossActorTier = expedition.bossTier;
            }
            lastEncounter = lastPhase = -1;
        }

        void SetupLandscape(int id)
        {
            if (landscape == id) return;
            landscape = id;
            if (!landscapes.TryGetValue(id, out var sprites))
            {
                var stack = new List<Sprite>();
                for (int i = 0;; i++)
                {
                    var layer = Resources.Load<Sprite>($"ExpeditionArt/Forest{id}/Layer{i}");
                    if (layer == null) break;
                    stack.Add(layer);
                }
                sprites = stack.ToArray();
                landscapes[id] = sprites;
            }
            scenery.gameObject.SetActive(false);
            for (int i = 0; i < sprites.Length; i++)
            {
                if (i == layers.Count)
                {
                    var set = new SpriteRenderer[3];
                    for (int j = 0; j < set.Length; j++) set[j] = Object($"Camada {i} · {j}", panorama, sprites[i], -30 + i);
                    layers.Add(set);
                }
                foreach (var tile in layers[i])
                {
                    tile.sprite = sprites[i];
                    tile.gameObject.SetActive(sprites[i] != null);
                    bool glow = id == 3 && i >= 6;
                    var animator = tile.GetComponent<Animator>();
                    if (glow && animator == null)
                    {
                        animator = tile.gameObject.AddComponent<Animator>();
                        animator.runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>("ExpeditionArt/Fireflies");
                    }
                    if (animator != null)
                    {
                        animator.enabled = glow;
                        if (!glow) tile.color = Color.white;
                    }
                }
            }
            for (int i = sprites.Length; i < layers.Count; i++)
                foreach (var tile in layers[i]) tile.gameObject.SetActive(false);
        }

        static SpriteRenderer Object(string name, Transform parent, Sprite sprite, int order)
        {
            var item = new GameObject(name).AddComponent<SpriteRenderer>();
            item.transform.SetParent(parent, false);
            item.sprite = sprite;
            item.sortingOrder = order;
            return item;
        }

        internal void FrameScene(float cover, float cameraHeight)
        {
            panorama.localScale = Vector3.one * cover;
            panorama.localPosition = Vector3.up * (4.5f * cover - cameraHeight);
        }

        internal void Present(ForestJourney.Frame f)
        {
            float walk = f.phase == 0 ? Mathf.Clamp01(f.phaseSeconds * 1000 / ExpeditionRoutes.WalkMs(trip)) : 1f;
            float distance = (f.encounter + walk) * 5.4f;
            float framing = f.encounter == 0 ? Mathf.Lerp(-2.25f, .3f, walk) : .3f + .45f * Mathf.Sin(Mathf.PI * walk);
            march.localPosition = Vector3.right * framing;
            foeApproach.localPosition = Vector3.right * (1 - walk) * 4.5f;
            for (int i = 0; i < layers.Count; i++)
            {
                var tiles = layers[i];
                if (tiles[0].sprite == null || !tiles[0].gameObject.activeSelf) continue;
                float width = tiles[0].sprite.bounds.size.x;
                float offset = Mathf.Repeat(distance * (.08f + i * .105f), width);
                for (int j = 0; j < tiles.Length; j++)
                    tiles[j].transform.localPosition = Vector3.right * ((j - 1) * width - offset);
            }

            for (int i = 0; i < party.Length; i++)
                if (party[i] != null)
                {
                    bool alive = (deployedTeam & f.alive & (1 << i)) != 0;
                    if (party[i].gameObject.activeSelf != alive) party[i].gameObject.SetActive(alive);
                }
            if (f.encounter != lastEncounter || f.phase != lastPhase)
            {
                bool landmark = trip.isTrail && !trip.IsBoss && f.encounter % 2 == 1;
                int model = f.wave == 1 ? 1 : 0;
                for (int i = 0; i < opponents.Length; i++)
                    opponents[i].gameObject.SetActive(!trip.IsBoss && !landmark && i == model && f.phase < 3);
                if (ogre != null) ogre.gameObject.SetActive(trip.IsBoss && f.phase is 1 or 2);
                foreach (var actor in party)
                    if (actor != null && actor.gameObject.activeSelf) Pose(actor, f.phase < 2 ? f.phase : 2, f.phaseSeconds, true);
                if (trip.IsBoss)
                {
                    if (ogre != null && ogre.gameObject.activeSelf) Pose(ogre, f.phase, f.phaseSeconds, false);
                }
                else if (!landmark && f.phase < 3) Pose(opponents[model], f.phase, f.phaseSeconds, false);
                lastEncounter = f.encounter;
                lastPhase = f.phase;
            }
            RefreshFinds(f);
        }

        void RefreshFinds(ForestJourney.Frame frame)
        {
            if (!trip.isTrail)
            {
                foreach (var item in finds) if (item != null) item.gameObject.SetActive(false);
                for (int i = 0; i < loot.Length; i++) loot[i].SetActive((frame.available & (1 << i)) != 0);
                return;
            }
            for (int i = 0; i < finds.Length; i++)
            {
                bool available = (frame.available & (1 << i)) != 0;
                bool gold = i < ExpeditionRoutes.FirstWood;
                bool wood = i >= ExpeditionRoutes.FirstWood && i < ExpeditionRoutes.FirstOre;
                int stop = gold ? i * 2 : (wood ? i - ExpeditionRoutes.FirstWood : i - ExpeditionRoutes.FirstOre) * 2 + 1;
                bool fromHere = stop == frame.encounter || (trip.IsBoss && gold);
                bool visible = fromHere && (available || !gold && (frame.node & (wood ? 1 : 2)) != 0);
                if (finds[i] == null && visible)
                {
                    Sprite sprite;
                    if (gold) sprite = loot[1].GetComponentInChildren<SpriteRenderer>(true).sprite;
                    else if (!wood) sprite = Resources.Load<Sprite>("ExpeditionArt/OreRock");
                    else
                    {
                        if (stump == null)
                        {
                            var sheet = Resources.Load<Sprite>("ExpeditionArt/StumpSheet").texture;
                            stump = Sprite.Create(sheet, new Rect(0, 124, 106, 109), new Vector2(.5f, .1f), 80);
                        }
                        sprite = stump;
                    }
                    finds[i] = Object((gold ? "Ouro" : wood ? "Toco" : "Rocha de minério") + " " + i, transform, sprite, 8);
                    finds[i].transform.localPosition = new Vector3(gold ? 2.1f : wood ? .6f : 2.55f, gold ? -3.1f : -3.24f);
                    if (gold) finds[i].transform.localScale = Vector3.one * .35f;
                }
                if (finds[i] == null) continue;
                finds[i].gameObject.SetActive(visible);
                finds[i].color = !available ? new Color(.55f, .55f, .55f, 1) :
                    !gold && !wood ? new Color(.65f, .89f, 1, 1) : Color.white;
            }
            foreach (var item in loot) item.SetActive(false);
        }

        static void Pose(Animator actor, int phase, float seconds, bool isHero)
        {
            actor.SetInteger(Phase, phase);
            string state = phase == 0 ? "Marcha" : phase == 1 ? "Golpe" : isHero ? "Repouso" : "Derrotado";
            actor.PlayInFixedTime("Base Layer." + state, 0, seconds);
        }

        internal int ItemAt(Vector2 point)
        {
            if (trip.isTrail)
            {
                int available = ForestJourney.At(trip, ForestJourney.Clock).available;
                for (int i = 0; i < finds.Length; i++)
                {
                    if ((available & (1 << i)) == 0 || finds[i] == null || !finds[i].gameObject.activeSelf) continue;
                    var area = finds[i].bounds;
                    area.Expand(new Vector3(.25f, .25f, 1));
                    if (area.Contains(point)) return i;
                }
                return -1;
            }
            for (int i = 0; i < loot.Length; i++)
                if (loot[i].activeSelf && loot[i].GetComponent<Collider2D>().OverlapPoint(point)) return i;
            return -1;
        }

        void OnDestroy()
        {
            if (stump != null) Destroy(stump);
        }
    }
}

