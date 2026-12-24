using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace NullIE;

// An optional faction is not a blanket permission to recycle all of its pawns.
public sealed class VexOrigin : Def
{
    public List<FactionDef> factions;
    public List<ThingDef> hosts;
    public ResearchProjectDef research;
    internal static bool Enemy(Pawn p)
    {
        if (p.Faction == null || !p.Faction.HostileTo(Faction.OfPlayer)) return false;
        if (p.Faction == Faction.OfMechanoids) return true;
        return p.HomeFaction == p.Faction && DefDatabase<VexOrigin>.AllDefsListForReading.Any(o =>
            o.research.IsFinished && o.factions.Contains(p.Faction.def) && o.hosts.Contains(p.def));
    }
}

// Only loose, explicitly selected material can be spent. No transfer from pawn or building inventories.
public sealed class VexExchange : Def
{
    public ThingDef input;
    public ResearchProjectDef research;
    public SitePartDef site;
    private bool Ready(Thing archive, Thing item) => Works.Owned(archive) && research?.IsFinished == true &&
        input != null && item?.def == input && item.stackCount > 0 && Works.Local(archive,item) && Works.Free(item) &&
        item.questTags?.Count is not > 0 && !item.Position.Fogged(archive.Map) &&
        archive.Map.reachability.CanReach(archive.Position,item,Verse.AI.PathEndMode.Touch,TraverseParms.For(TraverseMode.PassDoors,Danger.Some)) &&
        (site == null ? !Works.Net.Knows(input) : archive.Map.IsPlayerHome && !VexSites.Exists(site));

    internal IEnumerable<Gizmo> Actions(Thing archive)
    {
        if (!research.IsFinished || (site == null && Works.Net.Knows(input))) yield break;
        yield return Works.Button(label,description,()=> Find.Targeter.BeginTargeting(new TargetingParameters {
            canTargetItems=true, canTargetPawns=false, canTargetBuildings=false, mapObjectTargetsMustBeAutoAttackable=false,
            validator=t=>Ready(archive,t.Thing)
        },t=>{
            var item=t.Thing;
            if (!Ready(archive,item)) return;
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation($"{label}：永久消耗 1 份{input.label}，不再用于原有用途。确认？",()=>{
                if (!Ready(archive,item) || site != null && !VexSites.Open(archive.Map,site)) {
                    Works.Warn("条件已变化或无法定位工厂，材料已保留。"); return;
                }
                item.SplitOff(1).Destroy();
                if (site == null) Works.Net.Sample(input);
            },true));
        }),"Extract");
    }
}
