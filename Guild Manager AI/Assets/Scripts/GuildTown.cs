using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace GuildManager
{
    [RequireComponent(typeof(UIDocument))]
    public sealed partial class GuildTown : MonoBehaviour
    {
        [SerializeField] Animator warrior;
        [SerializeField] Camera townCamera;
        [SerializeField] SpriteRenderer panorama;

        VisualElement root, districts;
        Label woodTotal, goldTotal, oreTotal, category, title, state, description, feedback, travelStatus;
        Button action, secondary;
        Action onAction, onSecondary;
        GuildCampaign game;
        string selected;
        bool observing;
        ForestStage trail;
        VisualElement stageArea, health;
        Label waveLabel, foeLabel;
        Button takeLoot;
        int displayedWave = -1, displayedHealth = -1, displayedItems = -1, displayedPhase = -1;

        void OnEnable()
        {
            var document = GetComponent<UIDocument>().rootVisualElement;
            var currentDistricts = document.Q("districts");
            if (districts != null && districts == currentDistricts) return;
            game = GuildSession.EnterTown();
            root = document;
            districts = currentDistricts;
            selected = null;
            observing = false;
            woodTotal = root.Q<Label>("wood-total");
            goldTotal = root.Q<Label>("gold-total");
            oreTotal = root.Q<Label>("ore-total");
            category = root.Q<Label>("category");
            title = root.Q<Label>("site-title");
            state = root.Q<Label>("site-state");
            description = root.Q<Label>("site-description");
            feedback = root.Q<Label>("feedback");
            travelStatus = root.Q<Label>("travel-status");
            action = root.Q<Button>("action");
            secondary = root.Q<Button>("secondary");
            stageArea = root.Q("battle-stage");
            health = root.Q("health-fill");
            waveLabel = root.Q<Label>("wave");
            foeLabel = root.Q<Label>("enemy-name");
            takeLoot = root.Q<Button>("take-loot");
            takeLoot.clicked += TakeFirstItem;
            stageArea.RegisterCallback<PointerDownEvent>(PickWorldItem);
            long nowMs = ForestJourney.Clock;
            int defeats = game.defeats;
            if (game.AdvanceTimedWork(nowMs) | ForestJourney.AdvanceRepeats(game, nowMs)) GuildSession.Save();
            SetupCity();
            SetupCityPresentation();
            SetupCityResidents();
            SetupSiteProfiles();
            SetupDispatchBoard();
            navigation = new TownMapNavigation(root);
            SetupMapControls();
            SetupAdventureWindow();
            SetupCityShortcuts();
            warrior.gameObject.SetActive(false);
            panorama.enabled = false;
            action.clicked += () => onAction?.Invoke();
            secondary.clicked += () => onSecondary?.Invoke();
            root.Q<Button>("menu").clicked += () => { GuildSession.Save(); SceneManager.LoadScene("Menu"); };
            foreach (Button site in districts.Query<CitySiteButton>().ToList())
            {
                string key = site.name.Substring("site-".Length);
                site.clicked += () => Select(key);
            }
            districts.EnableInClassList("unnamed", !GuildSession.Labels);
            Select("GuildHall", false);
            ShowDefeatNotice(game.defeats - defeats);
        }

        void Select(string key, bool open = true, bool center = false)
        {
            if (selected != null)
            {
                districts.Q<CitySiteButton>("site-" + selected).RemoveFromClassList("selected");

            }
            selected = key;
            root.Q<ScrollView>(className:"site-details").scrollOffset = Vector2.zero;
            districts.Q<CitySiteButton>("site-" + key).EnableInClassList("selected", open);
            if (open)
            {
                var site = districts.Q<CitySiteButton>("site-" + key);
                if (center) navigation.Center(site);
                else navigation.Reveal(site);
                SetCard(true, deferPosition: true);
            }
            feedback.text = "";
            Refresh();
        }

        void Update()
        {
            if (woodTotal == null) return;
            ReadMenuShortcut();
            long nowMs = ForestJourney.Clock;
            long now = nowMs / 1000;
            bool bossRunning = StepWatchedBoss(nowMs);
            bool workFinished = game.AdvanceTimedWork(nowMs);
            if (workFinished) GuildSession.Save();
            if (now != lastCityTick)
            {
                lastCityTick = now;
                int defeats = game.defeats;
                bool completed = ForestJourney.AdvanceRepeats(game, nowMs);
                if (completed || bossRunning)
                {
                    GuildSession.Save();
                }
                else game.TrainUntil(now);
                ShowDefeatNotice(game.defeats - defeats);
                if (workFinished || completed || game.expeditions.Count != 0 || game.ConstructionDeadline(selected) != 0 ||
                    cardOpen || bestiaryOpen || selected == "Camp" || selected == "Library" || selected == "Inn" ||
                    Array.IndexOf(GuildCampaign.Sites,selected) is >= 2 and <= 5) Refresh();
            }
            else if (workFinished) Refresh();
            if (observing) DrawEncounter();
        }

        void Refresh()
        {
            if (watchedTrip != null && !game.expeditions.Contains(watchedTrip)) ApplyAdventureWindow();
            woodTotal.text = $"Madeira  {game.wood:N0}";
            goldTotal.text = $"Ouro  {game.gold:N0}";
            oreTotal.text = $"Minério  {game.ore:N0}";
            if (menuOpen) RenderDebugMenu();
            RenderBestiary();
            RefreshShortcutIcons();
            RefreshAdventureWindow();
            SetButton(action, null, null);
            SetButton(secondary, null, null);
            RenderCity();

        }

        void Collect(Expedition trip)
        {
            if (trip == null || !trip.Ready || trip.repeat || !game.expeditions.Contains(trip)) return;
            ForestJourney.Deposit(game, trip);
            ApplyAdventureWindow();
            Finish("Carga entregue ao armazém.");
        }

        void Watch(Expedition trip)
        {
            if (BossMandatory && watchedTrip != trip) return;
            watchedTrip = trip;
            Observe(true);
        }

        void Observe(bool show)
        {
            if (!show && BossMandatory) return;
            if (game.expeditions.Count == 0) return;
            minimized = !show;
            SetCard(false);
            Hover(null);
            ApplyAdventureWindow();
            Refresh();
            if (show) stageArea.Focus();
            else restoreAdventure.Focus();
        }

        void LateUpdate()
        {
            UpdateCityResidents(Time.unscaledDeltaTime);
            PresentTownWorks(ForestJourney.Clock);
            if (cardOpen) PositionCard();
            if (!observing || watchedTrip.Waiting || trail == null) return;
            LayoutForestView();
            if (forestView != null) RenderPipeline.SubmitRenderRequest(forestCamera, forestRender);
        }

        void DrawEncounter()
        {
            if (watchedTrip.Waiting) return;
            if (trail == null)
                trail = Instantiate(Resources.Load<GameObject>("ForestTrail")).GetComponent<ForestStage>();
            if (!trail.gameObject.activeSelf) trail.gameObject.SetActive(true);
            if (displayedSlot != watchedTrip.slot || displayedTrip != watchedTrip.startMs)
            {
                displayedSlot = watchedTrip.slot;
                displayedTrip = watchedTrip.startMs;
                trail.SetParty(watchedTrip);
                float cover = Mathf.Max(forestCamera.orthographicSize / 4.5f, forestCamera.orthographicSize * forestCamera.aspect / 8f);
                trail.FrameScene(cover, forestCamera.orthographicSize);
                displayedWave = -1;
            }
            var f = ForestJourney.At(watchedTrip, ForestJourney.Clock);
            trail.Present(f);
            if (displayedWave == f.encounter && displayedHealth == f.hp && displayedItems == f.available && displayedPhase == f.phase) return;
            displayedWave = f.encounter; displayedHealth = f.hp; displayedItems = f.available; displayedPhase = f.phase;
            bool wiped = f.alive == 0;
            bool hunting = !watchedTrip.IsBoss && watchedTrip.isTrail && f.encounter % 2 == 1;
            waveLabel.text = wiped ? "DERROTA" : watchedTrip.IsBoss ? "CHEFE DA MURALHA" :
                f.phase == 3 ? "FIM DA TRILHA" : $"ENCONTRO {f.encounter + 1} DE {ExpeditionRoutes.EncounterCount(watchedTrip)}";
            foeLabel.text = wiped ? "Equipe caída · saque perdido" : f.phase == 3 ? "Clareira segura" :
                f.phase == 0 ? "A equipe avança pela floresta" : hunting ?
                (f.node == 0 ? "Nenhum recurso encontrado" : f.node == 3 ? "Toco de madeira e rocha mineral" : f.node == 1 ? "Toco de madeira" : "Rocha mineral") :
                ExpeditionRoutes.Enemy(watchedTrip, f.wave).Name + (f.phase == 2 ? " · derrotado" : $" · {f.hp}/{f.maximum}");
            health.parent.style.display = !hunting && f.phase is 1 or 2 ? DisplayStyle.Flex : DisplayStyle.None;
            health.style.width = Length.Percent(100f * f.hp / f.maximum);
            takeLoot.style.display = f.available != 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (f.available != 0) takeLoot.text = "Coletar " + ForestJourney.Item(watchedTrip, First(f.available));
        }

        static int First(int mask)
        {
            int index = 0;
            while ((mask & 1) == 0 && mask != 0) { mask >>= 1; index++; }
            return index;
        }

        void TakeFirstItem()
        {
            if (watchedTrip == null) return;
            int available = ForestJourney.At(watchedTrip, ForestJourney.Clock).available;
            if (available != 0) Take(First(available));
        }

        void PickWorldItem(PointerDownEvent e)
        {
            if (!observing || forestView == null || e.button != 0) return;
            Vector2 local = stageArea.WorldToLocal(e.position);
            Vector2 uv = new Vector2(local.x / stageArea.layout.width, 1f - local.y / stageArea.layout.height);
            int item = trail.ItemAt(forestCamera.ViewportToWorldPoint(new Vector3(uv.x, uv.y, -forestCamera.transform.position.z)));
            if (item >= 0) Take(item);
        }

        void Take(int item)
        {
            if (!ForestJourney.PickUp(watchedTrip, item)) return;
            Refresh();
            DrawEncounter();
        }

        void Card(string group, string name, string status, string text)
        {
            category.text = group;
            title.text = name;
            state.text = status;
            description.text = text;
        }

        void Link(string label, string site, bool primary = false) =>
            SetButton(primary ? action : secondary, label, () => Select(site));

        void SetButton(Button button, string label, Action handler)
        {
            if (button == action) onAction = handler;
            else onSecondary = handler;
            button.style.display = handler == null ? DisplayStyle.None : DisplayStyle.Flex;
            button.text = label ?? "";
            button.SetEnabled(handler != null);
        }

        void Finish(string message)
        {
            GuildSession.Save();
            Refresh();
            feedback.text = message;
        }
    }
}
