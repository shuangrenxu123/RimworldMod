from pathlib import Path
import sys
import xml.etree.ElementTree as E
from test_geneline import ROOT
biotech='--biotech' in sys.argv
if biotech: sys.argv.remove('--biotech')
packs={'AlphaMechs':'2973169158/1.6','ReinforcedMechs':'3853558632/1.7','NPCMechs':None,'MechanoidUpgrades':'3365118555/1.6','Genetics':'2801160906/1.7','DroneFactory':'3733951755/1.7'}
selected=[]
for arg in sys.argv[1:]:
    if arg.startswith('--pack='):
        selected.extend(packs if arg=='--pack=all' else [arg.split('=',1)[1]])
        sys.argv.remove(arg)
game=Path(sys.argv[1]) if len(sys.argv)>1 else Path("E:/SteamLibrary/steamapps/common/RimWorld")
workshop=Path(sys.argv[2]) if len(sys.argv)>2 else Path("E:/SteamLibrary/steamapps/workshop/content/294100")
base=workshop/"3309003431/1.7"
framework=workshop/"2023507013"
roots=[game/"Data/Core/Defs",framework/"Defs",framework/"1.7/Defs",base/"Defs",ROOT/"1.7/Defs"]
if biotech: roots.extend([game/'Data/Biotech/Defs',ROOT/'Compat/Biotech/Defs'])
for pack in selected:
    if packs[pack]:roots.append(workshop/packs[pack]/'Defs')
    if pack=='AlphaMechs' and biotech:roots.append(workshop/packs[pack]/'Mods/Biotech/Defs')
    roots.append(ROOT/'Compat'/pack/'Defs')
    assert list(roots[-1].glob('VexRoutes*.xml'))
    print(pack,end=' ')
parents=set()
defs={}
for directory in roots:
    for file in directory.rglob("*.xml"):
        tree=E.parse(file).getroot()
        for el in tree:
            if not biotech and el.get('MayRequire','').lower()=='ludeon.rimworld.biotech':continue
            if el.get("Name"):parents.add(el.get("Name"))
            if el.findtext("defName"):defs[(el.tag,el.findtext("defName"))]=el
own=[e for (tag,key),e in defs.items() if key.startswith("NullIE_")]
assert len(own)>=20
lookup={"defaultProjectile":"ThingDef","hive":"ThingDef","turretGunDef":"ThingDef","thingToSpawn":"ThingDef","leatherDef":"ThingDef","useMeatFrom":"ThingDef","boss":"PawnKindDef","insect":"PawnKindDef","spawn":"PawnKindDef","geneline":"VFEInsectoids.InsectGenelineDef","wave":"VFEInsectoids.InsectWaveDef","addsHediff":"HediffDef","damageDef":"DamageDef","soundCast":"SoundDef","soundDeath":"SoundDef","soundAngry":"SoundDef","spawnSound":"SoundDef","soundCall":"SoundDef","body":"BodyDef"}
found=0
def check(kind,key):
    global found
    assert (kind,key) in defs,(kind,key)
    found+=1
lookup.update({'challenger':'PawnKindDef','drone':'PawnKindDef','kind':'PawnKindDef','core':'ThingDef',
               'signal':'HediffDef','frenzy':'HediffDef','soundCastTail':'SoundDef','rules':'NullIE.VexRules','effect':'HediffDef','rush':'HediffDef','heat':'HediffDef',
               'research':'ResearchProjectDef','linkedBodyPartsGroup':'BodyPartGroupDef','trainability':'TrainabilityDef'})
