from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

BASE = Path(__file__).resolve().parents[1] / '1.7'
P = 'NullIE_Vex_'
DEFS = {(e.tag, e.findtext('defName')): e for f in (BASE/'Defs').glob('Vexara*.xml') for e in ET.parse(f).getroot()}


def get(name, kind='ThingDef'):
    return DEFS[kind, P+name]


class Hive(unittest.TestCase):
    def test_pools(self):
        regular = {P+n for n in 'Scrapper Stitcher Ripsaw Riveter Ironclad Breacher'.split()}
        gene = get('Geneline', 'VFEInsectoids.InsectGenelineDef')
        self.assertEqual({e.tag for e in gene.find('insects')}, regular)
        self.assertEqual(get('WildHive').findtext('.//geneline'), P+'Geneline')
        hive = get('ColonyHive')
        self.assertEqual({e.text for e in hive.findall('.//insect')}, regular)
        self.assertEqual([(e.findtext('kind'), e.findtext('research'), int(e.findtext('cost')), int(e.findtext('ticks'))) for e in hive.findall('.//options/li')],
                         [(P+'Capacitor', P+'LivingStorage', 25, 60000), (P+'Larva', P+'Nursing', 10, 30000)])
        self.assertIn(P+'HiveTech', [e.text for e in get('Nursing','ResearchProjectDef').findall('prerequisites/li')])

    def test_challenge(self):
        self.assertIsNone(get('Caller').find('costList/'+P+'Core'))
        self.assertEqual(get('Caller').findtext('.//wave'), P+'Challenge')
        self.assertEqual(get('Caller').findtext('researchPrerequisites/li'), P+'Summoning')
        waves = get('Challenge','VFEInsectoids.InsectWaveDef').findall('waves/li/insects')
        self.assertEqual(len(waves), 7)
        for wave in waves:
            self.assertEqual((wave[0].tag, wave[0].text), (P+'Challenger', '1'))
            self.assertTrue({e.tag for e in wave[1:]} <= {e.tag for e in get('Geneline','VFEInsectoids.InsectGenelineDef').find('insects')})
        self.assertEqual(get('Queen').findtext('.//challenger'), P+'Challenger')
        self.assertEqual(get('Challenger','PawnKindDef').findtext('race'), P+'Queen')
        self.assertEqual(len(set(e.text for e in get('Queen').findall('.//hosts/li'))), 6)

    def test_core(self):
        self.assertEqual(get('Core').findtext('tradeability'), 'None')
        self.assertEqual(get('Core').findtext('.//hive'), P+'ColonyHive')
        for name,tech in [('Rail','RailTech'),('ColonyHive','HiveTech')]:
            building = get(name)
            self.assertEqual(building.findtext('costList/'+P+'Core'), '1')
            self.assertEqual(building.findtext('building/leavingsBlacklist/li'), P+'Core')
            self.assertEqual(building.findtext('researchPrerequisites/li'), P+tech)
        surgery = get('ImplantCore','RecipeDef')
        self.assertEqual(surgery.findtext('recipeUsers/li'), 'Human')
        self.assertEqual(surgery.findtext('ingredients/li/filter/thingDefs/li'), P+'Core')
        self.assertEqual(surgery.findtext('addsHediff'), P+'Brood')
        self.assertEqual(get('Brood','HediffDef').findtext('.//spawn'), P+'Queen')

    def test_rail(self):
        rail = get('Rail')
        self.assertEqual(rail.findtext('.//basePowerConsumption'), '250')
        self.assertEqual(rail.findtext('.//fuelFilter/thingDefs/li'), P+'Biomass')
        self.assertEqual([rail.findtext('.//'+x) for x in ('initialFuelPercent','fuelMultiplier','fuelCapacity')], ['0','1','10'])
        self.assertEqual(get('RailGun').findtext('.//consumeFuelPerShot'), '0.2')
        self.assertEqual(get('RailSpine').findtext('projectile/armorPenetrationBase'), '0.65')

    def test_drone(self):
        drone = get('Drone')
        self.assertEqual(drone.findtext('race/hasCorpse'), 'false')
        self.assertEqual(drone.findtext('tradeability'), 'None')
        self.assertEqual(drone.findtext('.//role'), 'Temporary')
        excluded = {e.text for e in ET.parse(BASE/'Patches/QuestAnimals.xml').iter('li')}
        self.assertTrue({P+'Drone',P+'Challenger',P+'Queen'} <= excluded)
