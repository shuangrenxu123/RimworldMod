using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using UnityEngine;

namespace NullIE;

public enum VexRole { Worker, Hunter, Defender, PaidLarva, Queen, Temporary, Hybrid }

public sealed class VexPhysiology : CompProperties
{
    public VexRole role;
    public string stagePath;
    public bool siege, brood, nurse;
    public HediffDef cloak;
    public float mechanization;
    public int organSlots;
    public VexRules rules;
    public VexPower power;
    public VexSprint sprint;
    public VexPhysiology() => compClass = typeof(VexBody);

    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (var error in base.ConfigErrors(parentDef)) yield return error;
        if (rules == null || !(mechanization >= 0 && mechanization <= 1) || organSlots < 0)
            yield return "Invalid Vexara physiology";
        if (sprint != null && (sprint.checkInterval <= 0 || sprint.cooldown <= 0 || sprint.minRange < 0 ||
            sprint.maxRange < sprint.minRange || sprint.rush == null || sprint.heat == null))
            yield return "Invalid sprint settings";
    }
}

public sealed class VexSprint
{
    public float minRange, maxRange;
    public int checkInterval, cooldown;
    public HediffDef rush, heat;
}

public sealed class EmpBand
{
    public float threshold;
    public HediffDef effect;
    public int stun;
}

public sealed class VexRules : Def
{
    public int empCooldown, slowHours, haltHours, sleepHours, recoveryHours;
    public float fullShieldSize;
    public StatDef penetrationStat;
    internal int SupplyTier(int hours)=>hours>=sleepHours?4:hours>=haltHours?3:hours>=slowHours?2:hours>0?1:0;
    public List<EmpBand> bands;
    public List<float> appearanceThresholds;
    public override IEnumerable<string> ConfigErrors()
    {
        foreach (var error in base.ConfigErrors()) yield return error;
        if (penetrationStat==null) yield return "Missing melee penetration stat";
        if (slowHours<=0 || haltHours<=slowHours || sleepHours<=haltHours || recoveryHours<=0 || fullShieldSize<=0)
            yield return "Invalid supply thresholds or shield scaling";
        if (empCooldown <= 0 || bands == null || bands.Count == 0 || bands[0].threshold != 0 ||
            appearanceThresholds == null || appearanceThresholds.Count == 0 || appearanceThresholds[0] != 0)
        {
            yield return "EMP and appearance bands must start at zero and have a positive cooldown";
            yield break;
        }
        for (int i = 0; i < bands.Count; i++)
            if (bands[i].effect == null || bands[i].stun < 0 || bands[i].threshold > 1 || (i > 0 && bands[i-1].threshold >= bands[i].threshold))
                yield return "Invalid EMP band: " + i;
        for (int i = 1; i < appearanceThresholds.Count; i++)
            if (appearanceThresholds[i] <= appearanceThresholds[i-1] || appearanceThresholds[i] > 1)
                yield return "Invalid appearance threshold: " + i;
    }

    public EmpBand Response(float value)
    {
        for (int i = bands.Count - 1; i >= 0; i--)
            if (value >= bands[i].threshold) return bands[i];
        return bands[0];
    }

    public int Stage(float value)
    {
        for (int i = appearanceThresholds.Count - 1; i >= 0; i--)
            if (value >= appearanceThresholds[i]) return i + 1;
        return 1;
    }
}

public sealed class VexSkill
{
    public string label, description, icon;
    public ResearchProjectDef research;
    public int cost, cooldown, limit = 1;
    public float radius;
    public HediffDef effect;
}

public sealed class VexPower : Def
{
    public float capacity, awakeRate, sleepRate;
    public int interval, combatGrace;
    public VexSkill overdrive, pulse, restart;

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (var error in base.ConfigErrors()) yield return error;
        if (capacity <= 0 || awakeRate < 0 || sleepRate < 0 || interval <= 0 || combatGrace < 0)
            yield return "Invalid energy settings";
        foreach (var skill in new[] { overdrive, pulse, restart })
            if (skill == null || skill.research == null || skill.limit <= 0 || skill.cooldown <= 0 ||
                skill.cost <= 0 || skill.cost > capacity || skill.radius <= 0 || (skill != restart && skill.effect == null))
                yield return "Invalid capacitor skill: " + skill?.label;
    }

    public float Recharge(float current, int ticks, bool combat, bool asleep) =>
        Math.Clamp(current + (combat ? 0 : asleep ? sleepRate : awakeRate) * ticks / GenDate.TicksPerHour, 0, capacity);
}

