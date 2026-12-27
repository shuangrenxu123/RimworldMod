using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld;
using Verse;
using static NullIE.VexDefs;
namespace NullIE;

public sealed class VexLedger : GameComponent
{
    public VexLedger(Game game) { }
    private List<Pawn> members=new();
    private List<ThingDef> samples=new();
    private readonly HashSet<VexCocoon> embryos=new();
    private readonly HashSet<VexNode> nodes=new();
    internal void Track(Pawn p){if(p.Faction==Faction.OfPlayer && !p.Dead && !members.Contains(p))members.Add(p);}
    internal void Forget(Pawn p)=>members.Remove(p);
    internal void Track(VexCocoon c,bool add){if(add)embryos.Add(c);else embryos.Remove(c);}
    internal void Track(VexNode n,bool add){if(add)nodes.Add(n);else nodes.Remove(n);}
    internal void RemoveMap(Map map){embryos.RemoveWhere(c=>!c.Spawned || c.Map==map);nodes.RemoveWhere(n=>!n.parent.Spawned || n.parent.Map==map);}
    internal void Sample(ThingDef d){if(!samples.Contains(d))samples.Add(d);Messages.Message("结构信息已归档："+d.label,MessageTypeDefOf.PositiveEvent,false);}
    internal bool Knows(ThingDef d)=>samples.Contains(d);
    internal string Archive=>string.Join("、",samples.Where(d=>d!=null).Select(d=>d.label));
    private void Clean()=>members.RemoveAll(p=>{if(p==null || p.Destroyed || p.Dead)return true;if(p.Faction==Faction.OfPlayer)return false;p.TryGetComp<VexBody>()?.ForgetRegistration();return true;});
    internal int Load {get{Clean();int used=0;foreach(var p in members)used+=p.TryGetComp<VexBody>()?.Load??0;foreach(var c in embryos)if(Works.Owned(c))used+=c.Load;return used;}}
    internal int Capacity {get{int total=0;foreach(var node in nodes)total+=node.Capacity;return total;}}
    internal bool Allows(int extra)=>Load+extra<=Capacity;
    internal static int Tier(int used,int cap)=>used>cap*2?4:used*2>cap*3?3:used*5>cap*6?2:used>cap?1:0;
    internal int Stress=>Tier(Load,Capacity);
    internal int LastStress { get; private set; }
    public override void ExposeData(){
        if(Scribe.mode==LoadSaveMode.Saving)Clean();
        Scribe_Collections.Look(ref members,"vexMembers",LookMode.Reference);
        Scribe_Collections.Look(ref samples,"vexSamples",LookMode.Def);
        if(Scribe.mode==LoadSaveMode.PostLoadInit){members??=new();samples??=new();samples.RemoveAll(d=>d==null);}
    }
    public override void FinalizeInit(){Clean();foreach(var map in Find.Maps)foreach(var p in map.mapPawns.AllPawnsSpawned)if(p.TryGetComp<VexBody>() is {Load:>0})Track(p);LastStress=Stress;}
    public override void GameComponentTick(){
        if(Works.Now%2500!=0 || members.Count==0)return;
        int tier=LastStress=Stress;
        for(int i=members.Count-1;i>=0;i--){var p=members[i];if(p.Spawned)p.TryGetComp<VexBody>()?.Maintain(tier);}
    }
}

public sealed class VexMapCleanup : MapComponent
{
    public VexMapCleanup(Map map):base(map){}
    public override void MapRemoved()=>Works.Net.RemoveMap(map);
}

