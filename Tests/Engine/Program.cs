using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Xml.Linq;

var root = Path.GetFullPath(args.ElementAtOrDefault(0) ?? ".");
var game = args.ElementAtOrDefault(1) ?? @"E:\SteamLibrary\steamapps\common\RimWorld";
var workshop = args.ElementAtOrDefault(2) ?? @"E:\SteamLibrary\steamapps\workshop\content\294100";
var modAssemblies = Path.GetFullPath(args.ElementAtOrDefault(4) ?? Path.Combine(root,"1.7/Assemblies"));
string[] paths = [game, modAssemblies, .. new[]{"3309003431","2023507013","2009463077"}.Select(id=>Path.Combine(workshop,id,"1.7/Assemblies"))];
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
var optional=Directory.GetFiles(Path.Combine(root,"Compat"),"Vex*.xml",SearchOption.AllDirectories).Select(XDocument.Load);
var refs=Find("NullIE.VexBody").Assembly.GetReferencedAssemblies().Select(a=>a.Name).ToArray();
Console.WriteLine("NullIE 引用："+string.Join(", ",refs));
if(refs.Any(n=>!n.StartsWith("System.") && n is not ("Assembly-CSharp" or "UnityStubs" or "0Harmony" or "netstandard"))) throw new Exception("检查额外程序集依赖");
foreach(var node in docs.Concat(optional).SelectMany(d=>d.Root.Elements())){
    var type=Find(node.Name.LocalName);
    foreach(var el in node.Elements()) Field(type,el.Name.LocalName);
    foreach(var e in node.Descendants()){
        if(e.Attribute("Class") is {} cls) {
            var clsType = Find(cls.Value);
            if(cls.Value is "NullIE.VexPhysiology" or "HediffCompProperties_Invisibility" or "HediffCompProperties_Disappears" or "NullIE.VexQueenProps" or "NullIE.VexNurseryProps" or "CompProperties_Refuelable" or "CompProperties_Power" or "VFEInsectoids.CompProperties_Hive" or "NullIE.VexNodeProps" or "NullIE.VexSiteEventData" or "CompProperties_ProjectileInterceptor")
                foreach(var prop in e.Elements()) Field(clsType,prop.Name.LocalName);
        }
        if(e.Name.LocalName is "overdrive" or "restart" or "pulse" or "sprint" || e.Parent?.Name=="bands") {
            var dataType=Find(e.Name=="sprint" ? "NullIE.VexSprint" : e.Parent?.Name=="bands" ? "NullIE.EmpBand" : "NullIE.VexSkill");
            foreach(var prop in e.Elements()) Field(dataType,prop.Name.LocalName);
        }
        if(strictTags.Contains(e.Name.LocalName)||e.Parent.Name=="placeWorkers") Find(e.Value);
        if(e.Name=="building") foreach(var prop in e.Elements()) Field(Find("BuildingProperties"),prop.Name.LocalName);
        if(e.Parent?.Name=="options" && e.Parent.Parent?.Attribute("Class")?.Value=="NullIE.VexNurseryProps")
            foreach(var prop in e.Elements()) Field(Find("NullIE.VexIncubation"),prop.Name.LocalName);
        if(e.Name=="projectile") foreach(var prop in e.Elements()) Field(Find("ProjectileProperties"),prop.Name.LocalName);
        if(e.Parent?.Name=="verbs" && e.Name=="li") foreach(var prop in e.Elements()) Field(Find("VerbProperties"),prop.Name.LocalName);
        if(e.Name=="race" && e.HasElements)foreach(var prop in e.Elements())Field(raceType,prop.Name.LocalName);
    }
}
Console.WriteLine("基础 Def 字段、组件类型、种族字段、投射物字段与远程攻击字段核对通过。");
var systems = docs.SelectMany(d=>d.Root.Elements()).ToLookup(e=>e.Name.LocalName);
var power = Blank("NullIE.VexPower");
foreach(string key in new[]{"capacity","awakeRate","sleepRate"})
    Field(power.GetType(),key).SetValue(power,(float)systems["NullIE.VexPower"].Single().Element(key));
