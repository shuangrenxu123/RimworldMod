using System;
using UnityEngine;
using Verse;

namespace NullIE;

// Global ModSettings, not part of a colony save. Keep a vanilla-equivalent fallback
// for loading and for the headless probe, which does not construct Verse.Mod.
public sealed class ColonySettings : ModSettings
{
    internal static ColonySettings Active = new();
    internal int arcBonus = 50, retaliation = 100;
    internal int incubation = 100, biomass = 100, maintenance = 100, capacity = 100;
    internal int production = 100, sunlight = 100, cooldown = 15;
    internal bool elite = true, factoryEvents = true, showButton = true, pauseGuide = true;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref arcBonus, "arcBonus", 50);
        Scribe_Values.Look(ref retaliation, "retaliation", 100);
        Scribe_Values.Look(ref incubation, "incubation", 100);
        Scribe_Values.Look(ref biomass, "biomass", 100);
        Scribe_Values.Look(ref maintenance, "maintenance", 100);
        Scribe_Values.Look(ref capacity, "capacity", 100);
        Scribe_Values.Look(ref production, "production", 100);
        Scribe_Values.Look(ref sunlight, "sunlight", 100);
        Scribe_Values.Look(ref cooldown, "oasisDays", 15);
        Scribe_Values.Look(ref elite, "enableElite", true);
        Scribe_Values.Look(ref factoryEvents, "factoryEvents", true);
        Scribe_Values.Look(ref showButton, "showGuideButton", true);
        Scribe_Values.Look(ref pauseGuide, "pauseGuide", true);
        Clamp();
    }

    internal void Clamp()
    {
        arcBonus = Math.Clamp(arcBonus, 0, 100);
        retaliation = Math.Clamp(retaliation, 0, 200);
        incubation = Math.Clamp(incubation, 50, 200);
        biomass = Math.Clamp(biomass, 50, 200);
        maintenance = Math.Clamp(maintenance, 50, 200);
        capacity = Math.Clamp(capacity, 50, 200);
        production = Math.Clamp(production, 50, 200);
        sunlight = Math.Clamp(sunlight, 50, 150);
        cooldown = Math.Clamp(cooldown, 5, 30);
    }

    internal int NodeCapacity(int amount) => (amount * capacity + 50) / 100;
    internal float CounterChance(float chance) => Math.Min(1f, chance * (retaliation / 100f));
    internal float ProductionFactor => production / 100f;
    internal float UpkeepFactor => maintenance / 100f;

    internal void Reset(int tab)
    {
        switch (tab)
        {
            case 0: elite = factoryEvents = showButton = pauseGuide = true; break;
            case 1: arcBonus = 50; retaliation = 100; break;
            case 2: incubation = biomass = maintenance = capacity = 100; break;
            case 3: production = sunlight = 100; cooldown = 15; break;
        }
    }
}

public sealed class InsectExpansionMod : Mod
{
    private static readonly string[] Tabs = ["通用", "萨伊卡", "维克萨", "塔米亚"];
    private static readonly string[] Notes = [
        "设置由所有存档共用。关闭设置窗口时由游戏保存。",
        "敌我均生效。电棘先计算增伤，再按原版结算护甲；EMP 单独结算。",
        "成本和工期在工虫领单时锁定。降低容量可能让现有虫群超载。",
        "调速只影响后续进度，不改变已投入的材料、批量或采收成功率。"
    ];
    private int tab;
    private Vector2 scroll;
    public InsectExpansionMod(ModContentPack content) : base(content) => ColonySettings.Active = GetSettings<ColonySettings>();
    public override string SettingsCategory() => "null的虫族扩展包";

