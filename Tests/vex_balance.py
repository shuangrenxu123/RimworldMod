"""离线平衡复查。仓库根目录运行 python Tests/vex_balance.py [游戏目录] [VFEI2 版本目录]。"""
import math, random, struct, sys
from pathlib import Path
import xml.etree.ElementTree as ET
from statistics import median

base = Path(sys.argv[1]) if len(sys.argv)>1 else Path('E:/SteamLibrary/steamapps/common/RimWorld')
core = base/'Data/Core/Defs'
vfe = Path(sys.argv[2]) if len(sys.argv)>2 else base.parents[1]/'workshop/content/294100/3309003431/1.7'
pre = 'NullIE_Vex_'

def defs(files):
    return [d for f in sorted(files) for d in ET.parse(f).getroot()]

vx = defs([*Path('1.7/Defs').glob('Vex*.xml'), *Path('Compat/Biotech/Defs').glob('Vex*.xml')])
all_defs = vx + defs((vfe/'Defs/ThingDefs_Races').glob('*.xml')) + defs((core/'ThingDefs_Misc/Weapons').glob('Ranged*.xml')) + defs((core/'Bodies').glob('*.xml')) + defs([core/'ThingDefs_Races/Races_Mechanoid.xml'])
things = {d.findtext('defName'):d for d in all_defs if d.tag=='ThingDef' and d.findtext('defName')}
parents = {d.get('Name'):d for d in all_defs if d.get('Name')}
kinds = {d.findtext('defName'):d for d in all_defs if d.tag=='PawnKindDef'}
hediffs = {d.findtext('defName'):d for d in vx if d.tag=='HediffDef'}
routes = {d.findtext('output'):d for d in vx if d.tag=='NullIE.VexRoute' and d.findtext('load')}

def val(d, path, default=None):
    while d is not None:
        if d.findtext(path) is not None: return float(d.findtext(path))
        d=parents.get(d.get('ParentName'))
    if default is None: raise ValueError(path)
    return default

def table(header,rows):
    print('\n|'+header+'|'); print('|'+'---|'*(header.count('|')+1))
    for row in rows: print('|'+'|'.join(map(str,row))+'|')
    print()

print('# 维克萨数值复查 · 离线基线\n\n游戏 '+(base/'Version.txt').read_text(encoding='utf-8-sig').strip()+'；原始目标取自 c895c96 的 A 表，对照基线 0653878，受测对象为当前工作树。复跑：`python Tests/vex_balance.py`。本表不是游戏战报。')
print('\n## A 表逐字段差异（目标 → 当前）')
text=Path('docs/维克萨数值与平衡设计.md').read_text(encoding='utf-8')
rows=[l.strip('|').split('|') for l in text.split('## B')[0].splitlines() if l.startswith('|')][2:]
keys='Scrapper Stitcher Ripsaw Riveter Ironclad Breacher Larva Capacitor Queen Fabricator Dreadnought'.split()
assert len(rows)==len(keys)
stat='statBases/'; tool='tools/li/'
result=[]
for row,key in zip(rows,keys):
    n=pre+key; t=things[n]; assert row[0].split('（')[0] in t.findtext('label')
    want=[s.strip() for c in row[1:] for s in c.split('/')]
    got=[val(kinds[n],'combatPower'),val(t,'race/baseBodySize'),val(t,'race/baseHealthScale'),val(t,stat+'MoveSpeed'),*[100*val(t,stat+'ArmorRating_'+s) for s in ('Sharp','Blunt','Heat')],val(t,tool+'power'),val(t,tool+'cooldownTime'),100*val(t,tool+'armorPenetration'),100*val(t,'comps/li/mechanization')]
    diff=[]
    for field,w,g in zip('点数 体型 生命 移速 锐甲% 钝甲% 热甲% 伤害 间隔 穿甲% 机械化%'.split(),want,got,strict=True):
        if w=='待定' or not math.isclose(float(w),g): diff.append(f'{field} {w}→{g:g}')
    result.append([t.findtext('label'),'；'.join(diff) or '一致',f'{got[7]/got[8]:.2f}',int(val(t,'comps/li/organSlots'))])
