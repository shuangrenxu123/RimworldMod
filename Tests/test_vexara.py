import unittest
from xml.etree import ElementTree as ET
from test_geneline import ROOT


class IndustrialBiomass(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.root = ET.parse(ROOT / '1.7/Defs/VexaraBiomass.xml').getroot()

    def test_research_chain(self):
        tab = self.root.findtext('ResearchTabDef/defName')
        projects = self.root.findall('ResearchProjectDef')
        self.assertEqual(len(projects), 2)
        expected = {
            'NullIE_Vex_Symbiosis': {'VFEI2_StandardHivetech', 'BiofuelRefining'},
            'NullIE_Vex_IndustrialConversion': {'NullIE_Vex_Symbiosis'},
        }
        slots = set()
        for p in projects:
            self.assertEqual(p.findtext('tab'), tab)
            self.assertEqual({n.text for n in p.findall('prerequisites/li')}, expected.pop(p.findtext('defName')))
            self.assertGreater(int(p.findtext('baseCost')), 0)
            slots.add(tuple(float(p.findtext('researchView' + axis)) for axis in 'XY'))
        self.assertEqual(len(slots), 2)

    def test_industrial_exchange(self):
        base = self.root.find("RecipeDef[@Abstract='True']")
        self.assertEqual([n.text for n in base.findall('recipeUsers/li')], ['BiofuelRefinery'])
        expected = {'Steel': (10, 2, 'Symbiosis'), 'Plasteel': (10, 8, 'Symbiosis'),
                    'ComponentIndustrial': (1, 5, 'IndustrialConversion'),
                    'ComponentSpacer': (1, 20, 'IndustrialConversion')}
        recipes = self.root.findall('RecipeDef[defName]')
        self.assertEqual(len({r.findtext('defName') for r in recipes}), 4)
        for r in recipes:
            self.assertEqual(r.get('ParentName'), base.get('Name'))
            ingredient, = r.findall('ingredients/li')
            source, = ingredient.findall('filter/thingDefs/li')
            self.assertEqual([v.text for v in r.findall('fixedIngredientFilter/thingDefs/li')], [source.text])
            cost, output, gate = expected.pop(source.text)
            self.assertEqual(int(ingredient.findtext('count')), cost)
            product, = r.findall('products/*')
            self.assertEqual((product.tag, int(product.text)), ('NullIE_Vex_Biomass', output))
            self.assertEqual(r.findtext('researchPrerequisite'), 'NullIE_Vex_' + gate)
            self.assertGreater(int(r.findtext('workAmount')), 0)
        self.assertFalse(expected)

    def test_material_not_food(self):
        item = self.root.find("ThingDef[defName='NullIE_Vex_Biomass']")
        self.assertEqual(item.get('ParentName'), 'ResourceBase')
        self.assertIsNone(item.find('ingestible'))
        self.assertEqual(item.findtext('tradeability'), 'None')
        self.assertEqual(item.findtext('thingCategories/li'), 'Manufactured')
