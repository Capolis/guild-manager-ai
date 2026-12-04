using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    public sealed partial class GuildTown
    {
        static readonly string[] SiteNames = { "Sede da guilda","Expedições","Salão do Guerreiro","Salão do Arqueiro","Salão do Mago","Salão do Clérigo","Área de treino","Taverna","Ferreiro","Mercado","Centro de pesquisas" };
        static readonly string[][] Talents = {
            new[]{"Disciplina","Golpe pesado","Guarda firme"}, new[]{"Pontaria","Flecha dupla","Rastreio"},
            new[]{"Sintonia","Raio arcano","Transmutação"}, new[]{"Devoção","Luz sagrada","Providência"} };
        readonly List<Button> options = new List<Button>();
        readonly List<Action> commands = new List<Action>();
        readonly Dictionary<string,int> facadeLevels = new Dictionary<string,int>();
        CityViews cityViews;
        VisualElement choices;
        Button upgrade;

        string hovering;
        long lastCityTick;

        void SetupCity()
        {
            cityViews=new CityViews();
            var ground = new StyleBackground(cityViews.Get("Ground", 1).Normal);
            districts.style.backgroundImage = ground;
            root.Q("map-viewport").style.backgroundImage = ground;
            foreach (var item in districts.Q("district-interior").Children())
            {
                if (!item.ClassListContains("decor")) continue;
                foreach (var cssClass in item.GetClasses())
                    if (cssClass.StartsWith("art-", StringComparison.Ordinal))
                        item.style.backgroundImage = new StyleBackground(cityViews.Get("Scenery" + cssClass.Substring(4), 1).Normal);
            }
            choices=root.Q("city-actions"); upgrade=root.Q<Button>("upgrade");
            upgrade.clicked+=()=>{if(game.Build(selected)) Finish("Obra iniciada.");};
            foreach(var site in districts.Query<VisualElement>(className:"site").ToList())
            {
                string key=site.name.Substring(5);
                // The composed facade contains the building and all its local annexes.
                foreach(var child in site.Children())
                    if(child.ClassListContains("decor")||child.ClassListContains("prop")||child.ClassListContains("rubble")) child.style.display=DisplayStyle.None;
                var art=site.Q(className:"building");
                art.style.width=Length.Percent(100); art.style.marginLeft=0;
                if (site is not CitySiteButton)
                {
                    if (key != "Plaza" && key != "Wall") art.style.backgroundImage = new StyleBackground(cityViews.Get(key, 1).Normal);
                    continue;
                }
                site.RegisterCallback<PointerEnterEvent>(e=>Hover(key));
                site.RegisterCallback<PointerLeaveEvent>(e=>{if(hovering==key)Hover(null);});

            }
            game.TrainUntil(GuildCampaign.Now);
        }
        void OnDestroy() { DisposeCityPresentation(); cityViews?.Dispose(); ReleaseForestView(); if (trail != null) Destroy(trail.gameObject); }
        void OnApplicationPause(bool pause) { if(pause && game!=null) GuildSession.Save(); }
        void OnApplicationQuit() { if(game!=null) GuildSession.Save(); }
        void Hover(string key)
        {
            string old=hovering; hovering=key;
            if(old!=null) Facade(old,false);
            if(key!=null) Facade(key,true);

        }
        void Facade(string key,bool highlighted)
        {
            var site=districts.Q<CitySiteButton>("site-"+key);
            int level=game.Building(key);
            site.Show(cityViews.Get(key,level),highlighted);
            UpdateBuildingMotion(key, level);
            var label=site.Q<Label>(className:"nameplate");
            string name=site.tooltip;
            label.text=level==0 ? name+" · Obra" : name+" · "+new[]{"","I","II","III"}[level];
            if (!facadeLevels.TryGetValue(key, out int previousLevel) || previousLevel != level)
            {
                if (key == "Gate") UpdateEastGateway(level);
                LayoutAccess(key);
            }
            facadeLevels[key]=level;
        }
        void Choice(string label,bool enabled,Action task)
        {
            int index=commands.Count;
            if(index==options.Count)
            {
                var b=new Button(()=>{if(index<commands.Count)commands[index]();}){name="service-"+index};
                b.AddToClassList("service");choices.Add(b);options.Add(b);
            }
            commands.Add(task);var button=options[index];button.text=label;button.SetEnabled(enabled);button.style.display=DisplayStyle.Flex;
        }
        void Buy(string text,int wood,int gold,bool allowed,Action apply)
        {
            Choice(text + CostLabel(wood, gold), allowed && game.CanAfford(wood, gold), () =>
            {
                if (!game.TrySpend(wood, gold)) return;
                game.TrainUntil(GuildCampaign.Now);apply();Finish("Concluído.");
            });
        }

        static string CostLabel(int wood, int gold)
        {
            if (GuildSession.DebugMode) return " · grátis";
            return wood > 0 ? $" · {wood} madeira" : gold > 0 ? $" · {gold} ouro" : "";
        }
        void RenderCity()
        {
            commands.Clear();
            ApplyCityLevel();
            PaintInfrastructure(ForestJourney.Clock);
            foreach(var site in districts.Query<CitySiteButton>().ToList())
            {
                string key=site.name.Substring(5);
                if(!facadeLevels.TryGetValue(key,out int old)||game.Building(key)!=old) Facade(key,hovering==key);
            }
            int index=Array.IndexOf(GuildCampaign.Sites,selected);
            RenderSiteProfile(index);
            PlaceDispatchActions(selected == "Gate");
            RenderDispatchBoard(cardOpen && selected == "Gate");
            bool main=index>=0;
            int level=game.Building(selected);
            upgrade.style.display=main?DisplayStyle.Flex:DisplayStyle.None;
            if(main)
            {
                bool tech=selected=="GuildHall"||level<game.hallLevel;
                upgrade.text=level==3?"Nível III · máximo":!tech?$"Requer sede nível {level+1}":
                    (level==0?"Construir":$"Ampliar para nível {level+1}") + CostLabel(game.MaterialCost(selected), 0);
                long deadline = game.ConstructionDeadline(selected);
                if (deadline != 0) upgrade.text = $"Obra em andamento · {GuildCampaign.RemainingSeconds(deadline, ForestJourney.Clock)} s";
                upgrade.SetEnabled(game.CanBuild(selected));
                Services(index,level);
            }
            for(int i=commands.Count;i<options.Count;i++) options[i].style.display=DisplayStyle.None;

        }
        void Services(int i,int level)
        {
            string status=level==0?"Terreno disponível":$"Nível {level} de 3";
            string name=SiteNames[i];
                if(i>=2&&i<=5){Hall(i==2 && game.veteranRecruited ? managedWarrior : i-2,name,level,status);return;}
            switch(selected)
            {
                case "GuildHall":
                    Card("GUILDA",name,status,$"Cidade nível {game.CityLevel}. A cidade e a muralha evoluem quando todos os estabelecimentos principais atingem o próximo nível.");
                    for(int h=1;h<4;h++){
                        int hero=h;
                        if(game.HasHero(h))continue;
                        bool open=game.buildings[2+h]>0;
                        if(open) Buy("Recrutar "+GuildCampaign.Classes[h],0,4,true,()=>game.recruits|=1<<(hero-1));
                        else Choice("Construir salão · "+GuildCampaign.Classes[h],true,()=>Select(GuildCampaign.Sites[2+hero]));
                    }
                    if(game.DispatchSlots == GuildCampaign.MaxDispatchSlots && !game.veteranRecruited)
                        Buy("Recrutar Escudeiro",0,4,true,()=>game.veteranRecruited=true);
                    Link("Abrir Expedições","Gate");break;
                case "Gate": GateServices(status);break;
                case "Camp":
                    Card("FORMAÇÃO",name,status,$"Heróis ociosos ganham 1 XP a cada {60/level} s, inclusive com o jogo fechado.");
                    for(int h=0;h<GuildCampaign.Classes.Length;h++)if(game.HasHero(h)){
                        int hero=h;
                        Choice($"{GuildCampaign.Classes[h]} · Nv. {game.HeroLevel(h)} · {game.experience[h]%40}/40 XP · {HeroActivity(h)}",true,()=>Select(GuildCampaign.Sites[2+GuildCampaign.HeroClass(hero)]));
                    }
                    break;
                case "Inn":
                    Card("DESCANSO",name,status,"Após 6 s na taverna, o herói recupera a fadiga até 100%. Com 0%, ele conclui rotas e recebe itens, mas deixa de ganhar XP na expedição.");
                    for(int h=0;h<GuildCampaign.Classes.Length;h++)if(game.HasHero(h)){
                        int hero=h;
                        long until = game.recoverAtMs[h];
                        if (until != 0)
                            Choice($"{GuildCampaign.Classes[h]} · {HeroActivity(h)}", false, () => {});
                        else Choice($"Descansar {GuildCampaign.Classes[h]} · fadiga {game.Fatigue[h]}%" + CostLabel(0, game.RestPrice),
                            game.Idle(h) && game.Fatigue[h] < 100 && game.CanAfford(0, game.RestPrice), () =>
                            {
                                if (game.ReserveRest(hero, ForestJourney.Clock)) Finish("Herói a caminho da taverna.");
                            });
                    }
                    break;
                case "Forge":
                    Card("OFÍCIO",name,status,"Fabrique equipamentos com madeira e minério. Equipe os itens no salão da classe.");
                    for (int slot = 0; slot < level; slot++)
                    {
                        int item = slot;
                        int wood = 4 + item * 3, ore = 1 + item;
                        string price = GuildSession.DebugMode ? "grátis" : $"{wood} madeira e {ore} minério";
                        Choice($"Forjar {GuildCampaign.Goods[item]} · {price}", game.CanForge(wood, ore), () =>
                        {
                            if (game.Forge(item, wood, ore)) Finish("Equipamento fabricado.");
                        });
                    }
                    break;
                case "Market":
                    Card("COMÉRCIO",name,status,"Venda materiais e equipamentos guardados. O valor de venda aumenta com o nível do mercado.");
                    Choice($"Vender 1 madeira · {level} ouro",game.CanAfford(1, 0),()=>{
                        if (!game.TrySpend(1, 0)) return;
                        game.gold+=level;Finish("Madeira vendida.");});
                    Choice($"Vender 1 minério · {2 * level} ouro", GuildSession.DebugMode || game.ore > 0, () =>
                    {
                        if (!GuildSession.DebugMode && game.ore <= 0) return;
                        if (!GuildSession.DebugMode) game.ore--;
                        game.gold += 2 * level;
                        Finish("Minério vendido.");
                    });
                    for(int slot=0;slot<3;slot++){int item=slot;int price=(slot+2)*level;
                        Choice($"Vender {GuildCampaign.Goods[slot]} ({game.stock[slot]}) · {price} ouro",game.CanUseItem(item),()=>{
                            if (!game.TryUseItem(item)) return;
                            game.gold+=price;Finish("Item vendido.");});}
                    break;
                case "Library":
                    ResearchServices(name, status, level);
                    break;
            }
        }
        void GateServices(string status)
        {
            int capacity=1+game.Building("Gate");
            Card("VIAGENS","Expedições",status,
                $"{game.expeditions.Count}/{game.DispatchSlots} vagas ocupadas · até {capacity} heróis por equipe.");
            if (game.DispatchSlots < GuildCampaign.MaxDispatchSlots)
                Choice("Ampliar vagas no Centro de pesquisas",true,()=>Select("Library"));
            if (!game.dispatchResearch) Choice("Pesquisar expedições automáticas",true,()=>Select("Library"));
        }

        string HeroActivity(int hero)
        {
            long recovery = game.recoverAtMs[hero];
            if (recovery < 0) return "A caminho da taverna";
            if (recovery > 0) return $"Descansando · {GuildCampaign.RemainingSeconds(recovery, ForestJourney.Clock)} s";
            if ((game.returningToHall & (1 << hero)) != 0) return "Voltando ao salão";
            foreach (var trip in game.expeditions)
                if ((trip.team & (1 << hero)) != 0)
                    return trip.resting ? trip.restBooked ? "Aguardando a equipe na taverna" : trip.Status :
                        trip.departing ? "Saindo da cidade" : trip.Ready && !trip.repeat ? "Carga pronta" :
                        game.HealthAt(hero, ForestJourney.Clock) == 0 ? "Caído" : "Em expedição";
            return game.HealthAt(hero, ForestJourney.Clock) < game.Stats(hero, ForestJourney.Clock).MaxHealth ? "Recuperando vida" : "Na cidade";
        }

        static string ResearchName(TownResearch kind) => kind switch
        {
            TownResearch.Capacity => "Capacidade de expedições",
            TownResearch.Repetition => "Expedições automáticas",
            TownResearch.Engineering => "Engenharia",
            TownResearch.Doctrine => "Doutrina",
            TownResearch.AutoRest => "Descanso automático",
            _ => ""
        };

        void ResearchServices(string name, string status, int level)
        {
            long now = ForestJourney.Clock;
            string phase = game.ritualStage switch
            {
                RitualStage.ToCircle => "Pesquisador a caminho do círculo",
                RitualStage.Invoking => $"Invocação · {GuildCampaign.RemainingSeconds(game.researchEndsMs, now)} s",
                RitualStage.ToCenter => "Pesquisador voltando ao centro",
                _ => ""
            };
            string progress = game.currentResearch == TownResearch.None ? status : $"{ResearchName(game.currentResearch)}\n{phase}";
            long buff = game.buffUntil - now / 1000;
            Card("TECNOLOGIA", name, progress, $"Expedições simultâneas {game.DispatchSlots}/{GuildCampaign.MaxDispatchSlots}. " +
                $"Engenharia {game.research}/3 · economiza 2 madeiras por obra." + (buff > 0 ? $" Doutrina ativa por {buff} s." : ""));
            if (game.DispatchSlots < GuildCampaign.MaxDispatchSlots)
                ResearchOption(TownResearch.Capacity, $"Ampliar para {game.DispatchSlots + 1} expedições", now);
            else Choice("✓ Capacidade máxima de expedições", false, () => {});
            if (game.dispatchResearch) Choice("✓ Expedições automáticas pesquisadas", false, () => {});
            else ResearchOption(TownResearch.Repetition, "Automatizar expedições", now);
            if (game.autoRestResearch) Choice("✓ Descanso automático pesquisado", false, () => {});
            else ResearchOption(TownResearch.AutoRest, "Automatizar descanso com fadiga zero", now);
            ResearchOption(TownResearch.Engineering, "Pesquisar engenharia", now);
            ResearchOption(TownResearch.Doctrine, $"Estudar doutrina · +{level*2} ATQ por {level*2} min", now);
        }

        void ResearchOption(TownResearch kind, string label, long now)
        {
            var cost = game.ResearchCost(kind);
            Choice(label + CostLabel(cost.Wood, cost.Gold), game.CanResearch(kind, now), () =>
            {
                if (game.BeginResearch(kind, ForestJourney.Clock)) Finish("Pesquisa iniciada.");
            });
        }

        void Hall(int hero,string name,int level,string status)
        {
            bool hired=game.HasHero(hero);
            Card("SALÃO DE CLASSE",name,status,level==0?"Reconstrua o salão para abrir o recrutamento desta classe na sede.":
                (hired?$"Talentos e equipamentos de {GuildCampaign.Classes[hero]}.":"Classe disponível para recrutamento na sede."));
            if(level==0)return;
            bool ready=hired&&game.Idle(hero);
            if(!hired)Link("Recrutar na sede","GuildHall",true);
            for(int n=0;n<3;n++)
            {
                int node=n;int bit=1<<n; bool known=(game.skills[hero]&bit)!=0;
                int heroClass=GuildCampaign.HeroClass(hero);
                bool parent=n==0||(game.skills[hero]&1)!=0;
                string prerequisite=!parent?" · requer "+Talents[heroClass][0]:level<n+1?$" · salão {n+1}":"";
                if(known)Choice("✓ "+Talents[heroClass][n],false,()=>{});
                else Buy(Talents[heroClass][n]+new[]{" · +2 ATQ"," · +5 ATQ"," · +2 madeira"}[n]+prerequisite,3+n*3,0,ready&&parent&&level>=n+1,()=>game.skills[hero]|=1<<node);
            }
            for(int n=0;n<level;n++){int slot=n;int bit=1<<n;bool on=(game.loadouts[hero]&bit)!=0;
                Choice((on?"Guardar ":"Equipar ")+GuildCampaign.Goods[n]+$" · estoque {game.stock[n]}",ready&&(on||game.CanUseItem(slot)),()=>{
                    if (!on && !game.TryUseItem(slot)) return;
                    game.loadouts[hero]^=bit;
                    if (on) game.stock[slot]++;
                    Finish("Equipamento atualizado.");
                });}
        }
    }
}