    public override void DoSettingsWindowContents(Rect rect)
    {
        var s = ColonySettings.Active;
        float w = rect.width, x = rect.x, y = rect.y;
        for (int i=0; i<Tabs.Length; i++)
        {
            var r = new Rect(x+i*w/4, y, w/4-4, 34);
            if (Widgets.ButtonText(r, Tabs[i])) { tab=i; scroll=Vector2.zero; }
            if (tab==i) Widgets.DrawBoxSolid(new Rect(r.x, r.yMax-3, r.width, 3), new Color(.47f,.86f,.69f));
        }
        var area = new Rect(x, y+44, w, rect.height-94);
        float width = w-22;
        string note=Notes[tab]+(tab==0?"":"　数值：当前 / 默认");
        float hintHeight = Text.CalcHeight(note, width)+12;
        int rows = tab==1 ? 2 : tab==3 ? 3 : 4;
        float rowHeight = width < 550 ? 116 : 94;
        Widgets.BeginScrollView(area, ref scroll, new Rect(0,0,width,hintHeight+rows*rowHeight+10));
        try
        {
            Widgets.Label(new Rect(0,0,width,hintHeight),note);
            float top=hintHeight;
            void Row(string title, string tip, ref int value, int min=50, int max=200, int normal=100, string unit="%")
            {
                Widgets.Label(new Rect(0,top,width-125,28),title);
                Widgets.Label(new Rect(width-120,top,120,28),$"{value}{unit}  /  {normal}{unit}");
                value=(int)Math.Round(Widgets.HorizontalSlider(new Rect(0,top+29,width,20),value,min,max,roundTo:unit==" 天"?1:5));
                Widgets.Label(new Rect(0,top+50,width,rowHeight-50),tip);
                top+=rowHeight;
            }
            void Check(string title, string tip, ref bool flag)
            {
                Widgets.CheckboxLabeled(new Rect(0,top,width,30),title,ref flag);
                Widgets.Label(new Rect(0,top+34,width,rowHeight-34),tip);
                top+=rowHeight;
            }
            switch(tab)
            {
                case 0:
                    Check("显示底栏的「虫族百科」", "隐藏后仍可从本页下方打开百科。",ref s.showButton);
                    Check("查阅百科时暂停游戏", "下次打开百科时生效。",ref s.pauseGuide);
                    Check("启用精英特性", "影响萨伊卡和维克萨的成年精英。进图或下次同步时更新特性，不会移除虫体。",ref s.elite);
                    Check("维克萨随机事件", "控制新出现的组装工厂、机械墓场和战场清道夫。保留已有地点、主动定位和塔米亚实验室。",ref s.factoryEvents);
                    break;
                case 1:
                    Row("电棘对机械体的额外伤害", $"机械体承受 {100+s.arcBonus}% 基础伤害。维克萨按机械化比例折算；普通人和建筑不变。",ref s.arcBonus,0,100,50);
                    Row("精英受击放电概率倍率", "只影响断路卫虫和女王受伤时的反击。不会改变普通颚击或电棘附带的 EMP。",ref s.retaliation,0,200);
                    break;
                case 2:
                    Row("结茧生质费用", "影响分解巢的寄生和独立培育，费用向上取整。零件、幼虫、信息核照常消耗。",ref s.biomass);
                    Row("孵化耗时", "比例越小越快。已结茧的个体保留原工期。",ref s.incubation);
                    Row("日常生质维护", "调整共生体及器官之后新增的维护费用，不免除已欠的生质。",ref s.maintenance);
                    Row("共生网络容量", "逐节点四舍五入。基础共生巢、中继器和高级节点受影响，普通巢虫数量不变。",ref s.capacity);
                    break;
                case 3:
                    Row("生产与精炼速度", "适用于三种工虫和女王。与诱导、低储备修正相乘，停产时不推进。",ref s.production);
                    Row("光合补给效率", "只改变光照带来的补给。无光时照常消耗储备，低于 20% 仍会停产。",ref s.sunlight,50,150);
                    Row("绿洲萌发冷却", "下次成功施放时生效。已开始的冷却不变，仍需要 20 个沃土囊。",ref s.cooldown,5,30,15," 天");
                    break;
            }
        }
        finally { Widgets.EndScrollView(); }
        float footer=rect.yMax-38;
        if(Widgets.ButtonText(new Rect(x,footer,w*.46f,36),"打开虫族百科")) InsectGuide.Open();
        if(Widgets.ButtonText(new Rect(x+w*.49f,footer,w*.24f,36),"重置本页")) s.Reset(tab);
        if(Widgets.ButtonText(new Rect(x+w*.75f,footer,w*.25f,36),"全部还原"))
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("将三个种系和通用设置恢复到默认值？此操作会影响全部存档。",()=>{
                for(int i=0;i<Tabs.Length;i++) s.Reset(i);
            }));
    }
}
