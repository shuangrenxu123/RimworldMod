using System;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
namespace NullIE;

public sealed class TamiaRender(Pawn pawn,PawnRenderNodeProperties props,PawnRenderTree tree):PawnRenderNode_AnimalPart_Body(pawn,props,tree)
{
    public override Graphic GraphicFor(Pawn p)
    {
        var original=base.GraphicFor(p);
        if(original==null || p.Dead || !p.ageTracker.Adult || p.TryGetComp<Tamia>() is not {} t || ((TamiaProps)t.props).stageRoot is not {} root) return original;
        string path=root+t.VisualStage;
        if(ContentFinder<Texture2D>.Get(path+"_south",false)==null || ContentFinder<Texture2D>.Get(path+"_east",false)==null || ContentFinder<Texture2D>.Get(path+"_north",false)==null) return original;
        return GraphicDatabase.Get<Graphic_Multi>(path,ShaderDatabase.Cutout,original.drawSize,Color.white);
    }
}
internal sealed class TamiaAmount : Window
{
    private int amount;
    private string buffer;
    private readonly string label;
    private readonly Action<int> apply;
    public TamiaAmount(string title,int value,Action<int> set){label=title;amount=value;buffer=value.ToString();apply=set;forcePause=true;doCloseX=true;}
    public override Vector2 InitialSize=>new(350,180);
    public override void DoWindowContents(Rect rect)
    {
        Widgets.Label(new Rect(0,0,290,32),label+"（0 表示不限制）");
        Widgets.TextFieldNumeric(new Rect(0,40,300,32),ref amount,ref buffer,0,999999);
        if(Widgets.ButtonText(new Rect(80,94,150,34),"确定") && int.TryParse(buffer,out int n) && n>=0 && n<=999999){apply(n);Close();}
    }
}
internal sealed class TamiaOverview : Window
{
    private readonly Map map;
    private readonly int[,] totals=new int[4,7];
    private static readonly string[] labels=["阳蜜虫","纺腐虫","铸甲虫","女王"];
    private static readonly string[] headers=["总数","生产中","待取料","待采收","待附甲","待排出","暂停"];
    public TamiaOverview(Map m){map=m;doCloseX=true;Refresh();}
    public override Vector2 InitialSize=>new(700,350);
    private void Refresh()
    {
        Array.Clear(totals);
        foreach(var p in map.mapPawns.AllPawnsSpawned)
        {
            if(p.TryGetComp<Tamia>() is not {Owned:true} t) continue;
            int i=(int)t.Role;
            totals[i,0]++; totals[i,t.Waiting?(t.ArmorReady?4:t.Queen?5:3):!t.Allowed?6:t.Need!=null?2:1]++;
        }
    }
    public override void DoWindowContents(Rect r)
    {
        Widgets.Label(new Rect(0,0,580,32),"塔米亚生产总览 · 本地图所有成年个体");
        for(int i=0;i<4;i++)Widgets.Label(new Rect(0,80+i*34,94,32),labels[i]);
        for(int j=0;j<7;j++){
            Widgets.Label(new Rect(100+j*78,44,78,32),headers[j]);
            for(int i=0;i<4;i++)Widgets.Label(new Rect(100+j*78,80+i*34,78,32),totals[i,j].ToString());
        }
        Widgets.Label(new Rect(0,220,650,58),"暂停包括低储备、研究未完成和达到库存目标。采收失败将损失整批产物及原料。\n点击个体可查看当前缺少的原料。此窗口仅在打开或刷新时重新统计。");
        if(Widgets.ButtonText(new Rect(240,278,150,32),"刷新"))Refresh();
    }
}
