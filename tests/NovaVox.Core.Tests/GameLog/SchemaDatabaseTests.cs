using NovaVox.Core.GameLog;
using Xunit;

namespace NovaVox.Core.Tests.GameLog;

public class SchemaDatabaseTests
{
    [Fact]
    public void Find_KnownSchema_ReturnsDescriptionAndManufacturer()
    {
        var info = SchemaDatabase.Find("Ezra");

        Assert.NotNull(info);
        Assert.Equal("Ezra", info!.Name);
        Assert.Equal("Shubin Interstellar", info.Manufacturer);
        Assert.False(string.IsNullOrWhiteSpace(info.Description));
        Assert.NotEmpty(info.Ingredients);
    }

    [Fact]
    public void Find_Armor_HasDamageReduction_OtherTypesDoNot()
    {
        Assert.Equal(40, SchemaDatabase.Find("Antium Arms")!.DamageReductionPercent);
        Assert.Null(SchemaDatabase.Find("Ezra")!.DamageReductionPercent);
    }

    [Fact]
    public void Find_ShipComponent_HasSizeGradeAndClass()
    {
        var info = SchemaDatabase.Find("AbsoluteZero")!;

        Assert.Equal(2, info.Size);
        Assert.Equal("B", info.Grade);
        Assert.Equal("Competition", info.ComponentClass);
    }

    [Fact]
    public void Find_Backpack_HasCapacity() =>
        Assert.Equal(127500, SchemaDatabase.Find("Aril Backpack")!.CapacityMicroScu);

    [Fact]
    public void Find_French_ReturnsActualTranslatedDescriptionNotEnglishFallback()
    {
        var english = SchemaDatabase.Find("Ezra");
        var french = SchemaDatabase.Find("Ezra", "fr");

        Assert.NotNull(english);
        Assert.NotNull(french);
        Assert.NotEqual(english!.Description, french!.Description);
        Assert.Contains("Shubin", french.Description); // la traduction reste cohérente, même manufacturier mentionné
    }

    [Theory]
    [InlineData("ezra")]
    [InlineData("EZRA")]
    [InlineData("  Ezra  ")]
    public void Find_IsCaseInsensitiveAndTrims(string query)
    {
        Assert.NotNull(SchemaDatabase.Find(query));
    }

