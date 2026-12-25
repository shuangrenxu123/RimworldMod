using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace NullIE;

public sealed class VexQueenProps : CompProperties
{
    public PawnKindDef challenger, drone;
    public ThingDef core, hive;
    public List<ThingDef> hosts;
    public HediffDef signal, frenzy;
    public string signalIcon, repairIcon, reclaimIcon;
    public float reclaimThreshold, repairThreshold, frenzyThreshold, signalRadius, repairRadius, reclaimRadius, repairAmount;
    public int interval, retry, signalLimit, signalCooldown, repairLimit, repairCooldown, repairBudget,
        reclaimBudget, reclaimCooldown, channelTicks, droneLife, maxActive, signalCost, repairCost, reclaimCost;
    public VexQueenProps() => compClass = typeof(VexQueen);

    public int Phase(float health) => health <= frenzyThreshold ? 4 : health <= repairThreshold ? 3 : health <= reclaimThreshold ? 2 : 1;
    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (var e in base.ConfigErrors(parentDef)) yield return e;
        if (challenger?.race != parentDef || drone?.race == null || !drone.race.HasComp(typeof(VexDrone)) || core == null ||
            hive == null || signal == null || frenzy == null || hosts == null || hosts.Count == 0)
            yield return "Invalid queen references";
        if (!(0 < frenzyThreshold && frenzyThreshold < repairThreshold && repairThreshold < reclaimThreshold && reclaimThreshold < 1) ||
            signalRadius <= 0 || repairRadius <= 0 || reclaimRadius <= 0 || repairAmount <= 0 ||
            new[] {interval,retry,signalLimit,signalCooldown,repairLimit,repairCooldown,repairBudget,reclaimBudget,
                reclaimCooldown,channelTicks,droneLife,maxActive,signalCost,repairCost,reclaimCost}.Any(x => x <= 0))
            yield return "Invalid queen thresholds, costs or cooldowns";
    }
}

// The drone has its own race, no corpse or nursery entry, and an absolute expiry across saves and transfers.
public sealed class VexDrone : ThingComp
{
    internal int expires;
    public override void PostExposeData() => Scribe_Values.Look(ref expires, "vexDroneUntil");
    public override void CompTickInterval(int delta)
    {
        if (parent.Spawned && Find.TickManager.TicksGame >= expires) parent.Destroy(DestroyMode.Vanish);
    }
    public override string CompInspectStringExtra() => "临时铸卫，剩余：" + Math.Max(0, expires - Find.TickManager.TicksGame).ToStringTicksToPeriod();
}

public sealed class VexQueen : ThingComp
{
    private VexQueenProps P => (VexQueenProps)props;
    private Pawn Queen => (Pawn)parent;
    private static int Now => Find.TickManager.TicksGame;
    private bool Player => Queen.Faction == Faction.OfPlayer;
    private bool Challenger => Queen.kindDef == P.challenger && Queen.Faction == Faction.OfInsects && !wasPlayer;
    private bool Active => Queen.Spawned && !Queen.Dead && !Queen.Downed && !Queen.InMentalState && Queen.Awake() &&
        !Queen.stances.stunner.Stunned && Queen.ageTracker.CurLifeStageIndex == Queen.RaceProps.lifeStageAges.Count - 1;
    private int phase = 1, signalAt, repairAt, reclaimAt, repairs, reclaimed, finishAt;
    private bool wasPlayer, spent, overloaded, playerChannel;
    private Corpse target;
    private List<Pawn> drones = new();

