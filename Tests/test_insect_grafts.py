import unittest
from xml.etree import ElementTree as ET
from test_geneline import ROOT, defs

P = 'NullIE_Graft_'
NAMES = ('Discharge', 'Insulator', 'Muscle', 'Plate', 'Film', 'Gel', 'Drive', 'Mend', 'Solar')
PARTS = ('Pronotum','Antenna','InsectLeg','Elytra','Elytra','Stomach','InsectLeg','Stomach','Elytra')


class Grafts(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.doc = ET.parse(ROOT / '1.7/Defs/InsectGrafts.xml')
        cls.d = defs()

    def test_gates_and_asset_links(self):
        self.assertEqual(len(self.doc.findall('ResearchProjectDef')),1)
        self.assertEqual(len(self.doc.findall('RecipeDef[defName]')),27)
        make = self.doc.find(f"RecipeDef[@Name='{P}Make']")
        self.assertEqual(make.findtext('recipeUsers/li'),'TableMachining')
        self.assertEqual(make.findtext('researchPrerequisite'),P+'Research')
        self.assertEqual(make.findtext('skillRequirements/Crafting'),'6')
        files = set()
        for name in NAMES:
            item = self.d['ThingDef',P+name]
            icon = ROOT / 'Textures' / (item.findtext('graphicData/texPath')+'.png')
            self.assertTrue(icon.is_file(),icon)
            files.add(icon)
            self.assertEqual(item.findtext('descriptionHyperlinks/RecipeDef'),P+'Install'+name)
        self.assertEqual(len(files),9)

    def test_material_graph(self):
        for name in NAMES:
            r = self.d['RecipeDef',P+'Make'+name]
            self.assertEqual(r.findtext('products/'+P+name),'1')
            needs = {e.findtext('filter/thingDefs/li'):int(e.findtext('count')) for e in r.findall('ingredients/li')}
            self.assertTrue(all(n>0 for n in needs.values()))
            self.assertEqual(set(needs),{e.text for e in r.findall('fixedIngredientFilter/thingDefs/li')})
            deps = {k[len(P):] for k in needs if k.startswith(P)}
            self.assertEqual(deps,{'Drive':{'Muscle','Discharge'},'Solar':{'Film'},'Mend':{'Film'}}.get(name,set()))
        for name,material,amount in [('Mend','NullIE_Vex_Biomass',40),('Mend','NullIE_Tam_Gel',3),('Solar','InsectJelly',25),('Solar','VFEI2_RoyalInsectJelly',5),('Solar','ComponentIndustrial',1)]:
            r=self.d['RecipeDef',P+'Make'+name]
            self.assertIn((material,amount),[(e.findtext('filter/thingDefs/li'),int(e.findtext('count'))) for e in r.findall('ingredients/li')])

    def test_surgery_round_trip(self):
        template = self.doc.find(f"RecipeDef[@Name='{P}Operation']")
        self.assertEqual(template.get('ParentName'),'SurgeryFlesh')
        self.assertEqual(template.findtext('skillRequirements/Medicine'),'5')
        for name,part in zip(NAMES,PARTS):
            install=self.d['RecipeDef',P+'Install'+name]
            remove=self.d['RecipeDef',P+'Remove'+name]
            effect=self.d['HediffDef',P+name]
            self.assertEqual(effect.findtext('modExtensions/li/kind'),name)
            self.assertEqual(install.findtext('appliedOnFixedBodyParts/li'),part)
            self.assertEqual(install.findtext('addsHediff'),P+name)
            self.assertEqual(install.findtext('researchPrerequisite'),P+'Research')
            self.assertEqual(remove.findtext('removesHediff'),P+name)
            self.assertEqual(effect.findtext('spawnThingOnRemoved'),P+name)
            for recipe,medicine,worker in [(install,2,'Install'),(remove,1,'Remove')]:
                self.assertEqual(recipe.get('ParentName'),P+'Operation')
                self.assertEqual(recipe.findtext('workerClass'),'NullIE.'+worker+'Graft')
                self.assertEqual(recipe.findtext('ingredients/li/filter/categories/li'),'Medicine')
                self.assertEqual(recipe.findtext('ingredients/li/count'),str(medicine))
                self.assertEqual([v.text for v in recipe.findall('ingredients/li/filter/thingDefs/li')], [P+name] if medicine==2 else [])

    def test_hosts(self):
        hosts=self.doc.findall(f"RecipeDef[@Name='{P}Operation']/recipeUsers/li")
        gates={h.text:set(filter(None,h.get('MayRequire','').split(','))) for h in hosts}
        self.assertEqual(len(hosts),len(gates))
        self.assertTrue({'Megascarab','Spelopede','Megaspider','VFEI2_Queen'} <= gates.keys())
        self.assertFalse({'Human','NullIE_Vex_Drone','VFEI2_Swarmling'} & gates.keys())
        races=set()
        for folder in ET.parse(ROOT/'LoadFolders.xml').findall('v1.7/li'):
            for path in (ROOT/folder.text.strip('/')/'Defs').rglob('*.xml'):
                for e in ET.parse(path).findall('ThingDef[race]'):
                    name=e.findtext('defName','')
                    if not name.startswith('NullIE_') or name=='NullIE_Vex_Drone':continue
                    self.assertEqual(gates[name],{m.lower() for m in (folder.get('IfModActive'),e.get('MayRequire')) if m})
                    races.add(name)
        self.assertEqual({s for s in gates if s.startswith('NullIE_')},races)

    def test_passive_effects(self):
        def stage(name):return self.d['HediffDef',P+name].find('stages/li')
        for name,stat,value in [('Plate','statOffsets/ArmorRating_Sharp',.2),('Plate','statFactors/MoveSpeed',.95),('Muscle','statFactors/MoveSpeed',1.1),('Drive','statFactors/MoveSpeed',1.12),('Drive','statFactors/MeleeCooldownFactor',.9),('Gel','naturalHealingFactor',1.3)]:
            self.assertEqual(float(stage(name).findtext(stat)),value)
        for name,factor in [('Film',.7),('Solar',.85)]:
            stages=self.d['HediffDef',P+name].findall('stages/li')
            self.assertEqual([(float(x.findtext('minSeverity')),float(x.findtext('hungerRateFactor'))) for x in stages],[(0,1),(.5,factor)])
            if name=='Solar':self.assertTrue(all(float(x.findtext('statOffsets/ArmorRating_Heat'))==.2 for x in stages))