var charge=power.GetType().GetMethod("Recharge");
foreach(var (start,combat,sleep,expected) in new[]{(0f,false,false,3f),(0f,false,true,6f),(12f,true,true,12f),(99f,false,true,100f)})
    if(!Equals(charge.Invoke(power,[start,2500,combat,sleep]),expected))throw new Exception("蓄能结算异常");
var config=systems["NullIE.VexRules"].Single();
var rules=Blank("NullIE.VexRules");
Field(rules.GetType(),"appearanceThresholds").SetValue(rules,config.Element("appearanceThresholds").Elements().Select(e=>(float)e).ToList());
var bands=Field(rules.GetType(),"bands");
var levels=(System.Collections.IList)Activator.CreateInstance(bands.FieldType);
foreach(var item in config.Element("bands").Elements()){
    var band=Blank("NullIE.EmpBand");
    Field(band.GetType(),"threshold").SetValue(band,(float)item.Element("threshold"));
    levels.Add(band);
}
bands.SetValue(rules,levels);
foreach(var (value,stage,emp) in new[]{(0f,1,0),(.3f,2,0),(.4f,2,1),(.55f,3,1),(.65f,3,2),(.75f,3,3),(.8f,4,3),(1f,4,3)})
    if(!Equals(rules.GetType().GetMethod("Stage").Invoke(rules,[value]),stage) || rules.GetType().GetMethod("Response").Invoke(rules,[value])!=levels[emp])
        throw new Exception("维克萨机械化分档异常");
Console.WriteLine("维克萨程序集：储能 4 例、结构和 EMP 分档 8 例通过。");
XElement VexThing(string key)=>systems["ThingDef"].Single(e=>(string)e.Element("defName")=="NullIE_Vex_"+key);
var queenProps=Blank("NullIE.VexQueenProps");
var queenXml=VexThing("Queen").Descendants("li").Single(e=>(string)e.Attribute("Class")=="NullIE.VexQueenProps");
foreach(var key in new[]{"reclaimThreshold","repairThreshold","frenzyThreshold"})
    Field(queenProps.GetType(),key).SetValue(queenProps,(float)queenXml.Element(key));
foreach(var (health,phase) in new[]{(1f,1),(.751f,1),(.75f,2),(.501f,2),(.5f,3),(.251f,3),(.25f,4),(0f,4)})
    if(!Equals(queenProps.GetType().GetMethod("Phase").Invoke(queenProps,[health]),phase))throw new Exception("女王阶段错误");
var ammo=VexThing("Rail").Descendants("minimumFueledThreshold").Single();
var shotCost=(float)VexThing("RailGun").Descendants("consumeFuelPerShot").Single();
for(int load=1;load<=10;load++){
    float fuel=load;
    for(int i=0;i<5*load;i++){
        if(fuel<(float)ammo)throw new Exception("弹仓提前耗尽");
        fuel=Math.Max(0f,fuel-shotCost);
    }
    if(fuel>=(float)ammo || fuel/10f >= (float)ammo.Parent.Element("autoRefuelPercent"))throw new Exception("弹仓余量异常");
}
Console.WriteLine("女王阶段 8 例、弹仓单精度扣料模拟 10 例通过。");
var quote=Find("NullIE.VexRoute").GetMethod("Quote",all);
foreach(var (hp,cost,time) in new[]{(.3f,56,180000),(.499f,56,180000),(.5f,44,144000),(.699f,44,144000),(.7f,35,120000),(.899f,35,120000),(.9f,30,108000),(1f,30,108000)}){
    if(!Equals(quote.Invoke(null,[35,2,hp,false]),(cost,time)))throw new Exception("完整度报价");
    var discounted=hp>=.9f?27:hp>=.7f?32:hp>=.5f?40:51;
    if(!Equals(quote.Invoke(null,[35,2,hp,true]),(discounted,time)))throw new Exception("侵染折扣");
}
var tier=Find("NullIE.VexLedger").GetMethod("Tier",all);
foreach(var (used,cap,want) in new[]{(0,0,0),(1,0,4),(10,10,0),(11,10,1),(12,10,1),(13,10,2),(15,10,2),(16,10,3),(20,10,3),(21,10,4)})
    if(!Equals(tier.Invoke(null,[used,cap]),want))throw new Exception("负载分档");
