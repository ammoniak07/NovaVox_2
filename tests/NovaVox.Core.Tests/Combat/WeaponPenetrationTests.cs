using NovaVox.Core.Combat;

namespace NovaVox.Core.Tests.Combat;

public class WeaponPenetrationTests
{
    private static readonly double[][] StandardShield = { new[] { 0.0, 0.45 }, new[] { 1.0, 1.0 }, new[] { 1.0, 1.0 } };

    private static CombatShip Ship(double physical, double energy, double distortion = 0) =>
        new("Test", "Test Ship", "Test", 1, new[] { physical, energy, distortion }, 1000, new[] { 1.0, 1.0, 1.0 }, 1000, StandardShield, Array.Empty<string>());

    private static CombatWeapon Weapon(double physical, double energy, double distortion = 0, int pellets = 1) =>
        new("Gun", "gun", 3, "Test", "Repeater", new[] { physical, energy, distortion }, pellets, 500, 700, 1200, 2000);

    [Fact]
    public void EnergyAboveDeflection_PenetratesArmorButNotShield()
    {
        var r = WeaponPenetration.Evaluate(Weapon(0, 85.5), Ship(41, 43));
        Assert.True(r.ArmorPenetrated);
        Assert.False(r.LeaksThroughShield);
        Assert.False(r.ShieldAndArmorPenetrated);
    }

    [Fact]
    public void EnergyBelowDeflection_IsDeflected()
    {
        var r = WeaponPenetration.Evaluate(Weapon(0, 85.5), Ship(554, 485));
        Assert.False(r.ArmorPenetrated);
        Assert.True(r.ArmorMargin < 1);
    }

    [Fact]
    public void EqualToDeflection_IsDeflected()
    {
        Assert.False(WeaponPenetration.Evaluate(Weapon(0, 40), Ship(50, 40)).ArmorPenetrated);
    }

    [Fact]
    public void Physical_LeaksThroughFullShield_At55Percent()
    {
        var r = WeaponPenetration.Evaluate(Weapon(100, 0), Ship(50, 50));
        var check = Assert.Single(r.Checks);
        Assert.Equal(0.55, check.ShieldLeak, 3);
        Assert.Equal(55, check.AlphaThroughShield, 3);
        Assert.True(r.ShieldAndArmorPenetrated);
    }

    [Fact]
    public void Physical_LeakBelowDeflection_PassesShieldButBouncesOffArmor()
    {
        var r = WeaponPenetration.Evaluate(Weapon(100, 0), Ship(60, 60));
        Assert.True(r.LeaksThroughShield);
        Assert.False(r.ShieldAndArmorPenetrated);
        Assert.True(r.ArmorPenetrated);
    }

    [Fact]
    public void MixedDamage_PenetratesIfAnyTypePasses()
    {
        var r = WeaponPenetration.Evaluate(Weapon(30, 200), Ship(50, 100));
        Assert.Equal(2, r.Checks.Count);
        Assert.True(r.ArmorPenetrated);
    }

    [Fact]
    public void Distortion_NeverCountsAsHullDamage()
    {
        var r = WeaponPenetration.Evaluate(Weapon(0, 0, 90), Ship(10, 10, 0));
        Assert.True(r.IsDistortionOnly);
        Assert.False(r.ArmorPenetrated);
        Assert.False(r.LeaksThroughShield);
    }

    [Fact]
    public void Scattergun_AlphaTotalCountsPellets()
    {
        Assert.Equal(840, Weapon(105, 0, pellets: 8).AlphaTotal, 3);
    }

    [Fact]
    public void EmbeddedDatabase_LoadsShipsAndWeapons()
    {
        Assert.NotEmpty(CombatDatabase.Ships);
        Assert.NotEmpty(CombatDatabase.Weapons);
        var ndb = CombatDatabase.FindWeapon("NDB-30 Repeater");
        Assert.NotNull(ndb);
        Assert.Equal(209.48, ndb!.Alpha(DamageKind.Energy), 3);
        var idris = CombatDatabase.Ships.First(s => s.Name == "Idris-M");
        Assert.Equal(873, idris.DeflectionOf(DamageKind.Energy));
        Assert.False(WeaponPenetration.Evaluate(ndb, idris).ArmorPenetrated);
        var mis = CombatDatabase.Ships.First(s => s.Name == "Freelancer MIS");
        Assert.True(WeaponPenetration.Evaluate(ndb, mis).ArmorPenetrated);
        Assert.NotEmpty(CombatDatabase.StockWeaponsOf(CombatDatabase.Ships.First(s => s.Name == "Gladius")));
    }
}