for el in own + E.parse(ROOT/'1.7/Defs/VexaraInsects.xml').findall('ThingDef[@Name]'):
    for path,kind in [('factions/li','FactionDef'),('comps/li/cloak','HediffDef'),('input','ThingDef'),('site','SitePartDef')]:
        for item in el.findall(path):
            if not biotech and item.get('MayRequire','').lower()=='ludeon.rimworld.biotech':continue
            check(kind,item.text)
    if el.tag in ('NullIE.VexModule','NullIE.VexRoute'):
        for field,kind in [('part','BodyPartDef'),('sample','ThingDef'),('host','ThingDef'),('output','PawnKindDef')]:
            if el.findtext(field):check(kind,el.findtext(field))
    for path,kind in [('races/li','ThingDef'),('requiredAnalyzed/li','ThingDef'),('linkWithSite','SitePartDef'),('modExtensions/li/part','SitePartDef'),('.//eligibleMechs/li','ThingDef'),('race/renderTree','PawnRenderTreeDef')]:
        for field in el.findall(path):check(kind,field.text)
    for elite in el.findall("comps/li[@Class='NullIE.EliteProps']"):
        for path in ('traits/li', 'armor', 'siege'):
            for field in elite.findall(path): check('HediffDef',field.text)
    if el.tag == 'NullIE.TamiaPlan':
        for path,kind in [('needs/li/item','ThingDef'),('product','ThingDef'),('armor','HediffDef')]:
            for field in el.findall(path):check(kind,field.text)
    if el.tag == 'ManeuverDef':
        check('ToolCapacityDef', el.findtext('requiredCapacity'))
        check('DamageDef', el.findtext('verb/meleeDamageDef'))
    if el.tag == 'BodyDef':
        for part in el.findall('.//def'): check('BodyPartDef',part.text)
        for group in el.findall('.//groups/li'): check('BodyPartGroupDef',group.text)
    if el.tag == 'PawnKindDef': check('ThingDef',el.findtext('race'))
    for power in el.findall("comps/li[@Class='NullIE.VexPhysiology']/power"): check('NullIE.VexPower',power.text)
    for stat in el.findall('.//statFactors/*') + el.findall('statBases/*') + el.findall('.//statOffsets/*'): check('StatDef',stat.tag)
    if el.get("ParentName"):assert el.get("ParentName") in parents,el.get("ParentName")
    for node in el.iter():
        if el.tag=='HediffDef' and el.findtext('defName','').startswith('NullIE_Graft_') and node.tag=='kind':
            assert el.findtext('defName') == 'NullIE_Graft_'+node.text
        elif el.tag=='NullIE.TamiaPlan' and node.tag=='kind':
            assert node.text in ('Juice','Protein','Rock','Rot','Item')
        elif node.tag in lookup and len(node)==0:check(lookup[node.tag],node.text)
        if node.tag=="insects":
            for item in node:check("PawnKindDef",item.tag)
        if node.tag in ("costList","killedLeavings"):
            for item in node:check("ThingDef",item.tag)
        for path,kind in [("hosts/li","ThingDef"),("leavingsBlacklist/li","ThingDef"),("researchPrerequisites/li","ResearchProjectDef"),("hiveGenelinesToSpawn/li","VFEInsectoids.InsectGenelineDef"),("thingDefs/li","ThingDef"),("recipeUsers/li","ThingDef"),("lifeStageAges/li/def","LifeStageDef"),("extraDamages/li/def","DamageDef"),("extraMeleeDamages/li/def","DamageDef"),("capacities/li","ToolCapacityDef")]:
            for v in node.findall(path):check(kind,v.text)
for el in own:
    if el.tag == 'ResearchProjectDef':
        check('ResearchTabDef', el.findtext('tab'))
        for p in el.findall('prerequisites/li'): check('ResearchProjectDef', p.text)
    if el.tag == 'RecipeDef':
        if el.find('researchPrerequisite') is not None: check('ResearchProjectDef', el.findtext('researchPrerequisite'))
        for product in el.findall('products/*'): check('ThingDef', product.tag)
        if el.find('removesHediff') is not None:check('HediffDef',el.findtext('removesHediff'))
        for part in el.findall('appliedOnFixedBodyParts/li'):check('BodyPartDef',part.text)
enabled={x.get('IfModActive') for x in E.parse(ROOT/'LoadFolders.xml').findall('v1.7/li')
         if x.text in {'Compat/'+name for name in selected}}
if biotech:enabled.add('ludeon.rimworld.biotech')
for template in E.parse(ROOT/'1.7/Defs/InsectGrafts.xml').findall('RecipeDef[@Name]'):
    for user in template.findall('recipeUsers/li'):
        if user.get('MayRequire') and not set(user.get('MayRequire').split(',')) <= enabled:continue
        check('ThingDef',user.text)
    if template.find('researchPrerequisite') is not None:check('ResearchProjectDef',template.findtext('researchPrerequisite'))
biomass=defs['ThingDef','NullIE_Vex_Biomass']
assert biomass.findtext('graphicData/texPath')=='NullIE/Vexara/Item/Biomass'
assert biomass.findtext('graphicData/graphicClass')=='Graphic_Single'
assert (ROOT/'Textures/NullIE/Vexara/Item/Biomass.png').is_file()
for recipe in E.parse(ROOT/'1.7/Defs/VexaraBiomass.xml').findall('RecipeDef[@Name]'):
    for user in recipe.findall('recipeUsers/li'): check('ThingDef',user.text)
assert defs["ThingDef","NullIE_Core"].get("ParentName")=="VFEI2_PherocoreBase"
patch=E.parse(ROOT/"1.7/Patches/QuestAnimals.xml").getroot().findtext(".//xpath")
assert len(E.parse(base/"Defs/AnimalsDisabledFromQuestsDef/AnimalsDisabledFromQuestsDef.xml").getroot().findall(patch.removeprefix("Defs/")))==1
for entry in E.parse(ROOT/'1.7/Patches/QuestAnimals.xml').findall('.//value/li'): check('PawnKindDef',entry.text)
if biotech:
    for entry in E.parse(ROOT/'Compat/Biotech/Patches/QuestAnimals.xml').findall('.//value/li'): check('PawnKindDef',entry.text)
print('Core + Biotech' if biotech else 'Core（无 DLC）',f'已核对 {len(own)} 个定义、{found} 处有类型的主要引用和任务排除补丁。')