var grave=Find("NullIE.VexFactoryLayout").GetMethod("GraveTier",all);
foreach(int ticks in new[]{-1,0,119999,120000,239999,240000,359999,360000,720000})
    if(!Equals(grave.Invoke(null,[ticks]),ticks<120000?0:ticks<240000?1:ticks<360000?2:3))throw new Exception("墓场分档");
var award=Find("NullIE.VexFactoryMachine").GetMethod("CanAward",all);
var modes=Enum.GetValues(Find("DestroyMode"));
foreach(var mode in modes)for(int bits=0;bits<16;bits++)
    if(!Equals(award.Invoke(null,[(bits&1)!=0,mode,(bits&2)!=0,(bits&4)!=0,(bits&8)!=0]),bits==1 && mode.ToString()=="KillFinalize"))throw new Exception("原初奖励");
Console.WriteLine($"报价 16、负载 10、墓场 9、原初奖励 {modes.Length*16} 例通过，含可选组件字段检查。");
var localHive = Path.Combine(game,"Mods/HiveWarcasket");
var stacks=Find("NullIE.VexSites").GetMethod("Stacks",BindingFlags.Static|BindingFlags.NonPublic);
foreach(int count in new[]{1,4,12,60}) foreach(int limit in new[]{1,3,10,75,int.MaxValue})
    if(!Equals(stacks.Invoke(null,[count,limit]),(int)Math.Ceiling((double)count/limit)))throw new Exception("工厂限堆异常");
var memory=Blank("NullIE.VexMemory");
if(!Equals(memory.GetType().GetMethod("CanStackWith").Invoke(memory,[Blank("NullIE.VexMemory")]),false))throw new Exception("记忆核心不应合堆");
Console.WriteLine("工厂限堆 20 例、记忆核心拒绝合堆通过。");
var workshopHive = Path.Combine(workshop,"3856086816");
string[] candidates = args.ElementAtOrDefault(3) switch {
    "workshop" => [workshopHive], "local" => [localHive], null or "auto" => [localHive, workshopHive],
    _ => throw new ArgumentException("战棺来源应为 auto、local 或 workshop")
};
var warcasket = candidates.Select(p=>Path.Combine(p,"1.7/Assemblies/HiveWarcasket.dll")).FirstOrDefault(File.Exists);
if (warcasket == null) Console.WriteLine("跳过虫巢战棺识别：未找到本地或工坊 1.7 程序集。");
else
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
    var things = docs.Concat(optional).Append(upstream).SelectMany(d=>d.Root.Elements("ThingDef")).ToArray();
    var bases = things.Where(e=>e.Attribute("Name")!=null).ToDictionary(e=>e.Attribute("Name").Value);
    var count = 0;
    foreach(var e in things.Where(e=>e.Element("defName")!=null && e.Element("defName").Value.StartsWith("NullIE_")))
    {
        var cur=e;
        var seen=new HashSet<string>();
        while(cur.Attribute("ParentName") is {} parent && parent.Value!="VFEI2_BaseInsect" && bases.TryGetValue(parent.Value,out var next)) {
            if(!seen.Add(parent.Value)) throw new Exception("继承循环: "+parent.Value);
            cur=next;
        }
        if ((string)cur.Attribute("ParentName")!="VFEI2_BaseInsect" && e.Element("race")==null && !seen.Any(k=>bases[k].Element("race")!=null)) continue;
        if ((string)cur.Attribute("ParentName")!="VFEI2_BaseInsect" || seen.Select(k=>bases[k]).Append(e).Any(t=>t.Element("race") is {} r && (r.Element("fleshType")!=null || (string)r.Attribute("Inherit")=="false")))
            throw new Exception("种族继承异常: "+e.Element("defName").Value);
        count++;
        var rp=Blank("RaceProperties");flesh.SetValue(rp,insect);
        if(!(bool)tests.Invoke(null,[rp])) throw new Exception("战棺无法识别本族");
    }
    if(count==0) throw new Exception("未发现可测试的虫种");
    Console.WriteLine($"{count} 种虫的继承与虫巢战棺 IsInsect 判定通过：{warcasket}");
}