public class MyShipsTests
{
    [Fact]
    public void Mounts_AreLoadedWithStockWeapons()
    {
        var cutlass = CombatDatabase.FindShip("Cutlass Black")!;
        Assert.Contains(cutlass.MountList, m => m.IsGun && m.MaxSize == 3 && m.Stock == "CF-337 Panther Repeater");
        Assert.Contains(cutlass.MountList, m => !m.IsGun && m.Count == 4);
    }

    [Fact]
    public void Mount_AcceptsOnlyRightKindAndSize()
    {
        var mount = new CombatMount("x", "gun nose", "gun", 3, 3, 1, null, true);
        Assert.All(CombatDatabase.WeaponsFor(mount), w => Assert.True(w.IsGun && w.Size == 3));
        Assert.Contains(CombatDatabase.WeaponsFor(mount), w => w.Name == "NDB-30 Repeater");
        var rack = new CombatMount("y", "missile rack", "missile", 3, 3, 2, null, true);
        Assert.All(CombatDatabase.WeaponsFor(rack), w => Assert.False(w.IsGun));
    }

    [Fact]
    public void EquippedWeapons_UsesChoicesThenStock_AndCountsMissiles()
    {
        var cutlass = CombatDatabase.FindShip("Cutlass Black")!;
        var loadout = new MyShipLoadout { Name = "Mon Cutlass", Ship = cutlass.Name };
        foreach (var m in cutlass.MountList.Where(m => m.IsGun)) loadout.Weapons[m.Id] = "NDB-30 Repeater";
        var equipped = loadout.EquippedWeapons(cutlass);
        Assert.Equal(6, equipped.Single(e => e.Weapon.Name == "NDB-30 Repeater").Count);
        Assert.DoesNotContain(equipped, e => e.Weapon.Name == "CF-337 Panther Repeater");
        Assert.Equal(8, equipped.Single(e => e.Weapon.Name == "Arrester III Missile").Count);
    }

    [Fact]
    public void Store_RoundTrips()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nv_myships_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new MyShipsStore(dir);
            Assert.Empty(store.Load());
            store.Save(new[] { new MyShipLoadout { Name = "Chasseur « PvP »", Ship = "Gladius", Weapons = { ["loadout.53.loadout.0"] = "NDB-30 Repeater" } } });
            var loaded = Assert.Single(store.Load());
            Assert.Equal("Chasseur « PvP »", loaded.Name);
            Assert.Equal("NDB-30 Repeater", loaded.Weapons["loadout.53.loadout.0"]);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Labels_AreTranslated()
    {
        Assert.Equal("Tourelle dessus › arme gauche haut", CombatLabels.French("turret top › weapon left upper"));
        Assert.Equal("Lance-missiles gauche", CombatLabels.French("missile rack left"));
    }
}

