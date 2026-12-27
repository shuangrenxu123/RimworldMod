using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace NullIE;

public enum GraftKind { Discharge, Insulator, Muscle, Plate, Film, Gel, Drive, Mend, Solar }
public sealed class GraftProperties : DefModExtension
{
    public GraftKind kind;
}

public sealed class InstallGraft : Recipe_InstallImplant
{
    internal static bool Eligible(Pawn p) => p is { Dead:false } && p.Faction == Faction.OfPlayer &&
        p.RaceProps.FleshType == FleshTypeDefOf.Insectoid && !p.RaceProps.Humanlike && !p.RaceProps.IsMechanoid &&
        p.ageTracker.Adult && p.TryGetComp<VexBody>()?.Temporary != true && !VexIntegration.Temporary(p) && !Works.Protected(p);

    internal static bool Conflict(BodyPartRecord a,BodyPartRecord b) =>
        a!=null && b!=null && (a.def==b.def || VexBody.Related(a,b));

    internal static bool Free(Pawn p, BodyPartRecord part, RecipeDef op)
    {
        if (part == null || !op.appliedOnFixedBodyParts.Contains(part.def) || p.health.hediffSet.PartIsMissing(part) ||
            p.health.hediffSet.PartOrAnyAncestorHasDirectlyAddedParts(part)) return false;
        var body=p.TryGetComp<VexBody>();
        if (op.addsHediff.GetModExtension<GraftProperties>().kind==GraftKind.Insulator && body==null) return false;
        if (body?.GraftConflict(part)==true) return false;
        foreach(var h in p.health.hediffSet.hediffs)
        {
            if(h.def==op.addsHediff || (h is InsectGraft && Conflict(h.Part,part))) return false;
            if((h is Hediff_AddedPart or Hediff_Implant || h.def.countsAsAddedPartOrImplant) && VexBody.Related(part,h.Part))return false;
        }
        return true;
    }

    public override bool AvailableOnNow(Thing thing, BodyPartRecord part=null) => thing is Pawn p && Eligible(p) &&
        base.AvailableOnNow(thing,part) && (part==null ? GetPartsToApplyOn(p,recipe).Any() : Free(p,part,recipe)) &&
        !(p.health.surgeryBills?.Bills.Any(b=>b is Bill_Medical med &&
            (b.recipe==recipe || (b.recipe.addsHediff?.GetModExtension<GraftProperties>()!=null &&
             Conflict(med.Part,part)))) ?? false);

    public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn,RecipeDef op)
    {
        if(!Eligible(pawn)) yield break;
        // The same type of leg or wing can only host one implant, even across sides.
        foreach(var part in base.GetPartsToApplyOn(pawn,op))
            if(Free(pawn,part,op)) yield return part;
    }

    public override void ApplyOnPawn(Pawn pawn,BodyPartRecord part,Pawn billDoer,List<Thing> ingredients,Bill bill)
    {
        if(!Eligible(pawn) || !Free(pawn,part,recipe))return;
        base.ApplyOnPawn(pawn,part,billDoer,ingredients,bill);
    }
}

public sealed class RemoveGraft : Recipe_RemoveImplant
{
    public override bool AvailableOnNow(Thing thing,BodyPartRecord part=null) => thing is Pawn p && InstallGraft.Eligible(p) &&
        base.AvailableOnNow(thing,part) && p.health.hediffSet.hediffs.Any(h=>h.def==recipe.removesHediff && (part==null || h.Part==part));

    public override void ApplyOnPawn(Pawn pawn,BodyPartRecord part,Pawn billDoer,List<Thing> ingredients,Bill bill)
    {
        if(part!=null && AvailableOnNow(pawn,part))base.ApplyOnPawn(pawn,part,billDoer,ingredients,bill);
    }
}

public sealed partial class VexBody
{
    internal bool GraftConflict(BodyPartRecord part) => modules.Any(m=>InstallGraft.Conflict(Anchor(m),part));
}

