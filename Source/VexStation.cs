using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using static NullIE.VexDefs;

namespace NullIE;

// A station keeps a reference, never a second copy of the pawn. Work pauses outside the service area.
public sealed class VexStation : Building
{
    private Pawn patient;
    private VexModule organ;
    private BodyPartRecord limb;
    private int remaining;
    private bool remove;
    private bool Clinic=>def==NullIE_Vex_Clinic;
    private bool Archive=>def==NullIE_Vex_Archive;
    private bool Local(Pawn p)=>Works.Owned(this) && Works.Owned(p) && !p.Dead && !p.InMentalState && !p.Drafted && Works.Local(this,p) && p.TryGetComp<VexBody>() is {Candidate:true} && !Works.Protected(p);
    private bool Busy(Pawn p)=>new[]{NullIE_Vex_Clinic,NullIE_Vex_Chamber}.Any(d=>Map.listerThings.ThingsOfDef(d).Any(t=>t is VexStation s && s.patient==p));
    public override void ExposeData(){base.ExposeData();Scribe_References.Look(ref patient,"patient");Scribe_Defs.Look(ref organ,"organ");Scribe_BodyParts.Look(ref limb,"limb",null);Scribe_Values.Look(ref remaining,"remaining");Scribe_Values.Look(ref remove,"remove");}
    public override string GetInspectString(){string info=Archive?"已解析："+Works.Net.Archive:patient==null?"等待指定八格内同族":$"{patient.LabelShort} · {organ?.label??limb?.Label??"结构维修"} · 剩余 {remaining/2500f:0.0} 小时\n离开八格、战斗、缺料或超载时暂停。";return (base.GetInspectString()+"\n"+info).Trim();}
    public override IEnumerable<Gizmo> GetGizmos(){
        foreach(var g in base.GetGizmos())yield return g;
        if(!Works.Owned(this))yield break;
        if(Archive){
            foreach(var exchange in DefDatabase<VexExchange>.AllDefsListForReading)
                foreach(var action in exchange.Actions(this))yield return action;
            yield break;
        }
        if(patient!=null){yield return Works.Button("取消处理","仅在完成时扣料。",Reset);yield break;}
        yield return Works.Button(Clinic?"指定维修":"指定改造","指定八格内的成年虫。请用活动区让它留在设施附近。",()=>Find.Targeter.BeginTargeting(new TargetingParameters{canTargetAnimals=true,canTargetPawns=true,validator=t=>t.Thing is Pawn p && Local(p)},t=>Select(t.Pawn)),Clinic?"Repair":"Upgrade");
    }
    private void Reset(){patient=null;organ=null;limb=null;remaining=0;remove=false;}
    private void Select(Pawn p){
        if(!Local(p) || patient!=null || Busy(p)){Works.Warn("目标已占用或离开范围。");return;}
        var b=p.GetComp<VexBody>();var list=new List<FloatMenuOption>();
        void Begin(int ticks,VexModule m=null,bool uninstall=false,BodyPartRecord part=null){if(!Local(p) || patient!=null || Busy(p))return;patient=p;remaining=ticks;organ=m;limb=part;remove=uninstall;}
        if(Clinic){
            if(VexMend.Wound(p)!=null)list.Add(new FloatMenuOption("修补外壳（1 生质 / 最多 10 点）",()=>Begin(1250)));
            foreach(var missing in p.health.hediffSet.GetMissingPartsCommonAncestors().Where(x=>x.Part.depth==BodyPartDepth.Outside && x.Part.parent!=null)){
                var part=missing.Part;list.Add(new FloatMenuOption("重建"+part.Label+"（20 生质，8 小时）",()=>Begin(20000,part:part)));}
        }else{
            foreach(var m in DefDatabase<VexModule>.AllDefsListForReading){
                if(b.Installed(m)){list.Add(new FloatMenuOption("拆除并销毁："+m.label,()=>Begin(2500,m,true),Works.Icon(m.icon),UnityEngine.Color.white));continue;}
                string title=$"{m.label} · {m.slots} 槽 / {m.cost} 生质 / {m.components} 工业件 / {m.days} 天 / +{m.load} 负载";
                if(!Works.Net.Knows(m.sample))title+="（需解析"+m.sample.label+"）";
                list.Add(new FloatMenuOption(title,b.CanFit(m)?()=>Begin(m.days*60000,m):null,Works.Icon(m.icon),UnityEngine.Color.white));
            }
            if(NullIE_Vex_Memory.IsFinished && b.MemoryFree){
                foreach(var core in Map.listerThings.ThingsOfDef(NullIE_Vex_MemoryCore).OfType<VexMemory>().Where(x=>x.Readable && Works.Free(x) && Works.Local(this,x)))
                    list.Add(new FloatMenuOption("继承："+core.data.Summary,()=>{if(Local(p) && !Busy(p) && b.MemoryFree && core.Readable && Works.Free(core) && Works.Local(this,core))b.Inherit(core);},Works.Icon("TransferMemory"),UnityEngine.Color.white));
            }
        }
        if(list.Count>0)Find.WindowStack.Add(new FloatMenu(list));else Works.Warn("没有符合条件的维修项目。");
    }
    public override void TickRare(){
        base.TickRare();if(patient==null || patient.Dead || patient.Destroyed || patient.Faction!=Faction.OfPlayer){if(remaining>0)Reset();return;}
        if(!Local(patient) || !VexMend.Quiet(patient) || (!remove && Works.Net.Stress>=(Clinic?3:1)))return;
        remaining=Math.Max(0,remaining-(Clinic?250:Works.Boost(this)?300:250));if(remaining>0)return;
        var b=patient.GetComp<VexBody>();
        if(Clinic){
            if(limb!=null){if(!patient.health.hediffSet.PartIsMissing(limb)){Reset();return;}if(!Works.Fuel(Map,20))return;patient.health.RestorePart(limb);}
            else if(VexMend.Wound(patient)!=null && !VexMend.Heal(patient))return;
        }else if(organ!=null){
            if(remove? !b.Installed(organ):!b.CanFit(organ)){Reset();return;}
            if(!remove && !Works.Pay(this,organ.cost,organ.components,0,false,true))return;
            b.Change(organ,remove);
        }
        Reset();
    }
}
