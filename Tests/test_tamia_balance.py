import unittest
from pathlib import Path
from xml.etree import ElementTree as ET
from math import prod
from test_geneline import ROOT

CORE = Path(r'E:\SteamLibrary\steamapps\common\RimWorld\Data\Core\Defs')

def definitions(files):
    return {e.findtext('defName') or e.get('Name'):e for file in files for e in ET.parse(file).getroot() if e.tag!='PawnKindDef'}

class TamiaBalance(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.d=definitions((ROOT/'1.7/Defs').glob('Tamia*.xml'))
        if CORE.exists():
            cls.base=definitions(p for folder in ('ThingDefs_Buildings','ThingDefs_Items','ThingDefs_Plants') for p in (CORE/folder).glob('*.xml'))

    def stat(self,key,path):
        return float(self.d[key].findtext('statBases/'+path))

    @unittest.skipUnless(CORE.exists(),'需要本机原版定义')
    def test_yield(self):
        basin=self.base['HydroponicsBasin']; rice=self.base['Plant_Rice']; brew=self.d['NullIE_Tam_Brew']
        area=prod(map(int,basin.findtext('size').strip('()').split(',')))
        grain=float(self.base['PlantFoodRawBase'].findtext('statBases/Nutrition'))
        reference=area*float(rice.findtext('plant/harvestYield'))*grain*float(basin.findtext('fertility'))*.55/float(rice.findtext('plant/growDays'))
        need=float(brew.findtext('needs/li/amount')); days=float(brew.findtext('days'))
        unit=self.stat('NullIE_Tam_Honey','Nutrition'); amount=int(float(brew.findtext('outputNutrition'))/unit+.0001)
        def net(success,delay=0): return (amount*unit*success-need)/(days+delay)
        self.assertAlmostEqual(reference,.616);self.assertEqual(amount,110)
        self.assertGreater(net(.90,.25),reference);self.assertLess(net(.85),reference)
        print(f'\n水培={reference:.3f}，阳蜜={amount}份，成功率100/95/90/85%：{[round(net(p),4) for p in (1,.95,.90,.85)]}，90%且延误6小时={net(.9,.25):.4f}，平衡点={(reference*days+need)/(unit*amount):.2%}')
        algae=self.d['NullIE_Tam_Algae'];self.assertAlmostEqual(float(algae.findtext('plant/growDays'))/.55,4)
        self.assertEqual(need/self.stat('NullIE_Tam_Algae','Nutrition'),7)

    @unittest.skipUnless(CORE.exists(),'需要本机原版定义')
    def test_materials(self):
        for stat in ['MedicalPotency','MedicalQualityMax']:
            self.assertLess(float(self.base['MedicineHerbal'].findtext('statBases/'+stat)),self.stat('NullIE_Tam_Gel',stat))
            self.assertLess(self.stat('NullIE_Tam_Gel',stat),float(self.base['MedicineIndustrial'].findtext('statBases/'+stat)))
        for stat in ['StuffPower_Armor_Sharp','StuffPower_Armor_Blunt']:
            self.assertLess(float(self.base['Cloth'].findtext('statBases/'+stat)),self.stat('NullIE_Tam_Thread',stat))
            self.assertLess(self.stat('NullIE_Tam_Thread',stat),float(self.base['DevilstrandCloth'].findtext('statBases/'+stat)))

    def test_shell(self):
        for armor in ('ArmorRating_Blunt','ArmorRating_Sharp'):
            original=self.stat('NullIE_Tam_Smith',armor)
            stages=self.d['NullIE_Tam_Soft'].findall('stages/li')
            self.assertEqual([round(1+float(s.findtext('statOffsets/'+armor))/original,3) for s in stages],[.5,.75,.9])
        for armor,days in [('Light',10),('Mineral',15),('Steel',20)]:
            self.assertEqual(int(self.d['NullIE_Tam_'+armor].findtext('comps/li/disappearsAfterTicks')),days*60000)

    def test_workflow(self):
        self.assertEqual(self.d['NullIE_Tam_Tree'].findtext('.//nodeClass'),'NullIE.TamiaRender')
        for caste in ['Bee','Silk','Smith']:
            t=self.d['NullIE_Tam_'+caste]
            if t.tag=='PawnKindDef':
                t=next(e for e in ET.parse(ROOT/'1.7/Defs/Tamia.xml').findall('ThingDef') if e.findtext('defName')=='NullIE_Tam_'+caste)
            self.assertEqual(t.findtext('race/renderTree'),'NullIE_Tam_Tree')
            self.assertTrue(t.findtext('.//stageRoot').endswith(caste))
