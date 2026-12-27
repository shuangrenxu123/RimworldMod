using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;
using RimWorld;
using UnityEngine;

namespace NullIE;

[DefOf]
public static class VexDefs
{
    public static ThingDef NullIE_Vex_Biomass, NullIE_Vex_ColonyHive, NullIE_Vex_Cocoon, NullIE_Vex_Core, NullIE_Vex_Larva,
        NullIE_Vex_Scrapper, NullIE_Vex_Stitcher, NullIE_Vex_Fabricator, NullIE_Vex_MemoryCore, NullIE_Vex_Archive, NullIE_Vex_Clinic, NullIE_Vex_Chamber;
    public static JobDef NullIE_Vex_Deliver, NullIE_Vex_Mend;
    public static HediffDef NullIE_Vex_Marked, NullIE_Vex_Starved, NullIE_Vex_Slow, NullIE_Vex_Halt, NullIE_Vex_Sleep,
        NullIE_Vex_Strain, NullIE_Vex_Critical, NullIE_Vex_Frenzy, NullIE_Vex_Legacy;
    public static ResearchProjectDef NullIE_Vex_Analysis, NullIE_Vex_Rebuild, NullIE_Vex_Infestation, NullIE_Vex_Memory;
    public static PawnKindDef NullIE_Vex_Drone;
    static VexDefs() => DefOfHelper.EnsureInitializedInCtor(typeof(VexDefs));
}

public sealed class VexRoute : Def
{
    public ThingDef host;
    public PawnKindDef output;
    public ResearchProjectDef research;
    public int biomass, components, advanced, days, load, low, high;
    public float upkeep;
    public bool requiresCore, standard;
    public static IEnumerable<VexRoute> All => DefDatabase<VexRoute>.AllDefsListForReading;
    public static VexRoute For(Pawn pawn) => All.FirstOrDefault(x => x.output == pawn.kindDef);
    public static (int price,int time) Quote(int amount,int days,float integrity,bool marked)
        => ScaledQuote(amount,days,integrity,marked,ColonySettings.Active.biomass,ColonySettings.Active.incubation);

    internal static (int price,int time) ScaledQuote(int amount,int days,float integrity,bool marked,int fee,int duration)
    {
        var (cost,time) = integrity >= .9f ? (85,90) : integrity >= .7f ? (100,100) : integrity >= .5f ? (125,120) : (160,150);
        long price = (long)amount * cost * (marked?90:100) * fee;
        return ((int)((price+999999)/1000000),days*6*time*duration);
    }
    public override IEnumerable<string> ConfigErrors()
    {
        foreach(var e in base.ConfigErrors()) yield return e;
        if(output==null || research==null || days<=0 || biomass<=0 || components<0 || advanced<0 || load<0 || upkeep<0 || standard && (host==null || low<=0 || high<low)) yield return "Invalid incubation route";
    }
}

