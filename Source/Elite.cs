using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace NullIE;

public sealed class EliteProps : CompProperties
{
    public List<HediffDef> traits = new();
    public HediffDef armor, siege;
    public float threshold, buildingBonus, heal, retaliation, chance, radius;
    public int interval, quiet, cooldown;
    public EliteProps() => compClass = typeof(EliteBody);
    internal bool Armored(float health) => health > threshold;
    internal float SiegeAmount(float amount, bool enabled) => enabled ? amount * (1f + buildingBonus) : amount;
    internal bool Ready(int now, int next, int harm, int attack) => now >= next &&
        (quiet == 0 || ((harm < 0 || now - harm >= quiet) && (attack < 0 || now - attack >= quiet)));
}

public sealed partial class VexBody
{
    internal bool RepairBlocked => Offline || Interference != null;
}

public sealed class EliteBody : ThingComp
{
    internal EliteProps Rules => (EliteProps)props;
    private Pawn Host => (Pawn)parent;
    private int nextHeal, nextPulse, lastHit = -1;
    // TakeDamage enumerates the attacker's hediff list. Resolve on the next update,
    // after EMP backlash and other mods can safely add or remove conditions.
    private HediffDef pending;
    private int primaryId;
    private IntVec3 impactCell;

    internal void QueueImpact(HediffDef effect, Thing target)
    {
        pending = effect;
        primaryId = target.thingIDNumber;
        impactCell = target.Position;
    }
    public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
    {
        pending = null;
    }
    internal static bool Adult(Pawn p) => p.ageTracker.CurLifeStageIndex == p.RaceProps.lifeStageAges.Count - 1;
    private void FlushImpact()
    {
        var r = pending.GetModExtension<EliteImpact>();
        pending = null;
        var pawn = Host;
        var map = pawn.Map;
        var center = impactCell;
        if (r == null || !center.InBounds(map)) return;
        // Snapshot first: damage may destroy structures or move pawns. Multi-cell buildings count once.
        var victims = new List<Thing>();
        int count = GenRadial.NumCellsInRadius(r.radius);
        for (int i = 0; i < count; i++)
        {
            var c = center + GenRadial.RadialPattern[i];
            if (!c.InBounds(map)) continue;
            foreach (var t in c.GetThingList(map))
            {
                if (t.thingIDNumber == primaryId || t == pawn) continue;
                if (r.buildings ? t is not Building : t is not Pawn p || p.Dead || !r.Smaller(pawn.BodySize, p.BodySize)) continue;
                if (t.HostileTo(pawn) && !victims.Contains(t) && (r.buildings || GenSight.LineOfSight(pawn.Position, c, map))) victims.Add(t);
            }
        }
        foreach (var t in victims)
            if (pawn.Spawned && t.Spawned && t.Map == map && t.HostileTo(pawn))
                t.TakeDamage(new DamageInfo(r.damageDef, r.damage, r.penetration, instigator: pawn));
    }
    public override void PostExposeData()
    {
        Scribe_Defs.Look(ref pending, "nieImpact");
        if (pending != null)
        {
            Scribe_Values.Look(ref impactCell, "nieImpactCell");
            Scribe_Values.Look(ref primaryId, "niePrimaryId");
        }
        Scribe_Values.Look(ref nextHeal, "nieEliteHeal");
        Scribe_Values.Look(ref nextPulse, "nieElitePulse");
        Scribe_Values.Look(ref lastHit, "nieEliteHit", -1);
    }
    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        if (!Host.Dead) Sync();
    }
    private void Sync()
    {
        var p = Host;
        bool adult = ColonySettings.Active.elite && Adult(p);
        foreach (var def in Rules.traits)
        {
            var old = p.health.hediffSet.GetFirstHediffOfDef(def);
            if (!adult && old != null) p.health.RemoveHediff(old);
            if (adult && old == null) p.health.AddHediff(def);
        }
        if (adult) UpdateArmor();
    }
    private void UpdateArmor()
    {
        if (Rules.armor == null || Host.health.hediffSet.GetFirstHediffOfDef(Rules.armor) is not {} armor) return;
        float value = Rules.Armored(Host.health.summaryHealth.SummaryHealthPercent) ? 1f : .1f;
        if (armor.Severity != value) armor.Severity = value;
    }
    public override void CompTickInterval(int delta)
    {
        if (!parent.Spawned || Host.Dead) return;
        if (parent.IsHashIntervalTick(120, delta)) Sync();
        if (!ColonySettings.Active.elite) { pending = null; return; }
        if (pending != null)
        {
            FlushImpact();
            if (!parent.Spawned || Host.Dead) return;
        }
        var r = Rules;
        if (r.interval <= 0 || !parent.IsHashIntervalTick(r.interval, delta)) return;
        var p = Host;
        int now = Find.TickManager.TicksGame;
        if (!Adult(p) || !r.Ready(now, nextHeal, Math.Max(lastHit, p.mindState.lastHarmTick), p.mindState.lastAttackTargetTick)) return;
        if (r.quiet > 0 && (p.IsFighting() || p.stances.stunner.Stunned || p.TryGetComp<VexBody>()?.RepairBlocked == true)) return;
        Hediff_Injury worst = null;
        foreach (var h in p.health.hediffSet.hediffs)
            if (h is Hediff_Injury i && i.Severity > (worst?.Severity ?? 0f) && !i.IsPermanent() && i.CanHealNaturally()) worst = i;
        if (worst == null) return;
        nextHeal = now + r.interval - delta;
        worst.Heal(Math.Min(worst.Severity, r.heal));
    }
    public override void PostPostApplyDamage(DamageInfo hit, float totalDamageDealt)
    {
        if (totalDamageDealt <= 0 || !parent.Spawned || Host.Dead) return;
        int now = lastHit = Find.TickManager.TicksGame;
        if (!ColonySettings.Active.elite) return;
        UpdateArmor();
        var r = Rules;
        if (r.retaliation <= 0 || now < nextPulse || !Adult(Host) || hit.Def == DamageDefOf.EMP || !hit.Def.ExternalViolenceFor(parent)) return;
        if (r.radius <= 0)
        {
            if (hit.Tool == null || hit.Instigator is not Pawn attacker || !ValidMech(attacker) || !Rand.Chance(ColonySettings.Active.CounterChance(r.chance))) return;
            nextPulse = now + r.cooldown;
            Shock(attacker);
            return;
        }
        if (!Rand.Chance(ColonySettings.Active.CounterChance(r.chance))) return;
        nextPulse = now + r.cooldown;
        var map = parent.Map;
        var center = parent.Position;
        int count = GenRadial.NumCellsInRadius(r.radius);
        for (int i = 0; i < count && parent.Spawned; i++)
        {
            var cell = center + GenRadial.RadialPattern[i];
            if (!cell.InBounds(map)) continue;
            var list = cell.GetThingList(map);
            for (int j = list.Count - 1; j >= 0; j--)
                if (j < list.Count && list[j] is Pawn target && ValidMech(target) && GenSight.LineOfSight(center, cell, map)) Shock(target);
        }
    }
    private bool ValidMech(Pawn p) => p.Spawned && !p.Dead && p.Map == parent.Map && p.HostileTo(parent) &&
        (p.RaceProps.IsMechanoid || p.TryGetComp<VexBody>()?.Ratio > 0f);
    private void Shock(Pawn p) => p.TakeDamage(new DamageInfo(DamageDefOf.EMP, Rules.retaliation, instigator: parent));
}

