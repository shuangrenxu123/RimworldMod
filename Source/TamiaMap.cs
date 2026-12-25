using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using UnityEngine;
using static NullIE.TamiaDefs;
namespace NullIE;

public sealed class TamiaMap : MapComponent
{
    internal readonly List<Tamia> queens = new();
    private Dictionary<TamiaRole,TamiaPlan> defaults = new();
    private Dictionary<ThingDef,int> floors = new(), targets = new();
    private List<TamiaRole> paused = new();
    internal bool wild = true, algae = true, hay = true, crops, leather = true, insects = true, human, carrion = true;
    internal Area field;
    // 同图共用游标；大面积或不可达藻田不会让每只阳蜜虫从地图第一格重新枚举。
    private int seedCursor, refreshField;
    private Area cachedField;
    private readonly List<IntVec3> seedCells=new();
    internal IEnumerable<IntVec3> SeedCandidates()
    {
        if(field==null || field.TrueCount==0) yield break;
        int now=Find.TickManager.TicksGame;
        if(cachedField!=field || seedCells.Count!=field.TrueCount || now>=refreshField)
        {
            cachedField=field; refreshField=now+6000;
            seedCells.Clear(); seedCells.AddRange(field.ActiveCells);
        }
        int remaining=Math.Min(64,seedCells.Count);
        while(remaining-->0)
        {
            if(seedCursor>=seedCells.Count) seedCursor=0;
            yield return seedCells[seedCursor++];
        }
    }
    public TamiaMap(Map map) : base(map) { }
    public override void ExposeData()
    {
        Scribe_Collections.Look(ref defaults,"tamPlans",LookMode.Value,LookMode.Def);
        Scribe_Collections.Look(ref floors,"tamFloors",LookMode.Def,LookMode.Value);
        Scribe_Collections.Look(ref targets,"tamTargets",LookMode.Def,LookMode.Value);
        Scribe_Collections.Look(ref paused,"tamPaused",LookMode.Value);
        Scribe_Values.Look(ref wild,"tamWild",true); Scribe_Values.Look(ref algae,"tamAlgae",true);
        Scribe_Values.Look(ref hay,"tamHay",true); Scribe_Values.Look(ref crops,"tamCrops");
        Scribe_Values.Look(ref leather,"tamLeather",true); Scribe_Values.Look(ref insects,"tamInsects",true);
        Scribe_Values.Look(ref human,"tamHuman"); Scribe_Values.Look(ref carrion,"tamCarrion",true);
        Scribe_References.Look(ref field,"tamField");
        defaults ??= new(); floors ??= new(); targets ??= new(); paused ??= new();
    }
    internal void Register(Tamia q) { if (!queens.Contains(q)) queens.Add(q); }
    internal TamiaMode Influence(IntVec3 pos)
    {
        int best = 401; TamiaMode mode = TamiaMode.Natural;
        foreach (var q in queens)
        {
            if (!q.Owned || q.P.Downed || q.mode == TamiaMode.Natural || q.P.Map != map) continue;
            var d = q.P.Position - pos;
            if (!TamiaMath.Near(d.x,d.z,best)) continue;
            best = d.LengthHorizontalSquared; mode = q.mode;
        }
        return mode;
    }
    internal TamiaPlan Default(TamiaRole role)
    {
        if (!defaults.TryGetValue(role,out var plan) || plan == null)
            defaults[role] = plan = DefDatabase<TamiaPlan>.AllDefsListForReading.First(r=>r.role==role);
        return plan;
    }
    internal bool Paused(TamiaRole role) => paused.Contains(role);
    internal bool Full(ThingDef product) => product!=null && targets.TryGetValue(product,out int n) && n>0 && map.resourceCounter.GetCount(product)>=n;
    internal int Floor(ThingDef d) => floors.GetValueOrDefault(d);
    // 结算才对有保留量的原料复查真实堆数，避免同一资源计数刷新周期内重复支取。
    internal int Available(ThingDef d)
    {
        int n=0;
        foreach (var t in map.listerThings.ThingsOfDef(d)) if (t.IsInAnyStorage() && !t.IsForbidden(Faction.OfPlayer)) n+=t.stackCount;
        return n;
    }
    internal static Command_Action Button(string label,string tip,Action act) => new() {defaultLabel=label,defaultDesc=tip,icon=TexCommand.GatherSpotActive,action=act};
    internal static void Menu(IEnumerable<FloatMenuOption> list) => Find.WindowStack.Add(new FloatMenu(list.ToList()));
    internal static void Choose(TamiaRole role, Action<TamiaPlan> set, bool personal)
    {
        var opts=new List<FloatMenuOption>();
        if (personal) opts.Add(new("跟随共生巢",()=>set(null)));
        foreach(var r in DefDatabase<TamiaPlan>.AllDefsListForReading.Where(r=>r.role==role))
            opts.Add(new(r.Info+(r.research.IsFinished?"":"（需要"+r.research.label+"）"), r.research.IsFinished?()=>set(r):null));
        Menu(opts);
    }
    internal IEnumerable<Gizmo> Controls()
    {
        yield return Button("生产总览","查看本地图成年塔米亚的生产状态。点击刷新可重新统计。",()=>Find.WindowStack.Add(new TamiaOverview(map)));
        string[] names=["阳蜜虫","纺腐虫","铸甲虫","女王"];
        foreach(var role in Enum.GetValues<TamiaRole>())
        {
            var r=Default(role);
            yield return Button(names[(int)role]+"："+(Paused(role)?"已暂停":r.label),r.Info+"。同地图共用计划，已投入原料的批次先做完。",()=>{
                var options=new List<FloatMenuOption>{new(Paused(role)?"恢复生产":"暂停生产",()=>{if(!paused.Remove(role))paused.Add(role);}),new("选择下一批配方",()=>Choose(role,p=>defaults[role]=p,false))};
                if(r.product!=null) options.Add(new("目标库存："+targets.GetValueOrDefault(r.product)+"（0为不限）",()=>Amounts(targets,r.product)));
                if(r.stone) options.Add(new("各岩种石砖目标库存",()=>Menu(DefDatabase<ThingDef>.AllDefsListForReading.Where(d=>d.IsWithinCategory(ThingCategoryDefOf.StoneBlocks)).Select(d=>new FloatMenuOption(d.label+"："+targets.GetValueOrDefault(d),()=>Amounts(targets,d))))));
                Menu(options);
            });
        }
        yield return Button("允许原料","只影响生产取料。人类遗体默认禁用；不取用己方遗体或机械残骸。",()=>{
            FloatMenuOption Toggle(string s,bool b,Action action)=>new((b?"✓ ":"— ")+s,action);
            Menu([Toggle("太阳藻",algae,()=>algae=!algae),Toggle("野生草木",wild,()=>wild=!wild),Toggle("干草酿蜜",hay,()=>hay=!hay),Toggle("稻米、玉米与土豆",crops,()=>crops=!crops),Toggle("腐烂动物尸体",carrion,()=>carrion=!carrion),Toggle("虫尸",insects,()=>insects=!insects),Toggle("腐烂的人类遗体",human,()=>human=!human),Toggle("普通皮革",leather,()=>leather=!leather)]);
        });
        yield return Button("原料保留量","所有共生巢共享库存下限，按仓库内可用数量结算。",()=>Menu(DefDatabase<TamiaPlan>.AllDefsListForReading.SelectMany(r=>r.needs).Select(n=>n.item).Where(d=>d!=null).Concat([RawRice,RawCorn,ThingDefOf.RawPotatoes,ThingDefOf.Leather_Plain]).Distinct().Select(d=>new FloatMenuOption(d.label+"："+Floor(d),()=>Amounts(floors,d)))));
        yield return Button("藻田："+(field?.Label??"未划定"),"先在区域管理中划出一块允许区。阳蜜虫会在其中空闲的沙地和沙砾地上补种。",()=>Menu(map.areaManager.AllAreas.OfType<Area_Allowed>().Select(z=>new FloatMenuOption(z.Label,()=>field=z)).Prepend(new("停止补种",()=>field=null))));
    }
    private static void Amounts(Dictionary<ThingDef,int> dict,ThingDef d)=>Find.WindowStack.Add(new TamiaAmount(d.label,dict.GetValueOrDefault(d),n=>dict[d]=n));
}
public sealed class TamiaNestProps : CompProperties { public TamiaNestProps()=>compClass=typeof(TamiaNest); }
public sealed class TamiaNest : ThingComp
{
    public override IEnumerable<Gizmo> CompGetGizmosExtra() => parent.Faction==Faction.OfPlayer && parent.Spawned ? parent.Map.GetComponent<TamiaMap>().Controls() : [];
    public override void CompTick()
    {
        if(!parent.Spawned || !parent.IsHashIntervalTick(250) || parent.Faction!=Faction.OfPlayer || parent.Map.GetComponent<TamiaMap>().Influence(parent.Position)!=TamiaMode.Brood) return;
        var hive=parent.TryGetComp<CompSpawnerPawn>(); int now=Find.TickManager.TicksGame;
        if(hive!=null && hive.nextPawnSpawnTick>now) hive.nextPawnSpawnTick=Math.Max(now,hive.nextPawnSpawnTick-75);
    }
}
