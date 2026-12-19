namespace NovaVox.Core.Localization;

/// <summary>
/// Traductions de l'interface .NET/WPF — port partiel de gui/i18n.js (app.py
/// Python), mêmes langues (fr/en/nl/es/it/de), avec des clés propres à
/// l'édition .NET là où un contrôle WPF équivalent existe. Les clés sont
/// réparties dans plusieurs fichiers UiLocalization.*.cs (un par domaine :
/// Core, Settings, Commands, Overlays, Log, Dialogs, ViewModels, Services,
/// Combat, Data) pour rester gérables ; ce fichier ne fait que les fusionner
/// et exposer T(lang, key). Une clé absente d'une langue retombe
/// silencieusement sur le français, puis sur la clé elle-même.
/// </summary>
public static class UiLocalization
{
    public const string DefaultLanguage = "fr";
    private static readonly string[] Languages = { "fr", "en", "nl", "es", "it", "de" };

    /// <summary>Code de culture .NET pour chaque langue de l'interface — utilisé pour que les contrôles WPF natifs (DatePicker, boutons de MessageBox...) suivent la langue choisie dans NovaVox plutôt que la langue du système, voir CultureInfo.CurrentUICulture (App.xaml.cs/MainWindow.xaml.cs).</summary>
    private static readonly IReadOnlyDictionary<string, string> CultureTags = new Dictionary<string, string>
    {
        ["fr"] = "fr-FR",
        ["en"] = "en-US",
        ["nl"] = "nl-NL",
        ["es"] = "es-ES",
        ["it"] = "it-IT",
        ["de"] = "de-DE",
    };

    /// <summary>Culture .NET correspondant à la langue donnée — repli sur le français si inconnue.</summary>
    public static System.Globalization.CultureInfo CultureFor(string? lang) =>
        System.Globalization.CultureInfo.GetCultureInfo(CultureTags.TryGetValue(lang ?? "", out var tag) ? tag : CultureTags[DefaultLanguage]);

    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Strings = Merge(
        UiLocalizationCore.Entries,
        UiLocalizationSettings.Entries,
        UiLocalizationCommands.Entries,
        UiLocalizationOverlays.Entries,
        UiLocalizationLog.Entries,
        UiLocalizationDialogs.Entries,
        UiLocalizationViewModels.Entries,
        UiLocalizationServices.Entries,
        UiLocalizationCombat.Entries,
        UiLocalizationData.Entries,
        UiLocalizationTelemetry.Entries
    );

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Merge(
        params IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>[] parts)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, string>>();
        foreach (var lang in Languages)
        {
            var merged = new Dictionary<string, string>();
            foreach (var part in parts)
            {
                if (part.TryGetValue(lang, out var dict))
                {
                    foreach (var pair in dict) merged[pair.Key] = pair.Value;
                }
            }
            result[lang] = merged;
        }
        return result;
    }

    /// <summary>Traduit une clé dans la langue donnée, avec repli sur le français puis sur la clé elle-même.</summary>
    public static string T(string? lang, string key)
    {
        if (Strings.TryGetValue(lang ?? "", out var dict) && dict.TryGetValue(key, out var value))
            return value;
        return Strings[DefaultLanguage].TryGetValue(key, out var fallback) ? fallback : key;
    }
}
