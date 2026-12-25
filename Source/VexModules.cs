using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using UnityEngine;
using static NullIE.VexDefs;

namespace NullIE;

public sealed class VexModule : Def
{
    public string icon;
    public BodyPartDef part;
    public ThingDef sample;
    public HediffDef effect;
    public ResearchProjectDef research;
    public int slots, load, cost, components, days, shield;
    public float ratio, emp=1;
    public bool mend, industrial;
    public override IEnumerable<string> ConfigErrors(){
        foreach(var error in base.ConfigErrors())yield return error;
        if(part==null || sample==null || effect==null || research==null || slots<=0 || load<0 || cost<=0 || days<1 || ratio<=0 || emp<=0)yield return "Invalid Vexara organ";
    }
}

public sealed class VexRecord : IExposable
{
    public string name;
    public int generation,kills;
    public long service;
    public List<string> lineage=new();
    public void ExposeData(){Scribe_Values.Look(ref name,"name");Scribe_Values.Look(ref generation,"generation");Scribe_Values.Look(ref kills,"kills");Scribe_Values.Look(ref service,"service");Scribe_Collections.Look(ref lineage,"lineage",LookMode.Value);}
    public string Summary=>$"{name} · 第 {generation} 代 · 击杀 {kills} · 服役 {service/60000f:0.0} 天\n{string.Join(" → ",lineage)}";
}
public sealed class VexMemory : ThingWithComps
{
    internal VexRecord data;
    public override bool CanStackWith(Thing other) => false;
    internal bool Readable => stackCount == 1 && data != null;
    public override void ExposeData(){base.ExposeData();Scribe_Deep.Look(ref data,"vexMemory");}
    public override string GetInspectString()=>(base.GetInspectString()+"\n"+data?.Summary).Trim();
}

// Only this family's animal render tree uses the override. Never mutate shared PawnKind graphics.
public sealed class VexRender : PawnRenderNode_AnimalPart_Body
{
    public VexRender(Pawn pawn,PawnRenderNodeProperties props,PawnRenderTree tree):base(pawn,props,tree){}
    public override Graphic GraphicFor(Pawn pawn){
        var original=base.GraphicFor(pawn);
        if(original==null || pawn.Dead || pawn.TryGetComp<VexBody>() is not {} b)return original;
        return b.StageGraphic(original);
    }
}

