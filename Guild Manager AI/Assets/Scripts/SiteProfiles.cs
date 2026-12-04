using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        VisualElement siteThumbnail, rosterPanel, heroStats;
        Label rosterHeading, statsHeading;
        readonly HeroBadge[] heroProfiles = new HeroBadge[GuildCampaign.Classes.Length];
        readonly Label[] heroAttributes = new Label[17];
        int managedWarrior;

        HeroBadge MakeHeroBadge(int hero, string name, Action click = null) =>
            new HeroBadge(hero, name, cityViews.Get("Hero", GuildCampaign.HeroClass(hero)).Normal, click);

        void SetupSiteProfiles()
        {
            siteThumbnail = root.Q("site-thumbnail");
            rosterPanel = root.Q("building-roster");
            rosterHeading = root.Q<Label>("roster-heading");
            var list = root.Q("hero-list");
            for (int hero = 0; hero < heroProfiles.Length; hero++)
            {
                int member = hero;
                int heroClass = GuildCampaign.HeroClass(hero);
                heroProfiles[hero] = MakeHeroBadge(hero, "profile-" + hero, () =>
                {
                    if (heroClass == 0) managedWarrior = member;
                    string hall = GuildCampaign.Sites[heroClass + 2];
                    if (selected == hall) Refresh();
                    else Select(hall);
                });
                list.Add(heroProfiles[hero].Root);
            }

            heroStats = root.Q("hero-stats");
            statsHeading = heroStats.Q<Label>("hero-stats-title");
            AddStatGroup("Atributos primários", 0, 5);
            AddStatGroup("Defesa e sobrevivência", 5, 6);
            AddStatGroup("Ofensiva", 11, 6);
        }

        void AddStatGroup(string title, int first, int count)
        {
            var heading = new Label(title);
            heading.AddToClassList("stats-heading");
            heroStats.Add(heading);
            var group = new VisualElement();
            group.AddToClassList("stats-grid");
            for (int i = first; i < first + count; i++)
            {
                var label = new Label();
                label.AddToClassList("stats-value");
                group.Add(label);
                heroAttributes[i] = label;
            }
            heroStats.Add(group);
        }

        void RenderSiteProfile(int siteIndex)
        {
            if (!cardOpen) return;
            siteThumbnail.style.backgroundImage = new StyleBackground(cityViews.Get(selected, game.Building(selected)).Normal);
            bool guild = siteIndex == 0;
            bool classHall = siteIndex is >= 2 and <= 5;
            rosterPanel.style.display = guild || classHall ? DisplayStyle.Flex : DisplayStyle.None;
            int focus = classHall ? siteIndex == 2 ? managedWarrior : siteIndex - 2 : -1;
            heroStats.style.display = focus >= 0 && game.HasHero(focus) ? DisplayStyle.Flex : DisplayStyle.None;
            if (!guild && !classHall) return;
            int visible = 0;
            long nowMs = ForestJourney.Clock;
            for (int hero = 0; hero < heroProfiles.Length; hero++)
            {
                bool show = game.HasHero(hero) && (guild || GuildCampaign.HeroClass(hero) == siteIndex - 2);
                var profile = heroProfiles[hero];
                profile.Root.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                visible++;
                profile.Root.EnableInClassList("hero-managed", hero == focus);
                profile.Paint(game, nowMs, HeroActivity(hero));
            }
            rosterHeading.text = visible == 0 ? "Nenhum herói recrutado" : guild ? $"Heróis recrutados · {visible}" : "Heróis deste salão";
            if (focus >= 0 && game.HasHero(focus)) RenderAttributes(focus, nowMs);
        }

        void RenderAttributes(int hero, long nowMs)
        {
            var stats = game.Stats(hero, nowMs);
            statsHeading.text = $"Ficha · {GuildCampaign.Classes[hero]}";
            string[] values =
            {
                $"Ataque (ATQ)  {stats.Attack:0.##}", $"Inteligência (INT)  {stats.Intelligence:0.##}",
                $"Agilidade (AGI)  {stats.Agility:0.##}", $"Vitalidade (VIT)  {stats.Vitality:0.##}",
                $"Sorte (SOR)  {stats.Luck:0.##}", $"Vida máxima (HP)  {stats.MaxHealth}",
                $"Defesa física  {stats.Armor:0.##}", $"Defesa mágica  {stats.Ward:0.##}",
                $"Esquiva  {stats.Dodge:0.##}%", $"Resistência a dano  {stats.Resistance:0.##}%",
                $"Tenacidade  {stats.Tenacity:0.##}%", $"Dano total  {stats.Damage:0.##}",
                $"Precisão  {stats.Accuracy:0.##}%", $"Vel. de ataque  {stats.Speed:0.##}/s",
                $"Penetração  {stats.Penetration:0.##}%", $"Chance crítica  {stats.Critical:0.##}%",
                $"Dano crítico  {stats.CriticalDamage:0.##}%"
            };
            for (int i = 0; i < values.Length; i++) heroAttributes[i].text = values[i];
        }

        sealed class HeroBadge
        {
            public readonly Button Root;
            readonly int hero;
            readonly Label activity;
            readonly Meter xp, health, fatigue;

            public HeroBadge(int hero, string name, Texture2D portraitTexture, Action click)
            {
                this.hero = hero;
                Root = new Button(click) { name = name, focusable = click != null };
                if (click == null) Root.pickingMode = PickingMode.Ignore;
                Root.AddToClassList("hero-profile");
                var portrait = Visual("hero-portrait");
                portrait.style.backgroundImage = new StyleBackground(portraitTexture);
                var details = Visual("hero-details");
                var heading = new Label(GuildCampaign.Classes[hero]) { pickingMode = PickingMode.Ignore };
                heading.AddToClassList("hero-name");
                activity = new Label { pickingMode = PickingMode.Ignore };
                activity.AddToClassList("hero-readout");
                details.Add(heading);
                xp = new Meter(details, "xp");
                health = new Meter(details, "life");
                fatigue = new Meter(details, "fatigue");
                details.Add(activity);
                Root.Add(portrait);
                Root.Add(details);
            }

            static VisualElement Visual(string css)
            {
                var element = new VisualElement { pickingMode = PickingMode.Ignore };
                element.AddToClassList(css);
                return element;
            }

            public void Paint(GuildCampaign game, long nowMs, string status, int? currentHealth = null)
            {
                int level = game.HeroLevel(hero);
                int progress = game.experience[hero] % 40;
                int maximum = game.Stats(hero, nowMs).MaxHealth;
                int life = currentHealth ?? game.HealthAt(hero, nowMs);
                xp.Paint(progress, 40, $"Nv. {level} · {progress}/40 XP");
                health.Paint(life, maximum, $"Vida {life}/{maximum}");
                fatigue.Paint(game.Fatigue[hero], 100, $"Fadiga {game.Fatigue[hero]}%");
                activity.text = status ?? "";
                activity.style.display = string.IsNullOrEmpty(status) ? DisplayStyle.None : DisplayStyle.Flex;
                Root.EnableInClassList("incapacitated", life == 0);
            }

            public void Ghost(VisualElement parent)
            {
                var preview = new VisualElement { pickingMode = PickingMode.Ignore };
                preview.AddToClassList("hero-drag-portrait");
                preview.style.backgroundImage = Root.Q(className: "hero-portrait").style.backgroundImage;
                var name = new Label(GuildCampaign.Classes[hero]) { pickingMode = PickingMode.Ignore };
                parent.Add(preview);
                parent.Add(name);
            }

            sealed class Meter
            {
                readonly VisualElement fill;
                readonly Label label;

                public Meter(VisualElement parent, string name)
                {
                    var track = Visual("hero-meter");
                    track.AddToClassList("hero-meter-" + name);
                    fill = Visual("hero-meter-fill");
                    label = new Label { pickingMode = PickingMode.Ignore };
                    label.AddToClassList("hero-meter-label");
                    track.Add(fill);
                    track.Add(label);
                    parent.Add(track);
                }

                public void Paint(int value, int maximum, string caption)
                {
                    fill.style.width = Length.Percent(Mathf.Clamp01(value / (float)maximum) * 100);
                    label.text = caption;
                }
            }
        }
    }
}

