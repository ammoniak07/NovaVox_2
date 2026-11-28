namespace NovaVox.Core.Localization;

/// <summary>Titres/filtres de boîtes de dialogue fichier, invites InputDialog, libellés dynamiques de boutons (capture clavier/souris, en-têtes compacts), indices Gemini/Game.log, mise à jour, statut Vosk/Piper.</summary>
internal static class UiLocalizationDialogs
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
