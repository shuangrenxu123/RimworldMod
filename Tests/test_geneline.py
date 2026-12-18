from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
def defs():
    return {(e.tag, e.findtext("defName")):e for p in (ROOT/"1.7/Defs").glob("*.xml") for e in ET.parse(p).getroot() if e.find("defName") is not None}

class Geneline(unittest.TestCase):
    def test_colony_can_raise_three_castes_and_challenge_queen(self):
        d = defs()
        line = d["VFEInsectoids.InsectGenelineDef","NullIE_Storm"]
        hive = d["ThingDef","NullIE_ColonyHive"]
        castes = {x.tag for x in line.find("insects")}
        self.assertEqual(castes, {x.text for x in hive.findall(".//insectTypes/li/insect")})
        self.assertEqual(sorted(int(d["PawnKindDef", x].findtext("combatPower")) for x in castes), [75,150,300])
        queen = line.findtext("boss")
        self.assertEqual(d["ThingDef",queen].findtext("killedLeavings/NullIE_Core"), "1")
        self.assertEqual(d["ThingDef",line.findtext("hive")].findtext(".//geneline"), "NullIE_Storm")
        self.assertEqual(d["ThingDef","NullIE_Core"].findtext(".//hive"), "NullIE_ColonyHive")
        self.assertTrue(all(w.find(queen) is not None for w in d["VFEInsectoids.InsectWaveDef","NullIE_Challenge"].findall("waves/li/insects")))

if __name__ == "__main__":
    unittest.main()
