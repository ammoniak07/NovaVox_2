using NovaVox.Core.GameLog;
using Xunit;

namespace NovaVox.Core.Tests.GameLog;

public class GameLogDestinationsTests
{
    // Valeurs de référence calculées directement avec game_log_watcher.py
    // (voir historique de session) pour garantir la parité de comportement.
    [Theory]
    [InlineData("ObjectContainer_RestStop", "RestStop")]
    [InlineData("rs_ext_pyro-stan_jp1", "Stanton Gateway (Pyro)")]
    [InlineData("OOC_Stanton_1d_Ita", "Ita")]
    [InlineData("ab_mine_stanton3_med_005", "Base minière DYV-JKE")]
    [InlineData("MISSION_QT_Quantum_Beacon_732699457697", "Balise quantique")]
    [InlineData("rs_ext_cru-leo1", "Seraphim Station")]
    [InlineData("rs_ext_pyro5_l2", "Gaslight")]
    [InlineData("Stanton4_NewBabbage", "NewBabbage")]
    [InlineData("NewBabbage_Loc", "NewBabbage")]
    public void HumanizeDestination_MatchesPythonReference(string rawId, string expected)
    {
        Assert.Equal(expected, GameLogDestinations.HumanizeDestination(rawId));
    }

    [Theory]
    [InlineData("RR_JP_StantonPyro", "Pyro Gateway (Stanton)")]
    [InlineData("RR_JP_PyroStanton", "Stanton Gateway (Pyro)")]
    [InlineData("RR_JP_StantonMagnus", "Nyx Gateway (Stanton)")]
    [InlineData("RR_JP_NyxCastra", "Stanton Gateway (Nyx)")]
    [InlineData("RR_JP_PyroNyx", "Nyx Gateway (Pyro)")]
    [InlineData("RR_JP_NyxPyro", "Pyro Gateway (Nyx)")]
    [InlineData("RR_Arc_L4", "Faint Glen Station")]
    [InlineData("RR_P3_LEO", "Orbituary")]
    [InlineData("RR_P6_LEO", "Ruine Station")]
    [InlineData("RR_Hur_L2", "Faithful Dream Station")]
    [InlineData("AsteroidClusterBase_Nyx_Social_Keeger_002", "Qv Breaker Station BRK 425")]
    [InlineData("Nyx_Levski", "Levski")]
    [InlineData("Stanton2_Orison", "Orison")]
    [InlineData("Stanton1_Lorville", "Lorville")]
    [InlineData("ObjectContainer_Lorville_City", "Lorville")]
    [InlineData("Orison_LOC", "Orison")]
    [InlineData("GrimHEX", "GrimHEX")]
    [InlineData("NavPoint_Dynamic", "NavPoint Dynamic")]
    [InlineData("Stanton3_Area18", "Area 18")]
    [InlineData("RR_MIC_L5", "Modern Icarus Station MIC L5")]
    [InlineData("RR_HUR_L3", "Thundering Express Station HUR L 3")]
    [InlineData("RR_HUR_L1", "Green Glade Station HUR L1")]
    [InlineData("RR_HUR_L5", "High Course Station HUR L5")]
    [InlineData("RS_EXT_MIC_LEO1", "Port Tressler")]
    [InlineData("RR_MIC_LEO", "Port Tressler")]
    [InlineData("RR_ARC_LEO", "Baijini Point")]
    [InlineData("LOC_RR_S1_L5", "High Course Station HUR L5")]
    [InlineData("LOC_RR_S1_L1", "Green Glade Station HUR L1")]
    [InlineData("LOC_RR_S1_L3", "Thundering Express Station HUR L 3")]
    [InlineData("LOC_RR_S4_L5", "Modern Icarus Station MIC L5")]
    [InlineData("ObjectContainer_Area18_City", "Area 18")]
    [InlineData("Stanton4a_Shubin_SMCa_6", "Mine Shubin SMCA6")]
    [InlineData("Stanton2b_ShubinMining_SCD1", "Mine Shubin SCD1")]
    [InlineData("Stanton1_DistributionCentre_Covalex_S1DC06", "Centre de Distribution Covalex S1DC06")]
    [InlineData("Stanton4_DistributionCentre_microTech_S4LD13", "Centre de Distribution S4LD13")]
    [InlineData("Stanton3b_ArcCorp_Area045", "Mine ArcCorp Area045")]
    [InlineData("Stanton2c_ArcCorpMining_Area157", "Mine ArcCorp Area157")]
    [InlineData("Stanton1_HurDynMining_HDMSPinewood", "HDMS Pinewood")]
    [InlineData("Stanton4_RayariHydro_Deltana", "Rayari Deltana Research")]
    [InlineData("Nyx_TSG_QVExtractionStation_019", "Station d'extraction QV 19 (Nyx)")]
    [InlineData("Nyx_TSG_QVExtractionStation_014", "Station d'extraction QV 14 (Nyx)")]
    [InlineData("Stanton3b_ASD_Delve_Facility_007", "Installation ASD Delve 7")]
    [InlineData("MISSION_QT_Distress_Beacon_SupportAttackedShip", "Balise de détresse (vaisseau attaqué)")]
    [InlineData("MISSION_QT_Distress_Beacon_MinningAsteroidBase", "Balise de détresse (base minière sur astéroïde)")]
    [InlineData("MISSION_QT_Quantum_Beacon_ExplorationRange", "Balise quantique d'exploration")]
    [InlineData("MISSION_QT_Quantum_Beacon_ShortRange_Salvage", "Balise quantique de récupération (courte portée)")]
    [InlineData("MISSION_QT_Quantum_Beacon_LongRange", "Balise quantique (longue portée)")]
    [InlineData("MISSION_QT_Quantum_Beacon_TSG", "Balise quantique TSG")]
    [InlineData("MISSION_QT_Quantum_Beacon_SomethingNew", "Balise quantique")]
    [InlineData("MISSION_QT_Bounty_Beacon_816657711603", "Balise de prime")]
    [InlineData("MISSION_QT_Beacon", "Balise de mission")]
    [InlineData("PartyMemberMarker", "Membre du groupe")]
    [InlineData("Nyx_Kaboos", "QV Logistics")]
    public void HumanizeDestination_NewCatalogEntries(string rawId, string expected)
    {
        Assert.Equal(expected, GameLogDestinations.HumanizeDestination(rawId));
    }