/// <summary>
/// Test de cohérence avec un autre outil : valeurs relevées à l'origine
/// dans le tableur de pénétration de la 1CC (source différente de
/// scunpacked) et sur StarBreaker/CStone, jeu 4.10.2. Si un patch ou un
/// changement de parsing déplace la valeur du blindage sur un autre
/// champ, ces tests le signalent avant la sortie.
///
/// Depuis la 5.0.0 (build 13468618), le rééquilibrage complet de
/// l'armure/des dégâts rend ces anciennes valeurs externes obsolètes :
/// les InlineData ci-dessous ont été mises à jour avec les valeurs de
/// notre propre extraction (StarBreaker + ScDataDumper), revérifiées sur
/// un export propre pour écarter un artefact de cache. Un futur patch qui
/// recoupe ces outils externes pourra retrouver une vraie double-source.
/// </summary>
public class CombatReferenceValuesTests
{
    // 5.0.0 (build 13468618) : rééquilibrage complet de l'armure des
    // vaisseaux par CIG (notes de patch officielles + nouvel affichage
    // d'armure sur le MFD d'ingénierie) — hausse très inégale selon la
    // taille : quasi inchangée sur les petits chasseurs, jusqu'à ×30+ sur
    // les plus gros vaisseaux capitaux (Idris-M, Javelin). Revérifié sur
    // un export entièrement propre (sans aucun cache réutilisé) : les
    // valeurs sont reproductibles à l'identique, donc un vrai changement
    // du jeu et pas un artefact d'extraction.
    [Theory]
    [InlineData("Idris-M", 873, 3019302)]
    [InlineData("Polaris", 828, 563040)]
    [InlineData("Perseus", 752, 559728)]
    [InlineData("Reclaimer", 752, 378488)]
    [InlineData("890 Jump", 616, 375360)]
    [InlineData("Hammerhead", 684, 102960)]
    [InlineData("Asgard", 158, 28750)]
    [InlineData("Hermes", 198, 36432)]
    [InlineData("Freelancer MIS", 77, 19166)]
    [InlineData("Corsair", 180, 34776)]
    [InlineData("Vanguard Hoplite", 72, 34155)]
    [InlineData("Ares Star Fighter Inferno", 65, 17424)]
    [InlineData("Constellation Mk IV Taurus", 198, 30912)]
    [InlineData("C2 Hercules Starlifter", 540, 52000)]
    [InlineData("Prowler", 70, 27945)]
    [InlineData("Hull C", 648, 27830)]
    [InlineData("Zeus Mk II CL", 72, 26496)]
    [InlineData("MOLE", 72, 13576)]
    [InlineData("Prospector", 34, 9956)]
    [InlineData("Cutlass Black", 52, 8821)]
    [InlineData("Golem", 29, 8146)]
    [InlineData("Gladius", 16, 3036)]
    [InlineData("Arrow", 11, 3036)]
    [InlineData("Talon", 18, 2760)]
    [InlineData("Khartu-al", 16, 2208)]
    [InlineData("Mustang Alpha", 16, 1840)]
    [InlineData("Avenger Stalker", 16, 1133)]
    [InlineData("P-52 Merlin", 7, 331)]
    public void ShipArmor_MatchesOtherTool(string ship, double energyDeflection, double armorHp)
    {
        var s = CombatDatabase.FindShip(ship);
        Assert.NotNull(s);
        Assert.Equal(energyDeflection, s!.DeflectionOf(DamageKind.Energy));
        Assert.Equal(armorHp, s.ArmorHp);
    }

    /// <summary>
    /// Valeurs lues directement dans Data.p4k avec StarBreaker (jeu 4.10.2) :
    /// déflexion physique / énergie / distorsion et PV du blindage. Les 195
    /// vaisseaux de la base étaient identiques lors de la comparaison.
    /// </summary>
    // Mêmes vaisseaux, mêmes valeurs mises à jour en 5.0.0 (voir le commentaire
    // de ShipArmor_MatchesOtherTool ci-dessus).
    [Theory]
    [InlineData("Idris-M", 909, 873, 0, 3019302)]
    [InlineData("Javelin", 884, 851, 0, 4064445)]
    [InlineData("Hammerhead", 871, 684, 0, 102960)]
    [InlineData("Carrack", 689, 432, 0, 74800)]
    [InlineData("Asgard", 228, 158, 0, 28750)]
    [InlineData("Hermes", 190, 198, 0, 36432)]
    [InlineData("Corsair", 156, 180, 0, 34776)]
    [InlineData("Cutlass Black", 52, 52, 0, 8821)]
    [InlineData("S-65 Stingray", 39, 23, 0, 7986)]
    [InlineData("Gladius", 18, 16, 0, 3036)]
    public void ShipArmor_MatchesStarBreaker(string ship, double physical, double energy, double distortion, double armorHp)
    {
        var s = CombatDatabase.FindShip(ship)!;
        Assert.Equal(physical, s.DeflectionOf(DamageKind.Physical));
        Assert.Equal(energy, s.DeflectionOf(DamageKind.Energy), 3);
        Assert.Equal(distortion, s.DeflectionOf(DamageKind.Distortion));
        Assert.Equal(armorHp, s.ArmorHp);
    }

