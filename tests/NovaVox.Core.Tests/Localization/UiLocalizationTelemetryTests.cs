using NovaVox.Core.Localization;
using Xunit;

namespace NovaVox.Core.Tests.Localization;

/// <summary>Vérifie que toutes les clés de l'onglet Réglages > 📡 Télémétrie et des annonces/réponses vocales (voir MainWindow.xaml.cs) sont traduites dans les 6 langues, sans repli silencieux sur la clé brute.</summary>
public class UiLocalizationTelemetryTests
{
    private static readonly string[] Languages = { "fr", "en", "nl", "es", "it", "de" };

    private static readonly string[] Keys =
    {
        "settings.tab.telemetry",
        "settings.telemetry.intro",
        "settings.telemetry.enable",
        "settings.telemetry.statusLabel",
        "settings.telemetry.status.connected",
        "settings.telemetry.status.connecting",
        "settings.telemetry.status.unauthenticated",
        "settings.telemetry.status.unavailable",
        "settings.telemetry.status.disconnected",
        "settings.telemetry.passphrase",
        "settings.telemetry.passphraseHint",
        "settings.telemetry.advanced",
        "settings.telemetry.host",
        "settings.telemetry.port",
        "settings.telemetry.announcesLabel",
        "settings.telemetry.announceMission",
        "settings.telemetry.announceCrimeStat",
        "settings.telemetry.announceQuantumEta",
        "settings.telemetry.announceShieldCritical",
        "settings.telemetry.debugLabel",
        "settings.telemetry.debugMode",
        "settings.telemetry.debugHint",
        "log.telemetry.crimeStatChanged",
        "log.telemetry.quantumTravelStarted",
        "log.telemetry.quantumTravelStartedWithDestination",
        "log.telemetry.quantumTravelStartedWithDestinationAndEta",
        "log.telemetry.etaMinutesSeconds",
        "log.telemetry.etaSecondsOnly",
        "log.telemetry.shieldCritical",
        "log.telemetry.shieldFace.bubble",
        "log.telemetry.shieldFace.front",
        "log.telemetry.shieldFace.back",
        "log.telemetry.shieldFace.left",
        "log.telemetry.shieldFace.right",
        "log.telemetry.voice.notConnected",
        "log.telemetry.voice.noMission",
        "log.telemetry.voice.missionStatus",
        "log.telemetry.voice.missionStatusWithObjective",
        "log.telemetry.voice.debugInfoDisabled",
        "log.telemetry.voice.connectionStatus",
        "log.telemetry.voice.connectionStatusWithServer",
    };

    public static IEnumerable<object[]> KeyLanguagePairs()
    {
        foreach (var key in Keys)
            foreach (var lang in Languages)
                yield return new object[] { key, lang };
    }

    [Theory]
    [MemberData(nameof(KeyLanguagePairs))]
    public void EveryTelemetryKey_IsTranslatedInEveryLanguage_NotJustFrenchFallback(string key, string lang)
    {
        var value = UiLocalization.T(lang, key);
        Assert.NotEqual(key, value); // Pas de repli silencieux sur la clé brute.
    }
}
