using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

internal static class GuideChecks
{
    // No windows, writes to player configuration, or Unity drawing in the probe.
    internal static void Run(Func<string, Type> find, object mech)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static void Check(bool valid, string label) { if (!valid) throw new Exception("百科/设置：" + label); }
        Type settings = find("NullIE.ColonySettings");
        var active = settings.GetField("Active",flags);
        var old = active.GetValue(null);
        var s = Activator.CreateInstance(settings);
        void Set(string key,object value) => settings.GetField(key,flags).SetValue(s,value);
        object Get(string key) => settings.GetField(key,flags).GetValue(s);
        object Call(string name,params object[] args) => settings.GetMethod(name,flags).Invoke(s,args);
        object Static(string type,string name,params object[] args) => find("NullIE."+type).GetMethod(name,flags).Invoke(null,args);
        var lists=new List<IList>();
        // Populate just the local offline process's Def databases and remove our fixtures afterwards.
        object Fixture(string kind,string key,string name)
        {
            var t=find(kind);
            var list=(IList)find("DefDatabase`1").MakeGenericType(t).GetProperty("AllDefsListForReading").GetValue(null);
            Check(list.Count==0,"offline database unexpectedly populated");
            lists.Add(list);
            var def=RuntimeHelpers.GetUninitializedObject(t);
            t.GetField("defName").SetValue(def,key);
            t.GetField("label").SetValue(def,name);
            t.GetField("description").SetValue(def,"示例正文");
            list.Add(def);
            return def;
        }
        try
        {
            active.SetValue(null,s);
            Check(find("Mod").IsAssignableFrom(find("NullIE.InsectExpansionMod")),"原生设置入口");
            Check(find("MainButtonWorker").IsAssignableFrom(find("NullIE.InsectGuideButton")),"底栏入口");
            Check(find("Window").IsAssignableFrom(find("NullIE.InsectGuide")),"窗口类型");
            var original=settings.GetFields(flags).Where(f=>!f.IsStatic && f.DeclaringType==settings).ToArray();
            Check(original.Length==13,"选项数量");
            foreach(var f in original) Set(f.Name,f.FieldType==typeof(bool)?false:-100);
            Call("Clamp");
            Check((int)Get("arcBonus")==0 && (int)Get("capacity")==50 && (int)Get("cooldown")==5,"下限");
            Set("sunlight",int.MaxValue);Set("retaliation",234);Set("incubation",333);Set("cooldown",55);
            Call("Clamp");
            Check((int)Get("sunlight")==150 && (int)Get("retaliation")==200 && (int)Get("cooldown")==30,"上限");
            Check(Equals(Call("NodeCapacity",7),4) && Equals(Call("CounterChance",.7f),1f),"容量和概率");
            Check(Equals(Static("VexRoute","Quote",35,2,.7f,false),(18,240000)),"结茧费用和耗时");
            Check(Equals(Static("VexDelivery","OrderRates",new List<int>{0,2}),(100,100)),"旧单默认值");
            Check(Equals(Static("VexDelivery","OrderRates",new List<int>{0,2,125,70}),(125,70)),"新单倍率快照");
            var natural=Enum.ToObject(find("NullIE.TamiaMode"),0);
            Check(Equals(Static("TamiaMath","Rate",1f,natural),.5f) && Equals(Static("TamiaMath","Rate",.1f,natural),0f),"调速和停产");
            Check((float)Static("TamiaMath","Charge",0f,1f,3f,6000)>.11f,"光合效率");
            var damage=find("DamageInfo");var packet=Activator.CreateInstance(damage);
            damage.GetMethod("SetAmount").Invoke(packet,[10f]);
            Check(Equals(damage.GetProperty("Amount").GetValue(Static("ArcInjury","AdjustForTarget",packet,mech)),10f),"关闭电棘额外伤害");
            Call("Reset",1);
            Check((int)Get("arcBonus")==50 && (int)Get("production")==50,"重置当前页不影响其他页");
            for(int tab=0;tab<4;tab++)Call("Reset",tab);
            Check(original.All(f=>Equals(f.GetValue(old),Get(f.Name))),"恢复默认");
            Fixture("ThingDef","NullIE_Tam_Core","实验室样本");
            Fixture("HediffDef","NullIE_Vex_Halt","系统停摆");
            Fixture("ResearchProjectDef","NullIE_Vex_Light","轻型寄生");
            Fixture("SitePartDef","NullIE_Tam_Lab","遗落的信息核");
            var pages=((IEnumerable)Static("InsectIndex","Build")).Cast<object>().ToArray();
            var match=find("NullIE.GuidePage").GetMethod("Matches",flags);
            int Count(string family,string kind,string term)=>pages.Count(p=>(bool)match.Invoke(p,[family,kind,term]));
            Check(Count("全部","指南","")>=11 && Count("塔米亚","指南","太阳藻")>0,"攻略与正文检索");
            Check(Count("萨伊卡","指南","emp")>0 && Count("维克萨","状态","系统停摆")==1,"中英文搜索");
            Check(Count("塔米亚","物品","nullie_tam_core")==1 && Count("塔米亚","研究","轻型寄生")==0,"按实际加载定义筛选");
            Check(Count("维克萨","研究","轻型寄生")==1 && Count("塔米亚","地点","信息核")==1,"研究与地点");
            Check(Count("通用","指南","异种虫族器官移植")==1,"改造指南检索");
            Check(find("Recipe_InstallImplant").IsAssignableFrom(find("NullIE.InstallGraft")) &&
                  find("Recipe_RemoveImplant").IsAssignableFrom(find("NullIE.RemoveGraft")) &&
                  find("Hediff_Implant").IsAssignableFrom(find("NullIE.InsectGraft")),"手术类型");
            var kinds=Enum.GetValues(find("NullIE.GraftKind"));
            Check(kinds.Length==9,"改造体数量");
            foreach(var kind in kinds)
            {
                string n=kind.ToString();
                Check(Equals(Static("InsectGraft","EmpScale",kind),n=="Drive"?1.2f:n=="Insulator"?.7f:1f),"EMP 倍率 "+n);
                Check(Equals(Static("InsectGraft","ProcChance",kind,false),n=="Discharge"?.2f:0f),"主动放电 "+n);
                Check(Equals(Static("InsectGraft","ProcChance",kind,true),n=="Solar"?.15f:0f),"反击放电 "+n);
            }
            foreach(float light in new[]{0,.499f,.5f,1})Check(Equals(Static("InsectGraft","InSun",light),light>=.5f),"光照边界");
            var partType=find("BodyPartRecord");
            object Part(object def, object parent=null){var part=RuntimeHelpers.GetUninitializedObject(partType);partType.GetField("def",flags).SetValue(part,def);partType.GetField("parent",flags).SetValue(part,parent);return part;}
            object BodyDef()=>RuntimeHelpers.GetUninitializedObject(find("BodyPartDef"));
            var legs=BodyDef();var shell=Part(BodyDef());var leg1=Part(legs,shell);var leg2=Part(legs,shell);var wing=Part(BodyDef(),shell);
            foreach(var (a,b,want) in new[]{(leg1,leg2,true),(leg1,shell,true),(shell,leg1,true),(wing,leg2,false),(wing,wing,true),(wing,null,false)})
                Check(Equals(Static("InstallGraft","Conflict",a,b),want),"改造体部位冲突");
            Console.WriteLine("异种器官：九件放电和 EMP 分组、四个光照边界、六种部位关系与手术类型通过。");
            Console.WriteLine("设置 13 项、倍率与边界、旧单/新单、分页重置、百科入口与检索通过（离线模拟，未绘制界面）。");
        }
        finally
        {
            foreach(var list in lists)list.Clear();
            active.SetValue(null,old);
        }
    }
}