    // 5.0.0 : dégâts des armes revus par CIG (+~145 % DPS laser, +~116 %
    // balistique en moyenne, voir le commentaire de ShipArmor_MatchesOtherTool) ;
    // vitesse/cadence de tir inchangées pour cette arme.
    [Fact]
    public void Ndb30_MatchesOtherTool()
    {
        var w = CombatDatabase.FindWeapon("NDB-30 Repeater")!;
        Assert.Equal(209.48, w.Alpha(DamageKind.Energy), 3);
        Assert.Equal(500, w.Rpm);
        Assert.Equal(1258, w.Speed);
        Assert.Equal(1745.7, w.Dps, 1);
    }

    /// <summary>
    /// Dégâts par tir relevés à l'origine sur CStone (finder.cstone.space),
    /// autre source que scunpacked, jeu 4.10.x. Vérifie aussi que l'arme
    /// « normale » est retenue et pas une variante de PNJ ou de
    /// l'exosquelette ATLS du même nom. Valeurs mises à jour en 5.0.0 (voir
    /// le commentaire de ShipArmor_MatchesOtherTool) : CStone n'a pas encore
    /// republié ses propres relevés pour cette version au moment de cette
    /// mise à jour.
    /// </summary>
    [Theory]
    [InlineData("Tarantula GT-870 Mark 3 Cannon", 3, 295.1)]
    [InlineData("CF-117 Bulldog Repeater", 1, 47.15)]
    [InlineData("PyroBurst Scattergun", 3, 970.24)]
    [InlineData("GVSR Repeater", 2, 244.31)]
    [InlineData("Revenant Gatling", 4, 95.7)]
    [InlineData("CF-337 Panther Repeater", 3, 117.64)]
    [InlineData("NDB-30 Repeater", 3, 209.48)]
    public void WeaponAlpha_MatchesCStone(string name, int size, double alpha)
    {
        var w = CombatDatabase.FindWeapon(name);
        Assert.NotNull(w);
        Assert.Equal(size, w!.Size);
        Assert.InRange(w.AlphaTotal, alpha * 0.99, alpha * 1.01);
    }

    [Fact]
    public void Database_HasNoSuspiciousValues()
    {
        Assert.True(CombatDatabase.Ships.Count > 150);
        Assert.All(CombatDatabase.Ships, s =>
        {
            Assert.True(s.ArmorHp > 0, s.Name);
            Assert.Equal(3, s.Deflection.Length);
            Assert.All(s.Deflection, d => Assert.InRange(d, 0, 5000));
        });
        Assert.All(CombatDatabase.Weapons, w => Assert.True(w.AlphaTotal > 0, w.Name));
        Assert.All(CombatDatabase.Weapons.Where(w => w.IsGun), w => Assert.True(w.Rpm > 0 && w.Speed > 0, w.Name));
    }
}

public class DefenseTests
{
    [Fact]
    public void Profile_StockShields_MatchShipShieldHp()
    {
        foreach (var ship in CombatDatabase.Ships.Where(s => s.MountList.Any(m => m.IsShield)))
            Assert.Equal(ship.ShieldHp, DefenseCalculator.Profile(ship).ShieldHp, 0);
    }

    [Fact]
    public void Profile_OnlyTwoStrongestShieldsAreActive()
    {
        var asgard = CombatDatabase.FindShip("Asgard")!;
        var p = DefenseCalculator.Profile(asgard);
        Assert.Equal(4, p.Mounted.Count);
        Assert.Equal(2, p.Active.Count);
    }

    [Fact]
    public void Profile_UsesChosenShields()
    {
        var cutlass = CombatDatabase.FindShip("Cutlass Black")!;
        var mount = cutlass.MountList.Single(m => m.IsShield);
        var best = CombatDatabase.ShieldsFor(mount).First();
        var loadout = new MyShipLoadout { Ship = cutlass.Name, Weapons = { [mount.Id] = best.Name } };
        Assert.Equal(best.Hp, DefenseCalculator.Profile(cutlass, loadout).ShieldHp);
        Assert.True(best.Hp >= cutlass.ShieldHp);
    }

