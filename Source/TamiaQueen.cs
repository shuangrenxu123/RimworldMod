using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using static NullIE.TamiaDefs;
using static NullIE.TamiaMap;
namespace NullIE;

public sealed partial class Tamia
{
    private static readonly string[] Modes=["自然代谢","生产诱导","劳作诱导","繁育诱导"];
    private static readonly string[] Effects=["不干预工虫的活动。","生产加快30%，工作减慢30%。","暂停工虫生产，工作加快20%。","暂停女王精炼，共生巢繁育速度提高30%。"];
    private bool Ready => Owned && !P.Downed && !P.InMentalState && !spent;
    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if(!Ready) yield break;
        if(Role is TamiaRole.Smith or TamiaRole.Queen)
            yield return Button("下一批："+(choice?.label??"跟随共生巢"),"只改变这只虫的下一批配方。已吃下的材料将照原配方用完。",()=>Choose(Role,r=>choice=r,true));
        if(ArmorReady)
            yield return Button("附着"+batch.label,batch.armor.description,()=>Find.Targeter.BeginTargeting(new TargetingParameters{canTargetAnimals=true,canTargetPawns=true,validator=x=>TamiaFit.Valid(P,x.Thing as Pawn)},x=>{
                if(!Ready || !ArmorReady || !TamiaFit.Valid(P,x.Pawn) || !P.CanReserveAndReach(x.Pawn,PathEndMode.Touch,Danger.Some) || !P.jobs.TryTakeOrderedJob(JobMaker.MakeJob(NullIE_Tam_Fit,x.Pawn))) Works.Warn("无法靠近目标或目标已被占用，甲片仍保留在背上。");
            }));
        if(!Queen) yield break;
        yield return Button(Modes[(int)mode],"影响20格内的己方塔米亚。只听从最近一只正在诱导的女王。\n"+Effects[(int)mode],()=>Menu(Enum.GetValues<TamiaMode>().Select(m=>new FloatMenuOption(Modes[(int)m]+"："+Effects[(int)m],()=>mode=m))));
        if(NullIE_Tam_Eco.IsFinished)
        {
            int wait=Math.Max(0,oasisUntil-Find.TickManager.TicksGame);
            var oasis=Button("绿洲萌发",$"指定地面。女王会取来20个沃土囊，消耗20%储备，改良半径5.9格内最多30格沙地或沙砾，避开农田和作物。冷却{ColonySettings.Active.cooldown}天。",()=>Find.Targeter.BeginTargeting(new TargetingParameters{canTargetPawns=false,canTargetBuildings=false,canTargetLocations=true,validator=x=>Ready && x.Cell.InBounds(P.Map) && x.Cell.Standable(P.Map) && !x.Cell.Fogged(P.Map)},x=>Oasis(x.Cell)));
            if(wait>0) oasis.Disable($"还需{wait/60000f:0.0}天"); else if(reserve<.2f) oasis.Disable("光合储备不足20%。");
            yield return oasis;
        }
        yield return Button("最后的馈赠","女王会把自己的内脏也化成阳蜜。她将永久死亡，不留下尸体或信息核。",()=>Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation($"确定要向塔米亚女王索取最后一批食物吗？\n\n女王会耗尽腹中的储备，随后分解自己的器官，继续分泌阳蜜。按她目前的身体状况，可获得约{GiftSize}份阳蜜。\n\n女王将永久死亡，不留下尸体或信息核。此操作无法撤销。",Gift,true)));
    }
    private int GiftSize => (int)((200+600*reserve)*P.health.summaryHealth.SummaryHealthPercent)+100;
    private void Gift()
    {
        if(!Ready) return;
        if(!VexSites.Drop(P.Map,P.Position,NullIE_Tam_Honey,GiftSize)) {Works.Warn("请先在女王附近腾出空地。女王没有受伤。");return;}
        spent=true; reserve=0; P.Kill(null); P.Corpse?.Destroy(DestroyMode.Vanish);
    }
    private bool CanBloom=>Ready && Queen && reserve>=.2f && Find.TickManager.TicksGame>=oasisUntil && NullIE_Tam_Eco.IsFinished;
    private List<IntVec3> Ground(IntVec3 center)=>GenRadial.RadialCellsAround(center,5.9f,true).Where(c=>TamiaPod.Cost(c,P.Map) is 1 or 2 && c.GetZone(P.Map)==null && c.GetPlant(P.Map)?.sown!=true && !c.IsForbidden(P) && GenSight.LineOfSight(center,c,P.Map)).Take(30).ToList();
    private void Oasis(IntVec3 center)
    {
        if(!CanBloom) return;
        var map=P.Map; int count=Ground(center).Count;
        if(count==0 || !P.CanReserveAndReach(center,PathEndMode.OnCell,Danger.Some)){Works.Warn("女王无法抵达，或附近没有可改良的土地。");return;}
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation($"预计改良{count}格土地。即使不足30格，也会用掉20个沃土囊和20%光合储备。继续吗？",()=>{
            if(!CanBloom || P.Map!=map) return;
            var stack=GenClosest.ClosestThingReachable(P.Position,map,ThingRequest.ForDef(NullIE_Tam_Pod),PathEndMode.Touch,TraverseParms.For(P,Danger.Some),validator:t=>t.stackCount>=20 && !t.IsForbidden(P) && P.CanReserve(t));
            if(stack==null){Works.Warn("需要一叠至少20个、未被占用的沃土囊。");return;}
            var job=JobMaker.MakeJob(NullIE_Tam_Bloom,stack,center);job.count=20;
            if(!P.jobs.TryTakeOrderedJob(job)) Works.Warn("女王现在无法前去改良土地。");
        }));
    }
    internal void Bloom(IntVec3 center)
    {
        if(!CanBloom || P.Position!=center || P.carryTracker.CarriedThing is not {} stack || stack.def!=NullIE_Tam_Pod || stack.stackCount<20) return;
        var map=P.Map; var cells=Ground(center);
        if(cells.Count==0){Works.Warn("附近已没有可改良的土地，沃土囊未消耗。");return;}
        stack.SplitOff(20).Destroy(); reserve-=.2f; oasisUntil=Find.TickManager.TicksGame+ColonySettings.Active.cooldown*60000;
        foreach(var c in cells)
        {
            TamiaPod.Improve(c,map);
            if(c.GetPlant(map)!=null || !Rand.Chance(.35f)) continue;
            var d=map.Biome.AllWildPlants.Where(d=>!d.plant.IsTree || Rand.Chance(.05f)).Where(d=>PlantUtility.CanEverPlantAt(d,c,map,false)).RandomElementWithFallback();
            if(d!=null) {var plant=(Plant)ThingMaker.MakeThing(d);plant.Growth=.08f;GenSpawn.Spawn(plant,c,map);}
        }
    }
}
public sealed class TamiaBloom : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)=>pawn.Reserve(job.targetA,job) && pawn.Reserve(job.targetB,job);
    protected override IEnumerable<Toil> MakeNewToils()
    {
        yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.Touch).FailOnDespawnedNullOrForbidden(TargetIndex.A);
        yield return Toils_Haul.StartCarryThing(TargetIndex.A);
        yield return Toils_Goto.GotoCell(TargetIndex.B,PathEndMode.OnCell);
        yield return Toils_General.Wait(240,TargetIndex.B).WithProgressBarToilDelay(TargetIndex.B);
        yield return Toils_General.Do(()=>pawn.TryGetComp<Tamia>()?.Bloom(TargetB.Cell));
    }
}
public sealed class TamiaPod : ThingComp
{
    internal static int Cost(IntVec3 c,Map map)
    {
        if(!c.InBounds(map) || c.Fogged(map) || c.GetEdifice(map)!=null || c.GetThingList(map).Any(t=>t is Building or Blueprint or Frame) || map.terrainGrid.UnderTerrainAt(c)!=null) return 0;
        var d=c.GetTerrain(map);
        return d==TerrainDefOf.Sand?1:d==TerrainDefOf.Gravel?2:d==TerrainDefOf.Soil?5:0;
    }
    internal static void Improve(IntVec3 c,Map map)=>map.terrainGrid.SetTerrain(c,Cost(c,map) switch {1=>TerrainDefOf.Gravel,2=>TerrainDefOf.Soil,5=>TerrainDefOf.SoilRich,_=>c.GetTerrain(map)});
    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if(!parent.Spawned || !NullIE_Tam_Eco.IsFinished) yield break;
        yield return Button("埋入沃土囊",parent.def.description,()=>Find.Targeter.BeginTargeting(new TargetingParameters{canTargetLocations=true,canTargetPawns=false,canTargetBuildings=false,validator=x=>parent.Spawned && Cost(x.Cell,parent.Map)>0},x=>{
            if(!parent.Spawned) return;
            int cost=Cost(x.Cell,parent.Map);
            var workers=parent.Map.mapPawns.FreeColonistsSpawned.Where(p=>!p.Downed && !p.Drafted && !p.InMentalState && !p.WorkTypeIsDisabled(WorkTypeDefOf.Growing) && p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) && p.CanReserveAndReach(parent,PathEndMode.Touch,Danger.Some) && p.CanReserveAndReach(x.Cell,PathEndMode.Touch,Danger.Some));
            if(cost<=0 || parent.stackCount<cost || !workers.Any()){Works.Warn("沃土囊不足，或没有可前往此处的种植者。");return;}
            Menu(workers.Select(p=>new FloatMenuOption($"{p.LabelShort}：使用{cost}个沃土囊",()=>{var job=JobMaker.MakeJob(NullIE_Tam_Soil,parent,x.Cell);job.count=cost;p.jobs.TryTakeOrderedJob(job);})));
        }));
    }
}
public sealed class TamiaSoil : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)=>pawn.Reserve(job.targetA,job) && pawn.Reserve(job.targetB,job);
    protected override IEnumerable<Toil> MakeNewToils()
    {
        yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.Touch).FailOnDespawnedNullOrForbidden(TargetIndex.A);
        yield return Toils_Haul.StartCarryThing(TargetIndex.A);
        yield return Toils_Goto.GotoCell(TargetIndex.B,PathEndMode.Touch);
        yield return Toils_General.Wait(240,TargetIndex.B).WithProgressBarToilDelay(TargetIndex.B);
        yield return Toils_General.Do(()=>{
            var t=pawn.carryTracker.CarriedThing; int cost=TamiaPod.Cost(TargetB.Cell,pawn.Map);
            if(cost<=0 || t?.def!=NullIE_Tam_Pod || t.stackCount<cost || !pawn.Position.AdjacentTo8WayOrInside(TargetB.Cell))return;
            t.SplitOff(cost).Destroy();TamiaPod.Improve(TargetB.Cell,pawn.Map);
        });
    }
}
