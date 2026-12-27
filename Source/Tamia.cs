using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using static NullIE.TamiaDefs;

namespace NullIE;

[DefOf]
public static class TamiaDefs
{
    public static JobDef NullIE_Tam_Gather, NullIE_Tam_Take, NullIE_Tam_Fit, NullIE_Tam_Seed, NullIE_Tam_Soil, NullIE_Tam_Bloom;
    public static ThingDef NullIE_Tam_Honey, NullIE_Tam_Pod, NullIE_Tam_Algae, NullIE_Tam_Core, NullIE_Tam_Box, RawRice, RawCorn;
    public static HediffDef NullIE_Tam_Soft, NullIE_Tam_Mother, NullIE_Tam_Work, NullIE_Tam_Slow, NullIE_Tam_Dim;
    public static ResearchProjectDef NullIE_Tam_Sun, NullIE_Tam_Eco;
    public static SitePartDef NullIE_Tam_Lab;
    static TamiaDefs() => DefOfHelper.EnsureInitializedInCtor(typeof(TamiaDefs));
}
public enum TamiaRole { Bee, Silk, Smith, Queen }
public enum TamiaMode { Natural, Produce, Work, Brood }
public enum TamiaFeed { Item, Juice, Protein, Rock, Rot }
public sealed class TamiaNeed
{
    public TamiaFeed kind;
    public ThingDef item;
    public float amount = 1;
    public string Label => item?.label ?? kind switch { TamiaFeed.Juice => "植物营养", TamiaFeed.Rock => "岩石块", TamiaFeed.Rot => "腐肉", _ => "腐肉或皮革" };
}
public sealed class TamiaPlan : Def
{
    public TamiaRole role;
    public ResearchProjectDef research;
    public ThingDef product;
    public HediffDef armor;
    public bool stone;
    public int days, yieldCount;
    public float outputNutrition;
    public int Yield=>outputNutrition>0 && product!=null ? TamiaMath.Portions(outputNutrition,product.GetStatValueAbstract(StatDefOf.Nutrition)) : yieldCount;
    public List<TamiaNeed> needs;
    public string Info => $"{label}：{string.Join("、", needs.Select(n => n.Label + " × " + n.amount))}，正常储备无诱导约 {days / ColonySettings.Active.ProductionFactor:0.##} 天" + (product == null ? "" : $"，产出{Yield}份");
}
public sealed class TamiaProps : CompProperties
{
    public TamiaRole role;
    public float reserveDays = 3;
    public string stageRoot;
    public TamiaProps() => compClass = typeof(Tamia);
}
// 纯计算入口同时供离线回归使用。太阳下每昼夜净补约半天，低照度不足以无限维生。
public static class TamiaMath
{
    public static float Charge(float old, float glow, float days, int ticks) =>
        Math.Clamp(old + ((glow >= .2f ? 3f * glow * (ColonySettings.Active.sunlight/100f) : 0f) - 1f) * ticks / (60000f * days), 0f, 1f);
    public static float Rate(float level, TamiaMode mode) => level < .2f || mode == TamiaMode.Work ? 0 :
        (level < .5f ? .75f : 1f) * (mode == TamiaMode.Produce ? 1.3f : 1f) * ColonySettings.Active.ProductionFactor;
    public static int Take(int requested, int stack, int available, int floor) => Math.Max(0, Math.Min(Math.Min(stack, requested), available - floor));
    public static int Portions(float nutrition,float unit)=>unit>0?(int)Math.Floor(nutrition/unit+.0001f):0;
    public static int Guards(float points,float power)=>(int)Math.Clamp(Math.Round(Math.Clamp(points*.65f,240,1100)/Math.Max(1,power)),2,10);
    public static int Shell(int remaining)=>remaining<=0?3:remaining<=30000?2:remaining<=60000?1:0;
    public static int Stage(float progress) => progress >= 1 ? 2 : progress >= .4f ? 1 : 0;
    public static int Retry(int now, int id) => now + 600 + (id & 511);
    public static bool Near(int dx, int dz, int best) => dx * dx + dz * dz < best;
}
public sealed partial class Tamia : CompHasGatherableBodyResource
{
    internal Pawn P => (Pawn)parent;
    internal TamiaRole Role => ((TamiaProps)props).role;
    internal bool Queen => Role == TamiaRole.Queen;
    internal bool Owned => parent.Spawned && P.Faction == Faction.OfPlayer && !P.Dead && P.ageTracker.Adult;
    internal TamiaMap Policy => parent.Map.GetComponent<TamiaMap>();
    internal TamiaMode mode;
    internal TamiaPlan choice, batch;
    internal float reserve = .75f;
    internal int nextSearch, oasisUntil, feedIndex, stoneCount;
    internal float fed;
    private float juiceLeft;
    private ThingDef bricks;
    private int elapsed, oldStage;
    private bool spent;
    private int shellUntil;
    private int ShellTime=>Math.Max(0,shellUntil-Find.TickManager.TicksGame);
    internal int VisualStage=>TamiaMath.Stage(fullness);
    internal bool StockFull(TamiaPlan r)=>Policy.Full(bricks??r.product);
    private TamiaMode effective;
    internal TamiaPlan Plan => batch ?? choice ?? Policy.Default(Role);
    internal TamiaNeed Need => Plan is {} r && feedIndex < r.needs.Count ? r.needs[feedIndex] : null;
    internal bool Waiting => batch != null && fullness >= 1;
    internal bool ArmorReady => Waiting && batch.armor != null;
    internal bool HasStock(TamiaPlan r) => StockFull(r);
    internal bool Allowed => Owned && !P.Downed && !P.Drafted && !P.InMentalState && !Policy.Paused(Role) &&
        reserve >= .2f && (Queen ? mode != TamiaMode.Brood : effective != TamiaMode.Work) && Plan is {} r && r.research.IsFinished && !HasStock(r);
    protected override int GatherResourcesIntervalDays => batch?.days ?? 1;
    protected override int ResourceAmount => batch?.stone == true ? stoneCount : batch?.Yield ?? 0;
    protected override ThingDef ResourceDef => bricks ?? batch?.product;
    protected override string SaveKey => "tamiaFull";
    protected override bool Active => base.Active && Owned && !Queen && Waiting && ResourceDef != null;
    public override void CompTick() { } // 关闭原版无原料的自动增长；仍走原版 Gathered。
    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref reserve,"tamSun",.75f); Scribe_Values.Look(ref elapsed,"tamElapsed");
        Scribe_Values.Look(ref mode,"tamMode"); Scribe_Values.Look(ref oasisUntil,"tamOasis");
        Scribe_Values.Look(ref juiceLeft,"tamJuiceLeft");
        Scribe_Values.Look(ref fed,"tamFed"); Scribe_Values.Look(ref feedIndex,"tamFeedIndex");
        Scribe_Defs.Look(ref bricks,"tamBricks"); Scribe_Values.Look(ref stoneCount,"tamStones");
        Scribe_Defs.Look(ref batch,"tamBatch"); Scribe_Defs.Look(ref choice,"tamChoice");
        Scribe_Values.Look(ref shellUntil,"tamShellUntil"); Scribe_Values.Look(ref spent,"tamSpent");
    }
    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        if (Queen) Policy.Register(this);
        oldStage = TamiaMath.Stage(fullness);
        nextSearch = Find.TickManager.TicksGame + (P.thingIDNumber & 127);
    }
    public override void PostDeSpawn(Map map, DestroyMode mode)
    {
        if (Queen) map?.GetComponent<TamiaMap>()?.queens.Remove(this);
        base.PostDeSpawn(map,mode);
    }
    public override void Notify_Killed(Map map, DamageInfo? dinfo = null)
    {
        base.Notify_Killed(map,dinfo);
        if (Queen && !spent && map != null && P.PositionHeld.InBounds(map))
            GenPlace.TryPlaceThing(ThingMaker.MakeThing(NullIE_Tam_Core),P.PositionHeld,map,ThingPlaceMode.Near);
    }
    private void State(HediffDef def, bool on)
    {
        var h = P.health.hediffSet.GetFirstHediffOfDef(def);
        if (on && h == null) P.health.AddHediff(def);
        else if (!on && h != null) P.health.RemoveHediff(h);
    }
    internal void ResetBatch()
    {
        fullness = fed = 0; feedIndex = stoneCount = 0; bricks = null; batch = null;
        if(Role==TamiaRole.Bee && juiceLeft>0 && Need is {} juice)
        {
            batch=Plan; fed=Math.Min(juice.amount,juiceLeft); juiceLeft-=fed;
            if(fed>=juice.amount){feedIndex=1;fed=0; fullness=float.Epsilon;}
        }
        if (Role == TamiaRole.Smith) shellUntil=Find.TickManager.TicksGame+90000;
    }
    public override void CompTickInterval(int delta)
    {
        if (!parent.Spawned || P.Dead) return;
        elapsed += delta;
        if (!parent.IsHashIntervalTick(250,delta)) return;
        int ticks = elapsed; elapsed = 0;
        float glow = parent.Map.glowGrid.GroundGlowAt(parent.Position);
        reserve = TamiaMath.Charge(reserve,glow,((TamiaProps)props).reserveDays,ticks);
        if (reserve > 0 && P.needs?.food is {} food) food.CurLevelPercentage = 1;
        if (!P.ageTracker.Adult) return;
        if (Queen)
        {
            State(NullIE_Tam_Mother,true);
            if (glow >= .5f && reserve >= .5f && parent.IsHashIntervalTick(2500, ticks))
                foreach (var h in P.health.hediffSet.hediffs)
                    if (h is Hediff_Injury i && !i.IsPermanent() && i.CanHealNaturally()) { i.Heal(.5f); break; }
        }
        effective = Owned && !Queen ? Policy.Influence(parent.Position) : TamiaMode.Natural;
        State(NullIE_Tam_Work,effective == TamiaMode.Work); State(NullIE_Tam_Slow,effective == TamiaMode.Produce);
        State(NullIE_Tam_Dim,reserve < .2f);
        // 原版采收成功或失败均会清空 fullness。两种情况都要消耗这一批原料。
        if (batch != null && feedIndex == batch.needs.Count && fullness == 0) ResetBatch();
        if (batch != null && Need == null && !Waiting && Allowed)
            fullness = Math.Min(1,fullness + ticks * TamiaMath.Rate(reserve,effective) / (60000f * batch.days));
        if (Queen && Waiting && Owned && !P.Downed && !Policy.Paused(Role) && !HasStock(batch) && VexSites.Drop(P.Map,P.Position,ResourceDef,ResourceAmount)) ResetBatch();
        int stage = TamiaMath.Stage(fullness);
        if (Role == TamiaRole.Smith)
        {
            int shell=TamiaMath.Shell(ShellTime);
            State(NullIE_Tam_Soft,shell<3);
            if(shell<3 && P.health.hediffSet.GetFirstHediffOfDef(NullIE_Tam_Soft) is {} h && h.CurStageIndex!=shell)
                h.Severity=shell==0?.1f:shell==1?.5f:.9f;
        }
        if (stage != oldStage) { oldStage = stage; P.Drawer?.renderer?.SetAllGraphicsDirty(); }
    }
    public override string CompInspectStringExtra()
    {
        string s = $"光合储备：{reserve:P0}"+(reserve<.2f?"（停产，工作减慢20%）":reserve<.5f?"（减产25%）":"");
        if(ShellTime>0) s+=$"\n甲壳完全硬化还需 {ShellTime/2500f:0.0} 小时";
        if (!Owned) return s;
        var r = Plan;
        string status = Waiting ? ArmorReady ? "可附着" : Queen ? "等待排出" : "等待采收" : Policy.Paused(Role) ? "已暂停" :
            !r.research.IsFinished ? "需要研究：" + r.research.label : HasStock(r) ? "库存充足" : !Allowed ? "暂缓生产" :
            Need is {} n ? $"需要{n.Label}：{fed:0.##}/{n.amount}" : $"{fullness:P0}";
        if(Need!=null && Allowed && shortage!=null) status+="（"+shortage+"）";
        return s + "\n" + r.label + "：" + status + (Queen ? "\n" + Modes[(int)mode] : "");
    }
}
public sealed class TamiaHarvest : WorkGiver_GatherAnimalBodyResources
{
    protected override JobDef JobDef => NullIE_Tam_Gather;
    protected override CompHasGatherableBodyResource GetComp(Pawn animal) => animal.TryGetComp<Tamia>();
}
public sealed class TamiaGather : JobDriver_GatherAnimalBodyResources
{
    protected override float WorkTotal => 400;
    protected override CompHasGatherableBodyResource GetComp(Pawn animal) => animal.TryGetComp<Tamia>();
}
public sealed class TamiaMeal : IngestionOutcomeDoer
{
    protected override void DoIngestionOutcomeSpecial(Pawn pawn,Thing food,int count)
    {
        if (pawn.needs?.food is not {} f || pawn.TryGetComp<Tamia>() != null) return;
        float bonus = pawn.RaceProps.Humanlike ? .1f : pawn.RaceProps.FleshType == FleshTypeDefOf.Insectoid ? .5f : 0;
        f.CurLevel += food.def.GetStatValueAbstract(StatDefOf.Nutrition)*count*bonus;
    }
}