    [Fact]
    public void Evaluate_EnergyBelowDeflection_HitsShieldOnly()
    {
        var idris = DefenseCalculator.Profile(CombatDatabase.FindShip("Idris-M")!);
        var ndb = CombatDatabase.FindWeapon("NDB-30 Repeater")!;
        var r = DefenseCalculator.Evaluate(idris, "test", null, new[] { (ndb, 2) });
        // 5.0.0 : le bouclier de l'Idris-M résiste désormais à une partie des
        // dégâts énergie (absorption/résistance de bouclier revues), donc
        // ShieldDps n'est plus un simple 2×Dps comme en 4.10.3.
        Assert.Equal(1920.27, r.ShieldDps, 2);
        Assert.Equal(0, r.HullDps);
        Assert.False(r.CanHurtHull);
        Assert.Equal(idris.ShieldHp / r.ShieldDps, r.SecondsToDropShield, 1);
    }

    [Fact]
    public void Evaluate_EnergyAboveDeflection_HurtsHullWithArmorMultiplier()
    {
        var gladiusShip = CombatDatabase.FindShip("Gladius")!;
        var gladius = DefenseCalculator.Profile(gladiusShip);
        var ndb = CombatDatabase.FindWeapon("NDB-30 Repeater")!;
        var r = DefenseCalculator.Evaluate(gladius, "test", null, new[] { (ndb, 1) });
        Assert.Equal(1745.7 * gladiusShip.ArmorMultiplierOf(DamageKind.Energy), r.HullDps, 1);
        Assert.Equal(0, r.LeakHullDps);
    }

    [Fact]
    public void Evaluate_Ballistic_LeaksThroughShield()
    {
        // 5.0.0 : Gladius/Mantis GT-220 Gatling ne « fuient » plus (le bouclier
        // du Gladius absorbe désormais trop le physique pour ça, voir le
        // commentaire de ShipArmor_MatchesOtherTool) ; Prowler/Havoc Scattergun
        // reproduit le même cas (alpha au-dessus de la déflexion même réduit
        // par la fuite du bouclier plein).
        var prowler = DefenseCalculator.Profile(CombatDatabase.FindShip("Prowler")!);
        var cvsa = CombatDatabase.FindWeapon("CVSA Cannon")!;
        var r = DefenseCalculator.Evaluate(prowler, "test", null, new[] { (cvsa, 1) });
        Assert.True(r.LeakHullDps > 0);
        Assert.True(r.ShieldDps < cvsa.Dps);
    }

    [Fact]
    public void AllStockAttackers_ListsArmedShips()
    {
        var target = DefenseCalculator.Profile(CombatDatabase.FindShip("Cutlass Black")!);
        var all = DefenseCalculator.AllStockAttackers(target);
        Assert.True(all.Count > 150);
        Assert.Contains(all, a => a.CanHurtHull);
    }
}

public class DefenseConsistencyTests
{
    [Fact]
    public void Distortion_DoesNotHurtHull()
    {
        var polaris = DefenseCalculator.Profile(CombatDatabase.FindShip("Polaris")!);
        var suckerpunch = CombatDatabase.FindWeapon("Suckerpunch Cannon")!;
        var r = DefenseCalculator.Evaluate(polaris, "test", null, new[] { (suckerpunch, 4) });
        Assert.False(r.CanHurtHull);
        Assert.True(r.DistortionDps > 0);
    }

    [Fact]
    public void Destruction_IncludesStructureAfterArmor()
    {
        var polarisShip = CombatDatabase.FindShip("Polaris")!;
        Assert.Equal(918000, polarisShip.HullHp);
        var polaris = DefenseCalculator.Profile(polarisShip);
        var m7a = CombatDatabase.FindWeapon("M7A Cannon")!;
        var r = DefenseCalculator.Evaluate(polaris, "test", null, new[] { (m7a, 2) });
        Assert.True(r.GunsPierce);
        // Le facteur ×10 (valable en 4.10.3) ne tient plus depuis le
        // rééquilibrage de l'armure en 5.0.0 (armure proportionnellement
        // bien plus rapide à percer par rapport au bouclier) : on vérifie
        // directement l'intention du test, qu'une phase de structure existe
        // bien après bouclier+blindage, sans marge arbitraire sensible au
        // rapport dégâts/armure d'un patch donné.
        Assert.True(r.SecondsToDestroy > r.SecondsToDropShield + r.SecondsToStripArmor);
    }

