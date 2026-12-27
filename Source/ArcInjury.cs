using Verse;

namespace NullIE;

public sealed class ArcInjury : DamageWorker_AddInjury
{
    // 只调整送入原版伤害流程的电棘威力。护甲、部位、伤口以及独立的 EMP 均由游戏处理。
    internal static DamageInfo AdjustForTarget(DamageInfo hit, Thing target)
    {
        if (target is Pawn pawn)
        {
            float fraction = pawn.RaceProps.IsMechanoid ? 1f : pawn.TryGetComp<VexBody>()?.Ratio ?? 0f;
            if (fraction > 0) hit.SetAmount(hit.Amount * (1f + ColonySettings.Active.arcBonus / 100f * fraction));
        }
        return hit;
    }

    public override DamageResult Apply(DamageInfo dinfo, Thing victim) =>
        base.Apply(AdjustForTarget(dinfo, victim), victim);
}