internal static class Works
{
    internal static int Now => Find.TickManager.TicksGame;
    internal static VexLedger Net => Current.Game.GetComponent<VexLedger>();
    internal static void Warn(string text) => Messages.Message(text,MessageTypeDefOf.RejectInput,false);
    internal static Command_Action Button(string name,string desc,Action action,string icon="Signal") => new() {defaultLabel=name,defaultDesc=desc,action=action,icon=Icon(icon)};
    internal static Texture2D Icon(string key) => ContentFinder<Texture2D>.Get(key.Contains('/') ? key : "NullIE/Vexara/UI/" + key);
    internal static Graphic Variant(Graphic original, string suffix) =>
        GraphicDatabase.Get<Graphic_Single>(original.path + suffix, original.Shader, original.drawSize, original.color);
    internal static bool Owned(Thing t) => t is {Spawned:true} && t.Faction==Faction.OfPlayer;
    internal static bool Free(Thing t,Pawn worker=null) => t is {Spawned:true} && !t.IsForbidden(Faction.OfPlayer) &&
        !t.Map.physicalInteractionReservationManager.IsReserved(t) && (!t.Map.reservationManager.IsReserved(t) || worker!=null && t.Map.reservationManager.ReservedBy(t,worker,worker.CurJob));
    internal static bool Local(Thing a,Thing b,float radius=8) => a is {Spawned:true} && b is {Spawned:true} && a.Map==b.Map && a.Position.InHorDistOf(b.Position,radius) && GenSight.LineOfSight(a.Position,b.Position,a.Map);
    internal static bool Adult(Pawn p) => Owned(p) && !p.Dead && !p.Downed && !p.InMentalState && p.Awake() && !p.stances.stunner.Stunned && p.ageTracker.CurLifeStageIndex==p.RaceProps.lifeStageAges.Count-1;
    internal static bool Protected(Pawn p) => p.questTags?.Count>0 || p.HostFaction!=null || Find.QuestManager.IsReservedByAnyQuest(p) || p.IsQuestHelper() || p.IsQuestLodger() || p.HasDeathRefusalOrResurrecting;
    internal static bool Eligible(Corpse c,bool mine)
    {
        if(c==null || c.Destroyed || c.questTags?.Count>0 || c.InnerPawn is not {Dead:true} p || !p.RaceProps.IsMechanoid || Protected(p) ||
           p.Faction==null || (mine ? !ModsConfig.BiotechActive || p.Faction!=Faction.OfPlayer || p.HomeFaction!=Faction.OfPlayer : !VexOrigin.Enemy(p))) return false;
        return !VexGuard.Blocked(c) && p.inventory?.innerContainer.Count is not >0 && p.apparel?.WornApparel.Count is not >0 && p.equipment?.AllEquipmentListForReading.Count is not >0 &&
            !p.health.hediffSet.hediffs.Any(h=>h is not Hediff_Injury && h is not Hediff_MissingPart && h.def!=VexDefs.NullIE_Vex_Marked);
    }
    internal static float Integrity(Corpse c)
    {
        var p=c.InnerPawn; float max=0,left=0;
        foreach(var part in p.RaceProps.body.AllParts){max+=part.def.GetMaxHealth(p); if(!p.health.hediffSet.PartIsMissing(part)) left+=p.health.hediffSet.GetPartHealth(part);}
        return Math.Clamp(Math.Min(left/Math.Max(1,max),c.HitPoints/(float)Math.Max(1,c.MaxHitPoints)),0,1);
    }
    internal static Pawn Worker(Thing at,ThingDef race) => at.Map.listerThings.ThingsOfDef(race).OfType<Pawn>().FirstOrDefault(p=>Adult(p) && !p.Drafted && !p.IsFighting() && p.CurJob?.playerForced!=true && p.GetComp<VexBody>().Available && p.carryTracker.CarriedThing==null && p.CanReserveAndReach(at,PathEndMode.Touch,Danger.Some));
    internal static bool Boost(Thing at) => at.Map.listerThings.ThingsOfDef(VexDefs.NullIE_Vex_Fabricator).OfType<Pawn>().Any(p=>Adult(p) && Local(at,p,10));
    internal static bool Fuel(Map map,int price,bool spend=true)=>DrawFuel(map,price,spend,false)==price;
    // Maintenance alone permits installments. A zero bill checks for a usable reserve without consuming it.
    internal static int MaintenanceFuel(Map map,int due)=>DrawFuel(map,Math.Max(1,due),due>0,true);
    private static int DrawFuel(Map map,int price,bool spend,bool partial)
    {
        var hives=map.listerThings.ThingsOfDef(VexDefs.NullIE_Vex_ColonyHive);
        int available=0;
        foreach(var hive in hives) if(Owned(hive)){
            available+=(int)hive.TryGetComp<CompRefuelable>().Fuel;
            if(available>=price)break;
        }
        if(available<price && !partial)return 0;
        int amount=price=Math.Min(price,available);
        if(spend && price>0)foreach(var hive in hives){if(!Owned(hive))continue;var store=hive.TryGetComp<CompRefuelable>();int use=Math.Min(price,(int)store.Fuel);if(use>0)store.ConsumeFuel(use);if((price-=use)==0)break;}
        return amount;
    }
    // Loose, visible materials staged within eight cells. Never remove from a container or another job.
    internal static bool Pay(Thing at,int bio,int industrial,int advanced,bool core,bool spend)
    {
        var take=new List<(Thing t,int n)>();
        bool Plan(ThingDef def,int n){
            if(n==0)return true;
            foreach(var t in at.Map.listerThings.ThingsOfDef(def)){
                if(!Local(at,t) || !Free(t) || !at.Map.reachability.CanReach(at.Position,t,PathEndMode.Touch,TraverseParms.For(TraverseMode.PassDoors,Danger.Some)))continue;
                int qty=Math.Min(n,t.stackCount);take.Add((t,qty));if((n-=qty)==0)return true;
            }return false;
        }
        if(!Plan(VexDefs.NullIE_Vex_Biomass,bio) || !Plan(ThingDefOf.ComponentIndustrial,industrial) || !Plan(ThingDefOf.ComponentSpacer,advanced) || !Plan(VexDefs.NullIE_Vex_Core,core?1:0))return false;
        if(spend)foreach(var (t,n) in take)t.SplitOff(n).Destroy();
        return true;
    }
    internal static IntVec3 Spot(Thing t) => GenAdj.CellsAdjacent8Way(t).FirstOrDefault(c=>c.InBounds(t.Map) && c.Standable(t.Map) && c.GetThingList(t.Map).Count==0 && !t.Map.reservationManager.IsReserved(c) && GenSight.LineOfSight(t.Position,c,t.Map),IntVec3.Invalid);
}

