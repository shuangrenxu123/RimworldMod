using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace NullIE;

// No soft-mod assembly references. Only selected LoadFolders branches register contracts.
public sealed class VexIntegration : Def
{
    public SpecialThingFilterDef rejectFilter;
    public List<ThingDef> processors;
    public JobDef resurrection;
    public HediffDef temporary;
    internal static bool Temporary(Pawn p)
    {
        foreach (var rule in DefDatabase<VexIntegration>.AllDefsListForReading)
            if (rule.temporary != null && p.health.hediffSet.HasHediff(rule.temporary)) return true;
        return false;
    }
    public string abilityType, ranchType, apparelType, surgeryType;
    public bool protectSurgery, requireFilter;
}

[StaticConstructorOnStartup]
internal static class VexGuard
{
    private static readonly HashSet<ThingDef> processors = new();
    private static readonly List<SpecialThingFilterDef> filters = new();
    private static readonly Harmony harmony = new("null.insectoidsexpansion.vex.compat");
    private static bool unsafeFilter;

    static VexGuard()
    {
        // Patch only the outer overload used by melee DamageInfosToApply, not its delegates.
        Hook(typeof(VerbProperties).FullName, nameof(VerbProperties.AdjustedArmorPenetration),
            [typeof(Verb), typeof(Pawn)], typeof(float), nameof(OrganPenetration));
        bool surgery = false;
        foreach (var rule in DefDatabase<VexIntegration>.AllDefsListForReading)
        {
            surgery |= rule.protectSurgery;
            if (rule.surgeryType != null)
                Hook(rule.surgeryType, nameof(RecipeWorker.GetPartsToApplyOn), [typeof(Pawn), typeof(RecipeDef)], typeof(IEnumerable<BodyPartRecord>), nameof(Parts));
            if (rule.requireFilter && rule.rejectFilter == null)
            {
                unsafeFilter = true;
                Log.Warning($"[NullIE] {rule.defName} 找不到升级过滤器，暂停处理机械遗骸。");
            }
            if (rule.processors != null) processors.UnionWith(rule.processors);
            if (rule.rejectFilter != null) filters.Add(rule.rejectFilter);
            if (rule.ranchType != null)
                Hook(rule.ranchType, "CanAcceptPawn", [typeof(Pawn)], typeof(AcceptanceReport), nameof(Ranch));
            if (rule.abilityType != null)
            {
                Hook(rule.abilityType, "CanResurrect", [typeof(Corpse), typeof(string).MakeByRefType(), typeof(int).MakeByRefType(), typeof(bool)], typeof(bool), nameof(Revive));
                Hook(rule.resurrection?.driverClass?.FullName, nameof(JobDriver.TryMakePreToilReservations), [typeof(bool)], typeof(bool), nameof(Reserve));
            }
            if (rule.apparelType != null)
                Hook(rule.apparelType, "CanEquipApparel", [typeof(ApparelProperties), typeof(Pawn), typeof(string).MakeByRefType()], typeof(bool), nameof(Equipment));
        }
        if (surgery)
        {
            foreach (var type in new[] { typeof(Recipe_InstallArtificialBodyPart), typeof(Recipe_InstallImplant) })
                Hook(type.FullName, nameof(RecipeWorker.GetPartsToApplyOn), [typeof(Pawn), typeof(RecipeDef)], typeof(IEnumerable<BodyPartRecord>), nameof(Parts));
        }
    }

    private static void OrganPenetration(Verb __0, Pawn __1, ref float __result) =>
        VexBody.ApplyOrganPenetration(__0,__1,ref __result);

    private static void Parts(Pawn __0, ref IEnumerable<BodyPartRecord> __result)
    {
        if (__result != null && __0?.TryGetComp<VexBody>() is { HasModules: true } body)
            __result = System.Linq.Enumerable.Where(__result, part => !body.Overlaps(part));
    }

