using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using static NullIE.TamiaDefs;
namespace NullIE;

// 只在自然生成的初始巢穴布置一次，不随扩巢、搬动或读档生成资源。
public sealed class TamiaWild : ThingComp
{
    private bool settled;
    public override void PostExposeData()=>Scribe_Values.Look(ref settled,"tamSettled");
    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        if(respawningAfterLoad || settled || MapGenerator.mapBeingGenerated!=parent.Map || parent.Faction==Faction.OfPlayer) return;
        settled=true;
        var map=parent.Map;
        int plants=0;
        foreach(var c in GenRadial.RadialCellsAround(parent.Position,6,true))
        {
            if(plants>=12)break;
            if(!c.InBounds(map) || c.Roofed(map) || c.GetZone(map)!=null || c.GetPlant(map)!=null || c.GetEdifice(map)!=null || !Rand.Chance(.35f))continue;
            var terrain=c.GetTerrain(map);
            if(terrain!=TerrainDefOf.Sand && terrain!=TerrainDefOf.Gravel && terrain!=TerrainDefOf.Soil)continue;
            var def=plants%3==0?NullIE_Tam_Algae:map.Biome.AllWildPlants.Where(d=>!d.plant.IsTree && d.plant.harvestedThingDef==null && PlantUtility.CanEverPlantAt(d,c,map,false)).RandomElementWithFallback()??NullIE_Tam_Algae;
            if(!PlantUtility.CanEverPlantAt(def,c,map,false))continue;
            var plant=(Plant)ThingMaker.MakeThing(def);plant.Growth=Rand.Range(.55f,1f);GenSpawn.Spawn(plant,c,map);plants++;
        }
        VexSites.Drop(map,parent.Position,NullIE_Tam_Honey,Rand.RangeInclusive(8,20));
        VexSites.Drop(map,parent.Position,ThingDefOf.WoodLog,Rand.RangeInclusive(4,10));
    }
}
public sealed class TamiaSample : ThingComp
{
    internal bool sealedSample;
    public override void PostExposeData()=>Scribe_Values.Look(ref sealedSample,"tamSample");
    public override bool AllowStackWith(Thing other)=>!sealedSample && other.TryGetComp<TamiaSample>()?.sealedSample!=true;
    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        if(!sealedSample || !parent.Map.IsPlayerHome)return;
        sealedSample=false;
        if(!respawningAfterLoad)Messages.Message("塔米亚信息核已运抵聚落。蜡封完好，里面的卵仍在缓慢跳动。",parent,MessageTypeDefOf.PositiveEvent);
    }
}
public sealed class TamiaSiteWorker : SitePartWorker
{
    public override void Notify_SiteMapAboutToBeRemoved(SitePart part)
    {
        base.Notify_SiteMapAboutToBeRemoved(part);
        int state=part.parms.randomValue;
        if(state==0 || state==3 || state==4)return;
        bool carried=state<0 && Find.WorldObjects.Caravans.Any(c=>c.Faction==Faction.OfPlayer && CaravanInventoryUtility.AllInventoryItems(c).Any(t=>t.def==NullIE_Tam_Core && t.thingIDNumber==-state));
        part.parms.randomValue=4;
        Messages.Message(carried?"远行队已携带封存的塔米亚信息核撤离实验室。":"队伍离开了实验室，未在己方远行队中发现这枚样本。遗址已关闭。",carried?MessageTypeDefOf.PositiveEvent:MessageTypeDefOf.NeutralEvent);
    }
}