public enum VexMode { Digest, Extract, Incubate }
public sealed class VexProcessor : Building
{
    private bool processing;
    public override Graphic Graphic => processing ? Works.Variant(base.Graphic,"Active") : base.Graphic;
    internal void Processing(bool active)
    {
        if(processing == active) return;
        processing = active;
        if(Spawned) DirtyMapMesh(Map);
    }
    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach(var g in base.GetGizmos())yield return g;
        if(!Works.Owned(this))yield break;
        yield return Works.Button("处理机械遗骸","指定已解禁、未被占用的机械遗骸，由成年拾械工虫搬回。消化、提取或寄生都会永久消耗遗骸。\n提取和寄生要求完整度至少 30%。寄生还需八格内的单独培育的蚀机幼虫、散装材料、可用负载和巢旁空位。",()=>Find.Targeter.BeginTargeting(new TargetingParameters{canTargetPawns=false,canTargetCorpses=true,onlyTargetCorpses=true,canTargetMechs=true,canTargetItems=true,mapObjectTargetsMustBeAutoAttackable=false,validator=t=>t.Thing is Corpse},t=>Choose(t.Thing as Corpse)),"Digest");
        foreach(var r in VexRoute.All.Where(r=>r.host==null && r.research.IsFinished))
            yield return Works.Button("培育"+r.output.label,Describe(r,.7f,false)+"\n无需遗骸。由成年拾械工虫操作，在分解巢八格内备好单独培育的蚀机幼虫和散装材料。",()=>Start(null,r,VexMode.Incubate,false),"Infest");
    }
    static string Describe(VexRoute r,float integrity,bool marked){var q=VexRoute.Quote(r.biomass,r.days,integrity,marked);return $"{r.output.label}：{q.price} 生质，{r.components} 工业件，{r.advanced} 高级件，{(r.requiresCore?"1 信息核，":"")}1 蚀机幼虫，负载 {r.load}，{q.time/60000f:0.##} 天";}
    void Choose(Corpse c)
    {
        bool mine=c?.InnerPawn?.Faction==Faction.OfPlayer;
        if(!Works.Owned(this) || !Works.Free(c) || c.Map!=Map || !Works.Eligible(c,mine)){Works.Warn("请选择解禁、未预留的合格机械遗骸。先移出加工区、拆除升级件并解除任务或复活占用。");return;}
        var options=new List<FloatMenuOption>();float hp=Works.Integrity(c);
        foreach(var r in VexRoute.All.Where(x=>x.host==c.InnerPawn.def)){
            void Add(string title,VexMode mode){options.Add(new FloatMenuOption(title,()=>{
                void Run()=>Start(c,r,mode,mine);
                if(mine)Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation($"永久销毁己方机械体 {c.InnerPawn.LabelShort}，将无法复活或取回。确认执行：{title}？",Run,true));else Run();},Works.Icon(mode switch {VexMode.Incubate=>"Infest",VexMode.Extract=>"Extract",_=>"Digest"}),Color.white));}
            if(r.standard){Add($"消化（完整度 {hp:P0}，{Yield(r,hp)} 生质）",VexMode.Digest);if(hp>=.3f && VexDefs.NullIE_Vex_Analysis.IsFinished)Add("精密提取结构样本（无生质）",VexMode.Extract);}
            if(hp>=.3f && r.research.IsFinished)Add(Describe(r,hp,c.InnerPawn.health.hediffSet.HasHediff(VexDefs.NullIE_Vex_Marked)),VexMode.Incubate);
        }
        if(options.Count>0)Find.WindowStack.Add(new FloatMenu(options));
        else if(!VexRoute.All.Any(x=>x.host==c.InnerPawn.def))Works.Warn("没有适用于这种机械体的处理方式，遗骸已保留。");
        else if(hp<.3f)Works.Warn("遗骸完整度不足 30%，无法提取样本或寄生。");
        else Works.Warn("尚未解锁该型号的寄生研究，遗骸已保留。");
    }
    int Yield(VexRoute r,float hp)=>r.low+(int)((r.high-r.low)*hp)+(Works.Boost(this)?1:0);
    void Start(Corpse c,VexRoute r,VexMode mode,bool mine)
    {
        if(!Works.Owned(this) || r.host!=null && (!Works.Free(c) || c.Map!=Map || !Works.Eligible(c,mine) || c.InnerPawn.def!=r.host))return;
        var worker=Works.Worker(this,VexDefs.NullIE_Vex_Scrapper);
        if(worker==null || c!=null && !worker.CanReserveAndReach(c,PathEndMode.Touch,Danger.Some)){Works.Warn("需要可到达遗骸和分解巢的空闲成年拾械工虫。");return;}
        Pawn larva=null;
        if(mode==VexMode.Incubate){
            larva=Map.listerThings.ThingsOfDef(VexDefs.NullIE_Vex_Larva).OfType<Pawn>().FirstOrDefault(p=>ValidLarva(p,null));
            if(larva==null){Works.Warn("分解巢八格内需要一只成年、未征召的单独培育的蚀机幼虫。请确认它清醒、可达且未被占用。");return;}
            if(!Ready(r,c,false,ColonySettings.Active.biomass,ColonySettings.Active.incubation)){
                if(!r.research.IsFinished)Works.Warn("需要研究："+r.research.LabelCap);
                else if(!Works.Net.Allows(r.load))Works.Warn($"共生负载不足：已用 {Works.Net.Load}/{Works.Net.Capacity}，本次还需 {r.load}。请先扩容。");
                else if(!Works.Spot(this).IsValid)Works.Warn("请在机械分解巢旁清出一格可见、可站立且未被预留的空地供结茧。");
                else if(c!=null && Works.Integrity(c)<.3f)Works.Warn("遗骸完整度不足 30%，无法寄生。");
                else Works.Warn("请将材料放在分解巢八格内可见、可达的地面上，解除禁用和预留。巢内储备不能代替散装材料。\n"+Describe(r,c==null?.7f:Works.Integrity(c),c!=null && c.InnerPawn.health.hediffSet.HasHediff(VexDefs.NullIE_Vex_Marked)));
                return;
            }
        }
        var j=JobMaker.MakeJob(VexDefs.NullIE_Vex_Deliver,this,c,larva);j.count=1;
        j.thingDefToCarry=r.output.race;
        // Keep the first two fields of legacy orders. Persist multipliers, not the
        // corpse integrity or mark: those must still be checked on delivery.
        j.countQueue=new(){mine?1:0,(int)mode,ColonySettings.Active.biomass,ColonySettings.Active.incubation};
        if(!worker.jobs.TryTakeOrderedJob(j))Works.Warn("工虫未能领单。");
    }
    bool ValidLarva(Pawn p,Pawn worker)=>Works.Adult(p) && Works.Local(this,p) && !p.Drafted && !Works.Protected(p) && Works.Free(p,worker) && p.def==VexDefs.NullIE_Vex_Larva && !VexIntegration.Temporary(p) && p.CanReach(this,PathEndMode.Touch,Danger.Some);
    bool Ready(VexRoute r,Corpse c,bool pay,int fee,int duration){
        float hp=c==null?.7f:Works.Integrity(c);var q=VexRoute.ScaledQuote(r.biomass,r.days,hp,c!=null && c.InnerPawn.health.hediffSet.HasHediff(VexDefs.NullIE_Vex_Marked),fee,duration);
        return hp>=.3f && r.research.IsFinished && Works.Net.Allows(r.load) && Works.Spot(this).IsValid && Works.Pay(this,q.price,r.components,r.advanced,r.requiresCore,pay);
    }
    internal bool Commit(Pawn worker,Corpse c,Pawn larva,VexRoute r,VexMode mode,bool mine,int fee,int duration)
    {
        if(!Works.Owned(this) || !Map.reservationManager.ReservedBy(this,worker,worker.CurJob) || !Works.Local(this,worker,2) || !Works.Adult(worker) || worker.def!=VexDefs.NullIE_Vex_Scrapper || this.IsForbidden(worker) || r==null)return false;
        if(r.host!=null && (c==null || worker.carryTracker.CarriedThing!=c || !Works.Eligible(c,mine) || c.InnerPawn.def!=r.host || c.IsForbidden(Faction.OfPlayer)))return false;
        if(r.host==null && (c!=null || mode!=VexMode.Incubate))return false;
        float hp=c==null?.7f:Works.Integrity(c);
        if(mode==VexMode.Incubate){
            if(!ValidLarva(larva,worker) || !Map.reservationManager.ReservedBy(larva,worker,worker.CurJob) || !Ready(r,c,false,fee,duration))return false;
            var q=VexRoute.ScaledQuote(r.biomass,r.days,hp,c!=null && c.InnerPawn.health.hediffSet.HasHediff(VexDefs.NullIE_Vex_Marked),fee,duration);
            var cocoon=(VexCocoon)ThingMaker.MakeThing(VexDefs.NullIE_Vex_Cocoon);cocoon.Init(this,r,q.time);
            var cell=Works.Spot(this);if(!cell.IsValid || !Ready(r,c,true,fee,duration))return false;
            larva.Destroy();c?.Destroy();GenSpawn.Spawn(cocoon,cell,Map);return true;
        }
        if(!r.standard || c==null)return false;
        if(mode==VexMode.Extract){if(hp<.3f || !VexDefs.NullIE_Vex_Analysis.IsFinished)return false;Works.Net.Sample(r.host);}
        else {var product=VexDefs.NullIE_Vex_Biomass;// Preflight empty cells: GenPlace can partially merge a stack even if placement fails.
            int count=Yield(r,hp), limit=product.stackLimit;
            var cells=GenRadial.RadialCellsAround(Position,4,true).Where(x=>x.InBounds(Map) && x.Standable(Map) && x.GetFirstItem(Map)==null && GenSight.LineOfSight(Position,x,Map)).Take((count+limit-1)/limit).ToList();
            if(cells.Count*limit<count)return false;
            foreach(var cell in cells){var stack=ThingMaker.MakeThing(product);stack.stackCount=Math.Min(count,limit);count-=stack.stackCount;GenSpawn.Spawn(stack,cell,Map);}}
        c.Destroy();return true;
    }
}

