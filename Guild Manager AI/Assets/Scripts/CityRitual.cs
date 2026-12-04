using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        VisualElement ritualCircle, ritualLightning, ritualDemon;
        CityMotion lightningMotion, demonMotion;
        CityWalker researcher;
        RitualStage shownRitual;

        void SetupRitual(VisualElement interior)
        {
            ritualCircle = PropBox(interior, "MagicCircle", new Rect(.306f, .731f, .052f, .088f));
            ritualCircle.name = "circulo-de-invocacao";
            ritualCircle.style.backgroundImage = new StyleBackground(citySprites.Get("MagicCircle")[0]);
            ritualCircle.style.opacity = .75f;
            ritualLightning = PropBox(ritualCircle, "RitualLightning", new Rect(.12f, -1.02f, .76f, 1.75f));
            ritualDemon = PropBox(ritualCircle, "RitualDemon", new Rect(.02f, -.54f, .96f, 1.22f));
            lightningMotion = Animate(ritualLightning, "RitualLightning", "RitualLightning");
            demonMotion = Animate(ritualDemon, "RitualDemon", "RitualDemon");
            ritualLightning.style.display = ritualDemon.style.display = DisplayStyle.None;
        }

        void UpdateResearcher(float delta)
        {
            var stage = game.ritualStage;
            if (stage == RitualStage.None)
            {
                if (shownRitual != RitualStage.None)
                {
                    researcher.Show(false);
                    PaintRitual(0, false);
                    shownRitual = RitualStage.None;
                }
                return;
            }

            if (researcher == null)
                researcher = AddWalker("pesquisador", "Invocador", stage == RitualStage.ToCircle ? "Library" : "Ritual", 64);

            if (stage != shownRitual)
            {
                if (stage == RitualStage.ToCircle)
                {
                    researcher.Place(cityRoads.OnRoad(trafficStops["Library"]));
                    if (!Go(researcher, "Ritual")) return;
                }
                else if (stage == RitualStage.Invoking)
                {
                    float elapsed = Mathf.Clamp((ForestJourney.Clock - (game.researchEndsMs - 5000)) / 1000f, 0, 5);
                    researcher.Train();
                    demonMotion.Seek(elapsed / 5f);
                    lightningMotion.Seek(Mathf.Min(1, elapsed / 1.2f));
                }
                else
                {
                    if (!Go(researcher, "Library")) return;
                    PaintRitual(0, false);
                }
                researcher.Show(true);
                shownRitual = stage;
            }

            if (stage == RitualStage.Invoking)
            {
                PaintRitual(game.researchEndsMs - ForestJourney.Clock, true);
                return;
            }

            if (!researcher.Move(delta)) return;
            if (stage == RitualStage.ToCircle) game.BeginInvocation(ForestJourney.Clock);
            else if (game.FinishResearch(ForestJourney.Clock))
            {
                researcher.Show(false);
                shownRitual = RitualStage.None;
                feedback.text = "Pesquisa concluída.";
            }
            GuildSession.Save();
            Refresh();
        }

        void PaintRitual(long remaining, bool invoking)
        {
            ritualCircle.style.opacity = invoking ? 1 : .75f;
            ritualCircle.style.unityBackgroundImageTintColor = invoking ? new Color(1, .67f, .98f) : Color.white;
            ritualLightning.style.display = invoking && remaining > 3800 ? DisplayStyle.Flex : DisplayStyle.None;
            ritualDemon.style.display = invoking ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
