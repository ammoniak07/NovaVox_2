namespace NovaVox.Core.Localization;

/// <summary>Zone liste des commandes : titres, recherche, boutons d'ajout, tooltips par ligne (glisser, synonymes, étapes), journal système (en-tête/bouton), tooltips des boutons d'en-tête (Vaisseaux/Game.log/Schémas/Pénétration/Statistiques/Réglages).</summary>
internal static class UiLocalizationCommands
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