    [Fact]
    public void Polaris_SmallFightersCannotPierceWithGuns()
    {
        var polaris = DefenseCalculator.Profile(CombatDatabase.FindShip("Polaris")!);
        var all = DefenseCalculator.AllStockAttackers(polaris);
        foreach (var name in new[] { "Gladius", "Arrow", "Cutlass Black", "Avenger Titan", "Hawk", "Cutlass Blue", "Vanguard Sentinel" })
            Assert.False(all.Single(a => a.Attacker == name).GunsPierce, name);
    }
}

public class DefenseLeakTests
{
    [Fact]
    public void Destroy_CountsDamageLeakedWhileShieldHolds()
    {
        var a = new AttackOnMe("x", null, Array.Empty<WeaponThreat>(), ShieldDps: 1000, HullDps: 1000, LeakHullDps: 500,
            MissileHullDamage: 0, ShieldHp: 100_000, ArmorHp: 50_000, HullHp: 100_000);
        // Bouclier : 100 s, pendant lesquelles 50 000 passent ; reste 100 000 à 1 000/s.
        Assert.Equal(200, a.SecondsToDestroy, 3);
    }

    [Fact]
    public void Destroy_LeakAloneCanFinishBeforeShieldDrops()
    {
        var a = new AttackOnMe("x", null, Array.Empty<WeaponThreat>(), ShieldDps: 10, HullDps: 1000, LeakHullDps: 1000,
            MissileHullDamage: 0, ShieldHp: 100_000, ArmorHp: 5_000, HullHp: 5_000);
        Assert.Equal(10, a.SecondsToDestroy, 3);
    }
}

public class PilotOnlyTests
{
    private static double PilotDps(string ship)
    {
        var s = CombatDatabase.FindShip(ship)!;
        return new MyShipLoadout { Ship = s.Name }.EquippedWeapons(s, pilotOnly: true).Where(w => w.Weapon.IsGun).Sum(w => w.Weapon.Dps * w.Count);
    }

    // 5.0.0 : valeurs mises à jour avec le rééquilibrage des dégâts d'armes
    // (voir le commentaire de ShipArmor_MatchesOtherTool).
    [Theory]
    [InlineData("Cutlass Black", 5129.8)]   // PilotDps du jeu (scunpacked)
    [InlineData("Polaris", 5882)]           // tourelle téléguidée du pilote seulement
    [InlineData("Idris-M", 36071)]
    [InlineData("Asgard", 8823)]
    [InlineData("Cutlass Steel", 6898)]
    public void PilotOnly_MatchesGamePilotDps(string ship, double expected)
    {
        Assert.InRange(PilotDps(ship), expected * 0.98, expected * 1.02);
    }

    [Fact]
    public void PilotOnly_HammerheadHasNoPilotGuns()
    {
        Assert.Equal(0, PilotDps("Hammerhead"));
    }

    [Fact]
    public void PilotOnly_ReducesThreatOfCrewedShips()
    {
        var polaris = DefenseCalculator.Profile(CombatDatabase.FindShip("Polaris")!);
        var crew = DefenseCalculator.AllStockAttackers(polaris).Count(a => a.GunsPierce);
        var solo = DefenseCalculator.AllStockAttackers(polaris, pilotOnly: true).Count(a => a.GunsPierce);
        Assert.True(solo < crew);
    }

    [Fact]
    public void DataVersionLabel_ShowsGameVersionAndBuild()
    {
        Assert.Equal("5.0.0", CombatDatabase.GameVersion);
        Assert.Equal("13468618", CombatDatabase.GameBuild);
        Assert.Equal("Données de la version 5.0.0 build 13468618", CombatDatabase.DataVersionLabel);
        Assert.Equal("Données de la version 5.0", CombatDatabase.DataVersionText("5.0", null));
    }
}
