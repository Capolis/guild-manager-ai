using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        static readonly string[] BestiaryArt = { "BestiaryScout", "BestiaryShaman", "BestiarySentinel" };
        VisualElement bestiary;
        ScrollView bestiaryList;
        Label bestiaryProgress, cityAlert;
        IVisualElementScheduledItem hideAlert;
        bool bestiaryOpen;
        int paintedDiscoveries = -1;

        void SetupCityShortcuts()
        {
            bestiary = root.Q("bestiary");
            bestiaryList = bestiary.Q<ScrollView>("bestiary-list");
            bestiaryProgress = bestiary.Q<Label>("bestiary-progress");
            cityAlert = root.Q<Label>("city-alert");
            var book = citySprites.Get("BestiaryBook")[0];
            bestiary.Q("bestiary-mark").style.backgroundImage = new StyleBackground(book);
            var bestiaryButton = root.Q<Button>("shortcut-bestiary");
            bestiaryButton.style.backgroundImage = new StyleBackground(book);
            bestiaryButton.clicked += () => SetBestiary(true);
            bestiary.Q<Button>("close-bestiary").clicked += () => SetBestiary(false);
            root.Q<Button>("shortcut-guild").clicked += () => OpenCityShortcut("GuildHall");
            root.Q<Button>("shortcut-trips").clicked += () => OpenCityShortcut("Gate");
            RefreshShortcutIcons();
        }

        void RefreshShortcutIcons()
        {
            root.Q("shortcut-guild").style.backgroundImage = new StyleBackground(cityViews.Get("GuildHall", game.Building("GuildHall")).Normal);
            root.Q("shortcut-trips").style.backgroundImage = new StyleBackground(cityViews.Get("Gate", game.Building("Gate")).Normal);
        }

        void OpenCityShortcut(string site)
        {
            if (observing) Observe(false);
            Select(site, center: true);
        }

        void SetBestiary(bool show)
        {
            bestiaryOpen = show;
            bestiary.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateInputLayers();
            if (show)
            {
                SetCard(false);
                RenderBestiary();
                bestiary.Q<Button>("close-bestiary").Focus();
            }
            else root.Q<Button>("shortcut-bestiary").Focus();
        }

        void RenderBestiary()
        {
            int journal = game.seenFoes | (game.bossSeen << 16);
            if (!bestiaryOpen || paintedDiscoveries == journal) return;
            paintedDiscoveries = journal;
            bestiaryList.Clear();
            int known = 0;
            for (int wave = 0; wave < ForestJourney.Waves; wave++)
            {
                var routes = new List<int>();
                for (int route = 0; route < GuildCampaign.Routes.Length; route++)
                    if ((game.seenFoes & (1 << (route * ForestJourney.Waves + wave))) != 0) routes.Add(route);
                var entry = new VisualElement();
                entry.AddToClassList("bestiary-entry");
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("bestiary-icon");
                icon.style.backgroundImage = new StyleBackground(citySprites.Get(BestiaryArt[wave])[0]);
                var text = new VisualElement();
                text.AddToClassList("bestiary-entry-text");
                bool unlocked = routes.Count > 0;
                icon.EnableInClassList("undiscovered", !unlocked);
                var title = new Label(unlocked ? ForestBattle.Enemy(wave, routes[0]).Name : "Inimigo desconhecido");
                title.AddToClassList("bestiary-entry-title");
                text.Add(title);
                if (unlocked)
                {
                    known++;
                    foreach (int route in routes)
                    {
                        var foe = ForestBattle.Enemy(wave, route);
                        var details = new Label($"{GuildCampaign.Routes[route]} · Vida {foe.Health} · ATQ {foe.Attack} {(foe.Magical ? "mágico" : "físico")}\n" +
                            $"DEF física {foe.Armor} · DEF mágica {foe.Ward} · PRE {foe.Accuracy}% · ESQ {foe.Dodge}% · Golpe a cada {foe.Pace / 1000f:0.00} s");
                        details.AddToClassList("bestiary-details");
                        text.Add(details);
                    }
                    string lootAmount = routes.Count == 1 ? $"{2 + routes[0] + wave}" : $"{2 + routes[0] + wave}–{2 + routes[^1] + wave}";
                    var loot = new Label($"Saque · {lootAmount} ouro");
                    loot.AddToClassList("bestiary-loot");
                    text.Add(loot);
                }
                else text.AddToClassList("unknown-foe");
                entry.Add(icon);
                entry.Add(text);
                bestiaryList.Add(entry);
            }
            for (int i = 1; i <= ExpeditionRoutes.Areas.Length; i++)
            {
                bool seen = (game.bossSeen & (1 << (i - 1))) != 0;
                if (seen) known++;
                var entry = new VisualElement();
                entry.AddToClassList("bestiary-entry");
                var icon = new VisualElement();
                icon.AddToClassList("bestiary-icon");
                icon.EnableInClassList("undiscovered", !seen);
                icon.style.backgroundImage = new StyleBackground(Resources.Load<Sprite>(ExpeditionRoutes.Boss(i).BossPortrait));
                entry.Add(icon);
                var boss = ExpeditionRoutes.Boss(i).Enemy;
                var details = new Label(seen
                    ? $"{boss.Name}\nVida {boss.Health} · ATQ {boss.Attack} · DEF física {boss.Armor} · DEF mágica {boss.Ward}\nSaque · 20 ouro"
                    : "Chefe desconhecido");
                details.AddToClassList("bestiary-details");
                entry.Add(details);
                bestiaryList.Add(entry);
            }
            bestiaryProgress.text = $"{known}/{ForestJourney.Waves + ExpeditionRoutes.Areas.Length} inimigos encontrados";
        }

        void ShowDefeatNotice(int count)
        {
            if (count <= 0) return;
            ShowCityNotice(count == 1 ? "Equipe derrotada. O saque foi perdido. Os heróis voltam aos seus salões." :
                $"{count} equipes derrotadas. Os saques foram perdidos. Os heróis voltam aos seus salões.");
        }

        void ShowCityNotice(string message)
        {
            cityAlert.text = message;
            cityAlert.style.display = DisplayStyle.Flex;
            hideAlert?.Pause();
            hideAlert = cityAlert.schedule.Execute(() => cityAlert.style.display = DisplayStyle.None).StartingIn(6500);
        }
    }
}