    [Fact]
    public void Find_UnknownSchema_ReturnsNull()
    {
        Assert.Null(SchemaDatabase.Find("Ce schéma n'existe vraiment pas"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Find_EmptyOrNull_ReturnsNull(string? query)
    {
        Assert.Null(SchemaDatabase.Find(query));
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("nl")]
    [InlineData("es")]
    [InlineData("it")]
    [InlineData("de")]
    [InlineData("en")]
    [InlineData(null)]
    [InlineData("xx")] // code inconnu : ne doit jamais faire planter la recherche
    public void Find_AnyLanguageCode_NeverLosesNameOrManufacturer(string? language)
    {
        var info = SchemaDatabase.Find("Ezra", language);

        Assert.NotNull(info);
        Assert.Equal("Ezra", info!.Name);
        Assert.Equal("Shubin Interstellar", info.Manufacturer);
        Assert.False(string.IsNullOrWhiteSpace(info.Description)); // traduit si dispo, sinon repli anglais — jamais vide
    }

    [Fact]
    public void Database_HasASubstantialNumberOfEntries()
    {
        // Vérifie que la ressource embarquée se charge réellement (pas juste
        // un dictionnaire vide suite à un échec silencieux) — voir quelques
        // noms connus plutôt qu'un total exact, pour ne pas casser ce test
        // à chaque régénération de la base.
        Assert.NotNull(SchemaDatabase.Find("Ezra"));
        Assert.NotNull(SchemaDatabase.Find("Deadbolt IV Cannon"));
        Assert.NotNull(SchemaDatabase.Find("NewDawn"));
    }

    // Deux entrées de la base elle-même utilisent des styles de guillemets
    // différents (apostrophe droite vs double guillemet) — sans ce
    // nivellement, un nom reçu du jeu avec l'autre style (ou des chevrons «
    // » côté client français) ne correspondrait jamais, alors que c'est le
    // même schéma. Voir SchemaDatabase.NormalizeForMatch.
    [Theory]
    [InlineData("7CA \"Nargun\"")] // base : 7CA 'Nargun' (apostrophes)
    [InlineData("7CA «Nargun»")]
    [InlineData("Demeco «Purgatory Camo» LMG")] // base : guillemets droits
    // Convention typographique française : espace À L'INTÉRIEUR des chevrons
    // (« Mot » et non «Mot») — remontée utilisateur directe, ce seul espace
    // en trop empêchait encore la correspondance malgré le nivellement des
    // caractères de guillemet lui-même.
    [InlineData("Demeco « Purgatory Camo » LMG")]
    [InlineData("Demeco « Purgatory Camo » LMG")] // espace insécable, comme le fait vraiment le jeu
    public void Find_QuoteStyleVariant_StillMatchesDespiteDifferentQuoteCharacters(string query)
    {
        var info = SchemaDatabase.Find(query);
        Assert.NotNull(info);
        Assert.False(string.IsNullOrWhiteSpace(info!.Description));
    }

    // Remontée utilisateur directe : liste de noms extraits du Game.log
    // d'un client Star Citizen en français par le scan d'archives — chacun
    // doit retrouver son fabricant/description via SchemaNameAliases.fr.json,
    // alors qu'aucun ne correspond tel quel à une clé de SchemaDatabase.json
    // (toujours en anglais, langue de la base communautaire).
    [Theory]
    [InlineData("Bras Antium", "Antium Arms")]
    [InlineData("Bras Antium Storm", "Antium Arms Storm")]
    [InlineData("Torse Antium Maroon", "Antium Core Maroon")]
    [InlineData("Casque Antium Jet", "Antium Helmet Jet")]
    [InlineData("Jambes Antium Désert", "Antium Legs Sand")]
    [InlineData("Fusil Parallax \"Shock Trooper\"", "Parallax \"Shock Trooper\" Energy Assault Rifle")]
    [InlineData("Fusil à Énergie Parallax", "Parallax Energy Assault Rifle")]
    [InlineData("Tête de recyclage Cinch", "Cinch Scraper Module")]
    [InlineData("Laser de minage Lawson", "Lawson Mining Laser")]
    [InlineData("H4-PBF Chargeur de munitions", "H4-PBF Ammo Carrier")]
    [InlineData("Mil/2/A QuadraCell MT", "QuadraCell MT")]
    [InlineData("Monde Arms Purgeatory Camo", "Monde Arms Purgatory Camo")] // coquille du jeu ("Purgeatory")
    [InlineData("Jambes Antium Maroon", "Antium Legs Maroon")]
    // "Clearcut" (coupe à blanc, terme minier/forestier) traduit en "à Blanc"
    // côté client français — absent de la base car c'était jugé, à tort,
    // une vraie lacune de données plutôt qu'un problème de correspondance.
    [InlineData("Module d'Extraction à Blanc", "Clearcut Module")]
    public void Find_FrenchClientName_ResolvesToCanonicalEnglishEntry(string frenchName, string expectedCanonicalName)
    {
        var info = SchemaDatabase.Find(frenchName);

        Assert.NotNull(info);
        Assert.Equal(expectedCanonicalName, info!.Name);
        Assert.False(string.IsNullOrWhiteSpace(info.Description));
    }

    // La matrice complète pièce × variante de chaque set d'armure "Piece
    // Brand Variant" (Antium, Chiron, Testudo, Monde, Strata, Morozov-SH,
    // TrueDef-Pro, Aril, CBH-3, BUL-H4) est générée mécaniquement dans
    // SchemaNameAliases.fr.json plutôt que couverte au cas par cas — un
    // échantillon suffit ici pour vérifier que la génération a bien
    // couvert chaque pièce et chaque marque, pas seulement Antium.
    [Theory]
    [InlineData("Casque Morozov-SH Thule", "Morozov-SH Helmet Thule")]
    [InlineData("Torse Testudo Clanguard", "Testudo Core Clanguard")]
    [InlineData("Bras Monde Daimyo", "Monde Arms Daimyo")]
    [InlineData("Jambes Strata Amber", "Strata Legs Amber")]
    [InlineData("Casque Chiron Purgatory Camo", "Chiron Helmet Purgatory Camo")]
    [InlineData("Torse TrueDef-Pro Black/Grey", "TrueDef-Pro Core Black/Grey")]
    public void Find_FrenchClientName_CoversFullArmorPieceByBrandMatrix(string frenchName, string expectedCanonicalName)
    {
        var info = SchemaDatabase.Find(frenchName);

        Assert.NotNull(info);
        Assert.Equal(expectedCanonicalName, info!.Name);
    }

    [Fact]
    public void Find_FrenchAlias_IsCaseInsensitive()
    {
        Assert.NotNull(SchemaDatabase.Find("casque antium"));
        Assert.NotNull(SchemaDatabase.Find("BRAS ANTIUM"));
    }

    // RegisterLiveNameAliases : reconnaissance via le global.ini LOCAL du
    // joueur (n'importe quelle traduction installée), voir GameLogLocalization
    // et le résumé de SchemaDatabase — complète les alias figés ci-dessus,
    // qui ne couvrent qu'UNE traduction précise.

    [Fact]
    public void LocalizationKeysOfInterest_ContainsOneKeyPerDatabaseEntry()
    {
        var keys = SchemaDatabase.LocalizationKeysOfInterest;
        Assert.True(keys.Count > 1000); // ~1589 dans la base actuelle, marge pour une régénération future
        Assert.Contains("Nozzle_FuelGiver_SHIN_NozzleMostExpensive_Name", keys); // clé réelle de "Ezra"
    }

    [Fact]
    public void RegisterLiveNameAliases_UnknownKey_IsIgnoredWithoutThrowing()
    {
        // Ne doit jamais planter même avec des clés qui ne correspondent à
        // aucun nom de la base (reste du global.ini, hors de propos ici).
        var before = SchemaDatabase.Find("Ezra");
        SchemaDatabase.RegisterLiveNameAliases(new Dictionary<string, string>
        {
            ["une_clé_qui_n_existe_pas_dans_la_base"] = "Peu importe",
        });
        Assert.Equal(before?.Name, SchemaDatabase.Find("Ezra")?.Name);
    }

    [Fact]
    public void RegisterLiveNameAliases_RealKey_MakesTranslatedNameResolvable()
    {
        // Simule un global.ini traduit (n'importe quelle langue, pas
        // seulement le français — le mécanisme ne connaît pas la notion de
        // langue, juste clé -> texte local) contenant la vraie clé de
        // "Ezra" avec un texte totalement inventé.
        const string translated = "NomInventéPourLeTest_Ezra_Novavox";
        Assert.Null(SchemaDatabase.Find(translated));

        SchemaDatabase.RegisterLiveNameAliases(new Dictionary<string, string>
        {
            ["Nozzle_FuelGiver_SHIN_NozzleMostExpensive_Name"] = translated,
        });

        var info = SchemaDatabase.Find(translated);
        Assert.NotNull(info);
        Assert.Equal("Ezra", info!.Name);
        Assert.Equal("Shubin Interstellar", info.Manufacturer);
    }

    [Fact]
    public void RegisterLiveNameAliases_EnglishValueFromUntranslatedGlobalIni_StillResolvesNormally()
    {
        // Un joueur SANS traduction installée a un global.ini déjà en
        // anglais : l'alias enregistré (nom -> lui-même) ne doit rien casser.
        SchemaDatabase.RegisterLiveNameAliases(new Dictionary<string, string>
        {
            ["item_Name_POWR_SASU_S03_NewDawn"] = "NewDawn",
        });

        var info = SchemaDatabase.Find("NewDawn");
        Assert.NotNull(info);
        Assert.Equal("NewDawn", info!.Name);
    }

    // SearchNames : autocomplétion de l'ajout manuel (Réglages > 📐 Schémas).

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SearchNames_EmptyOrNullQuery_ReturnsEmpty(string? query)
    {
        Assert.Empty(SchemaDatabase.SearchNames(query));
    }

    [Fact]
    public void SearchNames_IsCaseInsensitive()
    {
        Assert.Contains("Ezra", SchemaDatabase.SearchNames("ezr"));
        Assert.Contains("Ezra", SchemaDatabase.SearchNames("EZR"));
    }

    [Fact]
    public void SearchNames_MatchesSubstringNotJustPrefix()
    {
        // "ntium" ne préfixe aucun nom, mais doit quand même trouver "Antium Arms" etc.
        Assert.Contains("Antium Arms", SchemaDatabase.SearchNames("ntium"));
    }

    [Fact]
    public void SearchNames_PrefixMatchesSortedBeforeSubstringMatches()
    {
        // "Anti" préfixe "Antium Arms" mais n'apparaît qu'au milieu de
        // "Manticore Helmet" (M-anti-core) — le premier doit toujours
        // passer avant le second.
        var results = SchemaDatabase.SearchNames("Anti", maxResults: 50);
        var prefixIndex = results.ToList().IndexOf("Antium Arms");
        var substringOnlyIndex = results.ToList().IndexOf("Manticore Helmet");

        Assert.True(prefixIndex >= 0, "Antium Arms devrait être dans les résultats");
        Assert.True(substringOnlyIndex >= 0, "Manticore Helmet devrait être dans les résultats");
        Assert.True(prefixIndex < substringOnlyIndex, "le préfixe doit passer avant le simple 'contient'");
    }

    [Fact]
    public void SearchNames_RespectsMaxResults()
    {
        var results = SchemaDatabase.SearchNames("a", maxResults: 3);
        Assert.True(results.Count <= 3);
    }

    [Fact]
    public void SearchNames_UnknownQuery_ReturnsEmpty()
    {
        Assert.Empty(SchemaDatabase.SearchNames("zzzzznevermatchesanything"));
    }

    [Fact]
    public void RegisterLiveDescriptions_UsesInstalledTranslationForMatchingLanguageOnly()
    {
        try
        {
            SchemaDatabase.RegisterLiveDescriptions(new Dictionary<string, string>
            {
                ["item_DescKBAR_BallisticCannon_S2"] = "Fabricant: KnightBridge Arms\\nType d'article: Canon balistique\\nTaille: 2\\n\\n<EM4>Texte</EM4> officiel.\\nLe polyvalent Greatsword 10-Series de taille deux, avec ses puissantes munitions balistiques, vous accompagnera jusqu'au bout du conflit grâce à sa longue portée et à son fort potentiel de dégâts.",
                // Variante de couleur sans description propre : repli sur le modèle de base.
                ["item_Desc_cds_legacy_armor_heavy_arms_01"] = "Fabricant: CDS\\n\\nArmure ADP.",
                ["item_Desc_ccc_medium_armor_arms_01_01_shrike"] = "Type d'article : Armure Moyenne\\n\\nHonorez l'esthétique Tevarin",
            });

            Assert.Equal("fr", SchemaDatabase.LiveDescriptionLanguage);
            Assert.Equal("Texte officiel.\nLe polyvalent Greatsword 10-Series de taille deux, avec ses puissantes munitions balistiques, vous accompagnera jusqu'au bout du conflit grâce à sa longue portée et à son fort potentiel de dégâts.", SchemaDatabase.Find("10-Series Greatsword Cannon", "fr")!.Description);
            // Traduction tronquée (moins de la moitié du texte anglais) : la traduction intégrée reste utilisée.
            Assert.DoesNotContain("Honorez l'esthétique Tevarin", SchemaDatabase.Find("Aves Shrike Arms", "fr")!.Description);
            // Autre langue d'interface : la traduction installée (en français) ne s'applique pas, c'est la traduction allemande intégrée qui est utilisée.
            Assert.StartsWith("KnightBridge Arms weiß, dass im Kampf", SchemaDatabase.Find("10-Series Greatsword Cannon", "de")!.Description);
        }
        finally
        {
            SchemaDatabase.RegisterLiveDescriptions(new Dictionary<string, string>());
        }
    }

    [Fact]
    public void Find_SchemaNewerThanDatabase_IsDescribedFromGlobalIni()
    {
        try
        {
            SchemaDatabase.RegisterLiveDescriptions(new Dictionary<string, string>
            {
                ["item_Name_zorg_heavy_helmet_01_01_01"] = "Casque Zorg",
                ["item_Desc_zorg_heavy_helmet_01"] = "Type d'article : Armure lourde\\nFabricant : Zorg Industries\\nRéduction des dégâts : 40%\\n\\nUn casque tout neuf.",
            });

            var info = SchemaDatabase.Find("Casque Zorg", "fr");

            Assert.NotNull(info);
            Assert.Equal("Casque Zorg", info!.Name);
            Assert.Equal("Zorg Industries", info.Manufacturer);
            Assert.Equal("Armure lourde", info.ItemType);
            Assert.Equal("Char_Armor_Helmet", info.Type);
            Assert.Equal("Un casque tout neuf.", info.Description);
            Assert.Equal(new SchemaStat("Réduction des dégâts", "40%"), Assert.Single(info.Stats!));
            Assert.Empty(info.Ingredients);
            Assert.Null(SchemaDatabase.Find("Objet totalement inconnu", "fr"));
        }
        finally
        {
            SchemaDatabase.RegisterLiveDescriptions(new Dictionary<string, string>());
        }
    }

    [Fact]
    public void RawLocalizationKey_ResolvesToKnownSchema()
    {
        // Le jeu écrit la clé brute quand le global.ini installé est plus ancien que le patch.
        Assert.Equal("Skarnov Rifle Battery (30 cap)", SchemaDatabase.NameFromLocalizationKey("@item_Namelbco_rifle_energy_01_mag"));
        Assert.Equal("Skarnov \"Raider Camo\" Rifle", SchemaDatabase.Find("@item_Namelbco_rifle_energy_01_mr01")!.Name);
        Assert.Equal("Palatino Arms Raider Camo", SchemaDatabase.NameFromLocalizationKey("@item_Name_qrt_utility_heavy_arms_01_04_01"));
        Assert.Null(SchemaDatabase.NameFromLocalizationKey("@item_Name_inconnu_99"));
        Assert.Equal("Skarnov Rifle Battery (30 cap)",
            GameLogAnnouncer.TryExtractReceivedSchemaName("Schémas reçu : @item_Namelbco_rifle_energy_01_mag"));
    }

    [Fact]
    public void ResolveRawKeyNames_ReplacesWithoutDuplicates()
    {
        var received = new List<string> { "Skarnov Rifle Battery (30 cap)", "@item_Namelbco_rifle_energy_01_mag", "@item_Namelbco_rifle_energy_01_mr01", "@item_Name_inconnu_99" };
        var unseen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "@item_Namelbco_rifle_energy_01_mr01" };
        Assert.True(SchemaDatabase.ResolveRawKeyNames(received, unseen));
        Assert.Equal(new[] { "Skarnov Rifle Battery (30 cap)", "Skarnov \"Raider Camo\" Rifle", "@item_Name_inconnu_99" }, received);
        Assert.Contains("Skarnov \"Raider Camo\" Rifle", unseen);
        Assert.False(SchemaDatabase.ResolveRawKeyNames(received, unseen));
    }
}