public sealed class InsectGraft : Hediff_Implant
{
    private GraftProperties rules;
    internal GraftKind Kind => (rules ??= def.GetModExtension<GraftProperties>()).kind;
    private Thing pending;
    private int queuedAt;
    internal static float EmpScale(GraftKind kind) => kind switch
    {
        GraftKind.Insulator=>.7f, GraftKind.Drive=>1.2f, _=>1f
    };
    internal static float EmpScaleFor(Pawn p)
    {
        float scale=1f;
        foreach(var h in p.health.hediffSet.hediffs)
            if(h is InsectGraft g)scale*=EmpScale(g.Kind);
        return scale;
    }

    internal static bool InSun(float glow) => glow>=.5f;
    internal static float ProcChance(GraftKind kind,bool defending) => (kind,defending) switch
    {
        (GraftKind.Discharge,false)=>.2f, (GraftKind.Solar,true)=>.15f, _=>0f
    };
    private bool Valid(Thing t) => pawn.Spawned && !pawn.Dead && t is { Spawned:true } && t.Map==pawn.Map &&
        t!=pawn && (t is Pawn { Dead:false } or Building) && t.HostileTo(pawn);

    // Queue one pulse per melee contact. EMP damage has no Tool and must not recurse
    // into the attacker's health list while the engine is enumerating it.
    private void Arm(Thing other,DamageInfo hit,bool defending)
    {
        if(hit.Tool==null || hit.Def==DamageDefOf.EMP || hit.Def.isRanged || pending!=null || !Valid(other))return;
        float chance=ProcChance(Kind,defending);
        if(chance<=0 || !Rand.Chance(chance))return;
        pending=other;
        queuedAt=Find.TickManager.TicksGame;
    }
    public override void Notify_PawnDamagedThing(Thing target,DamageInfo hit,DamageWorker.DamageResult result)
    {
        base.Notify_PawnDamagedThing(target,hit,result);
        if(Kind==GraftKind.Discharge && hit.Instigator==pawn && result.totalDamageDealt>0)Arm(target,hit,false);
    }
    public override void Notify_PawnPostApplyDamage(DamageInfo hit,float totalDamageDealt)
    {
        base.Notify_PawnPostApplyDamage(hit,totalDamageDealt);
        if(Kind==GraftKind.Solar && totalDamageDealt>0 && hit.Instigator is Pawn attacker)Arm(attacker,hit,true);
    }
    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref pending,"nieGraftPulse");
        Scribe_Values.Look(ref queuedAt,"nieGraftTick");
    }
    public override void PostTickInterval(int delta)
    {
        base.PostTickInterval(delta);
        if(pending!=null)
        {
            var target=pending;
            pending=null;
            if(Valid(target) && Find.TickManager.TicksGame-queuedAt<=60)
                target.TakeDamage(new DamageInfo(DamageDefOf.EMP,4f,instigator:pawn));
        }
        var k=Kind;
        if(k is GraftKind.Film or GraftKind.Solar)
        {
            if(!pawn.IsHashIntervalTick(120,delta))return;
            bool lit=pawn.Spawned && InSun(pawn.Map.glowGrid.GroundGlowAt(pawn.Position));
            if(lit!=(CurStageIndex==1))Severity=lit ? .75f : .1f;
        }
        else if(k==GraftKind.Mend && pawn.Spawned && !pawn.Dead && pawn.IsHashIntervalTick(GenDate.TicksPerHour,delta) &&
                VexMend.Quiet(pawn) && InSun(pawn.Map.glowGrid.GroundGlowAt(pawn.Position)))
        {
            foreach(var h in pawn.health.hediffSet.hediffs)
                if(h is Hediff_Injury injury && injury.Part?.depth==BodyPartDepth.Outside && injury.Severity>0 &&
                   !injury.IsPermanent() && injury.CanHealNaturally())
                {
                    injury.Heal(Math.Min(1f,injury.Severity));
                    break;
                }
        }
    }
}
