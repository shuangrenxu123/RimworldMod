using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace NullIE;

public sealed class InsectGuideButton : MainButtonWorker
{
    public override bool Visible => ColonySettings.Active.showButton && base.Visible;
    public override void Activate() => InsectGuide.Open();
}

internal sealed record GuidePage(string Family, string Kind, string Title, string Body, Def Source = null)
{
    internal bool Matches(string family, string category, string query) =>
        (family == "全部" || family == Family) && (category == "全部" || category == Kind) &&
        (query.Length == 0 || Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
         Body.Contains(query, StringComparison.OrdinalIgnoreCase) || Family.Contains(query, StringComparison.OrdinalIgnoreCase) ||
         (Source?.defName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
}

internal static class InsectIndex
{
    internal static readonly string[] Families = ["全部", "萨伊卡", "维克萨", "塔米亚", "通用"];
    internal static readonly string[] Kinds = ["全部", "指南", "生物", "设施", "物品", "研究", "配方", "器官", "状态", "精英", "地点"];

    internal static List<GuidePage> Guides(ColonySettings s) => [
        new("通用","指南","从第一枚信息核开始",
            "想对付机械体，选萨伊卡；想利用机械残骸，选维克萨；缺粮少木，选塔米亚。\n\n萨伊卡和维克萨：研究各自的召唤器，备好守卫，再挑战女王。塔米亚：等待「遗落的信息核」，派远行队进入实验室。\n\n三种信息核不能互换。建议先建第一座人造巢，后续再考虑扩巢和孕育。把信息核植入人体会在孵化时杀死宿主。\n\n上方按种系和分类筛选，左侧搜索名称、正文或内部名称。仅显示本局已加载的内容。说明中的固定数值以默认设置为基准，当前调整见「本局使用的全局设置」。"),
        new("通用","指南","异种虫族器官移植：制作与手术",
            "在塔米亚研究页完成「异种虫族器官移植」，然后在机械加工台添加制作账单。基础器官 6 种，混合器官 3 种。混合器官用的是库存里的成品，不需要先装到虫身上。\n\n选择己方成年虫，在健康 → 手术中安排植入。制作需手工 6，手术需医疗 5、成品一件和药品两份。取出需一份药品，成功后回收器官。\n\n每种部位只装一件，左右虫腿或鞘翅不重复计数；已装机械器官、部位缺失或冲突时请换一处或先取出。绝缘神经束仅适用于维克萨。临时铸卫不适用。\n\n不会增加共生负载或改变外观。光合效果按脚下光照判断，不直接产生食物。筛选「通用 → 器官」查看每件的材料和效果。"),
        new("通用","指南","本局使用的全局设置",
            $"设置在所有存档间共用。请从「选项 → 模组设置 → null的虫族扩展包」调整。\n\n精英特性：{On(s.elite)}　维克萨随机事件：{On(s.factoryEvents)}\n\n萨伊卡｜电棘额外伤害 +{s.arcBonus}%　精英放电概率倍率 {s.retaliation}%\n\n维克萨｜结茧生质 {s.biomass}%　孵化耗时 {s.incubation}%\n维护 {s.maintenance}%　网络容量 {s.capacity}%\n\n塔米亚｜生产速度 {s.production}%　光合补给 {s.sunlight}%\n绿洲萌发冷却 {s.cooldown} 天\n\n改动不重算已有茧的工期、已派出的寄生订单倍率、已欠的生质或正在倒计时的绿洲冷却。"),
        new("萨伊卡","指南","召唤女王与养殖",
            "完成标准虫巢科技和电力研究，建造萨伊卡女王召唤器。激活前留出射界，安排断路卫虫或其他重甲成员守住通道。重复挑战会改变护卫和女王数量。\n\n拿到信息核后，研究异域虫巢科技。人造巢能养鸣须工虫、弧棘猎虫或断路卫虫。用于棘巢、扩巢或人体孕育的核不能再用于建巢。"),
        new("萨伊卡","指南","电棘、EMP 与机械化",
            $"猎虫单发，女王两连发，棘巢使用女王型电棘。每枚命中的电棘独立结算。\n\n按当前设置，原版机械体受到 {100+s.arcBonus}% 电棘基础伤害；机械化 80% 的维克萨受到 {100+s.arcBonus*.8f:0.#}%。然后仍需结算护甲和部位。普通生物与建筑没有这项增伤。\n\nEMP 不等于直接生命伤害。精英放电倍率只改卫虫和女王受击反击的几率，不改变颚击和电棘自身的 EMP 几率。"),
        new("维克萨","指南","首次寄生：从遗骸到破茧",
            "1　研究共生学，使用生物燃料精炼厂生产机械生质。召唤并击败铸巢女王，带核建共生巢。\n\n2　养成年拾械工虫，向共生巢装填生质，另行培育蚀机幼虫。完成机械分解、神经网络和对应寄生研究。\n\n3　选中机械分解巢，点「处理机械遗骸」。例如用机械飞螳转化蚀刃共生体。完整度至少 30%，先解禁遗骸并清除预留、装备和升级件。\n\n4　让幼虫待在八格内，准备可见可达的散装材料，巢旁留空位。成茧后保留连接，孵化完成还需相邻的安全空格。\n\n消化、提取和寄生只能选一种。处理己方机械体后不能复活原机。"),
        new("维克萨","指南","排查：断供、超载或茧不孵化",
            $"维护看同一地图共生巢内的机械生质，仓库和炮塔弹仓不算。寄生和改造则使用设施八格内的散装材料。补足储备后等候逐步恢复；紧急重启不能免除欠料。\n\n超载看全网容量。按当前设置，基础巢提供 {s.NodeCapacity(8)} 点，中继器 {s.NodeCapacity(6)} 点，高级节点 {s.NodeCapacity(12)} 点。先检查节点供电，必要时扩巢或拆除高负载器官。\n\n暂停的茧仍占用负载。失联时重新连接十二格内可见的机械分解巢，再恢复孵化。缝械工虫和蓄能虫可以加快进度。"),
        new("维克萨","指南","器官移植与记忆传承",
            "精密提取消耗整具遗骸，不产生生质。到结构档案囊查看样本，再在改造蛹室指定成年虫，检查部位、研究、槽位和负载。拆下的器官会销毁。\n\n机械化越高，越容易受到电磁脉冲干扰。器官依附部位缺失时，先用活体维修巢重建。\n\n机械记忆研究完成后，将死亡共生体留下的核心放在蛹室八格内，让未继承过记忆的成年共生体读取。核心会被消耗，器官不会复制。"),
        new("维克萨","指南","机械墓场与原初机巢",
            "墓场拖得越久，留下的物资越少。组装工厂清场后只能处置一次生产线。关闭随机事件不影响已有地点。\n\n完成高级共生后，用普通维克萨信息核在机械加工台制作译码器，主动定位原初机巢。先拆掉西侧增援供能器官和东侧维修神经节点，再攻击中央主核心。\n\n撤离前带走唯一的原初共生核心。分析会保留核心，建造原初神经中枢则会永久消耗它。"),
        new("塔米亚","指南","实验室夺核与第一批阳蜜",
            "收到「遗落的信息核」后派远行队前往实验室。守敌可能是虫族、机械体或海盗。不要对封蜡样本箱开火，清场后开箱，把信息核装入远行队行囊再撤离。\n\n完成建巢研究，培育阳蜜虫。在共生巢开启允许原料，设定库存下限，安排驯兽师采收。正常光照储备下，每批需 3.5 营养。采收失败会损失整批，不返还原料。\n\n塔米亚没有专属召唤器。女王的「最后的馈赠」会永久消耗女王，不会留下遗体或信息核。"),
        new("塔米亚","指南","排查：停产、缺料与太阳藻",
            "先开共生巢的「生产总览」，再选虫查看缺料。检查是否暂停、研究未完成、库存达标、原料下限过高，或女王正在劳作诱导。同地图各巢共享生产策略。\n\n光合储备低于 50% 会减产，低于 20% 停产。工虫不会主动追光，请让活动区覆盖明亮位置。\n\n在沙地或沙砾地划允许区，不是种植区。从共生巢指定「藻田」，允许太阳藻，阳蜜虫会自行播种并就地采食。生产进度到 40% 和 100% 时换图。"),
        new("塔米亚","指南","覆甲、诱导与绿洲萌发",
            $"铸甲虫可以生产木材、石砖或覆甲。甲片成熟后选中铸甲虫，指定己方虫族附甲。蜕壳后原有护甲需要时间恢复。\n\n二十格内只听最近的诱导女王。生产诱导提高产速但减慢工作；劳作诱导暂停工虫生产；繁育诱导暂停女王精炼、加速育虫。\n\n绿洲萌发需要一叠至少 20 个沃土囊和 20% 储备。一次最多改良 30 格，即使不足也全额扣料。当前冷却 {s.cooldown} 天。小块土地可直接使用沃土囊。")
    ];

    private static string On(bool value) => value ? "开启" : "关闭";
    private static bool Own(Def d) => d.defName?.StartsWith("NullIE_",StringComparison.Ordinal)==true;
    private static bool Graft(Def d) => d.defName.StartsWith("NullIE_Graft_",StringComparison.Ordinal);
    private static string Family(Def d) => Graft(d) ? "通用" : d.defName.StartsWith("NullIE_Tam_") ? "塔米亚" :
        d.defName.StartsWith("NullIE_Vex_") ? "维克萨" : "萨伊卡";
    private static string Requirements(IEnumerable<ResearchProjectDef> list) => list?.Any()==true ?
        "\n\n前置研究："+string.Join("、",list.Select(x=>x.label)) : "";

    internal static List<GuidePage> Build()
    {
        // Resolve only the current game's Defs when opening. No per-tick database scans.
        var settings=ColonySettings.Active;
        var result=Guides(settings);
        var things=DefDatabase<ThingDef>.AllDefsListForReading.Where(Own).ToList();
        var bodies=things.Where(t=>t.race!=null).ToList();
        var modules=DefDatabase<VexModule>.AllDefsListForReading.Where(Own).ToList();
        var recipes=DefDatabase<RecipeDef>.AllDefsListForReading.Where(Own).ToList();
        foreach(var d in things)
        {
            if(d.IsCorpse || d.IsBlueprint || d.IsFrame || d.projectile!=null || d.label.NullOrEmpty() || d.description.NullOrEmpty()) continue;
            string kind=Graft(d)?"器官":d.race!=null?"生物":d.category==ThingCategory.Building?"设施":"物品";
            var body=d.description+Requirements(d.researchPrerequisites);
            if(Graft(d))
            {
                var make=recipes.FirstOrDefault(r=>r.products?.Any(c=>c.thingDef==d)==true && Graft(r));
                if(make!=null)body+="\n\n原料："+string.Join("、",make.ingredients.Select(i=>$"{i.filter.AnyAllowedDef?.label} × {i.GetBaseCount():0.##}"));
                body+="\n研究：异种虫族器官移植（塔米亚页）\n植入：医疗 5、两份药品。取出：一份药品。与相同部位的维克萨机械器官互斥。";
            }
            if(d.costList?.Count>0) body+="\n\n建造用料："+string.Join("、",d.costList.Select(c=>$"{c.thingDef.label} × {c.count}"));
            var traits=d.comps?.OfType<EliteProps>().FirstOrDefault()?.traits;
            if(traits?.Count>0)body+="\n\n成年精英（"+On(settings.elite)+"）："+string.Join("、",traits.Select(t=>t.label));
            foreach(var r in VexRoute.All.Where(r=>r.output.race==d))
            {
                var q=VexRoute.Quote(r.biomass,r.days,.7f,false);
                body+=$"\n\n{r.host?.label??"无需遗骸"} → {r.research.label}\n{q.price} 生质、{r.components} 工业件、{r.advanced} 高级件、1 蚀机幼虫{(r.requiresCore?"、1 信息核":"")}。约 {q.time/60000f:0.##} 天，负载 {r.load}，每日基础维护 {r.upkeep*settings.UpkeepFactor:0.###} 生质。";
                if(r.host!=null) body+="按完整度 70%、无标记估算。";
            }
            result.Add(new(Family(d),kind,d.label,body,d));
        }
        foreach(var d in DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(Own))
            result.Add(new(Family(d),"研究",d.label,d.description+Requirements(d.prerequisites),d));
        foreach(var d in DefDatabase<HediffDef>.AllDefsListForReading.Where(Own))
        {
            if(Graft(d))continue; // One page per physical implant, including its installed effects.
            var m=modules.FirstOrDefault(x=>x.effect==d);
            var host=bodies.FirstOrDefault(t=>t.comps?.OfType<EliteProps>().Any(c=>c.traits?.Contains(d)==true)==true);
            string extra=m!=null ? $"\n\n部位：{m.part.label}　槽位：{m.slots}　负载：{m.load}\n研究：{m.research.label}　样本：{m.sample.label}\n安装：{m.cost} 生质、{m.components} 工业件、{m.days} 天。机械化增加 {m.ratio*100:0.#} 个百分点。" :
                host!=null ? $"\n\n所属：{host.label}（成年）　精英特性：{On(settings.elite)}" : "";
            result.Add(new(Family((Def)host??d),m!=null?"器官":host!=null?"精英":"状态",d.label,d.description+extra,d));
        }
        foreach(var p in DefDatabase<TamiaPlan>.AllDefsListForReading.Where(Own))
        {
            string output=p.stone?"按岩种产出对应石砖":p.armor?.label??p.product?.label;
            string producer=p.role switch {TamiaRole.Bee=>"阳蜜虫",TamiaRole.Silk=>"纺腐虫",TamiaRole.Smith=>"铸甲虫",_=>"塔米亚女王"};
            result.Add(new("塔米亚","配方",p.label,$"{producer}　/　{p.Info}\n\n产物：{output}\n研究：{p.research.label}\n\n{p.armor?.description}",p));
        }
        foreach(var r in recipes.Where(r=>!Graft(r)))
            result.Add(new(Family(r),"配方",r.label,r.description+(r.researchPrerequisite!=null?"\n\n研究："+r.researchPrerequisite.label:""),r));
        foreach(var d in DefDatabase<SitePartDef>.AllDefsListForReading.Where(Own))
            result.Add(new(Family(d),"地点",d.label,d.description,d));
        return result.Where(p=>!p.Title.NullOrEmpty() && !p.Body.NullOrEmpty()).OrderBy(p=>Array.IndexOf(Kinds,p.Kind)).ToList();
    }
}
