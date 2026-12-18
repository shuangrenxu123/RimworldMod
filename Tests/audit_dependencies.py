from pathlib import Path
import sys
import xml.etree.ElementTree as E
from test_geneline import ROOT
game=Path(sys.argv[1]) if len(sys.argv)>1 else Path("E:/SteamLibrary/steamapps/common/RimWorld")
workshop=Path(sys.argv[2]) if len(sys.argv)>2 else Path("E:/SteamLibrary/steamapps/workshop/content/294100")
base=workshop/"3309003431/1.7"
framework=workshop/"2023507013"
roots=[game/"Data/Core/Defs",framework/"Defs",framework/"1.7/Defs",base/"Defs",ROOT/"1.7/Defs"]
parents=set()
defs={}
for directory in roots:
    for file in directory.rglob("*.xml"):
        tree=E.parse(file).getroot()
        for el in tree:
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
for el in own:
    if el.get("ParentName"):assert el.get("ParentName") in parents,el.get("ParentName")
    for node in el.iter():
        if node.tag in lookup and len(node)==0:check(lookup[node.tag],node.text)
        if node.tag=="insects":
            for item in node:check("PawnKindDef",item.tag)
        if node.tag in ("costList","killedLeavings"):
            for item in node:check("ThingDef",item.tag)
        for path,kind in [("researchPrerequisites/li","ResearchProjectDef"),("hiveGenelinesToSpawn/li","VFEInsectoids.InsectGenelineDef"),("thingDefs/li","ThingDef"),("recipeUsers/li","ThingDef"),("lifeStageAges/li/def","LifeStageDef"),("extraDamages/li/def","DamageDef"),("extraMeleeDamages/li/def","DamageDef"),("capacities/li","ToolCapacityDef")]:
            for v in node.findall(path):check(kind,v.text)
assert defs["ThingDef","NullIE_Core"].get("ParentName")=="VFEI2_PherocoreBase"
patch=E.parse(ROOT/"1.7/Patches/QuestAnimals.xml").getroot().findtext(".//xpath")
assert len(E.parse(base/"Defs/AnimalsDisabledFromQuestsDef/AnimalsDisabledFromQuestsDef.xml").getroot().findall(patch.removeprefix("Defs/")))==1
print(f"已核对 {len(own)} 个基础定义、{found} 处有类型的主要引用和女王任务补丁；未使用付费 DLC 定义库。")