table('成员|差异|主攻击裸近战伤害/秒|槽',result)
print('## 贴身主攻击压力测试\n\n双方仅用第一把近战工具，从贴身、同时就绪开始；每次 75% 命中。按锐/钝甲扣对应穿甲，有效甲 a 在 0–2 之间，随机数小于 a/2 阻挡、小于 a 半伤。所有命中只打核心 Shell，耐久为部件基础值×生命倍率，不取整；同刻伤害同时结算。每组 100 个种子，交换两套随机流，共 200 次。结果只衡量核心耐久与攻击循环，不等于实战胜率。未模拟部位抽取、流血、疼痛、其他工具、技能、距离、断肢、AI 或群战。锯刃对照差 5 点；熔甲两组严格同点。')
shell=next(val(d,'hitPoints') for d in all_defs if d.tag=='BodyPartDef' and d.findtext('defName')=='Shell')

def profile(n,mods=(),hp=None):
    d=things[n]; cap=d.findtext(tool+'capacities/li'); assert cap in ('Cut','Blunt','Bite','Stab')
    assert d.findtext('race/body','NullIE_Vex_Chassis') in ('BeetleLikeWithClaw','NullIE_Vex_Chassis')
    def mod(k,factor=True):
        p='stages/li/'+('statFactors/' if factor else 'statOffsets/')+k
        return (math.prod if factor else sum)(val(hediffs[pre+'Module'+m],p,int(factor)) for m in mods)
    return (shell*(hp or val(d,'race/baseHealthScale')),val(d,tool+'power')*mod('MeleeDamageFactor'),round(60*val(d,tool+'cooldownTime')*mod('MeleeCooldownFactor')),val(d,tool+'armorPenetration'),int(cap=='Blunt'),*[val(d,stat+'ArmorRating_'+k)+mod('ArmorRating_'+k,False) for k in ('Sharp','Blunt')])

def duel(a,b,seed,swap):
    rng=[random.Random(2*seed+swap),random.Random(2*seed+1-swap)]
    hp=[a[0],b[0]]; ready=[0,0]; units=(a,b)
    while min(hp)>0:
        tick=min(ready)
        if tick>36000: raise ValueError('超时')
        for i,u in enumerate(units):
            if ready[i]!=tick: continue
            ready[i]+=u[2]; hit,roll=rng[i].random(),rng[i].random()
            armor=max(0,min(2,units[1-i][5+u[4]]-u[3]))
            if hit<.75: hp[1-i]-=u[1]*(0 if roll<armor/2 else .5 if roll<armor else 1)
    return (int(hp[0]>0),int(hp[1]>0),tick/60,max(0,hp[0])/a[0])

out=[]
for k,ref in [('Ripsaw','Megawasp'),('Ripsaw','RoyalSpelopede'),('Ironclad','Tankroach'),('Ironclad','RoyalMegaspider')]:
    n=pre+k; other='VFEI2_'+ref; b=profile(other)
    for label,mods in [('原生',()),('液压',('Hydraulic',)),('装甲',('Plate',)),('液压+装甲',('Hydraulic','Plate'))]:
        a=profile(n,mods); w,l,t,h=zip(*(duel(a,b,i,j) for i in range(100) for j in (0,1)))
        out.append([things[n].findtext('label')+' / '+ref, label, f'{a[0]:g} / {b[0]:g}', f'{sum(w)}/{200-sum(w)-sum(l)}/{sum(l)}',f'{median(t):.1f}',f'{sum(h)/2:.1f}%'])
table('对阵|配置|双方核心耐久|胜/平/负|中位秒|己方平均剩余核心',out)
print('## 只改变锯刃生命倍率的敏感性试验\n\n同一批随机流和对手，不改运行文件。下列为核心测试胜/平/负，用于筛选实机候选，不拿它拟合游戏胜率。')
out=[]
for hp in (1.2,1.6,1.8,2.0,2.2,2.4):
    row=[hp]
    for ref in ('Megawasp','RoyalSpelopede'):
        b=profile('VFEI2_'+ref)
        for mods in ((),('Hydraulic','Plate')):
            a=profile(pre+'Ripsaw',mods,hp); w,l,_,_=zip(*(duel(a,b,i,j) for i in range(100) for j in (0,1)))
            row.append(f'{sum(w)}/{200-sum(w)-sum(l)}/{sum(l)}')
    out.append(row)
table('生命倍率|对 Megawasp 原生|双改|对 RoyalSpelopede 原生|双改',out)
print('## 射击循环\n\n满命中裸输出 = 发数 × 单发 ÷（预热 + 冷却 + (发数−1) × 发间 tick / 60）。不含命中率、护甲、起火、溅射、技能、射击姿态与装备修正；低精度多弹武器尤其不能按此比例直接调伤。')

