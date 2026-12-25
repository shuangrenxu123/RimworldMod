using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using RimWorld;
using Verse;
using Verse.AI;
using static NullIE.TamiaDefs;
namespace NullIE;

// 原样移动已有节点，保留前置和其他补丁提供的参数，不复制一份通用工虫职责。
public sealed class TamiaWrap : PatchOperationPathed
{
    protected override bool ApplyWorker(XmlDocument xml)
    {
        var nodes=xml.SelectNodes(xpath).Cast<XmlNode>().ToArray();
        foreach(var n in nodes)
        {
            var wrapper=xml.CreateElement("li"); wrapper.SetAttribute("Class","NullIE.TamiaOtherWork");
            n.ParentNode.ReplaceChild(wrapper,n); wrapper.AppendChild(xml.CreateElement("subNodes")).AppendChild(n);
        }
        return nodes.Length>0;
    }
}
public sealed class TamiaOtherWork : ThinkNode_Conditional { protected override bool Satisfied(Pawn pawn)=>pawn.TryGetComp<Tamia>()==null; }
public sealed class TamiaBeeWork : ThinkNode_Conditional { protected override bool Satisfied(Pawn pawn)=>pawn.TryGetComp<Tamia>()?.Role==TamiaRole.Bee; }
public sealed class TamiaSilkWork : ThinkNode_Conditional { protected override bool Satisfied(Pawn pawn)=>pawn.TryGetComp<Tamia>()?.Role==TamiaRole.Silk; }
public sealed class TamiaSmithWork : ThinkNode_Conditional { protected override bool Satisfied(Pawn pawn)=>pawn.TryGetComp<Tamia>()?.Role==TamiaRole.Smith; }
public sealed class TamiaTasks : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        if(pawn.Faction!=Faction.OfPlayer || pawn.TryGetComp<Tamia>() is not {} t || !t.Owned || pawn.Downed || pawn.Drafted || pawn.InMentalState || pawn.needs?.rest?.CurLevelPercentage<.25f || pawn.needs?.food?.CurLevelPercentage<.3f) return null;
        return t.FindJob();
    }
}
public sealed partial class Tamia
{
    private int seedAfter;
    private string shortage;
    internal bool Seedable(IntVec3 c)
    {
        var map=P.Map;
        if(!Owned || Role!=TamiaRole.Bee || !NullIE_Tam_Sun.IsFinished || !c.InBounds(map) || Policy.field is not {} field || !map.areaManager.AllAreas.Contains(field) || !field[c]) return false;
        var terrain=c.GetTerrain(map);
        return (terrain==TerrainDefOf.Sand || terrain==TerrainDefOf.Gravel) && c.GetPlant(map)==null && c.GetEdifice(map)==null && !c.Fogged(map) && !c.IsForbidden(P) && c.GetZone(map)==null && PlantUtility.CanEverPlantAt(NullIE_Tam_Algae,c,map,false);
    }
    internal Job FindJob()
    {
        int now=Find.TickManager.TicksGame;
        if(Role==TamiaRole.Bee && now>=seedAfter && Policy.field is {} field && Policy.algae && !Policy.Paused(Role) && NullIE_Tam_Sun.IsFinished)
        {
            seedAfter=TamiaMath.Retry(now,P.thingIDNumber);
            if(P.Map.areaManager.AllAreas.Contains(field))
            {
                int attempts=0;
                foreach(var c in Policy.SeedCandidates())
                {
                    if(!Seedable(c) || !P.CanReserve(c)) continue;
                    if(P.CanReach(c,PathEndMode.Touch,Danger.Some)) {seedAfter=now+250;return JobMaker.MakeJob(NullIE_Tam_Seed,c);}
                    if(++attempts>=4) break;
                }
            }
            else Policy.field=null;
        }
        if(now<nextSearch || !Allowed || Waiting || Need is not {} n) return null;
        nextSearch=TamiaMath.Retry(now,P.thingIDNumber);
        Thing Search(ThingRequest request)=>GenClosest.ClosestThingReachable(P.Position,P.Map,request,PathEndMode.Touch,TraverseParms.For(P,Danger.Some),60,
            t=>Valid(t,n) && P.CanReserve(t),searchRegionsMin:0,searchRegionsMax:32,forceAllowGlobalSearch:false);
        Thing Group(ThingRequestGroup g)=>Search(ThingRequest.ForGroup(g));
        var found=n.kind switch
        {
            TamiaFeed.Rock=>Group(ThingRequestGroup.Chunk),
            TamiaFeed.Juice=>(Policy.algae && P.Map.listerThings.ThingsOfDef(NullIE_Tam_Algae).Count>0?Search(ThingRequest.ForDef(NullIE_Tam_Algae)):null) ?? (Policy.wild?Group(ThingRequestGroup.Plant):null) ?? (Policy.hay||Policy.crops?Group(ThingRequestGroup.FoodSourceNotPlantOrTree):null),
            TamiaFeed.Protein=>Group(ThingRequestGroup.Corpse) ?? (Policy.leather?Search(ThingRequest.ForDef(ThingDefOf.Leather_Plain)):null),
            TamiaFeed.Rot=>Group(ThingRequestGroup.Corpse),
            _=>Search(ThingRequest.ForDef(n.item))
        };
        if(found==null)
        {
            shortage=n.item!=null && Policy.Floor(n.item)>0 && P.Map.resourceCounter.GetCount(n.item)<=Policy.Floor(n.item)?"已到库存下限":
                n.kind==TamiaFeed.Juice && !Policy.algae && !Policy.wild && !Policy.hay && !Policy.crops?"未允许任何原料":
                n.kind==TamiaFeed.Rock && bricks!=null?"需要同种岩块："+bricks.label:"附近没有获准且可取用的原料";
            return null;
        }
        shortage=null;
        nextSearch=now+90;
        return JobMaker.MakeJob(NullIE_Tam_Take,found);
    }
    private bool CorpseAllowed(Corpse c,bool rotOnly)
    {
        var p=c.InnerPawn;
        if(p==null || !p.RaceProps.IsFlesh || p.RaceProps.IsMechanoid || p.Faction==Faction.OfPlayer || p.IsColonist || p.IsQuestLodger() ||
            p.questTags?.Count>0 || p.TryGetComp<VexBody>()!=null || p.relations?.GetFirstDirectRelationPawn(PawnRelationDefOf.Bond)!=null) return false;
        var rot=c.GetRotStage();
        if(rot==RotStage.Dessicated || (rotOnly && rot!=RotStage.Rotting)) return false;
        if(p.RaceProps.FleshType==FleshTypeDefOf.Insectoid) return Policy.insects;
        return rot==RotStage.Rotting && (p.RaceProps.Humanlike?Policy.human:Policy.carrion);
    }
    private bool Valid(Thing t,TamiaNeed n)
    {
        if(t==null || !t.Spawned || t.Map!=P.Map || t.IsForbidden(P) || t.Position.Fogged(P.Map) || t.questTags?.Count>0) return false;
        var d=t.def;
        if(t is Corpse c) return n.kind is TamiaFeed.Protein or TamiaFeed.Rot && CorpseAllowed(c,n.kind==TamiaFeed.Rot);
        if(t is Plant plant)
        {
            if(n.kind!=TamiaFeed.Juice || plant.Growth<.99f || plant.Blighted) return false;
            if(d==NullIE_Tam_Algae) return Policy.algae;
            return Policy.wild && !plant.sown && plant.Position.GetZone(P.Map)==null && !d.plant.IsTree && d.plant.harvestedThingDef==null && d.IsNutritionGivingIngestible && plant.GetStatValue(StatDefOf.Nutrition)>0;
        }
        if(n.kind==TamiaFeed.Rock) return d.butcherProducts is {Count:1} bp && bp[0].thingDef.IsWithinCategory(ThingCategoryDefOf.StoneBlocks) && (!Plan.stone || !Policy.Full(bp[0].thingDef)) && (bricks==null || bricks==bp[0].thingDef);
        bool ok=n.kind switch
        {
            TamiaFeed.Protein=>Policy.leather && d==ThingDefOf.Leather_Plain,
            TamiaFeed.Juice=>d==ThingDefOf.Hay && Policy.hay || Policy.crops && (d==RawRice || d==RawCorn || d==ThingDefOf.RawPotatoes),
            TamiaFeed.Item=>d==n.item,
            _=>false
        };
        return ok && !t.IsNotFresh() && (Policy.Floor(d)==0 || P.Map.resourceCounter.GetCount(d)>Policy.Floor(d));
    }
    internal void Consume(Thing t)
    {
        if(!Allowed || Need is not {} n || !Valid(t,n) || !P.Position.AdjacentTo8WayOrInside(t.Position)) return;
        float unit=t is Corpse corpse ? Math.Max(1,40*corpse.InnerPawn.BodySize*corpse.InnerPawn.health.hediffSet.GetCoverageOfNotMissingNaturalParts(corpse.InnerPawn.RaceProps.body.corePart)) : n.kind==TamiaFeed.Juice ? t.GetStatValue(StatDefOf.Nutrition) : 1;
        if(unit<=0) return;
        var floor=Policy.Floor(t.def);
        int count=TamiaMath.Take((int)Math.Ceiling((n.amount-fed)/unit-.00001f),t.stackCount,floor>0?Policy.Available(t.def):int.MaxValue,floor);
        if(count<=0) return;
        var plan=Plan;
        var rock=plan.stone?t.def.butcherProducts[0]:null;
        if(t is Corpse or Plant) t.Destroy(DestroyMode.Vanish); else t.SplitOff(count).Destroy();
        shortage=null; batch=plan;
        if(rock!=null){bricks=rock.thingDef;stoneCount+=rock.count*count;}
        fed+=unit*count;
        if(fed+.0001f>=n.amount)
        {
            if(n.kind==TamiaFeed.Juice) juiceLeft=Math.Max(0,fed-n.amount);
            feedIndex++; fed=0;
            if(Need==null) fullness=float.Epsilon;
        }
    }
}
public abstract class TamiaTouch : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)=>pawn.Reserve(job.targetA,job,1,-1,null,errorOnFailed);
    protected abstract void Commit(Tamia t);
    protected override IEnumerable<Toil> MakeNewToils()
    {
        if(job.targetA.HasThing) this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        yield return Toils_Goto.GotoCell(TargetIndex.A,PathEndMode.Touch);
        yield return Toils_General.Wait(140,TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
        yield return Toils_General.Do(()=>{if(pawn.TryGetComp<Tamia>() is {} t && t.Owned && pawn.Position.AdjacentTo8WayOrInside(TargetA.Cell)) Commit(t);});
    }
}
public sealed class TamiaTake : TamiaTouch { protected override void Commit(Tamia t)=>t.Consume(TargetA.Thing); }
public sealed class TamiaSeed : TamiaTouch
{
    protected override void Commit(Tamia t)
    {
        if(!t.Seedable(TargetA.Cell)) return;
        var algae=(Plant)ThingMaker.MakeThing(NullIE_Tam_Algae); algae.Growth=.05f; algae.sown=true; GenSpawn.Spawn(algae,TargetA.Cell,pawn.Map);
    }
}
public sealed class TamiaFit : TamiaTouch
{
    internal static bool Valid(Pawn p,Pawn target)=>target!=null && target!=p && target.Spawned && !target.Dead && target.Map==p.Map && target.Faction==Faction.OfPlayer && target.RaceProps.FleshType==FleshTypeDefOf.Insectoid && !target.RaceProps.IsMechanoid;
    protected override void Commit(Tamia t)
    {
        if(t.ArmorReady && TargetA.Thing is Pawn recipient && Valid(pawn,recipient))
        {recipient.health.AddHediff(t.batch.armor);t.ResetBatch();}
    }
}
