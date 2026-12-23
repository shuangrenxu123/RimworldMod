import unittest
from pathlib import Path
import xml.etree.ElementTree as E

ROOT=Path(__file__).resolve().parents[1]

class Addons(unittest.TestCase):
    def test_optional_hosts(self):
        for pack,count in [('AlphaMechs',9),('ReinforcedMechs',6)]:
            path=ROOT/'Compat'/pack
            nodes=[x for f in (path/'Defs').glob('*.xml') for x in E.parse(f).getroot()]
            routes=[x for x in nodes if x.tag=='NullIE.VexRoute']
            self.assertEqual(len({x.findtext('host') for x in routes}),count)
            self.assertEqual(len(routes),count)
            excluded={x.text:x.get('MayRequire') for f in (path/'Patches').glob('*.xml') for x in E.parse(f).findall('.//value/li')}
            self.assertEqual(excluded,{x.findtext('output'):x.get('MayRequire') for x in routes})
            for r in routes:
                for tag in ('ThingDef','PawnKindDef'):
                    obj,=[x for x in nodes if x.tag==tag and x.findtext('defName')==r.findtext('output')]
                    self.assertEqual(obj.get('MayRequire'),r.get('MayRequire'))
                self.assertLess(int(obj.findtext('combatPower')),1000)
                self.assertEqual(len(obj.findall('lifeStages/li')),3)
    def test_projects(self):
        defs=[x for folder in [ROOT/'1.7/Defs',ROOT/'Compat'] for f in folder.rglob('Vex*.xml') for x in E.parse(f).getroot()]
        tech=[x for x in defs if x.tag=='ResearchProjectDef']
        self.assertEqual(len(tech),35)
        self.assertEqual(len({(x.findtext('researchViewX'),x.findtext('researchViewY')) for x in tech}),35)
        samples={x.findtext('input') for x in defs if x.tag=='NullIE.VexExchange' and x.find('site') is None}
        self.assertEqual(len(samples),3)
        self.assertTrue(samples <= {x.findtext('sample') for x in defs if x.tag=='NullIE.VexModule'})
