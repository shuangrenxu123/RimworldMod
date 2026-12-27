using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace NullIE;

internal sealed class InsectGuide : Window
{
    private readonly List<GuidePage> pages;
    private List<GuidePage> matches;
    private GuidePage current;
    private string family="全部", kind="全部", query="";
    private Vector2 indexScroll, articleScroll;
    private static readonly Color Accent=new(.51f,.84f,.69f);
    private static readonly Color Panel=new(.08f,.12f,.15f,.8f);
    private static readonly Color Selected=new(.17f,.32f,.31f);
    public override Vector2 InitialSize => new(Math.Min(1000,UI.screenWidth-24),Math.Min(720,UI.screenHeight-42));

    internal static void Open()
    {
        if(!Find.WindowStack.IsOpen<InsectGuide>()) Find.WindowStack.Add(new InsectGuide());
    }

    private InsectGuide()
    {
        doCloseX=true;
        draggable=true;
        closeOnAccept=false;
        forcePause=ColonySettings.Active.pauseGuide;
        absorbInputAroundWindow=true;
        pages=InsectIndex.Build();
        Filter();
    }

    private void Filter()
    {
        string term=query.Trim();
        matches=pages.Where(p=>p.Matches(family,kind,term))
            .OrderByDescending(p=>term.Length>0 && p.Title.Contains(term,StringComparison.OrdinalIgnoreCase)).ToList();
        current=matches.FirstOrDefault();
        indexScroll=articleScroll=Vector2.zero;
    }
    private void Clear()
    {
        family=kind="全部";
        query="";
        Filter();
    }
    public override void DoWindowContents(Rect rect)
    {
        float w=rect.width, h=rect.height;
        float left=Math.Clamp(w*.33f,220,316);
        var oldFont=Text.Font;
        try
        {
            Text.Font=GameFont.Medium;
            Widgets.Label(new Rect(0,0,190,40),"虫族百科");
            Text.Font=GameFont.Small;
            Widgets.Label(new Rect(170,7,w-225,30),$"已收录 {pages.Count} 条　·　仅列出当前加载的种系与联动");
            var tabs=InsectIndex.Families;
            for(int i=0;i<tabs.Length;i++)
            {
                var r=new Rect(i*w/tabs.Length,45,w/tabs.Length-4,34);
                if(Widgets.ButtonText(r,tabs[i])){family=tabs[i];kind="全部";Filter();}
                if(family==tabs[i])Widgets.DrawBoxSolid(new Rect(r.x,r.yMax-3,r.width,3),Accent);
            }
            Widgets.Label(new Rect(0,97,44,28),"搜索");
            string input=Widgets.TextField(new Rect(45,94,w-326,32),query,80);
            if(input!=query){query=input;Filter();}
            if(Widgets.ButtonText(new Rect(w-271,94,170,32),"分类："+kind+"  ▾"))
            {
                var options=new List<FloatMenuOption>();
                foreach(string category in InsectIndex.Kinds)
                {
                    int count=pages.Count(p=>p.Matches(family,category,""));
                    if(count!=0) options.Add(new FloatMenuOption($"{category}  ({count})",()=>{kind=category;Filter();}));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            if(Widgets.ButtonText(new Rect(w-92,94,92,32),"清空筛选"))Clear();
            if(matches.Count==0)
            {
                Widgets.Label(new Rect(0,159,w,66),"没有符合条件的条目。试试「信息核」「断供」「阳蜜」或清空筛选。未启用的联动不会显示。");
                return;
            }
            var list=new Rect(0,142,left,h-177);
            Widgets.DrawBoxSolid(list,Panel);
            float rw=left-20;
            Widgets.BeginScrollView(list,ref indexScroll,new Rect(0,0,rw,48*matches.Count));
            try
            {
                int first=Math.Max(0,(int)(indexScroll.y/48));
                int end=Math.Min(matches.Count,first+(int)(list.height/48)+2);
                for(int i=first;i<end;i++)
                {
                    var item=matches[i];
                    var row=new Rect(0,i*48,rw,47);
                    if(current==item){Widgets.DrawBoxSolid(row,Selected);Widgets.DrawBoxSolid(new Rect(0,row.y,3,47),Accent);}
                    Widgets.DrawHighlightIfMouseover(row);
                    Widgets.Label(new Rect(10,row.y+1,rw-14,24),item.Title.Truncate(rw-16));
                    Text.Font=GameFont.Tiny;
                    Widgets.Label(new Rect(10,row.y+25,rw-14,21),item.Family+"   /   "+item.Kind);
                    Text.Font=GameFont.Small;
                    TooltipHandler.TipRegion(row,item.Title);
                    if(Widgets.ButtonInvisible(row)){current=item;articleScroll=Vector2.zero;}
                }
            }
            finally {Widgets.EndScrollView();}
            Widgets.Label(new Rect(3,h-29,left,28),$"找到 {matches.Count} 条");
            DrawPage(new Rect(left+14,142,w-left-14,h-142));
        }
        finally {Text.Font=oldFont;}
    }

    private void DrawPage(Rect area)
    {
        var p=current;
        var thing=p.Source as ThingDef;
        Widgets.DrawBoxSolid(area,Panel);
        float x=area.x+16, y=area.y+12, w=area.width-32;
        Widgets.Label(new Rect(x,y,w,26),p.Family+"    /    "+p.Kind);
        if(thing!=null)
        {
            Widgets.DefIcon(new Rect(x,y+32,62,62),thing);
            if(Current.Game!=null && Widgets.ButtonText(new Rect(x+w-108,y,108,28),"详细属性"))
                Find.WindowStack.Add(new Dialog_InfoCard(thing));
        }
        float inset=thing==null ? 0 : 74;
        Text.Font=GameFont.Medium;
        var title=new Rect(x+inset,y+38,w-inset,60);
        Widgets.Label(title,p.Title.Truncate(title.width));
        TooltipHandler.TipRegion(title,p.Title);
        Text.Font=GameFont.Small;
        float top=y+(thing==null?84:108);
        Widgets.DrawBoxSolid(new Rect(x,top-9,w,1),Accent);
        var view=new Rect(x,top,w,area.yMax-top-14);
        float width=w-22;
        string text=p.Body;
        if(p.Kind!="指南" && p.Kind!="配方")text+="\n\n说明中的固定数值为基础值。自定义倍率见「通用 → 本局使用的全局设置」。";
        var content=new Rect(0,0,width,Text.CalcHeight(text,width)+10);
        Widgets.BeginScrollView(view,ref articleScroll,content);
        try { Widgets.Label(content,text); }
        finally {Widgets.EndScrollView();}
    }
}
