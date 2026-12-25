using System.Collections.Generic;
using RimWorld;
using Verse;

namespace NullIE;

public sealed class VexIncubation
{
    public PawnKindDef kind;
    public ResearchProjectDef research;
    public int cost, ticks;
}

public sealed class VexNurseryProps : CompProperties
{
    public List<VexIncubation> options;
    public VexNurseryProps() => compClass = typeof(VexNursery);
    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (var e in base.ConfigErrors(parentDef)) yield return e;
        var seen = new HashSet<PawnKindDef>();
        if (options == null || options.Count == 0 || !parentDef.HasComp(typeof(CompRefuelable)))
            yield return "Missing nursery recipes or biomass store";
        else foreach (var o in options)
            if (o.kind == null || !seen.Add(o.kind) || o.cost <= 0 || o.ticks <= 0 || o.research == null)
                yield return "Invalid nursery recipe";
    }
}

public sealed class VexNursery : ThingComp
{
    private PawnKindDef pending;
    private int remaining;
    private CompRefuelable Store => parent.GetComp<CompRefuelable>();
    private bool Owned => parent.Spawned && parent.Faction == Faction.OfPlayer;

    public override void PostExposeData()
    {
        Scribe_Defs.Look(ref pending, "vexBroodKind");
        Scribe_Values.Look(ref remaining, "vexBroodTime");
    }

    private string Block(VexIncubation o)
    {
        if (!Owned || pending != null) return "巢室不可用或已有培育任务。";
        if (!o.research.IsFinished) return "需要研究：" + o.research.LabelCap;
        if (Store.Fuel < o.cost) return $"巢内需要 {o.cost} 机械生质。";
        return null;
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!Owned) yield break;
        foreach (var o in ((VexNurseryProps)props).options)
        {
            var cmd = new Command_Action
            {
                defaultLabel = "培育" + o.kind.label,
                defaultDesc = $"培育耗时 {o.ticks.ToStringTicksToPeriod()}，开始时就会消耗 {o.cost} 份机械生质。培育出的虫子不随巢换种或自动补员。巢穴被毁后无法取回材料。",
                icon = o.kind.race.uiIcon,
                action = () => {
                    if (Block(o) != null) return;
                    Store.ConsumeFuel(o.cost);
                    remaining = o.ticks;
                    pending = o.kind;
                }
            };
            if (Block(o) is string reason) cmd.Disable(reason);
            yield return cmd;
        }
    }

    internal static IntVec3 Exit(Thing t)
    {
        foreach (var cell in GenAdj.CellsAdjacent8Way(t))
            if (cell.InBounds(t.Map) && cell.Standable(t.Map) && cell.GetFirstPawn(t.Map) == null &&
                !cell.ContainsStaticFire(t.Map) && GenSight.LineOfSight(t.Position, cell, t.Map)) return cell;
        return IntVec3.Invalid;
    }

    internal static Pawn Adult(PawnKindDef kind, Faction faction)
    {
        var ages = kind.race.race.lifeStageAges;
        return PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true,
            fixedBiologicalAge: ages[ages.Count - 1].minAge));
    }

    public override void CompTick()
    {
        if (pending == null || !Owned) return;
        if (remaining > 0 && --remaining > 0) return;
        if (!parent.IsHashIntervalTick(GenTicks.TickRareInterval)) return;
        var cell = Exit(parent);
        if (!cell.IsValid) return;
        var pawn = Adult(pending, parent.Faction);
        pending = null;
        GenSpawn.Spawn(pawn, cell, parent.Map);
    }

    public override string CompInspectStringExtra() => pending == null ? null :
        $"培育{pending.label}：" + (remaining > 0 ? remaining.ToStringTicksToPeriod() : "等待相邻空位");
}