    // "RR_P6_L5" (vu dans RequestLocationInventory, vrai Game.log 30/09/2026)
    // désigne le même lieu que "rs_ext_pyro6_l5" (Megumi Ravitaillement) déjà
    // au catalogue, mais sous l'abréviation utilisée par le sous-système
    // d'inventaire de lieu plutôt que celui du voyage quantique.
    [Fact]
    public void HumanizeDestination_ResolvesLocationInventoryPyroStationIdFormat()
    {
        Assert.Equal("Megumi Ravitaillement", GameLogDestinations.HumanizeDestination("RR_P6_L5"));
    }

    // "RR_CRU_LEO" (vu en vrai, capture d'écran de l'overlay avec le joueur
    // à Seraphim Station) désigne le même lieu que "rs_ext_cru-leo1" déjà au
    // catalogue — sans numéro de station explicite cette fois (implicite "1").
    [Fact]
    public void HumanizeDestination_ResolvesLocationInventoryLeoStationIdFormat()
    {
        Assert.Equal("Seraphim Station", GameLogDestinations.HumanizeDestination("RR_CRU_LEO"));
    }

    // "RR_HUR_LEO" (vu en vrai, capture d'écran de l'overlay avec le joueur
    // à Everus Harbor) : même format que RR_CRU_LEO ci-dessus, pour Hurston.
    [Fact]
    public void HumanizeDestination_ResolvesHurstonLeoStationIdFormat()
    {
        Assert.Equal("Everus Harbor", GameLogDestinations.HumanizeDestination("RR_HUR_LEO"));
    }

    [Fact]
    public void DestinationAliasKey_ReturnsNullForAmbiguousId()
    {
        Assert.Null(GameLogDestinations.DestinationAliasKey("ObjectContainer_RestStop"));
    }

    [Fact]
    public void DestinationAliasKey_ReturnsNormalizedKeyForKnownId()
    {
        Assert.Equal("ooc stanton 1d ita", GameLogDestinations.DestinationAliasKey("OOC_Stanton_1d_Ita"));
    }

    [Theory]
    [InlineData("ObjectContainer_RestStop", false)]
    [InlineData("OOC_Stanton_1d_Ita", false)]
    [InlineData("some_unknown_thing", true)]
    public void DestinationIsUnresolved_MatchesPythonReference(string rawId, bool expected)
    {
        Assert.Equal(expected, GameLogDestinations.DestinationIsUnresolved(rawId));
    }

