using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        enum AdventureSize { Small, Medium, Full }

        const string WindowPreference = "GuildManager.AdventureWindow.";
        const float WindowMargin = 8;
        VisualElement screen, adventure, adventureDock, adventureConfirm;
        Image battleImage;
        Button smallAdventure, mediumAdventure, fullAdventure, repeatAdventure, restoreAdventure, collectAdventure;
        AdventureSize adventureSize;
        Vector2 windowAnchor, dragOrigin, windowOrigin;
        int dragPointer = -1;
        bool minimized, confirmingAdventureEnd, confirmAllTrips;
        long displayedTrip;
        int displayedSlot;
        Expedition watchedTrip;
        readonly Button[] travelTabs = new Button[GuildCampaign.MaxDispatchSlots];
        float bossMilliseconds;
        bool BossMandatory => watchedTrip != null && watchedTrip.IsBoss && game.expeditions.Contains(watchedTrip);
        Camera forestCamera;
        RenderTexture forestView;
        readonly UniversalRenderPipeline.SingleCameraRequest forestRender = new();

        string RepeatLabel => game.repeatDispatch ? "Repetição ligada" : "Repetição desligada";

        void SetupAdventureWindow()
        {
            screen = root.Q(className: "screen");
            adventure = root.Q("travel");
            adventureDock = root.Q("travel-dock");
            adventureConfirm = root.Q("travel-confirm");
            battleImage = root.Q<Image>("battle-image");
            smallAdventure = root.Q<Button>("travel-small");
            mediumAdventure = root.Q<Button>("travel-medium");
            fullAdventure = root.Q<Button>("travel-full");
            repeatAdventure = root.Q<Button>("travel-repeat");
            restoreAdventure = root.Q<Button>("travel-restore");
            collectAdventure = root.Q<Button>("travel-collect");
            if (forestCamera == null)
            {
                var forestCameraObject = new GameObject("Câmera da expedição");
                forestCameraObject.transform.SetParent(townCamera.transform, false);
                forestCamera = forestCameraObject.AddComponent<Camera>();
                forestCamera.CopyFrom(townCamera);
                forestCamera.enabled = false;
                var background = forestCamera.backgroundColor;
                background.a = 1;
                forestCamera.backgroundColor = background;
                townCamera.cullingMask = 0;
            }
            adventureSize = (AdventureSize)Mathf.Clamp(PlayerPrefs.GetInt(WindowPreference + "Size", 1), 0, 2);
            windowAnchor = new Vector2(Mathf.Clamp01(PlayerPrefs.GetFloat(WindowPreference + "X", 1)),
                Mathf.Clamp01(PlayerPrefs.GetFloat(WindowPreference + "Y", 1)));
            minimized = game.expeditions.Count != 0;
            watchedTrip = game.expeditions.Find(item => item.IsBoss);
            for (int i = 0; i < travelTabs.Length; i++)
            {
                int slot = i + 1;
                travelTabs[i] = root.Q<Button>("travel-slot-" + slot);
                travelTabs[i].clicked += () =>
                {
                    if (BossMandatory) return;
                    var trip = game.expeditions.Find(item => item.slot == slot);
                    if (trip == null) return;
                    watchedTrip = trip;
                    RefreshAdventureWindow();
                };
            }

            smallAdventure.clicked += () => ResizeAdventure(AdventureSize.Small);
            mediumAdventure.clicked += () => ResizeAdventure(AdventureSize.Medium);
            fullAdventure.clicked += () => ResizeAdventure(AdventureSize.Full);
            root.Q<Button>("travel-minimize").clicked += () => Observe(false);
            restoreAdventure.clicked += () => Observe(true);
            root.Q<Button>("travel-close").clicked += () => ConfirmAdventureEnd(true);
            root.Q<Button>("dock-close").clicked += () => ConfirmAdventureEnd(true, allTrips: true);
            root.Q<Button>("keep-traveling").clicked += () => ConfirmAdventureEnd(false);
            root.Q<Button>("confirm-end").clicked += EndAdventure;
            repeatAdventure.clicked += ToggleWatchedRepeat;
            collectAdventure.clicked += () => Collect(watchedTrip);
            screen.RegisterCallback<GeometryChangedEvent>(_ => PositionAdventure());

            var grip = root.Q("travel-grip");
            grip.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || dragPointer >= 0 || BossMandatory || adventureSize == AdventureSize.Full) return;
                dragPointer = e.pointerId;
                dragOrigin = (Vector2)e.position;
                windowOrigin = adventure.layout.position;
                grip.CapturePointer(dragPointer);
            });
            grip.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.pointerId != dragPointer) return;
                Vector2 travel = WindowTravel(adventure.layout.size);
                Vector2 position = windowOrigin + (Vector2)e.position - dragOrigin - Vector2.one * WindowMargin;
                windowAnchor = new Vector2(travel.x > 0 ? Mathf.Clamp01(position.x / travel.x) : windowAnchor.x,
                    travel.y > 0 ? Mathf.Clamp01(position.y / travel.y) : windowAnchor.y);
                PositionAdventure();
            });
            grip.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.pointerId == dragPointer && e.button == 0) grip.ReleasePointer(e.pointerId);
            });
            grip.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (e.pointerId != dragPointer) return;
                dragPointer = -1;
                PlayerPrefs.SetFloat(WindowPreference + "X", windowAnchor.x);
                PlayerPrefs.SetFloat(WindowPreference + "Y", windowAnchor.y);
                PlayerPrefs.Save();
            });
            ApplyAdventureWindow();
        }

        void ResizeAdventure(AdventureSize size)
        {
            if (BossMandatory) return;
            adventureSize = size;
            PlayerPrefs.SetInt(WindowPreference + "Size", (int)size);
            PlayerPrefs.Save();
            PositionAdventure();
            UpdateInputLayers();
        }

        Vector2 WindowTravel(Vector2 size) =>
            Vector2.Max(Vector2.zero, screen.contentRect.size - size - Vector2.one * (2 * WindowMargin));

        void PositionAdventure()
        {
            Vector2 panel = screen.contentRect.size;
            if (!(panel.x > 0 && panel.y > 0)) return;
            bool full = BossMandatory || adventureSize == AdventureSize.Full;
            Vector2 target = adventureSize == AdventureSize.Small ? new Vector2(424, 276) : new Vector2(664, 430);
            Vector2 size = full ? panel : Vector2.Min(target, panel - Vector2.one * (2 * WindowMargin));
            Vector2 position = full ? Vector2.zero : Vector2.one * WindowMargin + Vector2.Scale(WindowTravel(size), windowAnchor);
            adventure.style.left = position.x;
            adventure.style.top = position.y;
            adventure.style.width = size.x;
            adventure.style.height = size.y;
            smallAdventure.EnableInClassList("active", adventureSize == AdventureSize.Small);
            mediumAdventure.EnableInClassList("active", adventureSize == AdventureSize.Medium);
            fullAdventure.EnableInClassList("active", full);
        }

        void ApplyAdventureWindow()
        {
            if (BossMandatory) minimized = false;
            if (watchedTrip == null || !game.expeditions.Contains(watchedTrip))
                watchedTrip = game.expeditions.Count > 0 ? game.expeditions[0] : null;
            bool active = watchedTrip != null;
            observing = active && !minimized;
            adventure.style.display = observing ? DisplayStyle.Flex : DisplayStyle.None;
            adventureDock.style.display = active && minimized ? DisplayStyle.Flex : DisplayStyle.None;
            if (observing)
            {
                displayedTrip = -1;
                PositionAdventure();
            }
            else ReleaseForestView();
            if (trail != null) trail.gameObject.SetActive(observing && !watchedTrip.Waiting);
            UpdateInputLayers();
        }

        void UpdateInputLayers()
        {
            bool blocked = menuOpen || bestiaryOpen || confirmingAdventureEnd;
            bool full = observing && (BossMandatory || adventureSize == AdventureSize.Full);
            town.style.visibility = full ? Visibility.Hidden : Visibility.Visible;
            town.SetEnabled(!blocked && !full);
            adventure.SetEnabled(!blocked);
            adventureDock.SetEnabled(!blocked);
        }

        void RefreshAdventureWindow()
        {
            bool active = watchedTrip != null;
            bool mandatory = BossMandatory;
            root.Q<Label>("travel-grip").text = mandatory ? "Batalha contra o chefe" : "Expedição";
            foreach (string control in new[] { "travel-small", "travel-medium", "travel-full", "travel-menu", "travel-minimize", "travel-close" })
                root.Q(control).style.display = mandatory ? DisplayStyle.None : DisplayStyle.Flex;
            root.Q("travel-tabs").style.display = game.expeditions.Count > 1 && !mandatory ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < travelTabs.Length; i++)
            {
                int slot = i + 1;
                var trip = game.expeditions.Find(item => item.slot == slot);
                travelTabs[i].style.display = trip != null ? DisplayStyle.Flex : DisplayStyle.None;
                travelTabs[i].EnableInClassList("active", trip != null && trip == watchedTrip);
                travelTabs[i].EnableInClassList("cargo-ready", trip != null && trip.Ready);
                if (trip != null) travelTabs[i].tooltip = trip.RouteName + " · " + trip.Status;
            }
            repeatAdventure.text = game.dispatchResearch ? (watchedTrip?.repeat == true ? "Repetição ligada" : "Repetição desligada") : "Repetição requer pesquisa";
            repeatAdventure.style.display = mandatory ? DisplayStyle.None : DisplayStyle.Flex;
            repeatAdventure.SetEnabled(game.dispatchResearch);
            repeatAdventure.EnableInClassList("active", watchedTrip?.repeat == true && game.dispatchResearch);
            collectAdventure.style.display = !mandatory && watchedTrip?.Ready == true && !watchedTrip.repeat ? DisplayStyle.Flex : DisplayStyle.None;
            if (!active) return;
            bool waiting = watchedTrip.Waiting;
            var departure = stageArea.Q<Label>("travel-departure");
            departure.style.display = waiting ? DisplayStyle.Flex : DisplayStyle.None;
            stageArea.Q(className: "encounter-card").style.display = waiting ? DisplayStyle.None : DisplayStyle.Flex;
            if (waiting)
            {
                string detail;
                if (!watchedTrip.resting) detail = "A trilha começa quando toda a equipe passa pelo portão.";
                else if (!watchedTrip.restBooked) detail = $"A equipe precisa de {game.RestPrice * GuildCampaign.CountTeam(watchedTrip.team)} ouro para descansar.";
                else detail = watchedTrip.repeat ? "A expedição retoma quando todos descansarem e voltarem ao portão." :
                    "A equipe vai à taverna recuperar toda a fadiga.";
                departure.text = $"{watchedTrip.Status}\n{detail}";
                takeLoot.style.display = DisplayStyle.None;
                ReleaseForestView();
                if (trail != null) trail.gameObject.SetActive(false);
            }
            travelStatus.text = $"{watchedTrip.RouteName} · {watchedTrip.Status}" +
                (waiting || mandatory ? "" : $" · {watchedTrip.cargo} madeira · {ForestJourney.Gold(watchedTrip)} ouro · {watchedTrip.oreCargo} minério");
            restoreAdventure.text = game.expeditions.Count == 1 ? $"Restaurar · {watchedTrip.RouteName} · {watchedTrip.Status}" :
                $"{game.expeditions.Count} expedições · {watchedTrip.RouteName} · {watchedTrip.Status}";
        }

        void ToggleRepeat()
        {
            if (!game.dispatchResearch) return;
            game.repeatDispatch = !game.repeatDispatch;
            GuildSession.Save();
            Refresh();
        }

        void ToggleWatchedRepeat()
        {
            if (!game.dispatchResearch || watchedTrip == null || BossMandatory) return;
            watchedTrip.repeat = !watchedTrip.repeat;
            if (watchedTrip.repeat && watchedTrip.Ready)
                ForestJourney.Repeat(game, watchedTrip, ForestJourney.Clock, restartInTown: watchedTrip.battleSettled);
            GuildSession.Save();
            Refresh();
        }

        void ConfirmAdventureEnd(bool show, bool allTrips = false)
        {
            if (show && BossMandatory) return;
            if (show && watchedTrip == null) return;
            confirmingAdventureEnd = show;
            adventureConfirm.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateInputLayers();
            if (show)
            {
                confirmAllTrips = allTrips;
                root.Q<Label>("travel-confirm-title").text = allTrips ? "Encerrar todas as expedições?" : "Encerrar esta expedição?";
                root.Q<Label>("travel-confirm-body").text = allTrips
                    ? "Todas as equipes voltarão à cidade. As cargas das rotas concluídas serão entregues e as viagens em curso perderão a carga."
                    : "A equipe voltará à cidade. A carga de uma rota concluída será entregue. Se a rota ainda estiver em andamento, a carga dessa viagem será perdida.";
                root.Q<Button>("confirm-end").text = allTrips ? "Encerrar todas" : "Encerrar esta expedição";
                root.Q<Button>("keep-traveling").Focus();
            }
            else root.Q<Button>(minimized ? "dock-close" : "travel-close").Focus();
        }

        void EndAdventure()
        {
            if (watchedTrip == null || BossMandatory) return;
            int defeats = game.defeats;
            game.TrainUntil(GuildCampaign.Now);
            if (confirmAllTrips)
                for (int i = game.expeditions.Count - 1; i >= 0; i--)
                    EndTrip(game.expeditions[i]);
            else EndTrip(watchedTrip);
            ConfirmAdventureEnd(false);
            ApplyAdventureWindow();
            GuildSession.Save();
            Refresh();
            ShowDefeatNotice(game.defeats - defeats);
            if (observing) stageArea.Focus();
            else if (game.expeditions.Count > 0) restoreAdventure.Focus();
            else root.Q<Button>("open-menu").Focus();
        }

        bool StepWatchedBoss(long nowMs)
        {
            if (!BossMandatory || watchedTrip.Waiting || !observing || !Application.isFocused || forestView == null) return false;
            bossMilliseconds += Mathf.Min(.1f, Time.unscaledDeltaTime) * 1000f;
            int milliseconds = (int)bossMilliseconds;
            bossMilliseconds -= milliseconds;
            var boss = watchedTrip;
            int victories = game.bossesDefeated, defeats = game.defeats;
            bool changed = ForestJourney.AdvanceBoss(game, boss, milliseconds, nowMs);
            if (changed)
            {
                GuildSession.Save();
                if (!game.expeditions.Contains(boss))
                {
                    bossMilliseconds = 0;
                    minimized = game.expeditions.Count > 0;
                    ApplyAdventureWindow();
                    if (game.bossesDefeated > victories) ShowCityNotice("Chefe derrotado. A barra do próximo desafio voltou a 0%.");
                }
                ShowDefeatNotice(game.defeats - defeats);
                Refresh();
            }
            return true;
        }

        void EndTrip(Expedition trip)
        {
            if (trip.Ready) ForestJourney.Deposit(game, trip, end: true);
            else ForestJourney.Cancel(game, trip, ForestJourney.Clock);
        }

        void LayoutForestView()
        {
            Rect area = stageArea.worldBound;
            Vector2 panel = root.worldBound.size;
            if (!(area.width > 1 && area.height > 1 && panel.x > 1 && panel.y > 1)) return;
            int width = Mathf.Max(1, Mathf.RoundToInt(area.width * Screen.width / panel.x));
            int height = Mathf.Max(1, Mathf.RoundToInt(area.height * Screen.height / panel.y));
            if (forestView != null && forestView.width == width && forestView.height == height) return;

            ReleaseForestView();
            forestView = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point,
                name = "Janela da expedição"
            };
            forestView.Create();
            forestCamera.targetTexture = forestView;
            forestCamera.aspect = width / (float)height;
            forestRender.destination = forestView;
            battleImage.image = forestView;
            forestCamera.orthographicSize = Mathf.Max(4.5f, 4.25f / forestCamera.aspect);
            float cover = Mathf.Max(forestCamera.orthographicSize / 4.5f, forestCamera.orthographicSize * forestCamera.aspect / 8f);
            trail.FrameScene(cover, forestCamera.orthographicSize);
        }

        void ReleaseForestView()
        {
            if (forestView == null) return;
            if (forestCamera != null) forestCamera.targetTexture = null;
            forestRender.destination = null;
            battleImage.image = null;
            forestView.Release();
            Destroy(forestView);
            forestView = null;
        }
    }
}
