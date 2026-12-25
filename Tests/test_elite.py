from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1] / '1.7' / 'Defs'
DEFS = ET.parse(ROOT / 'Elite.xml')
P = 'NullIE_Elite_'
ELITES = {n.findtext('defName').removeprefix('NullIE_'): comp
          for file in ROOT.glob('*.xml') for n in ET.parse(file).findall('ThingDef')
          for comp in n.findall("comps/li[@Class='NullIE.EliteProps']")}


class EliteTests(unittest.TestCase):
    def test_traits(self):
        expected = {'Queen': 'Regrowth Trample RoyalWill Crown', 'Guard': 'Counter Insulation',
                    'Vex_Queen': 'Foundry Hydraulics Nerves', 'Vex_Dreadnought': 'Stamp Composite Siege',
                    'Vex_Fabricator': 'Symbiosis', 'Vex_Ironclad': 'Fused', 'Vex_Breacher': 'Breach'}
        self.assertEqual(set(ELITES), set(expected))
        for key, ids in expected.items():
            self.assertEqual([x.text for x in ELITES[key].findall('traits/li')], [P+s for s in ids.split()])
        effects = DEFS.findall('HediffDef[defName]')
        self.assertEqual(len(effects), 15)
        for item in effects:
            self.assertTrue(item.findtext('label'))
            self.assertIn(r'\n\n', item.findtext('description'))

    def test_regeneration(self):
        for unit, values in [('Queen',(600,1,0)), ('Vex_Queen',(600,2,900)), ('Vex_Fabricator',(900,1,1800))]:
            self.assertEqual(tuple(int(ELITES[unit].findtext(k,'0')) for k in ('interval','heal','quiet')),values)
        self.assertEqual(sum(c.find('heal') is not None for c in ELITES.values()),3)

    def test_splash(self):
        for trait, amount, cd in [('Trample',8,240), ('Hydraulics',10,240), ('Stamp',14,180), ('Breach',8,300)]:
            node = DEFS.find(f"HediffDef[defName='{P+trait}']")
            self.assertEqual(node.findtext('hediffClass'), 'NullIE.EliteStrike')
            effect = node.find('modExtensions/li')
            self.assertEqual(int(effect.findtext('damage')),amount)
            self.assertEqual(int(effect.findtext('cooldown')),cd)
            self.assertEqual(effect.findtext('buildings')=='true',trait=='Breach')
        self.assertEqual(DEFS.findtext("DamageDef[defName='NullIE_BreachShock']/buildingDamageFactor"),'1')

    def test_emp_and_armor(self):
        for unit, values in [('Queen',(12,.2,4.9,1200)), ('Guard',(8,.3,0,480))]:
            self.assertEqual(tuple(float(ELITES[unit].findtext(k,'0')) for k in ('retaliation','chance','radius','cooldown')),values)
        for unit, threshold, offset in [('Vex_Ironclad',.8,.1), ('Vex_Dreadnought',.7,.15)]:
            self.assertEqual(float(ELITES[unit].findtext('threshold')),threshold)
            key=ELITES[unit].findtext('armor')
            stages=DEFS.findall(f"HediffDef[defName='{key}']/stages/li")
            self.assertIsNone(stages[0].find('statOffsets'))
            for stat in ('Sharp','Blunt'):
                self.assertEqual(float(stages[1].findtext('statOffsets/ArmorRating_'+stat)),offset)
