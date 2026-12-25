using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;
using static NullIE.TamiaDefs;
namespace NullIE;

public sealed class TamiaSignal : IncidentWorker
{
    protected override bool CanFireNowSub(IncidentParms parms)=>base.CanFireNowSub(parms) && parms.target is Map {IsPlayerHome:true} && Faction.OfInsects!=null && !VexSites.Exists(NullIE_Tam_Lab);
    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        if(!CanFireNowSub(parms) || !TileFinder.TryFindNewSiteTile(out var tile,((Map)parms.target).Tile,3,12))return false;
        var site=SiteMaker.MakeSite(NullIE_Tam_Lab,tile,Faction.OfInsects,false);
        site.parts[0].parms.randomValue=0;
        site.parts[0].parms.threatPoints=StorytellerUtility.DefaultThreatPointsNow(parms.target);
        Find.WorldObjects.Add(site);
        Find.LetterStack.ReceiveLetter(def.LabelCap,NullIE_Tam_Lab.description,LetterDefOf.NeutralEvent,site);
        return true;
    }
}
public sealed class TamiaLab : GenStep
{
    public override int SeedPart=>7563381;
    public override void Generate(Map map,GenStepParams parms)
    {
        if(map.Parent is not Site site || parms.sitePart?.def!=NullIE_Tam_Lab || parms.sitePart.site!=site || parms.sitePart.parms.randomValue!=0)return;
        var center=map.Center;
        void Prepare(IntVec3 c)
        {
            foreach(var t in c.GetThingList(map).ToList()) if(t is Building or Plant) t.Destroy(DestroyMode.Vanish);
            map.roofGrid.SetRoof(c,null);map.terrainGrid.SetTerrain(c,TerrainDefOf.Concrete);
        }
        for(int z=0;z<center.z-6;z++)Prepare(new IntVec3(center.x,0,z));
        foreach(var c in CellRect.CenteredOn(center,19,13))
        {
            Prepare(c);var d=c-center;
            if((System.Math.Abs(d.x)==9 || d.z==6 || (d.z==-6 && System.Math.Abs(d.x)>1) || (d.z==2 && d.x!=0 && d.x>-6) || (d.x==-5 && d.z>2)) && Rand.Chance(.94f))
                GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall,ThingDefOf.BlocksGranite),c,map);
        }
        void Fixture(ThingDef def,int x,int z,ThingDef stuff=null)
        {
            var cell=center+new IntVec3(x,0,z);
            if(GenAdj.OccupiedRect(cell,Rot4.North,def.size).Any(c=>!c.InBounds(map) || c.GetEdifice(map)!=null))return;
            var fixture=ThingMaker.MakeThing(def,stuff);
            if(def.useHitPoints) fixture.HitPoints=System.Math.Max(1,fixture.MaxHitPoints/3);
            GenSpawn.Spawn(fixture,cell,map,Rot4.North);
        }
        Fixture(ThingDefOf.HydroponicsBasin,-7,-2);Fixture(ThingDefOf.HydroponicsBasin,7,-2);
        Fixture(ThingDefOf.SimpleResearchBench,4,4,ThingDefOf.Steel);
        Fixture(ThingDefOf.AncientMachine,-2,4);Fixture(ThingDefOf.AncientCrate,7,4);
        Fixture(ThingDefOf.AncientCrate,-2,-4);
        GenSpawn.Spawn(NullIE_Tam_Box,center+new IntVec3(1,0,4),map);
        // 地图重新生成也不补发已经生成过的样本箱。
        parms.sitePart.parms.randomValue=1;
        var groups=new List<(Faction faction,PawnKindDef kind)>{(Faction.OfInsects,PawnKindDefOf.Megaspider)};
        if(Faction.OfMechanoids is {} mechs && mechs.HostileTo(Faction.OfPlayer)) groups.Add((mechs,PawnKindDefOf.Mech_Scyther));
        if(Faction.OfPirates is {} pirates && pirates.HostileTo(Faction.OfPlayer)) groups.Add((pirates,PawnKindDefOf.Pirate));
        var pick=groups.RandomElement();var pawns=new List<Pawn>();
        int count=TamiaMath.Guards(parms.sitePart.parms.threatPoints,pick.kind.combatPower);
        for(int i=0;i<count;i++)
        {
            var guard=PawnGenerator.GeneratePawn(pick.kind,pick.faction);
            GenSpawn.Spawn(guard,center+new IntVec3((i%5)*2-4,0,-1-(i/5)*2),map); pawns.Add(guard);
        }
        LordMaker.MakeNewLord(pick.faction,new LordJob_DefendPoint(center),map,pawns);
    }
}
public sealed class TamiaOpen : CompUseEffect
{
    public override void PostDestroy(DestroyMode mode,Map previousMap)
    {
        base.PostDestroy(mode,previousMap);
        if(previousMap?.Parent is Site site && site.MainSitePartDef==NullIE_Tam_Lab && site.parts[0].parms.randomValue==1 && mode==DestroyMode.KillFinalize)
        {site.parts[0].parms.randomValue=3; Works.Warn("封蜡样本箱已被摧毁。里面的信息核也已损毁，队伍可以撤离了。");}
    }
    public override AcceptanceReport CanBeUsedBy(Pawn p)
    {
        if(!parent.Spawned || parent.Map.Parent is not Site s || s.MainSitePartDef!=NullIE_Tam_Lab || s.parts[0].parms.randomValue!=1) return "箱中已经没有样本了。";
        if(GenHostility.AnyHostileActiveThreatToPlayer(parent.Map,false,true))return "先清除实验室里的守卫。";
        return base.CanBeUsedBy(p);
    }
    public override void DoEffect(Pawn p)
    {
        if(!CanBeUsedBy(p).Accepted || !p.Spawned || p.Map!=parent.Map || !p.Position.AdjacentTo8WayOrInside(parent) || p.Faction!=Faction.OfPlayer)return;
        var sample=ThingMaker.MakeThing(NullIE_Tam_Core);
        sample.TryGetComp<TamiaSample>().sealedSample=true;
        if(!GenPlace.TryPlaceThing(sample,parent.Position,p.Map,ThingPlaceMode.Near)){Works.Warn("样本箱附近没有空地，信息核仍封存在箱内。");return;}
        ((Site)p.Map.Parent).parts[0].parms.randomValue=-sample.thingIDNumber;
        parent.Destroy();Messages.Message("蜡封下的信息核仍然温热。离开实验室前，记得把它装进远行队的行囊。",p,MessageTypeDefOf.PositiveEvent);
    }
}