public sealed class VexNodeProps:CompProperties
{
    public int capacity,upgrade,buffer;
    public VexNodeProps()=>compClass=typeof(VexNode);
}
public sealed class VexNode:ThingComp
{
    private int lastPower=-60000;
    private VexNodeProps P=>(VexNodeProps)props;
    private CompPowerTrader grid;
    private ThingComp upstream;
    private System.Reflection.FieldInfo expansion;
    public override void PostSpawnSetup(bool respawningAfterLoad){
        grid=parent.GetComp<CompPowerTrader>();
        if(P.upgrade>0){upstream=parent.AllComps.FirstOrDefault(c=>c.GetType().FullName=="VFEInsectoids.CompHive");expansion=upstream?.GetType().GetField("additionalCapacity");}
        Works.Net.Track(this,true);
    }
    public override void PostDeSpawn(Map map,DestroyMode mode)=>Works.Net.Track(this,false);
    public override void PostExposeData()=>Scribe_Values.Look(ref lastPower,"vexLastPower",-60000);
    public override void CompTickRare(){if(grid?.PowerOn==true)lastPower=Works.Now;}
    internal int Capacity=>!Works.Owned(parent) || grid!=null && !grid.PowerOn && Works.Now-lastPower>P.buffer?0:ColonySettings.Active.NodeCapacity(P.capacity+(expansion?.GetValue(upstream) is int n ? n*P.upgrade:0));
    public override string CompInspectStringExtra()=>Works.Owned(parent)?$"共生负载：{Works.Net.Load}/{Works.Net.Capacity}（本节点 +{Capacity}）":null;
}

public sealed class VexCocoon : Building
{
    private VexProcessor nest;
    private VexRoute route;
    private int total,progress,catalysts,nursed;
    internal bool CanNurse=>Bound && !done && !paused && progress<total && nursed<3;
    internal void Nurse(){if(CanNurse){Advance(total/50);nursed++;}}
    private bool paused,done;
    private string Phase => total<=0 ? null : progress>=total*.8f ? "Hatch" : progress>=total*.4f ? "Connect" : null;
    public override Graphic Graphic => Phase is string suffix ? Works.Variant(base.Graphic,suffix) : base.Graphic;
    private void Advance(int ticks){
        var before=Phase;
        progress=Math.Min(total,progress+ticks);
        if(Spawned && before!=Phase)DirtyMapMesh(Map);
    }
    internal int Load=>done?0:route?.load??0;
    internal void Init(VexProcessor station,VexRoute r,int ticks){nest=station;route=r;total=ticks;SetFactionDirect(station.Faction);}
    public override void SpawnSetup(Map map,bool respawningAfterLoad){base.SpawnSetup(map,respawningAfterLoad);Works.Net.Track(this,true);}
    public override void DeSpawn(DestroyMode mode=DestroyMode.Vanish){Works.Net.Track(this,false);base.DeSpawn(mode);}
    public override void ExposeData(){base.ExposeData();Scribe_References.Look(ref nest,"vexStation");Scribe_Defs.Look(ref route,"vexRoute");Scribe_Values.Look(ref total,"vexTotal");Scribe_Values.Look(ref progress,"vexProgress");Scribe_Values.Look(ref nursed,"vexNursed");Scribe_Values.Look(ref catalysts,"vexCatalysts");Scribe_Values.Look(ref paused,"vexPause");Scribe_Values.Look(ref done,"vexDone");}
    private bool Bound=>Works.Owned(nest) && Works.Local(this,nest,12);
    internal bool CanBoost=>Works.Owned(this) && Bound && !done && !paused && catalysts<3 && progress<total;
    internal void Boost(){if(CanBoost){catalysts++;Advance(total/10);}}
    public override void TickRare(){
        base.TickRare();if(!Works.Owned(this) || !Bound || paused || done || route==null || total<=0)return;
        Advance(250);if(progress<total)return;
        var cell=VexNursery.Exit(this);if(!cell.IsValid)return;
        var p=VexNursery.Adult(route.output,Faction);done=true;GenSpawn.Spawn(p,cell,Map);Destroy();
    }
    public override IEnumerable<Gizmo> GetGizmos(){foreach(var g in base.GetGizmos())yield return g;
        if(!Works.Owned(this))yield break;
        yield return Works.Button(paused?"恢复孵化":"暂停孵化","暂停仍占用负载。",()=>paused=!paused,paused?"Restart":"Stalled");
        if(!Bound)yield return Works.Button("重新连接","选择十二格内可见的己方机械分解巢。保留原有进度，已暂停的茧仍需手动恢复。",()=>Find.Targeter.BeginTargeting(new TargetingParameters{canTargetBuildings=true,validator=t=>t.Thing is VexProcessor s && Works.Owned(s) && Works.Local(this,s,12)},t=>nest=t.Thing as VexProcessor),"Load");}
    public override string GetInspectString(){
        var f=progress/(float)Math.Max(1,total);
        var state=!Bound?"等待连接":paused?"暂停":f>=1?"等待空位":f>=.8f?"复苏":f>=.6f?"重构":f>=.4f?"连接":f>=.2f?"侵蚀":"植入";
        var hint=!Bound?"请重新连接十二格内可见的机械分解巢。":paused?"已暂停，仍占用负载。":f>=1?"请清出相邻、可见且无火的落脚点。":"剩余时间："+(total-progress).ToStringTicksToPeriod();
        return (base.GetInspectString()+$"\n{route?.output.label}：{state} {f:P1}\n护理 {nursed}/3　催化 {catalysts}/3　负载 {Load}\n{hint}").Trim();
    }
}