    [Fact]
    public void ResolveDestinationLabel_UsesGenericObstructionAsStationLookup()
    {
        Assert.Equal("Baijini Point", GameLogDestinations.ResolveDestinationLabel("ObjectContainer_RestStop", obstructionLabel: "ArcCorp"));
    }

    [Theory]
    [InlineData("Stanton3_Area18")]
    [InlineData("Area18_City")]
    public void ResolveDestinationLabel_KnownDestinationWinsOverGenericPlanetObstruction(string rawId)
    {
        Assert.Equal("Area 18", GameLogDestinations.ResolveDestinationLabel(rawId, obstructionLabel: "ArcCorp"));
    }

    [Fact]
    public void ResolveDestinationLabel_UnknownDestinationBehindPlanetFallsBackToStation()
    {
        Assert.Equal("Baijini Point", GameLogDestinations.ResolveDestinationLabel("Some_Unknown_Place", obstructionLabel: "ArcCorp"));
    }

    [Fact]
    public void ResolveDestinationLabel_GenericNavPointBehindPlanetFallsBackToStation()
    {
        Assert.Equal("Baijini Point", GameLogDestinations.ResolveDestinationLabel("NavPoint_Dynamic_862331558486", obstructionLabel: "ArcCorp"));
    }

    [Theory]
    [InlineData("RR_HUR_L4", "Melodic Fields Station")]
    [InlineData("RR_ARC_L2", "Lively Pathway Station")]
    [InlineData("RR_ARC_L3", "Modern Express Station")]
    [InlineData("RR_ARC_L5", "Yellow Core Station")]
    [InlineData("RR_MIC_L1", "Shallow Frontier Station")]
    [InlineData("RR_MIC_L2", "Long Forest Station")]
    [InlineData("RR_MIC_L4", "Crossroads Station")]
    [InlineData("RR_ARC_L1", "Wide Forest Station")]
    [InlineData("RR_CRU_L1", "Ambitious Dream Station")]
    [InlineData("RR_CRU_L4", "Shallow Fields Station")]
    [InlineData("RR_CRU_L5", "Beautiful Glen Station")]
    [InlineData("RR_MIC_L3", "Endless Odyssey Station")]
    [InlineData("LOC_RR_S2_L1", "Ambitious Dream Station")]
    [InlineData("LOC_RR_S2_L4", "Shallow Fields Station")]
    [InlineData("LOC_RR_S3_L2", "Lively Pathway Station")]
    [InlineData("LOC_RR_S4_L3", "Endless Odyssey Station")]
    public void HumanizeDestination_RestStopShortIds(string rawId, string expected)
    {
        Assert.Equal(expected, GameLogDestinations.HumanizeDestination(rawId));
    }

    [Fact]
    public void LiveLocationNames_FromGlobalIni_ResolveUnknownDestinations()
    {
        GameLogDestinations.RegisterLiveLocationNames(new Dictionary<string, string>
        {
            ["AsteroidCluster_MiningBase_Stanton01_Medium_08"] = "Base minière #ODD-E9B",
            ["Stanton1_HurDynMining_001"] = "HDMS-Edmond",
            ["RR_ARC_L2"] = "ARC-L2 Lively Pathway Station",       // déjà au catalogue : le catalogue garde la main
            ["RR_ARC_L1_clinic"] = "Clinique de ARC-L1",             // bruit : ignoré
            ["NYX_DecryptionSuccessful"] = "Décryptage réussi",      // texte d'interface : ignoré
        });

        Assert.Equal("Base minière #ODD-E9B", GameLogDestinations.HumanizeDestination("AsteroidCluster_MiningBase_Stanton01_Medium_08_1234567890"));
        Assert.Equal("HDMS-Edmond", GameLogDestinations.HumanizeDestination("Stanton1_HurDynMining_001"));
        Assert.False(GameLogDestinations.DestinationIsUnresolved("Stanton1_HurDynMining_001"));
        Assert.Equal("Lively Pathway Station", GameLogDestinations.HumanizeDestination("RR_ARC_L2"));
        Assert.True(GameLogDestinations.DestinationIsUnresolved("NYX_DecryptionSuccessful"));
        Assert.False(GameLogDestinations.IsLiveLocationKey("RR_ARC_L1_clinic"));
    }

    [Fact]
    public void ResolveDestinationLabel_UsesSpecificObstructionLabelVerbatim()
    {
        Assert.Equal("Base minière #ODD-E9B", GameLogDestinations.ResolveDestinationLabel("ObjectContainer_RestStop", obstructionLabel: "Base minière #ODD-E9B"));
    }

