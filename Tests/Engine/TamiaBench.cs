using System.Diagnostics;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;

internal static class TamiaBench
{
    internal static void Run(string root,string workshop,Func<string,Type> find)
    {
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        static void Check(bool value,string msg){if(!value)throw new Exception(msg);}
        var type=find("NullIE.TamiaMath");
        T Bind<T>(string method) where T:Delegate=>type.GetMethod(method).CreateDelegate<T>();
        var portions=Bind<Func<float,float,int>>("Portions");
        Check(portions(5.5f,.05f)==110 && portions(5.5f,.1f)==55 && portions(5.5f,.075f)==73 && portions(5.5f,0)==0,"营养折算");
        var shell=Bind<Func<int,int>>("Shell");
        foreach(var (left,expected) in new[]{(90000,0),(60001,0),(60000,1),(30001,1),(30000,2),(1,2),(0,3),(-1,3)}) Check(shell(left)==expected,"独立硬化");
        var guards=Bind<Func<float,float,int>>("Guards");
        foreach(float power in new[]{50f,100f,150f,250f}){
            int last=0;foreach(float threat in new[]{0f,300f,750f,1500f,5000f}){int n=guards(threat,power);Check(n>=last && n>=2 && n<=10,"守卫边界");last=n;}
        }
        var charge=Bind<Func<float,float,float,int,float>>("Charge");
        var retry=Bind<Func<int,int,int>>("Retry");
        var near=Bind<Func<int,int,int,bool>>("Near");
        var take=Bind<Func<int,int,int,int,int>>("Take");
        var stage=Bind<Func<float,int>>("Stage");
        var rate=type.GetMethod("Rate");
        float Rate(float q,int m)=>(float)rate.Invoke(null,[q,Enum.ToObject(find("NullIE.TamiaMode"),m)]);
        Check(Rate(.15f,1)==0 && Rate(1,2)==0 && Rate(.3f,0)==.75f && Rate(.6f,1)==1.3f,"生产阈值");
        Check(near(20,0,401) && !near(20,1,401) && !near(2,1,5),"范围判定");
        Check(stage(0)==0 && stage(.4f)==1 && stage(1)==2,"阶段");
        float q=1;for(int i=0;i<720;i++) q=charge(q,0,3,250);
        Check(q<.0001f && charge(0,.19f,3,250)==0 && charge(.8f,.5f,3,250)>.8f,"缺光");
        int stock=317;for(int i=0;i<40;i++)stock-=take(70,75,stock,200);Check(stock==200,"保留库存");
        var group=find("ThingRequestGroupUtility").GetMethod("StoreInRegion",flags);
        foreach(string g in new[]{"Plant","Chunk","Corpse","FoodSourceNotPlantOrTree"})Check((bool)group.Invoke(null,[Enum.Parse(find("ThingRequestGroup"),g)]),"不支持区域搜索 "+g);
        var duties=new XmlDocument();duties.Load(Path.Combine(workshop,"3309003431/1.7/Defs/DutyDefs/Duties.xml"));
        foreach(var operation in XElement.Load(Path.Combine(root,"1.7/Patches/TamiaDuty.xml")).Elements()){
            var path=operation.Element("xpath").Value;Check(duties.SelectNodes(path).Count>0,"职责节点");
            if(operation.Attribute("Class").Value!="NullIE.TamiaWrap")continue;
            var wrap=find("NullIE.TamiaWrap");var obj=Activator.CreateInstance(wrap);wrap.BaseType.GetField("xpath",flags).SetValue(obj,path);
            Check((bool)wrap.GetMethod("ApplyWorker",flags).Invoke(obj,[duties]) && duties.SelectNodes("//li[@Class='NullIE.TamiaOtherWork']/subNodes/li").Count==2,"原职责保留");
        }
        foreach(var file in Directory.GetFiles(Path.Combine(root,"1.7/Defs"),"Tamia*.xml"))
        foreach(var node in XElement.Load(file).Elements()){
            var t=find(node.Name.LocalName);
            foreach(var f in node.Elements())Check(t.GetField(f.Name.LocalName,flags)!=null || t.GetProperty(f.Name.LocalName,flags)!=null,t.Name+"."+f.Name);
            foreach(var a in node.Descendants().Attributes("Class").Where(x=>x.Value.StartsWith("NullIE.")))find(a.Value);
            foreach(var f in node.Descendants().Where(e=>e.Name.LocalName is "driverClass" or "workerClass" or "giverClass" or "compClass" && e.Value.StartsWith("NullIE.")))find(f.Value);
        }
        var products=XElement.Load(Path.Combine(root,"1.7/Defs/TamiaProducts.xml"));
        var algae=products.Elements().Single(n=>n.Element("defName")?.Value=="NullIE_Tam_Algae");
        Check(algae.Attribute("ParentName")?.Value=="PlantBaseNonEdible" && algae.Element("ingestible")==null,"藻田不可作为普通食物");
        var recipes=XElement.Load(Path.Combine(root,"1.7/Defs/TamiaPlans.xml")).Elements("NullIE.TamiaPlan").ToList();
        Check(recipes.Count==10 && recipes.Count(n=>n.Element("armor")!=null)==3 && !recipes.Any(n=>n.Element("product")?.Value is "Steel" or "VFEI2_Chitin"),"配方范围");
        foreach(var n in new[]{17,40,100}){
            int attempts=0; for(int i=0;i<n;i++) for(int t=i&127;t<60000;t=retry(t,i*37))attempts++;
            Console.WriteLine($"缺料模拟 n={n} 每游戏日最多触发 {attempts} 轮取料查找（按样本ID，每轮最多3次查询）");
        }
        Console.WriteLine("塔米亚：光照、三阶段、并发扣料模拟、区域搜索组、配方、藻田、职责与 Def 字段通过。");
        foreach(int size in new[]{17,40,100})foreach(int queens in new[]{0,1,3}){
            var reserve=new float[size];var next=new int[size];
            int Sim(int days){int sum=0;
                for(int tick=0;tick<60000*days;tick+=250)for(int i=0;i<size;i++){
                    reserve[i]=charge(reserve[i],tick%60000<30000?1:.1f,3,250);
                    int best=401;
                    for(int j=0;j<queens;j++){int dx=i%25-j*4;if(near(dx,j,best))best=dx*dx+j*j;}
                    if(best<401)sum++;
                    if(tick>=next[i])next[i]=retry(tick,i*37);
                }return sum;
            }
            Sim(100);Array.Clear(next);var times=new double[5];int sink=0;long allocation=0;
            for(int r=0;r<5;r++){
                Array.Clear(next);var bytes=GC.GetAllocatedBytesForCurrentThread();var start=Stopwatch.GetTimestamp();
                sink+=Sim(500);times[r]=Stopwatch.GetElapsedTime(start).TotalMicroseconds/(500*240);allocation+=GC.GetAllocatedBytesForCurrentThread()-bytes;
            }
            Array.Sort(times);Console.WriteLine($"Tamia kernel n={size} queens={queens} median={times[2]:F3} us/round alloc={allocation} B sum={sink}");
        }
    }
}