public sealed partial class VexBody
{
    private List<VexModule> modules=new();
    private VexRecord history;
    private int born=-1,shieldUntil,abilityAt,autoAt;
    private float barrier;
    private bool released;
    private int ExtraLoad {get{int n=0;foreach(var m in modules)n+=m.load;return n;}}
    internal float Ratio {get{float n=Profile.mechanization;foreach(var m in modules)n+=m.ratio;return Math.Min(1,n);}}
    internal bool Available=>!Offline && Profile.role!=VexRole.Temporary;
    internal bool Candidate=>Profile.organSlots>0 && Works.Owned(Owner) && !Owner.Dead && Owner.ageTracker.CurLifeStageIndex==Owner.RaceProps.lifeStageAges.Count-1;
    internal bool Hybrid=>Profile.role==VexRole.Hybrid;
    internal bool MemoryFree=>Hybrid && history==null && !released;
    internal bool Installed(VexModule m)=>modules.Contains(m);
    internal bool CanFit(VexModule m)=>Candidate && m.research.IsFinished && Works.Net.Knows(m.sample) && !modules.Any(x=>x.part==m.part || x==m) && modules.Sum(x=>x.slots)+m.slots<=Profile.organSlots && FreeForGraft(m) && Works.Net.Allows(m.load);
    private BodyPartRecord Part(VexModule m)=>Anchor(m) is {} fixedPart && !Owner.health.hediffSet.PartIsMissing(fixedPart) && !Owner.health.hediffSet.PartOrAnyAncestorHasDirectlyAddedParts(fixedPart) ? fixedPart : null;
    internal void Change(VexModule m,bool remove){
        if(remove){modules.Remove(m);Toggle(m.effect,false);}else modules.Add(m);
        if(m.shield>0)barrier=remove?0:ShieldCapacity(m);
        if(Load>0)Works.Net.Track(Owner);else{Works.Net.Forget(Owner);missed=0;Supply();Toggle(NullIE_Vex_Strain,false);Toggle(NullIE_Vex_Critical,false);}
        UpdateModules(Works.Net.Stress);Owner.Drawer.renderer.SetAllGraphicsDirty();
    }
    private void UpdateModules(int tier){
        foreach(var m in modules){var part=Part(m);bool active=part!=null && !(tier>=4 && m.load>0) && !Offline;
            if(!active)Toggle(m.effect,false);else if(Get(Owner,m.effect)==null)Owner.health.AddHediff(m.effect,part);}
    }
    private bool Enabled(VexModule m)=>Get(Owner,m.effect)!=null && !Offline;
    internal static void ApplyOrganPenetration(Verb verb,Pawn attacker,ref float penetration){
        if(verb is not Verb_MeleeAttackDamage || attacker?.TryGetComp<VexBody>() is not {HasModules:true} body || body.Offline)return;
        foreach(var m in body.modules)if(Get(attacker,m.effect)?.CurStage?.statOffsets is { } offsets)
            foreach(var stat in offsets)if(stat.stat==body.Profile.rules.penetrationStat)penetration+=stat.value;
    }
    private float ShieldCapacity(VexModule m)=>m.shield*Math.Min(1f,Owner.BodySize/Profile.rules.fullShieldSize);
    private float EmpFactor {get{float f=1;foreach(var m in modules)if(m.emp!=1 && Enabled(m))f*=m.emp;return f;}}
    internal bool Industrial=>modules.Any(m=>m.industrial && Enabled(m));
    private bool Intercept(ref DamageInfo hit){
        if(modules.Count==0 || Now<shieldUntil)return false;
        foreach(var m in modules)if(m.shield>0 && Enabled(m)){
            if(hit.Def==DamageDefOf.EMP){barrier=0;shieldUntil=Now+1800;return false;}
            if(!hit.Def.isRanged || hit.Amount<=0)return false;
            float capacity=ShieldCapacity(m);barrier=barrier<=0?capacity:Math.Min(barrier,capacity);float remaining=hit.Amount-barrier;barrier=Math.Max(0,-remaining);
            if(barrier<=0)shieldUntil=Now+1800;
            hit.SetAmount(Math.Max(0,remaining));return remaining<=0;
        }return false;
    }
    internal Graphic StageGraphic(Graphic original){
        if(modules.Count==0 || Profile.stagePath==null)return original;
        for(int i=Profile.rules.Stage(Ratio);i>Profile.rules.Stage(Profile.mechanization);i--){
            string path=Profile.stagePath+i;
            if(ContentFinder<Texture2D>.Get(path+"_south",false)!=null && ContentFinder<Texture2D>.Get(path+"_east",false)!=null && ContentFinder<Texture2D>.Get(path+"_north",false)!=null)
                return GraphicDatabase.Get<Graphic_Multi>(path,ShaderDatabase.Cutout,original.drawSize,Color.white);
        }return original;
    }
    private void SaveModules(){
        Scribe_Collections.Look(ref modules,"vexOrgans",LookMode.Def);
        if(Scribe.mode==LoadSaveMode.PostLoadInit){modules??=new();modules.RemoveAll(x=>x==null);}
        Scribe_Deep.Look(ref history,"vexHistory");Scribe_Values.Look(ref born,"vexBorn",-1);Scribe_Values.Look(ref released,"vexReleased");
        Scribe_Values.Look(ref barrier,"vexBarrier");Scribe_Values.Look(ref shieldUntil,"vexShieldUntil");Scribe_Values.Look(ref abilityAt,"vexAbility");Scribe_Values.Look(ref autoAt,"vexAuto");
    }
    internal void Inherit(VexMemory core){history=core.data;core.data=null;core.Destroy();Toggle(NullIE_Vex_Legacy,true);}
    private void RecordDeath(Map map){
        if(!Hybrid || released || Owner.Faction!=Faction.OfPlayer || map==null || !NullIE_Vex_Memory.IsFinished)return;
        var pos=Owner.Corpse?.PositionHeld??Owner.PositionHeld;if(!pos.InBounds(map))return;
        var item=(VexMemory)ThingMaker.MakeThing(NullIE_Vex_MemoryCore);var data=history??new VexRecord{name=Owner.LabelShort};
        data.generation++;data.lineage.Add(Owner.LabelShort);if(data.lineage.Count>10)data.lineage.RemoveAt(0);
        data.service+=born<0?0:Math.Max(0,Now-born);data.kills+=Owner.records?.GetAsInt(RecordDefOf.Kills)??0;item.data=data;released=true;history=null;
        GenPlace.TryPlaceThing(item,pos,map,ThingPlaceMode.Near);
    }
    private void ServiceTick(){
        if(Owner.Faction!=Faction.OfPlayer)return;
        if(!registered && Load>0){Works.Net.Track(Owner);registered=true;}
        if(Offline){if(Get(Owner,NullIE_Vex_Halt)==null && Get(Owner,NullIE_Vex_Sleep)==null)Supply();Owner.stances.stunner.StunFor(270,null);return;}
        if(modules.Count==0 || Now<autoAt)return;
        autoAt=Now+1250;UpdateModules(Works.Net.LastStress);
        if(modules.Any(m=>m.mend && Enabled(m)))VexMend.Heal(Owner);
    }
    private bool registered;
    internal void ForgetRegistration()=>registered=false;
    private IEnumerable<Gizmo> Orders(){
        if(!Works.Owned(Owner) || Owner.Dead)yield break;
        if(Load>0 && missed>0 && Now>=awakeUntil){
            var state=SupplyTier switch { 4=>("休眠","Dormant"), 3=>("停摆","Stalled"), 2=>("迟缓","Sluggish"), _=>("供给不足","SupplyLow") };
            var status=Works.Button(state.Item1,"共生巢供应的机械生质不足。增加共生网络容量无法解决断供。",null,state.Item2);
            status.Disable($"已累计断供 {missed} 小时。向本地图的共生巢补足机械生质后，虫体会逐渐恢复。"+(Offline?"蓄能虫的紧急重启可临时唤醒 6 小时。":""));
            yield return status;
        }
        if(Available && NullIE_Vex_Rebuild.IsFinished && VexMend.Wound(Owner)!=null)yield return Works.Button("呼叫缝械工虫","脱战一分钟后，修补外部结构。消耗共生巢中 1 生质。",()=>VexMend.Order(Owner),"Repair");
        if(!Active)yield break;
        // Paid and reconstructed insects do not belong to an upstream hive lord.
        if(Hybrid || Profile.role is VexRole.PaidLarva or VexRole.Temporary or VexRole.Queen || Power!=null){
            yield return Works.Button("指定移动","前往可达地点。抵达后恢复正常行动。",()=>Find.Targeter.BeginTargeting(new TargetingParameters{
                canTargetLocations=true,canTargetPawns=false,canTargetBuildings=false,validator=t=>Active && t.Map==Owner.Map && t.Cell.Standable(Owner.Map)
            },t=>{if(Active && Owner.CanReach(t.Cell,PathEndMode.OnCell,Danger.Deadly))Owner.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto,t.Cell));}));
            yield return Works.Button("指定攻击","选择敌方单位或建筑。可射击时定点攻击，否则接近并近战。",()=>{
                bool Valid(Thing t)=>Active && t is {Spawned:true} && t.Map==Owner.Map && t.HostileTo(Owner) && !t.Position.Fogged(t.Map) && t is not Pawn {Downed:true};
                var targets=TargetingParameters.ForAttackAny();targets.validator=t=>Valid(t.Thing);
                Find.Targeter.BeginTargeting(targets,t=>{
                    if(!Valid(t.Thing))return;
                    var ranged=Owner.VerbTracker.AllVerbs.FirstOrDefault(v=>v is Verb_Shoot && v.Available() && v.CanHitTarget(t));
                    var j=JobMaker.MakeJob(ranged==null?JobDefOf.AttackMelee:JobDefOf.AttackStatic,t);j.verbToUse=ranged;
                    j.expiryInterval=3600;j.endIfCantShootInMelee=true;Owner.jobs.TryTakeOrderedJob(j);
                });
            });
        }
        if((Owner.def==NullIE_Vex_Stitcher || Profile.nurse) && NullIE_Vex_Rebuild.IsFinished)yield return Works.Button("结构护理","每次消耗巢内 1 份机械生质。可修补同族一处外伤（最多 10 点）、修理建筑（最多 20 点），或推进寄生茧约 2% 的进度（每茧最多三次）。\n伤员须脱战满一分钟。维修已适配的受控机械体还会消耗目标自身的能量。",()=>Find.Targeter.BeginTargeting(new TargetingParameters{canTargetBuildings=true,canTargetPawns=true,canTargetAnimals=true,canTargetMechs=true,validator=t=>VexMend.Target(t.Thing)},t=>VexMend.Order(t.Thing,Owner)),"Repair");
        if(Now<abilityAt)yield break;
        if(Profile.role==VexRole.PaidLarva && NullIE_Vex_Infestation.IsFinished)yield return Works.Button("蚀机侵染","干扰六格内可寄生的敌方机械体，持续 15 秒。若目标在此期间死亡，寄生其遗骸所需的机械生质减少 10%。冷却一分钟。",()=>{
            bool Valid(Pawn p)=>Active && Now>=abilityAt && p!=null && !p.Dead && !p.Downed && VexOrigin.Enemy(p) && p.HostileTo(Owner) && Works.Local(Owner,p,6) && !Works.Protected(p) && VexRoute.All.Any(x=>x.host==p.def) && Get(p,NullIE_Vex_Marked)==null;
            Find.Targeter.BeginTargeting(new TargetingParameters{canTargetPawns=true,canTargetMechs=true,validator=t=>Valid(t.Thing as Pawn)},t=>{if(Valid(t.Pawn)){t.Pawn.health.AddHediff(NullIE_Vex_Marked);abilityAt=Now+3600;}});},"Infestation");
        if(Profile.cloak!=null)yield return Works.Button("折光潜行","消耗 4 生质，折光隐蔽 10 秒，冷却 90 秒。",()=>{
            if(!Active || Now<abilityAt || Get(Owner,Profile.cloak)!=null || !Works.Fuel(Owner.Map,4))return;
            Owner.health.AddHediff(Profile.cloak);abilityAt=Now+5400;},"Veil");
        if(Profile.siege)yield return Works.Button("攻坚过载","消耗巢内 5 份机械生质。15 秒内移速提高 50%，近战间隔和远程冷却缩短 30%。冷却两分钟。",()=>{if(Active && Now>=abilityAt && Works.Fuel(Owner.Map,5)){Owner.health.AddHediff(NullIE_Vex_Frenzy);abilityAt=Now+7200;}},"Overdrive");
        if(Profile.brood)yield return Works.Button("组装临时铸卫","消耗 8 生质，部署一只限时 90 秒的铸卫。冷却 45 秒。",()=>{
            if(!Active || Now<abilityAt)return;var cell=VexNursery.Exit(Owner);if(!cell.IsValid || !Works.Fuel(Owner.Map,8))return;
            var p=VexNursery.Adult(NullIE_Vex_Drone,Owner.Faction);p.GetComp<VexDrone>().expires=Now+5400;GenSpawn.Spawn(p,cell,Owner.Map);abilityAt=Now+2700;},"NullIE/Vexara/Pawn/Drone/Drone_east");
    }
}

