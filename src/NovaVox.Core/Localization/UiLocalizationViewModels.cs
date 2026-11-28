namespace NovaVox.Core.Localization;

/// <summary>Libellés calculés dans les ViewModels (VoiceCommandRow, SchemaRowVm, HudOverrideRowVm, VoskModelRowVm, ShipTimeRowVm, DestinationVisitRowVm, GroupPlayerRowVm) et OrbZonesEditorWindow.</summary>
internal static class UiLocalizationViewModels
{
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Entries =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["fr"] = new Dictionary<string, string>
            {
                ["settings.voice.piper.download"] = "Télécharger",
                ["settings.voice.piper.delete"] = "Supprimer",
                ["settings.voice.piper.test"] = "Tester",
            },
            ["en"] = new Dictionary<string, string>
            {
                ["settings.voice.piper.download"] = "Download",
                ["settings.voice.piper.delete"] = "Delete",
                ["settings.voice.piper.test"] = "Test",
            },
            ["nl"] = new Dictionary<string, string>
            {
                ["settings.voice.piper.download"] = "Downloaden",
                ["settings.voice.piper.delete"] = "Verwijderen",
                ["settings.voice.piper.test"] = "Testen",
            },
            ["es"] = new Dictionary<string, string>
            {
                ["settings.voice.piper.download"] = "Descargar",
                ["settings.voice.piper.delete"] = "Eliminar",
                ["settings.voice.piper.test"] = "Probar",
            },
            ["it"] = new Dictionary<string, string>
            {
                ["settings.voice.piper.download"] = "Scarica",
                ["settings.voice.piper.delete"] = "Elimina",
                ["settings.voice.piper.test"] = "Prova",
            },
            ["de"] = new Dictionary<string, string>
            {
                ["settings.voice.piper.download"] = "Herunterladen",
                ["settings.voice.piper.delete"] = "Löschen",
                ["settings.voice.piper.test"] = "Testen",
            },
        };
}
