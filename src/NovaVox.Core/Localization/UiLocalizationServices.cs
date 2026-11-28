namespace NovaVox.Core.Localization;

/// <summary>Services d'arrière-plan : Install/*.cs (téléchargements), Speech/PiperTtsEngine.cs (diagnostics TTS), Gemini/GeminiClient.cs (erreurs/journal), Voice/VoiceOrchestrator.cs (journal), Tray/TrayIconService.cs (menu de la zone de notification).</summary>
internal static class UiLocalizationServices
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