// Only optional compatibility packs can opt a non-Vexara target into mechanical care.
public sealed class VexRepairList : Def
{
    public List<ThingDef> races;
    internal static bool Accepts(Pawn p) => ModsConfig.BiotechActive && p.IsColonyMechPlayerControlled &&
        !p.Downed && !p.Drafted && !Works.Protected(p) && p.needs?.energy!=null &&
        DefDatabase<VexRepairList>.AllDefsListForReading.Any(list=>list.races.Contains(p.def)) && MechRepairUtility.CanRepair(p);

    internal static bool Repair(Pawn p)
    {
        if(!Accepts(p) || !VexMend.Quiet(p))return false;
        float cost=p.GetStatValue(StatDefOf.MechEnergyLossPerHP);
        var energy=p.needs.energy;
        if(cost<0 || energy.CurLevel<cost || !Works.Fuel(p.Map,1))return false;
        for(int i=0;i<10 && energy.CurLevel>=cost && MechRepairUtility.CanRepair(p);i++){
            energy.CurLevel-=cost;
            MechRepairUtility.RepairTick(p);
        }
        return true;
    }
}

public sealed class VexMend : JobDriver
{
    internal static Hediff_Injury Wound(Pawn p)=>p.health.hediffSet.hediffs.OfType<Hediff_Injury>().FirstOrDefault(i=>!i.IsPermanent() && i.Part?.depth==BodyPartDepth.Outside && i.Severity>0);
    internal static bool Quiet(Pawn p)=>!p.IsFighting() && (p.mindState.lastHarmTick<=0 || Works.Now-p.mindState.lastHarmTick>=3600) && (p.mindState.lastAttackTargetTick<=0 || Works.Now-p.mindState.lastAttackTargetTick>=3600);
    internal static bool Target(Thing t)=>Works.Owned(t) && (t is Pawn p ? !p.Dead && (p.TryGetComp<VexBody>() is {Available:true} && Wound(p)!=null || VexRepairList.Accepts(p)) : t is VexCocoon c ? c.CanNurse : t is Building b && b.def.useHitPoints && b.HitPoints<b.MaxHitPoints && b.def.building.repairable);
    internal static bool Heal(Pawn p){if(!Target(p) || !Quiet(p) || Works.Net.Stress>=3 || !Works.Fuel(p.Map,1))return false;Wound(p).Heal(10);return true;}
    internal static void Order(Thing t,Pawn worker=null){
        if(!Target(t) || Works.Net.Stress>=3){Works.Warn("目标不适用或共生网络严重超载。");return;}
        worker??=Works.Worker(t,NullIE_Vex_Stitcher);
        if(worker==null || worker==t || !Works.Adult(worker) || !worker.CanReserveAndReach(t,PathEndMode.Touch,Danger.Some)){Works.Warn("没有可达的缝械工虫。");return;}
        worker.jobs.TryTakeOrderedJob(JobMaker.MakeJob(NullIE_Vex_Mend,t));
    }
    public override bool TryMakePreToilReservations(bool errorOnFailed)=>pawn.Reserve(job.targetA,job);
    protected override IEnumerable<Toil> MakeNewToils(){
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.Touch);
        yield return Toils_General.Wait(pawn.GetComp<VexBody>().Industrial?1042:1250,TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A).FailOnCannotTouch(TargetIndex.A,PathEndMode.Touch);
        yield return Toils_General.Do(()=>{
            var t=TargetA.Thing;if(!Works.Adult(pawn) || !Target(t) || Works.Net.Stress>=3)return;
            if(t is Pawn p){if(!(p.RaceProps.IsMechanoid?VexRepairList.Repair(p):Heal(p)))Works.Warn("维修未完成：检查脱战时间、生质与机械体能量。");}
            else if(Works.Fuel(pawn.Map,1)){if(t is VexCocoon c)c.Nurse();else {t.HitPoints=Math.Min(t.MaxHitPoints,t.HitPoints+20);pawn.Map.listerBuildingsRepairable.Notify_BuildingRepaired((Building)t);}}
        });
    }
}
