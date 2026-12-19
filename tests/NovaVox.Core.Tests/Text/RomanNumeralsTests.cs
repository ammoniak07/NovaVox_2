using NovaVox.Core.Text;
using Xunit;

namespace NovaVox.Core.Tests.Text;

public class RomanNumeralsTests
{
    [Theory]
    [InlineData("Nyx I", "Nyx 1")]
    [InlineData("Nyx II", "Nyx 2")]
    [InlineData("Croshaw IV", "Croshaw 4")]
    [InlineData("Stanton III", "Stanton 3")]
    [InlineData("Pyro V", "Pyro 5")]
    [InlineData("Magnus VI", "Magnus 6")]
    [InlineData("Terra IX", "Terra 9")]
    [InlineData("Terra XIV", "Terra 14")]
    public void ExpandForSpeech_ReplacesWholeWordRomanNumeral(string input, string expected)
    {
        Assert.Equal(expected, RomanNumerals.ExpandForSpeech(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ExpandForSpeech_NullOrEmpty_ReturnsInputUnchanged(string? input)
    {
        Assert.Equal(input ?? "", RomanNumerals.ExpandForSpeech(input));
    }

    [Fact]
    public void ExpandForSpeech_NoRomanNumeral_LeavesTextUnchanged()
    {
        Assert.Equal("Hurston", RomanNumerals.ExpandForSpeech("Hurston"));
    }

    [Fact]
    public void ExpandForSpeech_IsCaseSensitive_IgnoresLowercaseWords()
    {
        // "il" / "vit" / "mix" etc. ne doivent jamais être pris pour des
        // chiffres romains : seule une suite entièrement en MAJUSCULES compte.
        Assert.Equal("il arrive", RomanNumerals.ExpandForSpeech("il arrive"));
        Assert.Equal("un mix", RomanNumerals.ExpandForSpeech("un mix"));
    }

    [Fact]
    public void ExpandForSpeech_InvalidUppercaseSequence_LeftUnchanged()
    {
        // "IIII" n'est pas une forme romaine canonique valide (IV attendu) :
        // ne doit pas être converti, pour éviter un faux positif.
        Assert.Equal("IIII", RomanNumerals.ExpandForSpeech("IIII"));
    }

    [Fact]
    public void ExpandForSpeech_UnrelatedAllCapsWord_LeftUnchanged()
    {
        // "VIDE" est composé uniquement de lettres romaines valides mais ne
        // forme pas un nombre bien formé (D avant I) : laissé tel quel.
        Assert.Equal("VIDE", RomanNumerals.ExpandForSpeech("VIDE"));
    }

    [Fact]
    public void ExpandForSpeech_MultipleNumeralsInSameText_ReplacesEachOne()
    {
        Assert.Equal("De Nyx 1 à Croshaw 4", RomanNumerals.ExpandForSpeech("De Nyx I à Croshaw IV"));
    }

    [Fact]
    public void ExpandForSpeech_PureLetterWordThatHappensToBeValidRoman_StillConverted()
    {
        // "MIX" est à la fois un mot anglais et une forme romaine valide
        // (1000+9=1009) : le choix assumé est de toujours convertir une suite
        // de lettres romaines bien formée, sans distinguer les mots anglais —
        // en français ce risque de faux positif est en pratique nul (les mots
        // entièrement composés des lettres I/V/X/L/C/D/M sont très rares).
        Assert.Equal("1009", RomanNumerals.ExpandForSpeech("MIX"));
    }
}
