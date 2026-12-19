using System.Text.RegularExpressions;

namespace NovaVox.Core.Text;

/// <summary>
/// Convertit en chiffres arabes les chiffres romains isolés présents dans un
/// texte (ex. "Nyx I" -> "Nyx 1", "Pyro III" -> "Pyro 3") avant passage au
/// TTS : Star Citizen désigne systématiquement ses planètes/lunes par
/// "SystemName" + un numéro romain, mais un moteur de synthèse vocale lit
/// "I" comme la lettre isolée, pas comme "un" — d'où "Nyx i" au lieu de
/// "Nyx un" entendu en jeu. Volontairement sensible à la casse (seuls les
/// chiffres romains EN MAJUSCULES sont reconnus, comme toujours affichés en
/// jeu) : ça exclut d'office tout mot ordinaire en minuscules qui
/// contiendrait par coïncidence les mêmes lettres.
/// </summary>
public static partial class RomanNumerals
{
    /// <summary>Un ou plusieurs caractères romains isolés comme mot entier — volontairement permissif (n'importe quelle combinaison de lettres I/V/X/L/C/D/M), la validité réelle de la forme est vérifiée séparément par <see cref="WellFormedPattern"/> pour éviter tout risque de correspondance vide.</summary>
    [GeneratedRegex(@"\b[IVXLCDM]+\b")]
    private static partial Regex CandidateToken();

    /// <summary>Forme canonique d'un chiffre romain valide (1 à 3999, notation soustractive standard) — ancrée sur toute la chaîne candidate (déjà non vide par construction), jamais utilisée seule pour chercher des correspondances.</summary>
    [GeneratedRegex(@"^M{0,4}(?:CM|CD|D?C{0,3})(?:XC|XL|L?X{0,3})(?:IX|IV|V?I{0,3})$")]
    private static partial Regex WellFormedPattern();

    private static readonly Dictionary<char, int> Values = new()
    {
        ['I'] = 1,
        ['V'] = 5,
        ['X'] = 10,
        ['L'] = 50,
        ['C'] = 100,
        ['D'] = 500,
        ['M'] = 1000,
    };

    /// <summary>Remplace chaque chiffre romain valide trouvé comme mot entier par sa valeur en chiffres arabes ; tout le reste du texte (y compris un mot qui ressemble à un chiffre romain sans en être un, ex. "DIX" mal formé) reste inchangé.</summary>
    public static string ExpandForSpeech(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        return CandidateToken().Replace(text, m => WellFormedPattern().IsMatch(m.Value) ? ToArabic(m.Value).ToString() : m.Value);
    }

    private static int ToArabic(string roman)
    {
        var total = 0;
        for (var i = 0; i < roman.Length; i++)
        {
            var current = Values[roman[i]];
            var next = i + 1 < roman.Length ? Values[roman[i + 1]] : 0;
            total += current < next ? -current : current;
        }
        return total;
    }
}