var guardBody=Find("NullIE.VexBody");
var ranchCheck=guardBody.GetMethod("RanchRestricted",all);
int ranchCases=0;
foreach(var role in Enum.GetValues(Find("NullIE.VexRole")))
foreach(bool powered in new[]{true,false}) foreach(bool modified in new[]{true,false}) {
    bool allow=!powered && !modified && role.ToString() is "Worker" or "Hunter" or "Defender";
    if ((bool)ranchCheck.Invoke(null,[role,powered,modified])==allow) throw new Exception("牧场准入错误："+role);
    ranchCases++;
}
var anchor=Blank("BodyPartRecord"); var left=Blank("BodyPartRecord"); var right=Blank("BodyPartRecord");var foot=Blank("BodyPartRecord");
var parentField=Field(anchor.GetType(),"parent");parentField.SetValue(left,anchor);parentField.SetValue(right,anchor);parentField.SetValue(foot,left);
var relation=guardBody.GetMethod("Related",all);
foreach(var (a,b,expected) in new[]{(foot,anchor,true),(left,foot,true),(left,left,true),(left,right,false),(foot,right,false),(foot,(object)null,false)})
    if((bool)relation.Invoke(null,[a,b])!=expected) throw new Exception("器官部位互斥错误");
Console.WriteLine($"牧场准入 {ranchCases} 例、手术部位 6 例通过。");
if(args.Contains("--compat")) {
    var byString=typeof(string).MakeByRefType();var parts=typeof(IEnumerable<>).MakeGenericType(Find("BodyPartRecord"));
    void Contract(string dll,string owner,string method,Type result,params Type[] parameters){
        var type=dll==null ? Find(owner) : AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(workshop,dll))).GetType(owner,true);
        var m=type.GetMethod(method,all|BindingFlags.DeclaredOnly,null,parameters,null);
        if(m==null || m.ReturnType!=result)throw new Exception("兼容接口变化："+owner+"."+method);
        Console.WriteLine(owner+"."+method+" 签名通过");
    }
    var pawnType=Find("Pawn");var recipeType=Find("RecipeDef");
    Contract("3857119101/1.7/Assemblies/BioRanch.dll","BioRanch.Building_BioRanch","CanAcceptPawn",Find("AcceptanceReport"),pawnType);
    const string overlord="3841078351/1.6/Assemblies/OverlordWarcasket.dll";
    Contract(overlord,"OverlordWarcasket.Ability_ResurrectMech","CanResurrect",typeof(bool),Find("Corpse"),byString,typeof(int).MakeByRefType(),typeof(bool));
    Contract(overlord,"OverlordWarcasket.JobDriver_CastResurrectMech","TryMakePreToilReservations",typeof(bool),typeof(bool));
    Contract("3513825850/1.7/Assemblies/AnimalGear.dll","AnimalGear.AnimalGearHelper","CanEquipApparel",typeof(bool),Find("ApparelProperties"),pawnType,byString);
    Contract("2801160906/1.7/Assemblies/GeneticRim.dll","GeneticRim.Recipe_InstallGeneticBodyPart","GetPartsToApplyOn",parts,pawnType,recipeType);
    foreach(var worker in new[]{"Recipe_InstallImplant","Recipe_InstallArtificialBodyPart"}) Contract(null,worker,"GetPartsToApplyOn",parts,pawnType,recipeType);
    Contract("3365118555/1.6/Assemblies/MechanoidUpgrades.dll","MU.SpecialThingFilterWorker_CorpsesUpgraded","Matches",typeof(bool),Find("Thing"));
}