def shot(t):
    v=t.find('verbs/li'); p=things[v.findtext('defaultProjectile')]; count=int(val(v,'burstShotCount',1)); dmg=val(p,'projectile/damageAmountBase',0)
    cycle=val(v,'warmupTime')+(val(v,'defaultCooldownTime') if v.find('defaultCooldownTime') is not None else val(t,stat+'RangedWeapon_Cooldown'))+(count-1)*val(v,'ticksBetweenBurstShots',0)/60
    return f'{count}×{dmg:g}',val(v,'range'),cycle,count*dmg/cycle
out=[]
for k,g in [('Riveter',None),('Queen',None),('Lance','ChargeLance'),('Pike','Needle'),('Blaster','ChargeBlasterHeavy'),('Gunner','Minigun'),('Burner',None)]:
    d=things[pre+k]; burst,r,c,dps=shot(d); ref=shot(things['Gun_'+g]) if g else None
    out.append([d.findtext('label'),burst,r,f'{c:.2f}',f'{dps:.2f}',f'{g}：{ref[0]}，{ref[1]:g} 格，{ref[3]:.2f}/秒' if ref else '—',f'{dps/ref[3]:.1%}' if ref else '—'])
table('成员|连发|射程|周期秒|裸伤/秒|原版参照|裸伤比',out)
print('铸骸巨虫保持近战。燃烧型改为半径 1.5 的单发爆炸，原版半径 2.4；灼喉仍为直接火焰弹。')
out=[]
for k,g in [('Lance','ChargeLance'),('Pike','Needle'),('Blaster','ChargeBlasterHeavy'),('Gunner','Minigun')]:
    t=things[pre+k]; ref=things['Gun_'+g]; row=[t.findtext('label')]
    for band in ('Short','Medium'):
        a=shot(t)[3]*val(t,'verbs/li/accuracy'+band); b=shot(ref)[3]*val(ref,stat+'Accuracy'+band); row.extend([f'{a:.2f}/{b:.2f}',f'{a/b:.1%}'])
    out.append(row)
print('按 12/25 格精度系数修正（不含射手状态、护甲、散射误伤和掩体）。无装备器官默认系数 1，不能只对比裸伤。')
table('成员|12 格自身/宿主|比例|25 格自身/宿主|比例',out)
print('\n## 核心部件与女王预算\n\n按本机未打补丁的身体定义，以核心部件基础耐久乘生命倍率，不等于整只生物血量或战斗力。')
parts={d.findtext('defName'):d for d in all_defs if d.tag=='BodyPartDef'}
bodies={d.findtext('defName'):d.findtext('corePart/def') for d in all_defs if d.tag=='BodyDef'}
out=[]
for key in ('Blade','Lance','Pike','Blaster','Burner','Gunner'):
    n=pre+key; host=routes[n].findtext('host'); d=things[host]
    while not d.findtext('race/body'): d=parents[d.get('ParentName')]
    part=bodies[d.findtext('race/body')]; a=shell*val(things[n],'race/baseHealthScale'); b=val(parts[part],'hitPoints')*val(things[host],'race/baseHealthScale')
    out.append([things[n].findtext('label'),host,f'{val(kinds[n],"combatPower")/val(kinds[host],"combatPower"):.1%}',f'{a:g} / {b:g}',f'{a/b:.1%}',f'{val(things[n],stat+"ArmorRating_Sharp"):.0%} / {val(things[host],stat+"ArmorRating_Sharp"):.0%}'])
