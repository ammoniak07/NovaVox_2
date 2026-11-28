namespace NovaVox.Core.Localization;

/// <summary>Catalogues de données du noyau : noms de thèmes (ThemeManager), libellés de dégâts/armes (CombatLabels, WeaponPenetration.FrenchName), libellés de schémas.</summary>
internal static class UiLocalizationData
{
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Entries =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["fr"] = new Dictionary<string, string> { },
            ["en"] = new Dictionary<string, string> { },
            ["nl"] = new Dictionary<string, string> { },
            ["es"] = new Dictionary<string, string> { },
            ["it"] = new Dictionary<string, string> { },
            ["de"] = new Dictionary<string, string> { },
        };
}