public sealed class VexDelivery : JobDriver
{
    private VexRoute route;
    private bool mine;
    private VexMode mode;
    public override void ExposeData(){base.ExposeData();Scribe_Defs.Look(ref route,"vexRoute");Scribe_Values.Look(ref mine,"vexOwn");Scribe_Values.Look(ref mode,"vexMode");}
    public override bool TryMakePreToilReservations(bool errorOnFailed){
        if(job.countQueue?.Count is not (2 or 4))return false;
        route=VexRoute.All.FirstOrDefault(r=>r.output.race==job.thingDefToCarry && r.host==(job.targetB.Thing as Corpse)?.InnerPawn?.def);mine=job.countQueue[0]!=0;mode=(VexMode)job.countQueue[1];
        return route!=null && pawn.Reserve(job.targetA,job) && (route.host==null || pawn.Reserve(job.targetB,job)) && (mode!=VexMode.Incubate || pawn.Reserve(job.targetC,job));
    }
    protected override IEnumerable<Toil> MakeNewToils(){
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        if(route?.host!=null || job.targetB.HasThing){yield return Toils_Goto.GotoThing(TargetIndex.B,PathEndMode.Touch).FailOnDespawnedNullOrForbidden(TargetIndex.B);
            yield return Toils_General.Do(()=>{if(TargetB.Thing is not Corpse c || !Works.Eligible(c,mine) || !Works.Free(c,pawn))EndJobWith(JobCondition.Incompletable);});
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);}
        yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.Touch);
        var wait=Toils_General.Wait(pawn.GetComp<VexBody>().Industrial?250:300,TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
        wait.AddPreInitAction(()=> (TargetA.Thing as VexProcessor)?.Processing(true));
        wait.AddFinishAction(()=> (TargetA.Thing as VexProcessor)?.Processing(false));
        yield return wait;
        yield return Toils_General.Do(()=>{
            var (fee,duration)=OrderRates(job.countQueue);
            if(!((VexProcessor)TargetA.Thing).Commit(pawn,TargetB.Thing as Corpse,TargetC.Thing as Pawn,route,mode,mine,fee,duration))Works.Warn("交付条件有变，未消耗材料。请检查目标、幼虫、材料、负载和空位。");
        });
    }
    internal static (int fee,int duration) OrderRates(List<int> data) => data?.Count==4
        ? (Math.Clamp(data[2],50,200),Math.Clamp(data[3],50,200)) : (100,100);
}