    [Fact]
    public void ResolveDestinationLabel_FallsBackToStartLocationGuessForAmbiguousId()
    {
        Assert.Equal("Everus Harbor", GameLogDestinations.ResolveDestinationLabel("ObjectContainer_RestStop", startLocation: "Lorville"));
    }

    [Fact]
    public void ExtractShipName_StripsInstanceSuffixAndUnderscores()
    {
        Assert.Equal("ANVL Hornet F7C Mk2", GameLogDestinations.ExtractShipName("ANVL_Hornet_F7C_Mk2_1234567890123"));
    }

    [Fact]
    public void FixMojibake_RepairsDoubleEncodedAccents()
    {
        Assert.Equal("terminé", GameLogText.FixMojibake("terminÃ©"));
    }

    [Fact]
    public void FixMojibake_LeavesAlreadyCorrectTextUnchanged()
    {
        Assert.Equal("café", GameLogText.FixMojibake("café"));
    }

    [Fact]
    public void PruneAliasesCoveredByCatalog_RemovesEntriesAlreadyInKnownLocationAliases()
    {
        var userAliases = new Dictionary<string, string>
        {
            ["ooc stanton 1 hurston"] = "Hurston", // déjà dans le catalogue
            ["ab collector gas stanton4"] = "Wikelo emporium kinga station", // idem, texte périmé
            ["ma station perso"] = "Ma station perso", // lieu vraiment inconnu, à garder
        };

        var changed = GameLogDestinations.PruneAliasesCoveredByCatalog(userAliases);

        Assert.True(changed);
        Assert.Single(userAliases);
        Assert.True(userAliases.ContainsKey("ma station perso"));
    }

    [Fact]
    public void PruneAliasesCoveredByCatalog_RemovesUneditedPatternEntriesButKeepsRenamedOnes()
    {
        var userAliases = new Dictionary<string, string>
        {
            ["nyx tsg qvextractionstation 019"] = "Nyx TSG QVExtractionStation 019",
            ["mission qt distress beacon supportattackedship"] = "Distress Beacon SupportAttackedShip",
            ["mission qt beacon"] = "Beacon",
            ["partymembermarker"] = "PartyMemberMarker",
            ["nyx tsg qvextractionstation 014"] = "Ma station QV préférée",
        };

        Assert.True(GameLogDestinations.PruneAliasesCoveredByCatalog(userAliases));

        Assert.Single(userAliases);
        Assert.Equal("Ma station QV préférée", userAliases["nyx tsg qvextractionstation 014"]);
    }

    [Fact]
    public void IsUneditedAlias_RawNumericIdCopiedAsItsOwnValue_IsConsideredUnedited()
    {
        // Reproduit l'entrée auto-générée par MaybeRegisterDestinationAlias pour un
        // identifiant brut purement numérique (ex. "990388916465") : HumanizeDestination
        // renvoie l'identifiant lui-même (non vide), donc la valeur stockée == la clé.
        Assert.True(GameLogDestinations.IsUneditedAlias("990388916465", "990388916465"));
    }

    [Fact]
    public void IsUneditedAlias_UserRenamedValue_IsNotConsideredUnedited()
    {
        Assert.False(GameLogDestinations.IsUneditedAlias("990388916465", "Nyx I"));
    }

    [Fact]
    public void PruneAliasesCoveredByCatalog_ReturnsFalseWhenNothingToRemove()
    {
        var userAliases = new Dictionary<string, string> { ["ma station perso"] = "Ma station perso" };

        var changed = GameLogDestinations.PruneAliasesCoveredByCatalog(userAliases);

        Assert.False(changed);
        Assert.Single(userAliases);
    }

    [Fact]
    public void PruneAliasesCoveredByCatalog_KeepsUserRenamedNumberedSite()
    {
        var userAliases = new Dictionary<string, string>
        {
            ["stanton2c arccorpmining area157"] = "Installation minière Arccorp 157",
            ["stanton3b arccorp area045"] = "Stanton3b ArcCorp Area045", // jamais renommé : couvert par le catalogue
        };

        Assert.True(GameLogDestinations.PruneAliasesCoveredByCatalog(userAliases));
        Assert.Equal("Installation minière Arccorp 157", Assert.Single(userAliases).Value);
    }

