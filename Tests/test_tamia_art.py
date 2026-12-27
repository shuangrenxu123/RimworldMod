import csv
import hashlib
import struct
import unittest
from xml.etree import ElementTree as ET

from test_geneline import ROOT, defs


class TamiaArt(unittest.TestCase):
    def test_manifest_and_exports(self):
        with (ROOT / 'docs/塔米亚运行贴图.csv').open(encoding='utf-8-sig') as f:
            rows = list(csv.DictReader(f))
        self.assertEqual(len(rows), 51)
        paths = {r['path'] for r in rows}
        self.assertEqual(len(paths), 51)
        self.assertEqual(paths, {p.relative_to(ROOT).as_posix() for p in
                                 (ROOT / 'Textures/NullIE/Tamia').rglob('*.png')})
        self.assertEqual(len({r['source'] for r in rows}), 51)
        for row in rows:
            path = row['path']
            self.assertTrue(row['source'].startswith('docs/art/Tamia/'))
            self.assertTrue((ROOT / row['source']).is_file(), row['source'])
            data = (ROOT / path).read_bytes()
            self.assertEqual(hashlib.sha256(data).hexdigest(), row['sha256'], path)
            self.assertEqual(data[:8], b'\x89PNG\r\n\x1a\n')
            size = int(row['size'])
            self.assertEqual(struct.unpack('>IIBB', data[16:26]), (size, size, 8, 6), path)
        self.assertEqual(len({row['sha256'] for row in rows}),51)

    def test_stage_and_item_paths(self):
        d = defs()
        base = 'NullIE/Tamia/'
        used = set()
        for caste in ('Bee', 'Silk', 'Smith', 'Queen'):
            kind = 'NullIE_Tam_' + caste
            path = base + 'Pawn/' + caste
            stage = d['ThingDef',kind].findtext('.//stageRoot')
            self.assertEqual(stage, None if caste == 'Queen' else path)
            ages = d['PawnKindDef',kind].findall('lifeStages/li')
            self.assertEqual(len(ages), 3)
            for age in ages:
                self.assertEqual(age.findtext('bodyGraphicData/texPath'),path + ('0' if stage else ''))
                self.assertEqual(age.findtext('dessicatedBodyGraphicData/texPath'),path+'Dry')
                self.assertIsNone(age.find('.//color'))
            for suffix in (['0','1','2','Dry'] if stage else ['', 'Dry']):
                used.update(path+suffix+'_'+view for view in ('south','east','north'))
        self.assertEqual(len(used),42)
        for key, rel in {'Hive':'Building/Hive','Wild':'Building/Hive','Box':'Building/SampleBox',
                         'Algae':'Plant/SunAlgae','Honey':'Item/SunHoney','Thread':'Item/InsectSilk',
                         'Gel':'Item/MedicalGel','Pod':'Item/SoilSac','Core':'Item/Core'}.items():
            graphic=d['ThingDef','NullIE_Tam_'+key].find('graphicData')
            self.assertEqual(graphic.findtext('texPath'),base+rel)
            self.assertEqual(graphic.findtext('graphicClass'),'Graphic_Single')
            self.assertIsNone(graphic.find('color'))
            used.add(base+rel)
        self.assertEqual(d['ThingDef','NullIE_Tam_Algae'].findtext('plant/leaflessGraphicPath'),base+'Plant/SunAlgae')
        wave=d['VFEInsectoids.InsectGenelineDef','NullIE_Tam_Line'].findtext('waveIconPath')
        self.assertEqual(wave,base+'UI/Wave')
        used.add(wave)
        self.assertEqual({f'Textures/{s}.png' for s in used},
                         {f.relative_to(ROOT).as_posix() for f in (ROOT/'Textures/NullIE/Tamia').rglob('*.png')})


class PackIntegration(unittest.TestCase):
    def test_duplicate_defs_and_research_positions(self):
        entries, coords = {}, {}
        for li in ET.parse(ROOT/'LoadFolders.xml').findall('v1.7/li'):
            for f in (ROOT/li.text.strip('/')/'Defs').rglob('*.xml'):
                for e in ET.parse(f).getroot():
                    name = e.findtext('defName')
                    if not name:
                        continue
                    key = (e.tag, name)
                    self.assertNotIn(key, entries, (entries.get(key),f))
                    entries[key] = f
                    if e.tag == 'ResearchProjectDef':
                        xy = (e.findtext('tab'),float(e.findtext('researchViewX')),float(e.findtext('researchViewY')))
                        self.assertNotIn(xy, coords, (name,coords.get(xy)))
                        coords[xy] = name
        self.assertEqual(len(coords),42)
        self.assertIn('NullIE_Graft_Research', coords.values())
        self.assertEqual(sum(k=='VFEInsectoids.InsectGenelineDef' for k,n in entries),3)

    def test_each_core_selects_its_own_hive(self):
        d=defs()
        for prefix,line,colony in [('NullIE_','Storm','ColonyHive'),('NullIE_Vex_','Geneline','ColonyHive'),('NullIE_Tam_','Line','Hive')]:
            core=prefix+'Core'
            gene=d['VFEInsectoids.InsectGenelineDef',prefix+line]
            self.assertEqual(d['ThingDef',gene.findtext('hive')].findtext('.//geneline'),prefix+line)
            self.assertIn(('PawnKindDef',gene.findtext('boss')),d)
            self.assertEqual(d['ThingDef',core].findtext('.//hive'),prefix+colony)
            hive=d['ThingDef',prefix+colony]
            self.assertEqual(hive.findtext('costList/'+core),'1')
            domestic = {e.text for e in hive.findall('.//insectTypes/li/insect')}
            # Tamia's wild nests are defended by an allied megaspider, not a breedable caste.
            guards = {'Megaspider'} if prefix == 'NullIE_Tam_' else set()
            self.assertTrue(guards.isdisjoint(domestic))
            self.assertEqual({e.tag for e in gene.find('insects')}, domestic | guards)

    def test_achievement_definitions_even_without_optional_dll(self):
        entry=ET.parse(ROOT/'LoadFolders.xml').find("v1.7/li[@IfModActive='vanillaexpanded.achievements']")
        self.assertEqual(entry.text,'Compat/Achievements')
        targets=[]
        for path in (ROOT/entry.text/'Defs').glob('*.xml'):
            for e in ET.parse(path).getroot():
                self.assertEqual(e.tag,'AchievementsExpanded.AchievementDef')
                self.assertEqual(e.find('tracker').get('Class'),'AchievementsExpanded.ItemTracker')
                targets.append(e.findtext('tracker/thingList/li/key'))
                self.assertEqual(e.findtext('tracker/thingList/li/value'),'1')
                self.assertTrue((ROOT/'Textures'/(e.findtext('texPath')+'.png')).is_file())
        self.assertCountEqual(targets,['NullIE_Core','NullIE_Vex_Core'])
