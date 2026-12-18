import unittest
from test_geneline import defs

class Combat(unittest.TestCase):
    def test_shots_and_specialization(self):
        d=defs()
        for who,base in (("Lancer",8),("Queen",12)):
            verb=d["ThingDef","NullIE_"+who].find("verbs/li")
            shot=d["ThingDef",verb.findtext("defaultProjectile")].find("projectile")
            self.assertEqual(int(shot.findtext("damageAmountBase")),base)
            self.assertEqual(shot.findtext("extraDamages/li/def"),"EMP")
            self.assertEqual(d["DamageDef",shot.findtext("damageDef")].findtext("workerClass"),"NullIE.ArcInjury")
            self.assertLessEqual(float(shot.findtext("armorPenetrationBase")),0.30)