// The primary melee packet has Tool set. Secondary hits deliberately have no Tool.
public sealed class EliteImpact : DefModExtension
{
    public bool buildings;
    public float radius, damage, penetration, sizeRatio = .8f;
    public int cooldown;
    public DamageDef damageDef;
    internal bool Smaller(float source, float target) => target < source * sizeRatio;
}

public sealed class EliteStrike : Hediff
{
    private int next;
    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref next, "nieNextStrike");
    }
    public override void Notify_PawnDamagedThing(Thing target, DamageInfo hit, DamageWorker.DamageResult result)
    {
        if (!ColonySettings.Active.elite || hit.Tool == null || hit.Instigator != pawn || !pawn.Spawned || pawn.Dead || !EliteBody.Adult(pawn) || target == null || result.totalDamageDealt <= 0) return;
        int now = Find.TickManager.TicksGame;
        if (now < next) return;
        var r = def.GetModExtension<EliteImpact>();
        if (r.buildings && target is not Building) return;
        var map = pawn.Map;
        var center = target.Position;
        if (!center.InBounds(map)) return;
        next = now + r.cooldown;
        pawn.TryGetComp<EliteBody>()?.QueueImpact(def, target);
    }
}

public sealed class EliteSiege : DamageWorker_Blunt
{
    public override DamageResult Apply(DamageInfo hit, Thing victim)
    {
        if (ColonySettings.Active.elite && victim is Building && hit.Instigator is Pawn p && p.TryGetComp<EliteBody>() is {} body)
        {
            var r = body.Rules;
            hit.SetAmount(r.SiegeAmount(hit.Amount, r.siege != null && EliteBody.Adult(p) && p.health.hediffSet.HasHediff(r.siege)));
        }
        return base.Apply(hit, victim);
    }
}
