import csv, hashlib, struct, unittest
from xml.etree import ElementTree as E
from test_geneline import ROOT

class VexArt(unittest.TestCase):
    def test_runtime(self):
        with (ROOT/'docs/维克萨运行贴图.csv').open(encoding='utf-8-sig') as f:
            rows=list(csv.DictReader(f))
        self.assertEqual(len(rows),325)
        loaded={ROOT if n.text=='/' else ROOT/n.text for n in E.parse(ROOT/'LoadFolders.xml').findall('v1.7/li')}
        listed={row['path'] for row in rows}
        self.assertEqual(len(listed),325)
        self.assertEqual(listed,{p.relative_to(ROOT).as_posix() for folder in loaded for p in (folder/'Textures/NullIE/Vexara').rglob('*.png')})
        for row in rows:
            data=(ROOT/row['path']).read_bytes()
            self.assertEqual(hashlib.sha256(data).hexdigest(),row['sha256'],row['path'])
            self.assertEqual(struct.unpack('>IIBB',data[16:26]),(int(row['size']),int(row['size']),8,6))
        used=set()
        def check(folder,path):
            self.assertTrue(path.startswith('NullIE/Vexara/'),path)
            for suffix in ('_east','_south','_north') if '/Pawn/' in path else ('',):
                name='Textures/'+path+suffix+'.png'
                if name not in listed:name=(folder/name).relative_to(ROOT).as_posix()
                self.assertIn(name,listed,name)
                used.add(name)
        for folder in loaded:
            for xml in (folder/'Defs').glob('Vex*.xml'):
                root=E.parse(xml)
                for node in root.iter():
                    if node.tag in ('texPath','uiIconPath','waveIconPath','fuelIconPath','activateTexPath','icon','signalIcon','repairIcon','reclaimIcon'):
                        check(folder,node.text)
                for kind in root.findall('PawnKindDef'):
                    for age in kind.findall('lifeStages/li'):
                        live=age.findtext('bodyGraphicData/texPath')
                        self.assertEqual(live.split('/')[-1],kind.findtext('race').removeprefix('NullIE_Vex_'))
                        self.assertIsNone(age.find('.//color'))
                        self.assertEqual(age.findtext('dessicatedBodyGraphicData/texPath'),None if live.endswith('/Drone') else live+'Dry')
                for comp in root.findall('.//comps/li[stagePath]'):
                    for i,t in enumerate((.3,.55,.8),2):
                        if float(comp.findtext('mechanization'))<t:check(folder,comp.findtext('stagePath')+str(i))
        self.assertEqual(sum('/Pawn/' in n for n in used),252)
        for key in ('Building/ProcessorActive','Building/CocoonConnect','Building/CocoonHatch'):
            check(ROOT,'NullIE/Vexara/'+key)
        for key in 'Load TransferMemory Infest Digest Extract Upgrade Infestation Dormant Stalled Sluggish SupplyLow TransferPower Veil'.split():
            check(ROOT/'Compat/ReinforcedMechs' if key=='Veil' else ROOT,'NullIE/Vexara/UI/'+key)
        self.assertEqual(used,listed)