table('共生体|宿主|点数比|核心耐久|耐久比|锐甲',out)
q=things[pre+'Queen'].find('comps/li[@Class="NullIE.VexQueenProps"]'); period=val(q,'channelTicks')+val(q,'reclaimCooldown'); life=val(q,'droneLife')
print(f'单女王：读条 {val(q,"channelTicks")/60:g} 秒，完成后冷却 {val(q,"reclaimCooldown")/60:g} 秒，铸卫存活 {life/60:g} 秒。即使无伤且遗骸无限，每次一只，稳态峰值也只有 {math.ceil(life/period)} 只，达不到配置上限 {val(q,"maxActive"):g}。敌方维修理论上限 {val(q,"repairBudget")*val(q,"repairLimit")*val(q,"repairAmount"):g} 点，未计伤口不足和阶段切换。')
print('\n## 寄生与维护\n\n按完整度 30/50/70/90% 四档，生质向上取整；不含侵染、母虫和催化。常规寄生另需一只幼虫。')
larva=next(d for t in vx for d in t.findall('comps/li/options/li') if d.findtext('kind')==pre+'Larva'); fee=int(val(larva,'cost'))
out=[]
for n,d in routes.items():
    if not d.findtext('host'): continue
    amount=int(val(d,'biomass')); days=val(d,'days'); cost=[(amount*x+99)//100 for x in (160,125,100,85)]
    out.append([things[n].findtext('label'),kinds[n].findtext('combatPower'),d.findtext('low')+'–'+d.findtext('high'),'/'.join(map(str,cost)),'/'.join(f'{days*x:g}' for x in (1.5,1.2,1,.9)),d.findtext('components')+'/'+d.findtext('advanced'),d.findtext('load'),d.findtext('upkeep'),amount+fee])
table('成员|点|消化|四档费用|四档天数|工业/高级|负载|日耗|标准档含幼虫',out)
print(f'幼虫每只 {fee} 生质、{val(larva,"ticks")/60000:g} 天。下表按单图、持续生成、无改造，按 C# 单精度逐虫逐小时重放还账，不含建造、战损和人工。稳定补给假设每 15 天期初获得一具 70% 蜈蚣消化产物，非袭击频率预测。')

def f(x): return struct.unpack('f',struct.pack('f',x))[0]
team=[routes[pre+k] for k in ['Blade']*4+['Lance']*2+['Blaster']]; load=sum(int(val(d,'load')) for d in team)
print(f'4 蚀刃 + 2 蚀矛 + 1 重炮，负载 {load}；日耗 {sum(val(d,"upkeep") for d in team):g}；含幼虫初始投入 {sum(int(val(d,"biomass"))+fee for d in team)} 生质。')

rules=next(d for d in vx if d.tag=='NullIE.VexRules')
slow,halt,sleep,recover=[int(val(rules,key)) for key in ('slowHours','haltHours','sleepHours','recoveryHours')]
def run(days,start,period):
    stock=start; debt=[0.]*len(team); fail=[0]*len(team); pay=0; hours=0
    for h in range(days*24):
        if h%360==0: stock+=period
        for i,r in enumerate(team):
            debt[i]=f(debt[i]+f(f(val(r,'upkeep'))/24)); due=math.floor(f(debt[i]+f(.00001)))
            fail[i]=max(0,fail[i]-recover) if stock>=max(1,due) else min(sleep,fail[i]+1)
            paid=min(stock,due); stock-=paid; pay+=paid; debt[i]=max(0,f(debt[i]-paid))
            hours+=int(fail[i]>=halt)
    return [pay,stock,f'{sum(debt):.3f}',hours]
heavy=team[-1]; income=int(val(heavy,'low')+.7*(val(heavy,'high')-val(heavy,'low')))
table('情景|天|已付|余库存|累计未付含尾数|停摆及休眠虫时',[[label,days,*run(days,start,period)] for label,start,period in [('工业储备200',200,0),('每季补'+str(income),0,income),('完全断供',0,0)] for days in (30,60,120)])
print(f'库存 200 使用同图两巢，另配节点。按小时检查可用整数库存，不预扣小数。第 {slow} 小时迟缓、第 {halt} 小时停摆、第 {sleep} 小时休眠。恢复每小时消去 {recover} 小时惩罚，未清整数账单不能恢复。')
cap=int(val(things[pre+'ColonyHive'],'comps/li/fuelCapacity'))
debt=0; stock=0; missed=0; payments=[]; restored=None
for h in range(1,120*24+25):
    if h in (2881,2882):stock=cap
    debt=f(debt+f(f(val(routes[pre+'Brood'],'upkeep'))/24)); due=math.floor(f(debt+f(.00001)))
    missed=max(0,missed-recover) if stock>=max(1,due) else min(sleep,missed+1)
    paid=min(stock,due); stock-=paid; debt=max(0,f(debt-paid))
    if h>2880:
        payments.append(paid)
        if missed==0 and restored is None:restored=h-2880
assert payments[:2]==[100,44] and restored==13
print(f'单巢蚀巢断供 120 天后，连续两小时补满，分两次还款 {payments[0]} + {payments[1]}；从首次还款起第 {restored} 个结算小时完全恢复。欠款尾数保留，正常技能仍需全额。')