    // Patch only the declaring type, never a fallback method on a vanilla base class.
    private static void Hook(string owner, string method, Type[] args, Type returns, string handler)
    {
        try
        {
            var type = owner == null ? null : GenTypes.GetTypeInAnyAssembly(owner);
            var original = type?.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, args, null);
            if (original == null || original.ReturnType != returns) throw new MissingMethodException(owner, method);
            harmony.Patch(original, postfix: new HarmonyMethod(typeof(VexGuard), handler));
        }
        catch (Exception ex) { Log.Warning($"[NullIE] 未接入可选兼容 {owner}.{method}：{ex.Message}"); }
    }

    internal static bool Blocked(Corpse corpse)
    {
        if (unsafeFilter) return true;
        foreach (var filter in filters)
        {
            try { if (filter.Worker.Matches(corpse)) return true; }
            catch (Exception ex)
            {
                unsafeFilter = true;
                Log.Warning($"[NullIE] {filter.defName} 无法验证升级件，暂停机械遗骸处理：{ex.Message}");
                return true;
            }
        }
        if (!corpse.Spawned || processors.Count == 0) return false;
        if (corpse.GetSlotGroup()?.parent is Thing storage && processors.Contains(storage.def)) return true;
        foreach (var t in corpse.Position.GetThingList(corpse.Map))
            if (processors.Contains(t.def)) return true;
        return false;
    }

    private static bool Claimed(Corpse corpse)
    {
        if (corpse?.Spawned != true) return false;
        foreach (var r in corpse.Map.reservationManager.ReservationsReadOnly)
            if (r.Target.Thing == corpse && r.Job?.def?.driverClass == typeof(VexDelivery)) return true;
        return false;
    }

    private static void Revive(Corpse __0, ref string __1, ref bool __result)
    {
        if (!__result || !Claimed(__0)) return;
        __result = false;
        __1 = "拾械工虫已预留这具遗骸，请先取消交付。";
    }

    private static void Reserve(JobDriver __instance, ref bool __result)
    {
        if (!__result || __instance.job.targetA.Thing is not Corpse { Spawned: true } c ||
            c.InnerPawn == null || !System.Linq.Enumerable.Any(VexRoute.All, r => r.host == c.InnerPawn.def)) return;
        var p = __instance.pawn;
        var j = __instance.job;
        __result = !Claimed(c) && (c.Map.reservationManager.ReservedBy(c, p, j) || p.Reserve(c, j));
    }

    private static void Ranch(Pawn __0, ref AcceptanceReport __result)
    {
        if (__result.Accepted && __0?.TryGetComp<VexBody>() is { } body && body.RestrictRanch)
            __result = "该虫需要专用维护、独立培育或限时管理，不能收入生物牧场。";
    }

    private static void Equipment(Pawn __1, ref string __2, ref bool __result)
    {
        if (!__result || __1?.TryGetComp<VexBody>() is not { } b || !b.Temporary) return;
        __result = false;
        __2 = "临时铸卫到期解体，不能穿戴动物装备。";
    }
}

public sealed partial class VexBody
{
    internal bool HasModules => modules.Count != 0;
    internal bool Temporary => Profile.role == VexRole.Temporary;

    internal static bool Related(BodyPartRecord a, BodyPartRecord b)
    {
        if (a == null || b == null) return false;
        for (var p = a; p != null; p = p.parent) if (p == b) return true;
        for (var p = b.parent; p != null; p = p.parent) if (p == a) return true;
        return false;
    }

    internal bool Overlaps(BodyPartRecord part)
    {
        foreach (var module in modules)
            if (Related(Anchor(module), part)) return true;
        return false;
    }

    private BodyPartRecord Anchor(VexModule module) => Owner.RaceProps.body.AllParts.Find(p => p.def == module.part);

    private bool FreeForGraft(VexModule module)
    {
        var part = Part(module);
        if (part == null) return false;
        foreach (var h in Owner.health.hediffSet.hediffs)
        {
            if (h is InsectGraft && h.Part?.def == module.part) return false;
            if ((h is Hediff_AddedPart or Hediff_Implant || h.def.countsAsAddedPartOrImplant) && Related(part, h.Part)) return false;
        }
        if (Owner.health.surgeryBills is { } stack)
            foreach (var bill in stack.Bills)
                if (bill is Bill_Medical medical && (Related(part, medical.Part) ||
                    (medical.Part?.def == module.part && bill.recipe?.addsHediff?.GetModExtension<GraftProperties>() != null))) return false;
        return true;
    }
    internal static bool RanchRestricted(VexRole role, bool powered, bool modified) =>
        powered || modified || role is VexRole.Hybrid or VexRole.Queen or VexRole.Temporary or VexRole.PaidLarva;
    internal bool RestrictRanch => RanchRestricted(Profile.role, Power != null, modules.Count != 0 || Load > 0);
}