public sealed partial class VexBody : ThingComp
{
    private Pawn Owner => (Pawn)parent;
    private VexPhysiology Profile => (VexPhysiology)props;
    private VexPower Power => Profile.power;
    private int empReady, sprintReady, overdriveReady, pulseReady, restartReady, accumulated;
    internal int signalReady;
    private bool running;
    private float energy;
    private static int Now => Find.TickManager.TicksGame;

    public override void Initialize(CompProperties properties)
    {
        base.Initialize(properties);
        energy = Power?.capacity ?? 0;
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        SaveNetwork();
        Scribe_Values.Look(ref empReady, "vexEmpReady");
        Scribe_Values.Look(ref signalReady, "vexSignalReady");
        if (Profile.sprint != null)
        {
            Scribe_Values.Look(ref running, "vexRunning");
            Scribe_Values.Look(ref sprintReady, "vexSprintReady");
        }
        if (Power == null) return;
        Scribe_Values.Look(ref energy, "vexEnergy");
        Scribe_Values.Look(ref accumulated, "vexEnergyTicks");
        Scribe_Values.Look(ref overdriveReady, "vexOverdriveReady");
        Scribe_Values.Look(ref pulseReady, "vexPulseReady");
        Scribe_Values.Look(ref restartReady, "vexRestartReady");
    }

    public override string CompInspectStringExtra()
    {
        var p = Profile;
        var text = $"机械化：{Ratio:P0}（结构等级 {p.rules.Stage(Ratio)}）";
        if(p.organSlots>0)text+=$"\n器官槽位：{modules.Sum(m=>m.slots)}/{p.organSlots}";
        if(Load>0)text+=$"\n共生负载：{Load}　尚缺生质：{debt:0.00}　累计断供：{missed} 小时";
        if(awakeUntil>Now && missed>=24)text+="\n紧急重启剩余："+(awakeUntil-Now).ToStringTicksToPeriod();
        if(history!=null)text+="\n"+history.Summary;
        return Power == null ? text : text + $"\n储能：{energy:0.0} / {Power.capacity}";
    }

    private static Hediff Get(Pawn pawn, HediffDef def) => pawn.health.hediffSet.GetFirstHediffOfDef(def);
    private Hediff Interference => Get(Owner, Profile.rules.Response(Ratio).effect);

