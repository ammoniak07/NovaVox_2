namespace NovaVox.Core.Telemetry;

/// <summary>Une donnée de télémétrie (ratio 0.0-1.0) éligible à l'alerte vocale générique "donnée critique" (Réglages > 📡 Télémétrie > Alertes de données critiques).</summary>
public readonly record struct TelemetryCriticalDataPointInfo(string Key, string LabelLocalizationKey, string DefaultPhraseLocalizationKey);

/// <summary>
/// Liste fixe des données couvertes par l'alerte générique "donnée
/// critique" (voir MainWindow.AnnounceTelemetryCriticalDataPoints) —
/// le bouclier a sa propre alerte dédiée (TelemetryAnnounceShieldCritical)
/// et n'est délibérément pas repris ici.
/// </summary>
public static class TelemetryCriticalDataPoints
{
    /// <summary>Seuil par défaut (30%, repris de l'exemple donné par l'utilisateur) tant qu'aucun seuil n'a été enregistré pour une donnée.</summary>
    public const double DefaultThreshold = 0.3;

    public static readonly IReadOnlyList<TelemetryCriticalDataPointInfo> All = new[]
    {
        new TelemetryCriticalDataPointInfo("hydrogenFuel", "telemetry.criticalData.hydrogenFuel.label", "log.telemetry.criticalData.hydrogenFuel"),
        new TelemetryCriticalDataPointInfo("quantumFuel", "telemetry.criticalData.quantumFuel.label", "log.telemetry.criticalData.quantumFuel"),
        new TelemetryCriticalDataPointInfo("boostReserves", "telemetry.criticalData.boostReserves.label", "log.telemetry.criticalData.boostReserves"),
        new TelemetryCriticalDataPointInfo("health", "telemetry.criticalData.health.label", "log.telemetry.criticalData.health"),
        new TelemetryCriticalDataPointInfo("oxygen", "telemetry.criticalData.oxygen.label", "log.telemetry.criticalData.oxygen"),
        new TelemetryCriticalDataPointInfo("hunger", "telemetry.criticalData.hunger.label", "log.telemetry.criticalData.hunger"),
        new TelemetryCriticalDataPointInfo("thirst", "telemetry.criticalData.thirst.label", "log.telemetry.criticalData.thirst"),
    };
}
