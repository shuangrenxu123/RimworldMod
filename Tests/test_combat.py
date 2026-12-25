import unittest
from test_geneline import defs

class Combat(unittest.TestCase):
    def test_saika_roles_and_turret(self):
        d=defs()
        def thing(name): return d['ThingDef','NullIE_'+name]
        for stat in ('ArmorRating_Sharp','ArmorRating_Blunt'):
            self.assertGreater(float(thing('Guard').findtext('statBases/'+stat)),
                               float(thing('Queen').findtext('statBases/'+stat)))
        for name, count, projectile in [('Lancer',1,'Spine'),('Queen',2,'RoyalSpine'),('SentryGun',1,'RoyalSpine')]:
            v=thing(name).find('verbs/li')
            self.assertEqual(v.findtext('defaultProjectile'),'NullIE_'+projectile)
            self.assertEqual(int(v.findtext('burstShotCount')),count)
        self.assertEqual(thing('Sentry').findtext('building/turretGunDef'),'NullIE_SentryGun')
        self.assertEqual(float(thing('Sentry').findtext('building/turretBurstCooldownTime')),
                         float(thing('SentryGun').findtext('statBases/RangedWeapon_Cooldown')))
        for name in ('Worker','Guard'):
            emp=thing(name).find('tools/li/extraMeleeDamages/li')
            self.assertEqual(emp.findtext('def'),'EMP')
            self.assertTrue(0<float(emp.findtext('chance'))<1)

    def test_shots_and_specialization(self):
        d=defs()
        for who,base in (("Lancer",8),("Queen",12)):
            verb=d["ThingDef","NullIE_"+who].find("verbs/li")
            shot=d["ThingDef",verb.findtext("defaultProjectile")].find("projectile")
            self.assertEqual(int(shot.findtext("damageAmountBase")),base)
            self.assertEqual(shot.findtext("extraDamages/li/def"),"EMP")
            self.assertEqual(d["DamageDef",shot.findtext("damageDef")].findtext("workerClass"),"NullIE.ArcInjury")
            self.assertLessEqual(float(shot.findtext("armorPenetrationBase")),0.30)