    public override void PostSpawnSetup(bool respawningAfterLoad) => wasPlayer |= Player;
    public override void PostExposeData()
    {
        Scribe_Values.Look(ref phase, "vexPhase", 1);
        Scribe_Values.Look(ref wasPlayer, "vexDomesticated");
        Scribe_Values.Look(ref spent, "vexCoreSpent");
        Scribe_Values.Look(ref overloaded, "vexOverloaded");
        Scribe_Values.Look(ref signalAt, "vexCommandAt");
        Scribe_Values.Look(ref repairAt, "vexRepairAt");
        Scribe_Values.Look(ref reclaimAt, "vexReclaimAt");
        Scribe_Values.Look(ref repairs, "vexRepairs");
        Scribe_Values.Look(ref reclaimed, "vexReclaimed");
        Scribe_Values.Look(ref finishAt, "vexFinishAt");
        Scribe_Values.Look(ref playerChannel, "vexOwnerChannel");
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            drones.RemoveAll(d => d == null || d.Destroyed || d.Dead);
            if (target?.Destroyed == true) Interrupt();
        }
        Scribe_References.Look(ref target, "vexReclaimTarget");
        Scribe_Collections.Look(ref drones, "vexDrones", LookMode.Reference);
        if (Scribe.mode == LoadSaveMode.PostLoadInit) drones ??= new();
    }

    public override void Notify_Killed(Map prevMap, DamageInfo? dinfo = null)
    {
        if (spent || !Challenger || prevMap == null) return;
        spent = true;
        var cell = Queen.Corpse is { Spawned: true } corpse ? corpse.Position : Queen.Position;
        if (cell.InBounds(prevMap)) GenPlace.TryPlaceThing(ThingMaker.MakeThing(P.core), cell, prevMap, ThingPlaceMode.Near);
    }

    private CompRefuelable Store(int price)
    {
        foreach (var t in Queen.Map.listerThings.ThingsOfDef(P.hive))
            if (t.Faction == Queen.Faction && t.TryGetComp<CompRefuelable>() is { } store && store.Fuel >= price) return store;
        return null;
    }

    private bool Near(Thing t, float radius) => t != null && t.Spawned && t.Map == Queen.Map &&
        Queen.Position.InHorDistOf(t.Position, radius) && GenSight.LineOfSight(Queen.Position, t.Position, Queen.Map);

    private IEnumerable<Thing> Around(float radius) => GenRadial.RadialDistinctThingsAround(Queen.Position, Queen.Map, radius, true);

    private bool Support(bool repair)
    {
        if (!Active || target != null || (!Player && !Challenger) || Now < (repair ? repairAt : signalAt) ||
            (repair && (phase == 4 || (!Player && repairs >= P.repairBudget)))) return false;
        int price = repair ? P.repairCost : P.signalCost;
        var store = Player ? Store(price) : null;
        if (Player && store == null) return false;
        float radius = repair ? P.repairRadius : P.signalRadius;
        int count = 0;
        foreach (var t in Around(radius))
        {
            if (t is not Pawn pawn || pawn.Dead || pawn.Faction != Queen.Faction || pawn.InMentalState ||
                pawn.TryGetComp<VexBody>() is not { } body || !Near(pawn, radius)) continue;
            if (repair)
            {
                var wound = pawn.health.hediffSet.hediffs.OfType<Hediff_Injury>().FirstOrDefault(i => !i.IsPermanent() && i.Severity > 0);
                if (wound == null) continue;
                wound.Heal(Math.Min(P.repairAmount, wound.Severity));
            }
            else
            {
                if (pawn == Queen || pawn.Downed || body.signalReady > Now || pawn.health.hediffSet.HasHediff(P.signal)) continue;
                body.signalReady = Now + P.signalCooldown;
                pawn.health.AddHediff(P.signal);
            }
            if (++count >= (repair ? P.repairLimit : P.signalLimit)) break;
        }
        if (count == 0) return false;
        store?.ConsumeFuel(price);
        if (repair) { repairAt = Now + P.repairCooldown; if (!Player) repairs++; }
        else signalAt = Now + P.signalCooldown;
        return true;
    }

    private bool Eligible(Corpse c)
    {
        if (!Near(c, P.reclaimRadius) || c.questTags?.Count > 0 || c.InnerPawn is not { Dead: true } pawn ||
            pawn.Faction == null || pawn.Faction != Faction.OfMechanoids || !pawn.Faction.HostileTo(Faction.OfPlayer) ||
            pawn.HostFaction != null || !P.hosts.Contains(pawn.def) || pawn.questTags?.Count > 0 ||
            Find.QuestManager.IsReservedByAnyQuest(pawn) || pawn.IsQuestLodger() || pawn.IsQuestHelper() ||
            c.Map.reservationManager.IsReserved(c) || c.Map.physicalInteractionReservationManager.IsReserved(c)) return false;
        // Reject external alterations, inventories and implants instead of silently destroying their contents.
        return !pawn.HasDeathRefusalOrResurrecting && !VexGuard.Blocked(c) && pawn.inventory?.innerContainer.Count is not > 0 && pawn.apparel?.WornApparel.Count is not > 0 &&
            pawn.equipment?.AllEquipmentListForReading.Count is not > 0 &&
            !pawn.health.hediffSet.hediffs.Any(h => h is not Hediff_Injury && h is not Hediff_MissingPart);
    }

    private bool HasSlot()
    {
        drones.RemoveAll(d => d == null || d.Destroyed || d.Dead || d.TryGetComp<VexDrone>() is not { } life || life.expires <= Now);
        return drones.Count < P.maxActive && (Player || reclaimed < P.reclaimBudget);
    }

    private bool Begin(Corpse c)
    {
        if (!Active || (!Player && !Challenger) || target != null || phase == 4 || Now < reclaimAt || !HasSlot() ||
            !Eligible(c) || (Player && Store(P.reclaimCost) == null)) return false;
        target = c;
        playerChannel = Player;
        finishAt = Now + P.channelTicks;
        return true;
    }

    private void Interrupt()
    {
        if (target == null) return;
        target = null;
        reclaimAt = Now + P.retry;
    }
    public override void PostPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        if (totalDamageDealt > 0) Interrupt();
    }
    public override void PostDeSpawn(Map map, DestroyMode mode) => Interrupt();

    private void Finish()
    {
        var corpse = target;
        Interrupt();
        if (Player != playerChannel || (!Player && !Challenger) || !HasSlot() || !Eligible(corpse)) return;
        var cell = VexNursery.Exit(Queen);
        var store = Player ? Store(P.reclaimCost) : null;
        if (!cell.IsValid || (Player && store == null)) return;
        var pawn = VexNursery.Adult(P.drone, Queen.Faction);
        pawn.GetComp<VexDrone>().expires = Now + P.droneLife;
        corpse.Destroy(DestroyMode.Vanish);
        store?.ConsumeFuel(P.reclaimCost);
        reclaimAt = Now + P.reclaimCooldown;
        if (!Player) reclaimed++;
        GenSpawn.Spawn(pawn, cell, Queen.Map);
        drones.Add(pawn);
        if (!Player && Queen.GetLord() is { } lord && lord.CanAddPawn(pawn)) lord.AddPawn(pawn);
    }

    public override void CompTickInterval(int delta)
    {
        if (!Queen.Spawned || Queen.Dead || !Queen.IsHashIntervalTick(P.interval, delta)) return;
        wasPlayer |= Player;
        if (!Active || (!Player && !Challenger)) { Interrupt(); return; }
        int current = P.Phase(Queen.health.summaryHealth.SummaryHealthPercent);
        phase = Player ? current : Math.Max(phase, current);
        if (phase == 4)
        {
            Interrupt();
            if (!overloaded) { overloaded = true; Queen.health.AddHediff(P.frenzy); }
            return;
        }
        if (target != null)
        {
            if (!Near(target, P.reclaimRadius) || Player != playerChannel) Interrupt();
            else if (Now >= finishAt) Finish();
            return;
        }
        if (Player) return;
        if (phase == 1 && Now >= signalAt && !Support(false)) signalAt = Now + P.retry;
        if (phase == 2 && Now >= reclaimAt && reclaimed < P.reclaimBudget)
        {
            if (HasSlot()) foreach (var thing in Around(P.reclaimRadius))
                if (thing is Corpse corpse && Begin(corpse)) return;
            reclaimAt = Now + P.retry;
        }
        if (phase == 3 && repairs < P.repairBudget && Now >= repairAt && !Support(true)) repairAt = Now + P.retry;
    }

    private static void Reject() => Messages.Message("未消耗机械生质。请检查目标是否合适。本次所需的生质必须由本地图上的一座共生巢单独供应。", MessageTypeDefOf.RejectInput, false);
    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!Queen.Spawned || !Player || Queen.Dead) yield break;
        Command_Action Button(string name, string icon, string desc, int price, int ready, Action action)
        {
            var cmd = new Command_Action {defaultLabel=name, icon=ContentFinder<Texture2D>.Get(icon),
                defaultDesc=$"{desc} 消耗本地图共生巢内 {price} 份机械生质。", action=() => { if (Player && Active && phase != 4) action(); }};
            if (!Active || phase == 4 || target != null) cmd.Disable("女王无法行动、正在回收或濒死过载。");
            else if (Now < ready) cmd.Disable("冷却：" + (ready - Now).ToStringTicksToPeriod());
            return cmd;
        }
        yield return Button("集群指挥",P.signalIcon,$"让 {P.signalRadius} 格内至多 {P.signalLimit} 名维克萨同伴的移速提高 20%，持续 5 秒。多只女王的指挥不能叠加。",P.signalCost,signalAt,
            () => { if (!Support(false)) Reject(); });
        yield return Button("强化维修",P.repairIcon,$"修复 {P.repairRadius} 格内至多 {P.repairLimit} 名同族的伤口。每名只修一处非永久伤口，最多恢复 {P.repairAmount} 点，不再生肢体。",P.repairCost,repairAt,
            () => { if (!Support(true)) Reject(); });
        yield return Button("战场回收",P.reclaimIcon,$"指定 {P.reclaimRadius} 格内一具未占用的敌方机械遗骸。引导结束后永久消耗残骸，组装临时铸卫。受伤会中断。",P.reclaimCost,reclaimAt,
            () => Find.Targeter.BeginTargeting(new TargetingParameters {canTargetPawns=false,canTargetBuildings=false,canTargetItems=true,
                canTargetCorpses=true,onlyTargetCorpses=true,canTargetMechs=true,mapObjectTargetsMustBeAutoAttackable=false,
                validator=t=>t.Thing is Corpse c && Active && Player && Eligible(c)},
                t=> { if (!Player || !Begin(t.Thing as Corpse)) Reject(); }));
    }

    public override string CompInspectStringExtra() => target != null ? "正在回收：" + Math.Max(0,finishAt-Now).ToStringTicksToPeriod() :
        Player ? null : "铸巢阶段：" + (phase switch { 2 => "战场回收", 3 => "强化维修", 4 => "濒死过载", _ => "集群指挥" });
}
