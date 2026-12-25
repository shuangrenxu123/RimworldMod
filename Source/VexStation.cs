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
    public override string GetInspectString(){
        string info;
        if(Archive){
            var known=Works.Net.Archive;
            info=string.IsNullOrEmpty(known)?"暂无记录。可在机械分解巢精密提取结构样本。":"已解析："+known;
        }else if(patient==null)info="等待指定八格内可见、未征召的成年维克萨。";
        else{
            var task=organ!=null?(remove?"拆除并销毁":"安装")+organ.label:limb!=null?"重建"+limb.Label:"修补外壳";
            info=$"{patient.LabelShort} · {task} · 剩余 {remaining/2500f:0.0} 小时";
            if(!Local(patient))info+="\n暂停：解除征召，让目标恢复正常并回到八格内的视线范围。";
            else if(!VexMend.Quiet(patient))info+="\n暂停：请让目标脱离战斗，停止攻击并避免受伤满一分钟。";
            else if(!remove && Works.Net.Stress>=(Clinic?3:1))info+="\n暂停：请恢复神经节点供电或增加共生负载容量。";
            else if(remaining==0 && !remove)info+=Clinic?"\n维修尚未完成。请检查伤势和本地图共生巢内的机械生质储备。":"\n改造尚未完成。请检查蛹室八格内的散装材料是否可见、可达、已解禁且无人预留。";
        }
        return (base.GetInspectString()+"\n"+info).Trim();
    }
    public override IEnumerable<Gizmo> GetGizmos(){
        foreach(var g in base.GetGizmos())yield return g;
        if(!Works.Owned(this))yield break;
        if(Archive){
            foreach(var exchange in DefDatabase<VexExchange>.AllDefsListForReading)
                foreach(var action in exchange.Actions(this))yield return action;
            yield break;
        }
        if(patient!=null){yield return Works.Button("取消处理","放弃当前进度。只有完成操作才会消耗材料或销毁拆下的器官。",Reset);yield break;}
        var help=Clinic?"维修消耗同一地图共生巢内的机械生质。只能修补非永久性外伤或重建缺失的外部部位。":"安装所需的散装材料放在蛹室八格内。悬停查看器官效果，拆除会销毁器官。";
        yield return Works.Button(Clinic?"指定维修":"指定改造","指定八格内可见、未征召的成年维克萨。可用活动区让它留在附近。"+help,()=>Find.Targeter.BeginTargeting(new TargetingParameters{canTargetAnimals=true,canTargetPawns=true,validator=t=>t.Thing is Pawn p && Local(p)},t=>Select(t.Pawn)),Clinic?"Repair":"Upgrade");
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
                var help=$"{m.effect.description}\n\n安装部位：{m.part.label}　机械化：+{m.ratio*100:0.#} 个百分点\n研究：{m.research.label}　结构样本：{m.sample.label}";
                if(b.Installed(m)){
                    list.Add(new FloatMenuOption("拆除并销毁："+m.label,()=>Begin(2500,m,true),Works.Icon(m.icon),UnityEngine.Color.white)
                        {tooltip=help+"\n拆除耗时 1 小时，不返还器官或材料。"});
                    continue;
                }
                string title=$"{m.label} · {m.slots} 槽 / {m.cost} 生质 / {m.components} 工业件 / {m.days} 天 / +{m.load} 负载";
                if(!Works.Net.Knows(m.sample))title+="（需解析"+m.sample.label+"）";
                if(!m.research.IsFinished)title+="（需研究"+m.research.label+"）";
                list.Add(new FloatMenuOption(title,b.CanFit(m)?()=>Begin(m.days*60000,m):null,Works.Icon(m.icon),UnityEngine.Color.white)
                    {tooltip=help+"\n同类部位只能装一件。请确认部位完好、槽位与共生负载充足。"});
            }
            if(NullIE_Vex_Memory.IsFinished && b.MemoryFree){
                foreach(var core in Map.listerThings.ThingsOfDef(NullIE_Vex_MemoryCore).OfType<VexMemory>().Where(x=>x.Readable && Works.Free(x) && Works.Local(this,x)))
                    list.Add(new FloatMenuOption("继承："+core.data.Summary,()=>{if(Local(p) && !Busy(p) && b.MemoryFree && core.Readable && Works.Free(core) && Works.Local(this,core))b.Inherit(core);},Works.Icon("TransferMemory"),UnityEngine.Color.white)
                        {tooltip="立即消耗这枚核心，继承服役记录和战斗经验。每只共生体只能继承一次，不会继承前任的器官。"});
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