    public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        absorbed = parent.Spawned && !Owner.Dead && Intercept(ref dinfo);
        if(absorbed)return;
        if (dinfo.Def != DamageDefOf.EMP || !parent.Spawned || Owner.Dead || Now < empReady) return;
        var band = Profile.rules.Response(Ratio);
        empReady = Now + Profile.rules.empCooldown;
        var emp = Owner.health.AddHediff(band.effect);
        float duration=EmpFactor*InsectGraft.EmpScaleFor(Owner);
        if(emp.TryGetComp<HediffComp_Disappears>() is {} timer)timer.ticksToDisappear=(int)Math.Round(timer.ticksToDisappear*duration);
        if (band.stun > 0) Owner.stances.stunner.StunFor((int)Math.Round(band.stun*duration), dinfo.Instigator);
        if (running) EndSprint(Profile.sprint);
    }

    public override void CompTickInterval(int delta)
    {
        if (!parent.Spawned || Owner.Dead) return;
        if((Hybrid || modules.Count>0 || missed>0) && parent.IsHashIntervalTick(250,delta))ServiceTick();
        if(Offline)return;
        var sprint = Profile.sprint;
        if (sprint != null && parent.IsHashIntervalTick(sprint.checkInterval, delta)) CheckSprint(sprint);
        var power = Power;
        if (power == null || energy >= power.capacity) return;
        accumulated += delta;
        if (accumulated < power.interval) return;
        var mind = Owner.mindState;
        bool combat = Owner.IsFighting() || Recent(mind.lastHarmTick) || Recent(mind.lastAttackTargetTick);
        energy = power.Recharge(energy, accumulated, combat, !Owner.Awake());
        accumulated = 0;
        bool Recent(int tick) => tick > 0 && Now - tick < power.combatGrace;
    }

    private void EndSprint(VexSprint sprint)
    {
        running = false;
        if (Get(Owner, sprint.rush) is Hediff rush) Owner.health.RemoveHediff(rush);
        Owner.health.AddHediff(sprint.heat);
    }

    private void CheckSprint(VexSprint sprint)
    {
        if (running)
        {
            if (Get(Owner, sprint.rush) == null) EndSprint(sprint);
            return;
        }
        if (Now < sprintReady || Owner.Downed || Owner.CurJobDef != JobDefOf.AttackMelee || !Owner.pather.Moving ||
            Owner.CurJob.targetA.Thing is not Pawn target || !target.Spawned || target.Map != Owner.Map ||
            !Owner.HostileTo(target) || target.Downed || Interference != null) return;
        float range = Owner.Position.DistanceTo(target.Position);
        if (range < sprint.minRange || range > sprint.maxRange) return;
        sprintReady = Now + sprint.cooldown;
        Owner.health.AddHediff(sprint.rush);
        running = true;
    }

    private bool Active => !Offline && parent.Spawned && Owner.Faction == Faction.OfPlayer && !Owner.Dead && !Owner.Downed &&
        !Owner.InMentalState && Owner.Awake() && !Owner.stances.stunner.Stunned && Owner.ageTracker.CurLifeStageIndex == Owner.RaceProps.lifeStageAges.Count - 1;

    private int Ready(VexSkill skill) => skill == Power.pulse ? pulseReady : skill == Power.restart ? restartReady : overdriveReady;

    private bool Valid(Pawn target, VexSkill skill)
    {
        if (target == null || target == Owner || !target.Spawned || target.Map != Owner.Map || target.Dead ||
            target.Faction != Owner.Faction || target.InMentalState || target.TryGetComp<VexBody>() is not VexBody body ||
            !target.Position.InHorDistOf(Owner.Position, skill.radius) || !GenSight.LineOfSight(Owner.Position, target.Position, Owner.Map)) return false;
        if (skill == Power.restart) return body.Interference != null || body.Offline;
        return !target.Downed && Get(target, Power.overdrive.effect) == null && Get(target, skill.effect) == null;
    }

    private void Cast(VexSkill skill, Pawn selected)
    {
        if (!Active || !skill.research.IsFinished || energy < skill.cost || Now < Ready(skill)) return;
        int count = 0;
        if (skill == Power.pulse)
        {
            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(Owner.Position, Owner.Map, skill.radius, true))
            {
                if (thing is not Pawn pawn || !Valid(pawn, skill)) continue;
                pawn.health.AddHediff(skill.effect);
                if (++count >= skill.limit) break;
            }
            if (count == 0)
            {
                Messages.Message("范围内没有可强化的维克萨同伴。", Owner, MessageTypeDefOf.RejectInput, false);
                return;
            }
            pulseReady = Now + skill.cooldown;
        }
        else
        {
            if (!Valid(selected, skill)) return;
            if (skill == Power.restart)
            {
                var body=selected.TryGetComp<VexBody>();
                if(body.Interference is {} emp)selected.health.RemoveHediff(emp);
                if(body.Offline){body.awakeUntil=Now+15000;body.Supply();body.UpdateModules(Works.Net.Stress);}
                restartReady = Now + skill.cooldown;
            }
            else
            {
                if (Get(selected, Power.pulse.effect) is Hediff weak) selected.health.RemoveHediff(weak);
                selected.health.AddHediff(skill.effect);
                overdriveReady = Now + skill.cooldown;
            }
        }
        energy -= skill.cost;
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        foreach(var order in Orders())yield return order;
        if (Power == null || !Active) yield break;
        yield return Catalyst();
        yield return Button(Power.overdrive);
        yield return Button(Power.restart);
        yield return Button(Power.pulse);
    }

    private Command_Action Button(VexSkill skill)
    {
        var button = new Command_Action
        {
            defaultLabel = skill.label,
            defaultDesc = $"{skill.description}\n半径：{skill.radius} 格，消耗：{skill.cost} 储能。",
            icon = ContentFinder<Texture2D>.Get(skill.icon),
            action = () => {
                if (skill == Power.pulse) { Cast(skill, null); return; }
                var options = TargetingParameters.ForPawns();
                options.validator = info => Active && Valid(info.Thing as Pawn, skill);
                Find.Targeter.BeginTargeting(options, info => Cast(skill, info.Pawn), Owner);
            }
        };
        if (!skill.research.IsFinished) button.Disable("需要研究：" + skill.research.label);
        else if (Ready(skill) > Now) button.Disable($"冷却中：{(Ready(skill) - Now + 59) / 60} 秒");
        else if (energy < skill.cost) button.Disable("储能不足");
        return button;
    }
}
