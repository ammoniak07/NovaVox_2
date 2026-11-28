using NovaVox.Core.Localization;

namespace NovaVox.App.ViewModels;

/// <summary>
/// Une ligne du panneau "📊 Statistiques" (temps passé par vaisseau) — port
/// direct d'une entrée de AiConfig.ShipTimeSeconds, juste mise en forme
/// pour l'affichage (voir FormatDuration).
/// </summary>
public sealed class ShipTimeRowVm
{
    public required string ShipName { get; init; }
    public required double TotalSeconds { get; init; }
    public string Lang { get; set; } = UiLocalization.DefaultLanguage;
    public string FormattedDuration => FormatDuration(TotalSeconds, Lang);

    /// <summary>Partagé avec l'affichage du temps de jeu total (voir MainWindow.RefreshPlayTimeAndAuecDisplay).</summary>
    public static string FormatDuration(double totalSeconds, string? lang = null)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        if (span.TotalHours >= 1) return string.Format(UiLocalization.T(lang, "stats.duration.hoursMinutes"), (int)span.TotalHours, span.Minutes);
        if (span.TotalMinutes >= 1) return string.Format(UiLocalization.T(lang, "stats.duration.minutesSeconds"), span.Minutes, span.Seconds);
        return string.Format(UiLocalization.T(lang, "stats.duration.seconds"), span.Seconds);
    }
}
