using NovaVox.Core.Commands;
using Xunit;

namespace NovaVox.Core.Tests.Commands;

public class TelemetryVoiceTriggersTests
{
    [Theory]
    [InlineData("c'est quoi ma mission", "fr")]
    [InlineData("what is my mission", "en")]
    [InlineData("wat is mijn missie", "nl")]
    [InlineData("cuál es mi misión", "es")]
    [InlineData("qual è la mia missione", "it")]
    [InlineData("was ist meine mission", "de")]
    public void IsMissionQuery_MatchesPerLanguageKeyword(string text, string lang)
    {
        Assert.True(TelemetryVoiceTriggers.IsMissionQuery(text, lang));
        Assert.False(TelemetryVoiceTriggers.IsConnectionQuery(text, lang));
    }

    [Theory]
    [InlineData("comment est ma connexion", "fr")]
    [InlineData("how is my connection", "en")]
    [InlineData("hoe is mijn verbinding", "nl")]
    [InlineData("cómo está mi conexión", "es")]
    [InlineData("com'è la mia connessione", "it")]
    [InlineData("wie ist meine verbindung", "de")]
    public void IsConnectionQuery_MatchesPerLanguageKeyword(string text, string lang)
    {
        Assert.True(TelemetryVoiceTriggers.IsConnectionQuery(text, lang));
        Assert.False(TelemetryVoiceTriggers.IsMissionQuery(text, lang));
    }

    [Fact]
    public void UnrecognizedLanguage_FallsBackToFrench()
    {
        Assert.True(TelemetryVoiceTriggers.IsMissionQuery("c'est quoi ma mission", "xx"));
        Assert.True(TelemetryVoiceTriggers.IsConnectionQuery("mon ping", null));
    }

    [Fact]
    public void UnrelatedPhrase_MatchesNeither()
    {
        Assert.False(TelemetryVoiceTriggers.IsMissionQuery("sors le train d'atterrissage", "fr"));
        Assert.False(TelemetryVoiceTriggers.IsConnectionQuery("sors le train d'atterrissage", "fr"));
    }
}
