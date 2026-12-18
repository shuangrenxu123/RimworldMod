using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Xml.Linq;

var root = Path.GetFullPath(args.ElementAtOrDefault(0) ?? ".");
var game = args.ElementAtOrDefault(1) ?? @"E:\SteamLibrary\steamapps\common\RimWorld";
var workshop = args.ElementAtOrDefault(2) ?? @"E:\SteamLibrary\steamapps\workshop\content\294100";
string[] paths = [game, Path.Combine(root,"1.7/Assemblies"), .. new[]{"3309003431","2023507013","2009463077"}.Select(id=>Path.Combine(workshop,id,"1.7/Assemblies"))];
AssemblyLoadContext.Default.Resolving += (ctx,n) => paths.Select(p=>Path.Combine(p,n.Name+".dll")).Where(File.Exists).Select(ctx.LoadFromAssemblyPath).FirstOrDefault();
var assemblies = new[]{"Assembly-CSharp","UnityStubs","VFEInsectoids","MVCF","VEF","NullIE"}.Select(Assembly.Load).ToArray();
Type Find(string n) => assemblies.SelectMany(a=>new[]{"","Verse.","RimWorld.","Verse.AI.","Verse.AI.Group.","RimWorld.Planet."}.Select(ns=>a.GetType(ns+n))).FirstOrDefault(t=>t!=null) ?? throw new Exception("找不到类型 "+n);
const BindingFlags all=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
object Blank(string n)=>RuntimeHelpers.GetUninitializedObject(Find(n));
FieldInfo Field(Type t,string name) => t.GetField(name,all) ?? throw new Exception("找不到字段 "+t.Name+"."+name);
var raceType=Find("RaceProperties");
var flesh=Field(raceType,"fleshType");
var mech=Blank("FleshTypeDef");Field(Find("FleshTypeDefOf"),"Mechanoid").SetValue(null,mech);
object PawnWith(object fleshType){
    var race=Blank("RaceProperties");flesh.SetValue(race,fleshType);
    var def=Blank("ThingDef");Field(def.GetType(),"race").SetValue(def,race);
    var pawn=Blank("Pawn");Field(pawn.GetType(),"def").SetValue(pawn,def);return pawn;
}
var rule=Find("NullIE.ArcInjury").GetMethod("AdjustForTarget",all);
var di=Find("DamageInfo");var amount=di.GetProperty("Amount");
foreach(float baseHit in new[]{8f,12f}){
    var hit=Activator.CreateInstance(di);di.GetMethod("SetAmount").Invoke(hit,[baseHit]);
    foreach(var (target,factor) in new[]{(PawnWith(mech),1.5f),(PawnWith(Blank("FleshTypeDef")),1f),(Blank("Building"),1f)}){
        var result=rule.Invoke(null,[hit,target]);
        if(!Equals(amount.GetValue(result),baseHit*factor)||!Equals(amount.GetValue(hit),baseHit))throw new Exception("电棘倍率不符");
    }
}
Console.WriteLine("实际 1.7 DamageInfo 验证通过，机械体、非机械体和建筑两组输入共六例。");
var docs=Directory.GetFiles(Path.Combine(root,"1.7/Defs"),"*.xml").Select(XDocument.Load).ToArray();
var strictTags=new HashSet<string>{"workerClass","compClass","verbClass","thingClass","graphicClass","placeWorker","lordJob"};
foreach(var node in docs.SelectMany(d=>d.Root.Elements())){
    var type=Find(node.Name.LocalName);
    foreach(var el in node.Elements()) Field(type,el.Name.LocalName);
    foreach(var e in node.Descendants()){
        if(e.Attribute("Class") is {} cls) Find(cls.Value);
        if(strictTags.Contains(e.Name.LocalName)||e.Parent.Name=="placeWorkers") Find(e.Value);
        if(e.Name=="projectile") foreach(var prop in e.Elements()) Field(Find("ProjectileProperties"),prop.Name.LocalName);
        if(e.Parent?.Name=="verbs" && e.Name=="li") foreach(var prop in e.Elements()) Field(Find("VerbProperties"),prop.Name.LocalName);
        if(e.Name=="race" && e.HasElements)foreach(var prop in e.Elements())Field(raceType,prop.Name.LocalName);
    }
}
Console.WriteLine("基础 Def 字段、组件类型、种族字段、投射物字段与远程攻击字段核对通过。");
var warcasket = Path.Combine(game,"Mods/HiveWarcasket/1.7/Assemblies/HiveWarcasket.dll");
if (File.Exists(warcasket))
{
    // 离线探针的游戏配置与玩家目录完全隔离。
    var scratch = Directory.CreateDirectory(Path.Combine(root,"Tests/Engine/obj/ProbeData")).FullName;
    Directory.CreateDirectory(Path.Combine(scratch,"Config"));
    Directory.CreateDirectory(Path.Combine(scratch,"Mods"));
    File.WriteAllText(Path.Combine(scratch,"Config/ModsConfig.xml"),"<ModsConfigData><version>1.7.5028</version><activeMods><li>ludeon.rimworld</li></activeMods><knownExpansions/></ModsConfigData>");
    Field(Find("GenFilePaths"),"saveDataPath").SetValue(null,scratch);
    Field(Find("GenFilePaths"),"modsFolderPath").SetValue(null,Path.Combine(scratch,"Mods"));
    Field(Find("GenFilePaths"),"officialModsFolderPath").SetValue(null,Path.Combine(game,"Data"));
    var prefs=Field(Find("Prefs"),"data"); prefs.SetValue(null, RuntimeHelpers.GetUninitializedObject(prefs.FieldType));
    var tests = AssemblyLoadContext.Default.LoadFromAssemblyPath(warcasket)
        .GetType("HiveWarcasket.HiveInsects",true).GetMethod("IsInsect",all);
    var insect = Blank("FleshTypeDef");
    Field(insect.GetType(),"isOrganic").SetValue(insect,true);
    Field(Find("FleshTypeDefOf"),"Insectoid").SetValue(null,insect);
    var upstream = XDocument.Load(Path.Combine(workshop,"3309003431/1.7/Defs/ThingDefs_Races/Races_Bases.xml"));
    if (!upstream.Root.Elements().Any(n=>(string)n.Attribute("Name")=="VFEI2_BaseInsect" && (string)n.Element("race")?.Element("fleshType")=="Insectoid"))
        throw new Exception("上游虫族基类已变化");
    foreach(var e in docs.SelectMany(d=>d.Root.Elements("ThingDef")).Where(d=>d.Element("race")!=null))
    {
        if ((string)e.Attribute("ParentName")!="VFEI2_BaseInsect" || e.Element("race").Element("fleshType")!=null)
            throw new Exception("种族继承异常");
        var rp=Blank("RaceProperties");flesh.SetValue(rp,insect);
        if(!(bool)tests.Invoke(null,[rp])) throw new Exception("战棺无法识别本族");
    }
    Console.WriteLine("四种虫的继承与本地虫巢战棺 IsInsect 判定通过。");
}
