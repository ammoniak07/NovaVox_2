namespace NovaVox.Core.Localization;

/// <summary>Fenêtres/overlays XAML : Game.log "Entrées", Aide-mémoire vaisseaux, Schémas reçus, Statistiques, sélection de touche, notes de mise à jour, toast de mise à jour, popup couleurs, OrbWindow (bulle en jeu), OverlayWindow (statut en jeu), InputDialog.</summary>
internal static class UiLocalizationOverlays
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
