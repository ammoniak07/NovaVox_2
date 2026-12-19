namespace NovaVox.Core.Commands;

/// <summary>
/// Détecte les deux questions intégrées sur la télémétrie du jeu ("c'est
/// quoi ma mission", "comment est ma connexion") dans le texte restant
/// après le nom de l'IA — voir VoiceCommandDispatcher.Dispatch, même
/// principe que TtsStopPhrase (NovaVox.Core.Tts) pour "stop", mais traduit
/// dans les 6 langues de l'interface : une phrase intégrée comme celle-ci
/// doit fonctionner même pour un joueur qui n'a jamais lu une ligne de
/// français.
/// </summary>
public static class TelemetryVoiceTriggers
{
    private static readonly IReadOnlyDictionary<string, string[]> MissionKeywordsByLang = new Dictionary<string, string[]>
    {
        ["fr"] = new[] { "ma mission", "mission suivie", "mission en cours" },
        ["en"] = new[] { "my mission" },
        ["nl"] = new[] { "mijn missie" },
        ["es"] = new[] { "mi misión", "mi mision" },
        ["it"] = new[] { "la mia missione" },
        ["de"] = new[] { "meine mission" },
    };

    private static readonly IReadOnlyDictionary<string, string[]> ConnectionKeywordsByLang = new Dictionary<string, string[]>
    {
        ["fr"] = new[] { "ma connexion", "mon ping" },
        ["en"] = new[] { "my connection", "my ping" },
        ["nl"] = new[] { "mijn verbinding" },
        ["es"] = new[] { "mi conexión", "mi conexion" },
        ["it"] = new[] { "la mia connessione" },
        ["de"] = new[] { "meine verbindung" },
    };

    public static bool IsMissionQuery(string textNorm, string? uiLanguage) => Matches(textNorm, uiLanguage, MissionKeywordsByLang);

    public static bool IsConnectionQuery(string textNorm, string? uiLanguage) => Matches(textNorm, uiLanguage, ConnectionKeywordsByLang);

    private static bool Matches(string textNorm, string? uiLanguage, IReadOnlyDictionary<string, string[]> table)
    {
        var keywords = table.TryGetValue(uiLanguage ?? "", out var found) ? found : table["fr"];
        return keywords.Any(keyword => textNorm.Contains(keyword, StringComparison.Ordinal));
    }
}
