"""按工坊本地宿主与 Core/Biotech 父链核对共生体，不应用运行时补丁。"""
import sys
from pathlib import Path
import xml.etree.ElementTree as ET
base=Path(sys.argv[1]) if len(sys.argv)>1 else Path('E:/SteamLibrary/steamapps')
game=base/'common/RimWorld/Data'; ws=base/'workshop/content/294100'
roots=[game/'Core/Defs',game/'Biotech/Defs',ws/'2973169158/1.6/Defs',ws/'2973169158/1.6/Mods/Biotech/Defs',ws/'3853558632/1.7/Defs',Path('1.7/Defs'),*[Path('Compat')/p/'Defs' for p in ('Biotech','AlphaMechs','ReinforcedMechs')]]
parents={}; defs={}; routes=[]
for root in roots:
 for file in sorted(root.rglob('*.xml')):
  for d in ET.parse(file).getroot():
   if d.get('Name'):parents[d.tag,d.get('Name')]=d
   if d.findtext('defName'):defs[d.tag,d.findtext('defName')]=d
   if d.tag=='NullIE.VexRoute' and d.findtext('host') and d.findtext('load'): routes.append(d)
def get(d,p,default='?'):
 while d is not None:
  if d.findtext(p)!=None:return d.findtext(p)
  d=parents.get((d.tag,d.get('ParentName')))
 return default
def data(n):
 t=defs['ThingDef',n]; k,=[d for (tag,_),d in defs.items() if tag=='PawnKindDef' and get(d,'race')==n and (d.findtext('defName')==n or ('PawnKindDef',n) not in defs)]; b=defs.get(('BodyDef',get(t,'race/body'))); part=defs.get(('BodyPartDef',get(b,'corePart/def')))
 hp=float(get(t,'race/baseHealthScale',1))*float(get(part,'hitPoints',0));cp=int(get(k,'combatPower')); sh=float(get(t,'statBases/ArmorRating_Sharp',0));speed=get(t,'statBases/MoveSpeed'); power=float(get(t,'tools/li/power',0)); cd=float(get(t,'tools/li/cooldownTime',1)); v='verbs/li/'; bullet=get(t,v+'defaultProjectile',''); q=defs.get(('ThingDef',bullet)); burst=int(get(t,v+'burstShotCount',1)); cycle=float(get(t,v+'warmupTime',0))+float(get(t,v+'defaultCooldownTime',0))+(burst-1)*float(get(t,v+'ticksBetweenBurstShots',0))/60
 attack=f"{burst}×{get(q,'projectile/damageAmountBase')}@{get(t,v+'range')}" if bullet else f'近{power/cd:.1f}'
 if bullet and cycle>0:
  attack+=f"，12格 {burst*float(get(q,'projectile/damageAmountBase',0))*float(get(t,v+'accuracyShort',1))/cycle:.2f}"
 return cp,hp,sh,speed,attack,get(t,'label',n),get(t,'race/body')
print('|共生体 / 宿主|战斗点|点比|核心耐久|锐甲|移速|共生体主攻击|负载/日耗|宿主身体|');print('|'+'---|'*9)
assert len(routes)==23
for r in routes:
 h=r.findtext('host');n=r.findtext('output');a=data(n);b=data(h);print(f'|{a[5]} / {h}|{a[0]}/{b[0]}|{a[0]/b[0]:.1%}|{a[1]:g}/{b[1]:g}|{a[2]:.0%}/{b[2]:.0%}|{a[3]}/{b[3]}|{a[4]}|{get(r,"load")}/{get(r,"upkeep")}|{b[6]}|')