public sealed partial class VexBody
{
    private float debt;
    private int missed,awakeUntil,catalystReady;
    private VexRoute route;
    private bool resolved;
    internal int Load {get{if(!resolved){route=VexRoute.For(Owner);resolved=true;}return (route?.load??0)+ExtraLoad;}}
    public override void PostSpawnSetup(bool respawningAfterLoad){if(born<0)born=Now;route=VexRoute.For(Owner);resolved=true;registered=false;if(!respawningAfterLoad && Load>0)Works.Net.Track(Owner);}
    public override void PrePreTraded(TradeAction action,Pawn negotiator,ITrader trader){registered=false;if(action==TradeAction.PlayerSells)Works.Net.Forget(Owner);}
    public override void Notify_Killed(Map prevMap,DamageInfo? dinfo=null){registered=false;Works.Net.Forget(Owner);RecordDeath(prevMap);}
    private void SaveNetwork(){Scribe_Values.Look(ref debt,"vexDebt");Scribe_Values.Look(ref missed,"vexMissed");Scribe_Values.Look(ref awakeUntil,"vexEmergency");Scribe_Values.Look(ref catalystReady,"vexCatalystReady");SaveModules();}
    private void Toggle(HediffDef def,bool on){var old=Get(Owner,def);if(on && old==null)Owner.health.AddHediff(def);else if(!on && old!=null)Owner.health.RemoveHediff(old);}
    internal void Maintain(int tier){
        debt+=((route?.upkeep??0)+ExtraLoad*.05f)*ColonySettings.Active.UpkeepFactor/24;
        int due=(int)Math.Floor(debt+.00001f);
        int fuel=Works.MaintenanceFuel(Owner.Map,due);
        (debt,missed)=Settle(debt,missed,due,fuel,Profile.rules);
        Toggle(NullIE_Vex_Strain,tier==2);Toggle(NullIE_Vex_Critical,tier>=3);Supply();UpdateModules(tier);
    }
    internal static (float balance,int hours) Settle(float balance,int hours,int due,int fuel,VexRules rules){
        balance=Math.Max(0,balance-Math.Min(due,fuel));
        int capped=Math.Min(hours,rules.sleepHours);
        return (balance,fuel>=Math.Max(1,due)?Math.Max(0,capped-rules.recoveryHours):Math.Min(rules.sleepHours,capped+1));
    }
    private int SupplyTier=>Now<awakeUntil?0:Profile.rules.SupplyTier(missed);
    private void Supply(){int tier=SupplyTier;Toggle(NullIE_Vex_Starved,tier==1);Toggle(NullIE_Vex_Slow,tier==2);Toggle(NullIE_Vex_Halt,tier==3);Toggle(NullIE_Vex_Sleep,tier==4);}
    private bool Offline=>missed>=Profile.rules.haltHours && Now>=awakeUntil;
    private Gizmo Catalyst(){var cmd=Works.Button("孵化催化","接触寄生茧，消耗 50 储能，推进总进度 10%。每茧最多三次，冷却 12 游戏小时。",()=>{
        bool Valid(VexCocoon c)=>Active && Power.pulse.research.IsFinished && energy>=50 && Now>=catalystReady && c is {CanBoost:true} && Works.Local(Owner,c,1.5f);
        Find.Targeter.BeginTargeting(new TargetingParameters{canTargetBuildings=true,validator=t=>Valid(t.Thing as VexCocoon)},t=>{if(t.Thing is VexCocoon c && Valid(c)){c.Boost();energy-=50;catalystReady=Now+30000;}});},"TransferPower");
        if(!Power.pulse.research.IsFinished || energy<50 || catalystReady>Now)cmd.Disable("需要生物能量调控、50 储能且冷却结束。");return cmd;}
}
