import csv
import unittest
from test_geneline import defs, ROOT
from xml.etree import ElementTree as E

class Content(unittest.TestCase):
    def test_core_to_colony_and_queen(self):
        d=defs()
        for building in ("NullIE_ColonyHive","NullIE_Sentry"):
            self.assertEqual(d["ThingDef",building].findtext("costList/NullIE_Core"),"1")
        r=d["RecipeDef","NullIE_ImplantCore"]
        self.assertEqual(r.findtext("ingredients/li/filter/thingDefs/li"),"NullIE_Core")
        self.assertEqual(d["HediffDef",r.findtext("addsHediff")].findtext(".//spawn"),"NullIE_Queen")
        self.assertEqual(d["ThingDef","NullIE_SentryGun"].findtext(".//defaultProjectile"),"NullIE_RoyalSpine")
        pairs={n.findtext("insect"):n.findtext("insectType") for n in d["ThingDef","NullIE_ColonyHive"].findall(".//insectTypes/li")}
        self.assertEqual(pairs,{"NullIE_Worker":"Worker","NullIE_Lancer":"Hunter","NullIE_Guard":"Defender"})
        self.assertEqual(d["ThingDef","NullIE_Queen"].findtext(".//gender"),"Female")
        self.assertEqual(d["ThingDef","NullIE_Caller"].findtext(".//wave"),"NullIE_Challenge")
        self.assertEqual(d["VFEInsectoids.InsectMapGenDef","NullIE_StormMap"].findtext(".//hiveGenelinesToSpawn/li"),"NullIE_Storm")

    def test_art_handoff(self):
        expected=set()
        for directory in ("1.7/Defs","Compat/Achievements/Defs"):
            for file in (ROOT/directory).glob("*.xml"):
                root=E.parse(file).getroot()
                for node in root.iter():
                    if node.tag not in ("uiIconPath","texPath","waveIconPath"):continue
                    if file.name.startswith('Tamia'):
                        if node.text.startswith('Things/'):
                            self.assertIn(node.text, {'Things/Item/Resource/AnimalProductRaw/InsectJelly','Things/Item/Resource/Medicine/MedicineHerbal','Things/Item/Resource/Cloth','Things/Plant/Grass'})
                            continue
                        suffixes=('_south','_east','_north') if '/Pawn/' in node.text else ('',)
                        for suffix in suffixes:self.assertTrue((ROOT/'Textures'/(node.text+suffix+'.png')).is_file(),node.text)
                        continue
                    if file.name.startswith('Vex'):
                        self.assertTrue(node.text.startswith('NullIE/Vexara/'))
                        continue
                    self.assertTrue(node.text.startswith("NullIE/"))
                    suffixes=("_south","_east","_north") if "/Pawn/" in node.text else ("",)
                    expected.update("Textures/"+node.text+s+".png" for s in suffixes)
        with (ROOT/"docs/贴图文件.csv").open(encoding="utf-8-sig") as f:
            listed=[row[0] for row in list(csv.reader(f))[1:]]
        self.assertEqual(len(listed),35)
        self.assertEqual(set(listed),expected)
        load=E.parse(ROOT/"LoadFolders.xml").getroot().find("v1.7")
        self.assertEqual(load.find("li[@IfModActive='vanillaexpanded.achievements']").text,"Compat/Achievements")

    def test_balance_envelope(self):
        d=defs()
        for caste,power,cd,ap in (("Worker",7,2.1,.12),("Lancer",9,2.5,.14),("Guard",16,2.6,.22),("Queen",19,2.8,.26)):
            t=d["ThingDef","NullIE_"+caste]
            self.assertEqual(t.get("ParentName"),"VFEI2_BaseInsect")
            tool=t.find("tools/li")
            self.assertEqual(tuple(float(tool.findtext(k)) for k in ("power","cooldownTime","armorPenetration")),(power,cd,ap))
            self.assertEqual(d["PawnKindDef","NullIE_"+caste].get("ParentName"),"InsectKindBase")
