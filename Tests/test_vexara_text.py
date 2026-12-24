"""Check displayed Vexara descriptions, including optional content and module tooltips."""
from collections import defaultdict
import unittest
from xml.etree import ElementTree as ET
from test_geneline import ROOT


class VexaraText(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        folders = ET.parse(ROOT / 'LoadFolders.xml').findall('v1.7/li')
        cls.defs = {}
        for folder in folders:
            directory = ROOT / folder.text.strip('/') / 'Defs'
            for file in directory.rglob('*.xml'):
                for node in ET.parse(file).getroot():
                    name = node.findtext('defName', '')
                    if name.startswith('NullIE_Vex_'):
                        cls.defs[node.tag, name] = node

    def test_player_facing_descriptions(self):
        visible = {'ThingDef', 'HediffDef', 'ResearchProjectDef', 'SitePartDef', 'RecipeDef',
                   'NullIE.VexExchange', 'AchievementsExpanded.AchievementDef',
                   'VFEInsectoids.InsectGenelineDef', 'BodyDef'}
        texts = defaultdict(list)
        for (kind, name), node in self.defs.items():
            if kind not in visible:
                continue
            desc = node.findtext('description', '').strip()
            self.assertRegex(desc, '[\u4e00-\u9fff]', name)
            self.assertNotRegex(desc, '后续开放|神经信号影响机械执行器的响应|通过神经束联结活体组织|�', name)
            texts[desc].append(name)
        self.assertGreaterEqual(len(texts), 151)
        self.assertFalse([v for v in texts.values() if len(v) > 1])

    def test_organ_and_pawn_links(self):
        for (kind, name), node in self.defs.items():
            if kind == 'NullIE.VexModule':
                effect = self.defs['HediffDef', node.findtext('effect')]
                self.assertTrue(effect.findtext('description'), name)
            elif kind == 'PawnKindDef':
                race = self.defs['ThingDef', node.findtext('race')]
                self.assertTrue(race.findtext('description'), name)

    def test_irreversible_choices(self):
        def desc(kind, suffix):
            return self.defs[kind, 'NullIE_Vex_' + suffix].findtext('description')
        for suffix in ('ImplantCore', 'Brood'):
            self.assertRegex(desc('RecipeDef' if suffix == 'ImplantCore' else 'HediffDef', suffix), '杀死宿主|宿主会死亡')
        self.assertIn('译码器', desc('ThingDef', 'Core'))
        self.assertIn('销毁', desc('ThingDef', 'Chamber'))
        self.assertIn('无法取回', desc('ThingDef', 'FirstRelay'))
        for suffix in ('Fabricator', 'Dreadnought'):
            self.assertIn('无需机械遗骸', desc('ThingDef', suffix))
