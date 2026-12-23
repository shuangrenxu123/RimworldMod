from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]

class Compatibility(unittest.TestCase):
    def test_optional_contracts(self):
        entries = ET.parse(ROOT/'LoadFolders.xml').findall('v1.7/li')
        folders = {n.text:n.get('IfModActive') for n in entries}
        rules = {}
        for file in (ROOT/'Compat').glob('*/Defs/Vex*.xml'):
            for rule in ET.parse(file).findall('NullIE.VexIntegration'):
                key = folders[file.parents[1].relative_to(ROOT).as_posix()]
                self.assertTrue(key)
                self.assertNotIn(key, rules)
                rules[key] = rule
        self.assertEqual(len(rules), 13)
        self.assertEqual(len({n.findtext('defName') for n in rules.values()}),13)
        self.assertEqual(rules['rimbot.hivewarcasket'].findtext('temporary'),'RBHW_Summoned')
        self.assertIn('!VexIntegration.Temporary(p)', (ROOT/'Source/VexWorks.cs').read_text(encoding='utf8'))
        self.assertEqual(sum(n.findtext('protectSurgery')=='true' for n in rules.values()),6)
        self.assertEqual(sum(len(n.findall('processors/li')) for n in rules.values()),5)
        mu = rules['gogatio.mechanoidupgrades']
        self.assertEqual(mu.findtext('requireFilter'),'true')
        self.assertEqual(mu.findtext('rejectFilter'),'MU_AllowCorpsesWithUpgrades')
        self.assertFalse(any(ET.parse(p).find('NullIE.VexIntegration') is not None for p in (ROOT/'1.7/Defs').glob('*.xml')))

    def test_corpse_guards(self):
        for file in ['VexWorks','VexQueen','VexFactory']:
            source=(ROOT/'Source'/(file+'.cs')).read_text(encoding='utf8')
            self.assertIn('!VexGuard.Blocked(c)',source)
            self.assertIn('HasDeathRefusalOrResurrecting',source)
        source=(ROOT/'Source/VexWorks.cs').read_text(encoding='utf8')
        self.assertLess(source.index('!Works.Free(c,pawn)'),source.index('Toils_Haul.StartCarryThing'))
        self.assertIn('worker.carryTracker.CarriedThing!=c || !Works.Eligible(c,mine)',source)
