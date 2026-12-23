from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET
from test_geneline import ROOT

P = 'NullIE_Vex_'

def definitions(directory):
    return [e for file in (ROOT/directory).glob('*.xml') for e in ET.parse(file).getroot() if e.findtext('defName')]

base = definitions('1.7/Defs')
extra = definitions('Compat/Biotech/Defs')

def indexed(kind, defs=base):
    return {e.findtext('defName'): e for e in defs if e.tag == kind}

class VexWorksTests(unittest.TestCase):
    def test_research_graph(self):
        for defs, total in [(base,24),(base+extra,25)]:
            projects = indexed('ResearchProjectDef',defs)
            projects = {k:e for k,e in projects.items() if k.startswith(P)}
            xy = {k:tuple(int(e.findtext('researchView'+a)) for a in 'XY') for k,e in projects.items()}
            self.assertEqual(len(projects),total)
            self.assertEqual(len(set(xy.values())),total)
            for key,e in projects.items():
                self.assertEqual(e.findtext('tab'),P+'Research')
                self.assertGreater(int(e.findtext('baseCost')),0)
                for ref in e.findall('prerequisites/li'):
                    if ref.text.startswith(P): self.assertLess(xy[ref.text][0],xy[key][0],key)
            self.assertIn(P+'AdvancedSymbiosis',[i.text for i in projects[P+'Infestation'].findall('prerequisites/li')])

    def test_routes(self):
        for defs, count in [(base,6),(base+extra,8)]:
            routes = list(indexed('NullIE.VexRoute',defs).values())
            self.assertEqual(len(routes),count+5)
            self.assertEqual(len({(r.findtext('host'),r.findtext('output')) for r in routes}),len(routes))
            standard=[r for r in routes if r.findtext('standard')=='true']
            self.assertEqual(len({r.findtext('host') for r in standard}),count)
            for r in routes:
                self.assertIn(r.findtext('research'),indexed('ResearchProjectDef',defs))
                self.assertIn(r.findtext('output'),indexed('PawnKindDef',defs))
                for k in ('days','biomass'): self.assertGreater(int(r.findtext(k)),0)
                if r in standard:
                    self.assertGreaterEqual(int(r.findtext('high')),int(r.findtext('low')))
                    self.assertGreater(int(r.findtext('low')),0)
                if r.findtext('output')==P+'Queen':
                    self.assertTrue(r.findtext('host').startswith('Mech_Centipede'))
                    self.assertEqual(r.findtext('requiresCore'),'true')
                else:
                    self.assertGreater(int(r.findtext('load')),0)
                    self.assertGreater(float(r.findtext('upkeep')),0)
            self.assertEqual(sum(r.findtext('host') is None for r in routes),2)

    def test_dlc_isolation(self):
        load=ET.parse(ROOT/'LoadFolders.xml').find("v1.7/li[@IfModActive='ludeon.rimworld.biotech']")
        self.assertEqual(load.text,'Compat/Biotech')
        for f in (ROOT/'1.7').rglob('*.xml'):
            self.assertNotRegex(f.read_text('utf8'),r'Mech_(Centurion|Warqueen)|NullIE_Vex_(Superheavy|ShieldRoute|BroodRoute)')
        repairs=indexed('NullIE.VexRepairList',extra)[P+'ColonyRepairs']
        self.assertEqual(len({i.text for i in repairs.findall('races/li')}),20)
        self.assertFalse(indexed('NullIE.VexRepairList'))
        patch=ET.parse(ROOT/'Compat/Biotech/Patches/QuestAnimals.xml')
        self.assertEqual({e.text for e in patch.findall('.//value/li')},set(indexed('PawnKindDef',extra)))

    def test_organs(self):
        parts={e.text for e in indexed('BodyDef')[P+'Chassis'].findall('.//def')}
        modules=indexed('NullIE.VexModule')
        self.assertEqual(len(modules),10)
        samples={r.findtext('host') for r in indexed('NullIE.VexRoute').values() if r.findtext('standard')=='true'}
        for k,e in modules.items():
            self.assertIn(e.findtext('part'),parts)
            self.assertIn(e.findtext('sample'),samples)
            self.assertIn(e.findtext('effect'),indexed('HediffDef'))
            self.assertIn(int(e.findtext('slots')),(1,2))
            self.assertGreater(float(e.findtext('ratio')),0)
            self.assertEqual(e.findtext('research'),P+('AdvancedSymbiosis' if int(e.findtext('load')) else 'Graft'))
        self.assertEqual(indexed('ThingDef')[P+'MemoryCore'].findtext('stackLimit'),'1')

    def test_network_and_unique_core(self):
        for key,capacity,watts in [('Relay',6,300),('Node',12,800),('FirstRelay',20,1200)]:
            node=indexed('ThingDef')[P+key]
            self.assertEqual(node.findtext('tickerType'),'Rare')
            for field,value in [('capacity',capacity),('basePowerConsumption',watts),('buffer',30000)]:
                self.assertEqual(int(node.findtext('comps/li/'+field)),value)
        self.assertEqual(node.findtext('building/leavingsBlacklist/li'),P+'FirstCore')
        self.assertEqual(node.findtext('costList/'+P+'FirstCore'),'1')
        self.assertEqual(node.findtext('researchPrerequisites/li'),P+'FirstSymbiosis')
        self.assertEqual(indexed('ResearchProjectDef')[P+'FirstSymbiosis'].findtext('requiredAnalyzed/li'),P+'FirstCore')
        self.assertEqual(indexed('ThingDef')[P+'FirstCore'].findtext('.//destroyedOnAnalyzed'),'false')
        self.assertEqual(indexed('ThingDef')[P+'Cocoon'].findtext('tickerType'),'Rare')
        for k in ('Halt','Sleep'): self.assertEqual(indexed('HediffDef')[P+k].findtext('stages/li/hungerRateFactor'),'0')

    def test_factory_and_saves(self):
        sites={k for k in indexed('SitePartDef') if k.startswith(P)}
        self.assertEqual(len(sites),3)
        self.assertEqual(sites,{e.findtext('linkWithSite') for k,e in indexed('GenStepDef').items() if k.startswith(P)})
        source='\n'.join(f.read_text('utf8') for f in (ROOT/'Source').glob('Vex*.cs'))
        for k in 'vexRoute vexOwn vexMode vexStation vexCatalysts vexProgress vexDone vexMembers vexSamples vexDebt vexMissed vexOrgans vexHistory vexReleased'.split():
            self.assertRegex(source,r'Scribe_\w+\.Look\(ref \w+,\s*"'+k+'"')
        self.assertNotIn('HarmonyPatch',source)
        for name in ('VexDefs','VexFactoryDefs'):
            fields=re.search(r'class '+name+r'\s*\{([^}]+)',source)[1]
            for typ,values in re.findall(r'public static (\w+Def) ([^;]+);',fields):
                for key in values.split(','): self.assertIn(key.strip(),indexed(typ))
