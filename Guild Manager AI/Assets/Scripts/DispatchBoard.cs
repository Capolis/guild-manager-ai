using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        readonly Button[] dispatchTabs = new Button[GuildCampaign.MaxDispatchSlots];
        readonly HeroBadge[] availableBadges = new HeroBadge[GuildCampaign.Classes.Length];
        readonly HeroBadge[] assignedBadges = new HeroBadge[GuildCampaign.Classes.Length];
        VisualElement dispatchBoard, dispatchPool, dispatchDrop, dispatchFooter, heroDragGhost, capturedHeroCard;
        Label dispatchTeamTitle, dispatchHint, dispatchPoolTitle;
        DropdownField dispatchRoute;
        Button dispatchRepeat;
        Button dispatchBoss;
        int selectedDispatchSlot = 1, draggedHero = -1, capturedHeroPointer = -1;
        Vector2 heroDragStart;
        bool heroDragged;

        void SetupDispatchBoard()
        {
            dispatchBoard = root.Q("dispatch-board");
            dispatchFooter = root.Q("dispatch-footer");
            dispatchPool = dispatchBoard.Q("dispatch-pool");
            dispatchDrop = dispatchBoard.Q("dispatch-drop");
            dispatchTeamTitle = dispatchBoard.Q<Label>("dispatch-team-title");
            dispatchPoolTitle = dispatchBoard.Q<Label>("dispatch-pool-title");
            dispatchHint = dispatchBoard.Q<Label>("dispatch-hint");
            dispatchRoute = dispatchBoard.Q<DropdownField>("dispatch-route");
            dispatchRepeat = dispatchBoard.Q<Button>("dispatch-repeat");
            dispatchBoss = dispatchBoard.Q<Button>("dispatch-boss");
            dispatchBoss.clicked += () => DispatchSlot(selectedDispatchSlot, boss: true);
            dispatchRepeat.tooltip = "Repetição das próximas equipes enviadas";
            dispatchRepeat.clicked += ToggleRepeat;
            var tabs = dispatchBoard.Q("dispatch-slots");
            for (int i = 0; i < dispatchTabs.Length; i++)
            {
                int slot = i + 1;
                var tab = new Button(() => OpenDispatchSlot(slot)) { name = "dispatch-slot-" + slot };
                tab.AddToClassList("dispatch-tab");
                tabs.Add(tab);
                dispatchTabs[i] = tab;
            }
            dispatchRoute.RegisterValueChangedCallback(_ =>
            {
                if (FindSlot(selectedDispatchSlot) != null || dispatchRoute.index < 0) return;
                game.draftRoutes[selectedDispatchSlot - 1] = dispatchRoute.index;
                GuildSession.Save();
                Refresh();
            });

            var available = dispatchPool.Q("dispatch-available");
            var assigned = dispatchDrop.Q("dispatch-assigned");
            for (int i = 0; i < availableBadges.Length; i++)
            {
                int hero = i;
                availableBadges[i] = MakeHeroBadge(hero, "dispatch-available-" + hero, () => ClickAssignment(hero));
                assignedBadges[i] = MakeHeroBadge(hero, "dispatch-member-" + hero, () => ClickAssignment(hero));
                available.Add(availableBadges[i].Root);
                assigned.Add(assignedBadges[i].Root);
                BindHeroDrag(availableBadges[i], hero);
                BindHeroDrag(assignedBadges[i], hero);
            }
        }

        Expedition FindSlot(int slot) => game.expeditions.Find(trip => trip.slot == slot);

        void PlaceDispatchActions(bool isGate)
        {
            if (isGate && action.parent != dispatchFooter)
            {
                dispatchFooter.Add(action);
                dispatchFooter.Add(secondary);
            }
            else if (!isGate && action.parent == dispatchFooter)
            {
                int beforeServices = choices.parent.IndexOf(choices);
                choices.parent.Insert(beforeServices, action);
                choices.parent.Insert(beforeServices + 1, secondary);
            }
            dispatchFooter.style.display = isGate && cardOpen ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void OpenDispatchSlot(int slot)
        {
            selectedDispatchSlot = slot;
            Refresh();
        }

        void RenderDispatchBoard(bool show)
        {
            dispatchBoard.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            int capacity = 1 + game.Building("Gate");
            selectedDispatchSlot = Mathf.Clamp(selectedDispatchSlot, 1, game.DispatchSlots);
            long now = ForestJourney.Clock;
            for (int i = 0; i < dispatchTabs.Length; i++)
            {
                var tab = dispatchTabs[i];
                var active = FindSlot(i + 1);
                tab.style.display = i < game.DispatchSlots ? DisplayStyle.Flex : DisplayStyle.None;
                int planned = GuildCampaign.CountTeam(game.draftTeams[i]);
                tab.text = $"{i + 1:D2} · " + (active == null ? planned == 0 ? "Livre" : $"{planned}/{capacity}" :
                    active.Ready && !active.repeat ? "Carga" : active.resting ? "Pausa" : "Em rota");
                tab.tooltip = active != null ? $"{active.RouteName} · {active.Status}" : $"Equipe {i + 1}";
                tab.EnableInClassList("selected-slot", i + 1 == selectedDispatchSlot);
            }

            int current = selectedDispatchSlot - 1;
            var trip = FindSlot(selectedDispatchSlot);
            int team = trip?.team ?? game.draftTeams[current];
            int count = GuildCampaign.CountTeam(team);
            dispatchTeamTitle.text = trip == null ? $"Equipe {selectedDispatchSlot} · {count}/{capacity}" :
                $"{trip.RouteName} · {trip.Status}";
            dispatchHint.text = trip == null && count == 0 ? "Solte os heróis aqui para montar a equipe." : "";
            dispatchHint.style.display = dispatchHint.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            dispatchPool.style.display = trip == null ? DisplayStyle.Flex : DisplayStyle.None;
            dispatchPoolTitle.text = "Heróis da guilda";
            dispatchRoute.style.display = trip == null ? DisplayStyle.Flex : DisplayStyle.None;
            dispatchRepeat.style.display = trip == null && game.dispatchResearch ? DisplayStyle.Flex : DisplayStyle.None;
            dispatchRepeat.text = RepeatLabel;
            dispatchDrop.EnableInClassList("locked-dispatch", trip != null);
            int tier = ExpeditionRoutes.Tier(game, now);
            string[] tierRoutes = ExpeditionRoutes.Areas[tier - 1].Trails;
            int accessibleRoutes = Mathf.Clamp(game.farthest + 1, 1, tierRoutes.Length);
            if (dispatchRoute.choices.Count != accessibleRoutes || dispatchRoute.choices[0] != tierRoutes[0])
            {
                var routes = new List<string>(accessibleRoutes);
                for (int i = 0; i < accessibleRoutes; i++) routes.Add(tierRoutes[i]);
                dispatchRoute.choices = routes;
            }
            int route = Mathf.Clamp(game.draftRoutes[current], 0, accessibleRoutes - 1);
            dispatchRoute.SetValueWithoutNotify(dispatchRoute.choices[route]);

            bool ready = count > 0 && count <= capacity;
            for (int i = 0; i < availableBadges.Length; i++)
            {
                bool assigned = (team & (1 << i)) != 0;
                bool available = game.HasHero(i) && CanDraft(i, now);
                var badge = availableBadges[i];
                badge.Root.style.display = trip == null && !assigned && game.HasHero(i) ? DisplayStyle.Flex : DisplayStyle.None;
                badge.Root.SetEnabled(available);
                int drafted = DraftedSlot(i);
                string status = available ? drafted != 0 ? $"Na equipe {drafted}" : null : HeroActivity(i);
                badge.Paint(game, now, status);
                var member = assignedBadges[i];
                member.Root.style.display = assigned ? DisplayStyle.Flex : DisplayStyle.None;
                member.Root.SetEnabled(trip == null);
                member.Paint(game, now, trip == null && available ? null : HeroActivity(i));
                if (assigned && !available) ready = false;
            }

            int progress = game.BossProgress(tier);
            int percent = Mathf.RoundToInt(progress * 100f / tierRoutes.Length);
            var bossPanel = dispatchBoard.Q(className: "boss-unlock");
            bossPanel.Q<Label>("boss-progress-text").text = $"Chefe da muralha {tier} · {percent}% · {progress}/{tierRoutes.Length} florestas";
            bossPanel.Q("boss-progress-fill").style.width = Length.Percent(percent);
            bool anyBoss = game.expeditions.Exists(item => item.IsBoss);
            dispatchBoss.text = anyBoss ? "Luta do chefe em andamento" : progress == tierRoutes.Length ?
                "Enfrentar · " + ExpeditionRoutes.Boss(tier).Boss : "Conclua as três florestas";
            dispatchBoss.SetEnabled(trip == null && ready && !anyBoss && progress == tierRoutes.Length);

            if (trip != null)
            {
                SetButton(action, "Ver expedição", () => Watch(trip));
                if (trip.Ready && !trip.repeat)
                    SetButton(secondary, "Recolher carga", () => Collect(trip));
            }
            else
            {
                SetButton(action, "Enviar equipe", () => DispatchSlot(selectedDispatchSlot));
                action.SetEnabled(ready);
            }
        }

        void DispatchSlot(int slot, bool boss = false)
        {
            int index = slot - 1;
            long now = ForestJourney.Clock;
            int tier = ExpeditionRoutes.Tier(game, now);
            int count = ExpeditionRoutes.Areas[tier - 1].Trails.Length;
            int route = Mathf.Clamp(game.draftRoutes[index], 0, Mathf.Min(game.farthest, count - 1));
            var trip = ForestJourney.Dispatch(game, now, slot, game.draftTeams[index], route, boss);
            if (trip == null) { Refresh(); return; }
            GuildSession.Save();
            Watch(trip);
        }

        bool CanDraft(int hero, long now) => game.HasHero(hero) && game.Idle(hero) && game.HealthAt(hero, now) > 0;

        int DraftedSlot(int hero)
        {
            for (int i = 0; i < game.DispatchSlots; i++)
                if ((game.draftTeams[i] & (1 << hero)) != 0) return i + 1;
            return 0;
        }

        bool ValidDrop(int hero, int slot)
        {
            if (!CanDraft(hero, ForestJourney.Clock)) return false;
            if (slot == 0) return true;
            if (slot < 1 || slot > game.DispatchSlots || FindSlot(slot) != null) return false;
            int team = game.draftTeams[slot - 1];
            return (team & (1 << hero)) != 0 || GuildCampaign.CountTeam(team) < 1 + game.Building("Gate");
        }

        void ClickAssignment(int hero) => AssignHero(hero, DraftedSlot(hero) == selectedDispatchSlot ? 0 : selectedDispatchSlot);

        void AssignHero(int hero, int slot)
        {
            int previous = DraftedSlot(hero);
            if (!ValidDrop(hero, slot) || slot == previous) return;
            int bit = 1 << hero;
            if (previous > 0) game.draftTeams[previous - 1] &= ~bit;
            if (slot > 0)
            {
                game.draftTeams[slot - 1] |= bit;
                selectedDispatchSlot = slot;
            }
            GuildSession.Save();
            Refresh();
        }

        void BindHeroDrag(HeroBadge badge, int hero)
        {
            var card = badge.Root;
            card.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || capturedHeroPointer >= 0 || FindSlot(selectedDispatchSlot) != null ||
                    !CanDraft(hero, ForestJourney.Clock)) return;
                capturedHeroPointer = e.pointerId;
                capturedHeroCard = card;
                draggedHero = hero;
                heroDragStart = (Vector2)e.position;
                heroDragged = false;
                card.CapturePointer(e.pointerId);
                card.Focus();
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.pointerId != capturedHeroPointer) return;
                var point = (Vector2)e.position;
                if (!heroDragged && (point - heroDragStart).sqrMagnitude < 25) return;
                heroDragged = true;
                if (heroDragGhost == null)
                {
                    heroDragGhost = new VisualElement { pickingMode = PickingMode.Ignore };
                    heroDragGhost.AddToClassList("hero-drag-ghost");
                    badge.Ghost(heroDragGhost);
                    screen.Add(heroDragGhost);
                }
                Vector2 local = screen.WorldToLocal(point);
                heroDragGhost.style.left = local.x + 10;
                heroDragGhost.style.top = local.y + 8;
                HighlightDrop(DropAt(point));
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.pointerId != capturedHeroPointer || e.button != 0) return;
                bool moved = heroDragged;
                int slot = moved ? DropAt((Vector2)e.position) : -1;
                EndHeroDrag();
                if (!moved) ClickAssignment(hero);
                else if (slot >= 0) AssignHero(hero, slot);
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerCaptureOutEvent>(e => { if (e.pointerId == capturedHeroPointer) EndHeroDrag(); });
            card.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == capturedHeroPointer) EndHeroDrag(); });
        }

        int DropAt(Vector2 point)
        {
            if (!siteDetails.contentViewport.worldBound.Contains(point)) return -1;
            for (int i = 0; i < game.DispatchSlots; i++)
                if (dispatchTabs[i].worldBound.Contains(point)) return i + 1;
            if (dispatchDrop.worldBound.Contains(point)) return selectedDispatchSlot;
            return dispatchPool.worldBound.Contains(point) ? 0 : -1;
        }

        void HighlightDrop(int slot)
        {
            for (int i = 0; i < dispatchTabs.Length; i++)
                dispatchTabs[i].EnableInClassList("valid-drop", slot == i + 1 && ValidDrop(draggedHero, slot));
            dispatchDrop.EnableInClassList("valid-drop", slot == selectedDispatchSlot && ValidDrop(draggedHero, slot));
            dispatchPool.EnableInClassList("valid-drop", slot == 0 && ValidDrop(draggedHero, slot));
        }

        void EndHeroDrag()
        {
            if (capturedHeroPointer < 0) return;
            int pointer = capturedHeroPointer;
            capturedHeroPointer = -1;
            if (capturedHeroCard.HasPointerCapture(pointer)) capturedHeroCard.ReleasePointer(pointer);
            capturedHeroCard = null;
            heroDragGhost?.RemoveFromHierarchy();
            heroDragGhost = null;
            HighlightDrop(-1);
            draggedHero = -1;
        }
    }
}