    [Fact]
    public void RrP6L4_IsDudleyAndDaughters_NotNyxGateway()
    {
        Assert.Equal("Dudley & Daughters", GameLogDestinations.HumanizeDestination("RR_P6_L4"));
    }

    [Fact]
    public void LiveLocationNames_JumpStationsNamedAfterHostSystem()
    {
        GameLogDestinations.RegisterLiveLocationNames(new Dictionary<string, string>
        {
            ["Stanton_Nyx_JPStation"] = "Nyx Gateway",
            ["Pyro_Nyx_JPStation"] = "Nyx Gateway",
        });

        Assert.Equal("Nyx Gateway (Stanton)", GameLogDestinations.HumanizeDestination("Stanton_Nyx_JPStation"));
        Assert.Equal("Nyx Gateway (Pyro)", GameLogDestinations.HumanizeDestination("Pyro_Nyx_JPStation"));
    }

    [Fact]
    public void PruneAliasesCoveredByCatalog_RemovesJumpPointResolvableEntries()
    {
        // Points de saut absents de KnownLocationAliases mais déjà résolus par
        // l'algorithme (JumpPointIdRegex + SystemNames) — des entrées enregistrées
        // avant le correctif de MaybeRegisterDestinationAlias, dont une avec un
        // texte devenu faux ("Stanton Gateway" au lieu de "Castra Gateway").
        var userAliases = new Dictionary<string, string>
        {
            ["rs ext pyro stan jp1"] = "Stanton Gateway",
            ["rs ext nyx pyro jp1"] = "Pyro Gateway",
            ["rs ext nyx castra jp1"] = "Stanton Gateway", // faux, doit être retiré pour laisser l'algorithme reprendre la main
            ["ma station perso"] = "Ma station perso",
        };

        var changed = GameLogDestinations.PruneAliasesCoveredByCatalog(userAliases);

        Assert.True(changed);
        Assert.Single(userAliases);
        Assert.True(userAliases.ContainsKey("ma station perso"));
    }

    [Theory]
    [InlineData("MISSION_QT_Bounty_Beacon_816657711603", "mission qt bounty beacon")]
    [InlineData("NavPoint_Dynamic_811091209650", "navpoint dynamic")]
    [InlineData("ab_mine_stanton3_med_005", "ab mine stanton3 med 005")] // suffixe court (3 chiffres) : pas un numéro d'instance, conservé
    public void NormalizeForAliasLookup_StripsLongInstanceSuffixFromKey(string rawId, string expectedKey)
    {
        Assert.Equal(expectedKey, GameLogDestinations.NormalizeForAliasLookup(rawId));
    }

    [Fact]
    public void CollapseInstanceSuffixedAliases_MergesDuplicatesIntoCanonicalKey()
    {
        var userAliases = new Dictionary<string, string>
        {
            ["mission qt bounty beacon 816657711603"] = "Bounty Beacon",
            ["mission qt bounty beacon 816663687671"] = "Bounty Beacon",
            ["partymembermarker 781819795315"] = "PartyMemberMarker",
            ["partymembermarker 781800303699"] = "PartyMemberMarker",
            ["ma station perso"] = "Ma station perso",
        };

        var changed = GameLogDestinations.CollapseInstanceSuffixedAliases(userAliases);

        Assert.True(changed);
        Assert.Equal(3, userAliases.Count);
        Assert.True(userAliases.ContainsKey("mission qt bounty beacon"));
        Assert.True(userAliases.ContainsKey("partymembermarker"));
        Assert.True(userAliases.ContainsKey("ma station perso"));
    }

    [Fact]
    public void CollapseInstanceSuffixedAliases_ReturnsFalseWhenNothingToCollapse()
    {
        var userAliases = new Dictionary<string, string> { ["ma station perso"] = "Ma station perso" };

        var changed = GameLogDestinations.CollapseInstanceSuffixedAliases(userAliases);

        Assert.False(changed);
        Assert.Single(userAliases);
    }

    [Fact]
    public void NumberedSites_AreResolvedAndTheirAliasesPruned()
    {
        Assert.False(GameLogDestinations.DestinationIsUnresolved("Stanton3a_ShubinMining_SMCa8"));
        var aliases = new Dictionary<string, string> { ["stanton4a shubin smca 6"] = "Mine Shubin", ["autre lieu"] = "Autre" };

        GameLogDestinations.PruneAliasesCoveredByCatalog(aliases);

        Assert.Equal(new[] { "autre lieu" }, aliases.Keys);
    }
}
