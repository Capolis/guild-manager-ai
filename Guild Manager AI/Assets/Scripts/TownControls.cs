using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        TownMapNavigation navigation;
        VisualElement card, menuOverlay, town;
        VisualElement debugTools;
        Label debugStock;
        ScrollView siteDetails;
        bool cardOpen, cardAwaitingLayout, menuOpen;

        void SetupMapControls()
        {
            town = root.Q("town");
            card = root.Q("site-card");
            siteDetails = card.Q<ScrollView>();
            menuOverlay = root.Q("game-menu");
            root.Q<Button>("close-site").clicked += () => SetCard(false);
            root.Q<Button>("open-menu").clicked += () => SetMenu(true);
            root.Q<Button>("travel-menu").clicked += () => SetMenu(true);
            root.Q<Button>("resume").clicked += () => SetMenu(false);
            debugTools = menuOverlay.Q("debug-tools");
            debugStock = debugTools.Q<Label>("debug-stock");
            var debugToggle = menuOverlay.Q<Toggle>("debug-mode");
            debugToggle.SetValueWithoutNotify(GuildSession.DebugMode);
            debugToggle.RegisterValueChangedCallback(e =>
            {
                GuildSession.DebugMode = e.newValue;
                RenderDebugMenu();
                Refresh();
            });
            debugTools.Q<Button>("debug-wood").clicked += () => GrantDebugResource(() => game.wood += 100);
            debugTools.Q<Button>("debug-gold").clicked += () => GrantDebugResource(() => game.gold += 100);
            debugTools.Q<Button>("debug-ore").clicked += () => GrantDebugResource(() => game.ore += 100);
            for (int i = 0; i < GuildCampaign.Goods.Length; i++)
            {
                int item = i;
                debugTools.Q<Button>("debug-item-" + item).clicked += () => GrantDebugResource(() => game.stock[item]++);
            }
            RenderDebugMenu();
            root.Q("map-viewport").RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || !cardOpen || e.target is not VisualElement hit) return;
                if (hit is Button || hit.GetFirstAncestorOfType<Button>() != null) return;
                SetCard(false);
            });
        }

        void SetCard(bool show, bool deferPosition = false)
        {
            if (!show) EndHeroDrag();
            cardOpen = show;
            cardAwaitingLayout = show && deferPosition;
            card.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (selected != null)
                districts.Q<CitySiteButton>("site-" + selected).EnableInClassList("selected", show);
            if (!show) return;
            if (!deferPosition) { PositionCard(); return; }
            string site = selected;
            card.schedule.Execute(() =>
            {
                if (!cardOpen || selected != site) return;
                cardAwaitingLayout = false;
                PositionCard();
            });
        }

        void PositionCard()
        {
            if (cardAwaitingLayout) return;
            var site = districts.Q<CitySiteButton>("site-" + selected);
            Rect bounds = town.contentRect;
            if (bounds.width < 1 || bounds.height < 1) return;
            Vector2 top = town.WorldToLocal(site.worldBound.min);
            Vector2 bottom = town.WorldToLocal(site.worldBound.max);
            if (bottom.x < 0 || top.x > bounds.width || bottom.y < 0 || top.y > bounds.height)
            {
                SetCard(false);
                return;
            }

            const float margin = 10;
            bool wide = selected == "Gate" || System.Array.IndexOf(GuildCampaign.Sites, selected) is >= 2 and <= 5;
            float width = Mathf.Min(wide ? 426 : 350, bounds.width - 2 * margin);
            float left = bottom.x + margin <= bounds.width - width - margin ? bottom.x + margin : top.x - width - margin;
            bool alongside = left >= margin;
            if (!alongside && selected == "Gate" && bounds.width > width + 165)
            {
                left = bounds.width - width - margin;
                alongside = true;
            }
            if (!alongside) left = (top.x + bottom.x - width) * 0.5f;
            left = Mathf.Clamp(left, margin, bounds.width - width - margin);
            bool nearControls = left + width > bounds.width - 185 && bounds.height > 290;
            float topLimit = nearControls ? 62 : margin;
            float bottomLimit = nearControls ? 51 : margin;
            float heightLimit = Mathf.Min(wide ? 528 : 454, bounds.height - topLimit - bottomLimit);
            card.style.width = width;
            card.style.maxHeight = heightLimit;
            siteDetails.style.maxHeight = Mathf.Max(44, heightLimit - (selected == "Gate" ? 169 : 130));
            float height = card.layout.height;
            height = height > 0 ? Mathf.Min(height, heightLimit) : heightLimit;
            float y = alongside ? (top.y + bottom.y - height) * 0.5f :
                bottom.y + height + margin <= bounds.height ? bottom.y + margin : top.y - height - margin;
            card.style.left = left;
            card.style.top = Mathf.Clamp(y, topLimit, Mathf.Max(topLimit, bounds.height - height - bottomLimit));
        }

        void ReadMenuShortcut()
        {
            if (BossMandatory) return;
            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            if (confirmingAdventureEnd) ConfirmAdventureEnd(false);
            else if (bestiaryOpen) SetBestiary(false);
            else if (cardOpen && !menuOpen) SetCard(false);
            else SetMenu(!menuOpen);
        }

        void SetMenu(bool show)
        {
            if (show && BossMandatory) return;
            if (show) EndHeroDrag();
            menuOpen = show;
            menuOverlay.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateInputLayers();
            if (show)
            {
                Hover(null);
                RenderDebugMenu();
                root.Q<Button>("resume").Focus();
            }
            else root.Q<Button>(observing ? "travel-menu" : "open-menu").Focus();
        }

        void RenderDebugMenu()
        {
            debugTools.style.display = GuildSession.DebugMode ? DisplayStyle.Flex : DisplayStyle.None;
            debugStock.text = $"Madeira {game.wood:N0}  ·  Ouro {game.gold:N0}  ·  Minério {game.ore:N0}\n" +
                $"Armas {game.stock[0]}  ·  Armaduras {game.stock[1]}  ·  Amuletos {game.stock[2]}";
        }

        void GrantDebugResource(System.Action grant)
        {
            if (!GuildSession.DebugMode) return;
            grant();
            GuildSession.Save();
            Refresh();
        }
    }
}
