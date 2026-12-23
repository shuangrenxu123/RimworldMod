import unittest
import xml.etree.ElementTree as ET
from test_geneline import ROOT, defs


class NativeInsects(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.data = defs()
        cls.xml = ET.parse(ROOT / '1.7/Defs/VexaraInsects.xml')

    def test_caste_and_body(self):
        base = self.xml.find("ThingDef[@Name='NullIE_Vex_Native']")
        self.assertEqual(base.get('ParentName'), 'VFEI2_BaseInsect')
        body = self.data['BodyDef', base.findtext('race/body')]
        self.assertEqual(len(body.findall(".//li[def='InsectLeg']")), 6)
        for parts in body.findall('.//parts'):
            self.assertLess(sum(float(n.findtext('coverage')) for n in parts), 1)
        disabled = {e.text for e in ET.parse(ROOT/'1.7/Patches/QuestAnimals.xml').findall('.//value/li')}
        names = 'Scrapper Stitcher Ripsaw Riveter Ironclad Breacher Larva Capacitor'.split()
        roles = 'Worker Worker Hunter Hunter Defender Defender PaidLarva Worker'.split()
        for key, role, cp, ratio in zip(names, roles, [65,100,145,180,300,360,25,90], [20,35,40,50,65,70,10,40]):
            name = 'NullIE_Vex_' + key
            thing, kind = self.data['ThingDef', name], self.data['PawnKindDef', name]
            self.assertIn(name, disabled)
            self.assertEqual(thing.get('ParentName'), base.get('Name'))
            self.assertEqual(kind.findtext('race'), name)
            self.assertEqual(int(kind.findtext('combatPower')), cp)
            self.assertEqual(len(kind.findall('lifeStages/li')), len(base.findall('race/lifeStageAges/li')))
            comp = thing.find("comps/li[@Class='NullIE.VexPhysiology']")
            self.assertEqual(comp.findtext('role'), role)
            self.assertAlmostEqual(float(comp.findtext('mechanization')), ratio/100)
            self.assertEqual(comp.find('power') is not None, key == 'Capacitor')
            self.assertEqual(comp.find('sprint') is not None, key == 'Ripsaw')
            self.assertAlmostEqual(float(thing.findtext('race/baseHungerRate')), .4*float(thing.findtext('race/baseBodySize'))*(1-ratio/100), delta=.00051)
            for path in kind.findall('.//texPath'):
                for direction in ('east','north','south'):
                    self.assertTrue((ROOT/'Textures'/f'{path.text}_{direction}.png').is_file())

    def test_weapons(self):
        verb = self.data['ThingDef','NullIE_Vex_Riveter'].find('verbs/li')
        self.assertEqual(verb.findtext('burstShotCount'), '3')
        projectile = self.data['ThingDef',verb.findtext('defaultProjectile')].find('projectile')
        self.assertEqual(projectile.findtext('damageDef'), 'Bullet')
        self.assertEqual(projectile.findtext('damageAmountBase'), '7')
        self.assertIsNone(projectile.find('extraDamages'))
        self.assertEqual(self.data['ThingDef','NullIE_Vex_Breacher'].findtext('tools/li/capacities/li'), 'Demolish')

    def test_skills(self):
        power = self.data['NullIE.VexPower','NullIE_Vex_Power']
        self.assertEqual(power.findtext('pulse/limit'), '6')
        for key, radius, cost, cooldown in [('overdrive',8,30,1800),('restart',5,40,3600),('pulse',6,60,3600)]:
            skill = power.find(key)
            self.assertEqual(tuple(int(skill.findtext(k)) for k in ('radius','cost','cooldown')), (radius,cost,cooldown))
            self.assertTrue((ROOT/'Textures'/(skill.findtext('icon')+'.png')).is_file())
            research = self.data['ResearchProjectDef', skill.findtext('research')]
            self.assertEqual(research.findtext('prerequisites/li'), 'NullIE_Vex_' + ('LivingStorage' if key == 'pulse' else 'Network'))
            if key != 'restart':
                effect = self.data['HediffDef',skill.findtext('effect')]
                self.assertEqual(effect.findtext('comps/li/disappearsAfterTicks'), '720' if key == 'pulse' else '900')
        slots = [(x.findtext('researchViewX'), x.findtext('researchViewY')) for (tag,_),x in self.data.items() if tag == 'ResearchProjectDef' and x.findtext('tab') == 'NullIE_Vex_Research']
        self.assertEqual(len(slots),len(set(slots)))
