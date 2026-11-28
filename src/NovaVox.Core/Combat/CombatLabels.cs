using System.Text.RegularExpressions;

namespace NovaVox.Core.Combat;

/// <summary>Traduction mot à mot des noms d'emplacements du jeu (« turret top › weapon left upper »), dans les 6 langues de l'interface.</summary>
public static class CombatLabels
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> WordsByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["turret"] = "tourelle", ["turrets"] = "tourelles", ["weapon"] = "arme", ["weapons"] = "armes", ["gun"] = "canon", ["guns"] = "canons",
            ["left"] = "gauche", ["right"] = "droite", ["upper"] = "haut", ["lower"] = "bas", ["top"] = "dessus", ["bottom"] = "dessous",
            ["front"] = "avant", ["rear"] = "arrière", ["back"] = "arrière", ["nose"] = "nez", ["wing"] = "aile", ["wings"] = "ailes",
            ["body"] = "fuselage", ["side"] = "côté", ["center"] = "centre", ["centre"] = "centre", ["middle"] = "milieu",
            ["missile"] = "missile", ["missiles"] = "missiles", ["missilerack"] = "lance-missiles", ["rack"] = "lance-missiles",
            ["torpedo"] = "torpilles", ["remote"] = "téléguidée", ["manned"] = "pilotée", ["pylon"] = "pylône", ["inner"] = "intérieur",
            ["outer"] = "extérieur", ["chin"] = "menton", ["tail"] = "queue", ["belly"] = "ventre", ["dorsal"] = "dorsale",
            ["ventral"] = "ventrale", ["pdc"] = "défense rapprochée", ["fixed"] = "fixe", ["mount"] = "support", ["class"] = "classe",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["turret"] = "turret", ["turrets"] = "turrets", ["weapon"] = "weapon", ["weapons"] = "weapons", ["gun"] = "gun", ["guns"] = "guns",
            ["left"] = "left", ["right"] = "right", ["upper"] = "upper", ["lower"] = "lower", ["top"] = "top", ["bottom"] = "bottom",
            ["front"] = "front", ["rear"] = "rear", ["back"] = "rear", ["nose"] = "nose", ["wing"] = "wing", ["wings"] = "wings",
            ["body"] = "fuselage", ["side"] = "side", ["center"] = "center", ["centre"] = "center", ["middle"] = "middle",
            ["missile"] = "missile", ["missiles"] = "missiles", ["missilerack"] = "missile rack", ["rack"] = "missile rack",
            ["torpedo"] = "torpedoes", ["remote"] = "remote", ["manned"] = "manned", ["pylon"] = "pylon", ["inner"] = "inner",
            ["outer"] = "outer", ["chin"] = "chin", ["tail"] = "tail", ["belly"] = "belly", ["dorsal"] = "dorsal",
            ["ventral"] = "ventral", ["pdc"] = "point defense", ["fixed"] = "fixed", ["mount"] = "mount", ["class"] = "class",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["turret"] = "geschutskoepel", ["turrets"] = "geschutskoepels", ["weapon"] = "wapen", ["weapons"] = "wapens", ["gun"] = "kanon", ["guns"] = "kanonnen",
            ["left"] = "links", ["right"] = "rechts", ["upper"] = "boven", ["lower"] = "onder", ["top"] = "boven", ["bottom"] = "onder",
            ["front"] = "voor", ["rear"] = "achter", ["back"] = "achter", ["nose"] = "neus", ["wing"] = "vleugel", ["wings"] = "vleugels",
            ["body"] = "romp", ["side"] = "zijkant", ["center"] = "midden", ["centre"] = "midden", ["middle"] = "midden",
            ["missile"] = "raket", ["missiles"] = "raketten", ["missilerack"] = "raketwerper", ["rack"] = "raketwerper",
            ["torpedo"] = "torpedo's", ["remote"] = "afstandsbediend", ["manned"] = "bemand", ["pylon"] = "pyloon", ["inner"] = "binnen",
            ["outer"] = "buiten", ["chin"] = "kin", ["tail"] = "staart", ["belly"] = "buik", ["dorsal"] = "rugzijde",
            ["ventral"] = "onderzijde", ["pdc"] = "puntverdediging", ["fixed"] = "vast", ["mount"] = "bevestiging", ["class"] = "klasse",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["turret"] = "torreta", ["turrets"] = "torretas", ["weapon"] = "arma", ["weapons"] = "armas", ["gun"] = "cañón", ["guns"] = "cañones",
            ["left"] = "izquierda", ["right"] = "derecha", ["upper"] = "superior", ["lower"] = "inferior", ["top"] = "superior", ["bottom"] = "inferior",
            ["front"] = "delantera", ["rear"] = "trasera", ["back"] = "trasera", ["nose"] = "morro", ["wing"] = "ala", ["wings"] = "alas",
            ["body"] = "fuselaje", ["side"] = "lateral", ["center"] = "central", ["centre"] = "central", ["middle"] = "medio",
            ["missile"] = "misil", ["missiles"] = "misiles", ["missilerack"] = "lanzamisiles", ["rack"] = "lanzamisiles",
            ["torpedo"] = "torpedos", ["remote"] = "teledirigida", ["manned"] = "tripulada", ["pylon"] = "pilón", ["inner"] = "interior",
            ["outer"] = "exterior", ["chin"] = "mentón", ["tail"] = "cola", ["belly"] = "vientre", ["dorsal"] = "dorsal",
            ["ventral"] = "ventral", ["pdc"] = "defensa puntual", ["fixed"] = "fija", ["mount"] = "soporte", ["class"] = "clase",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["turret"] = "torretta", ["turrets"] = "torrette", ["weapon"] = "arma", ["weapons"] = "armi", ["gun"] = "cannone", ["guns"] = "cannoni",
            ["left"] = "sinistra", ["right"] = "destra", ["upper"] = "superiore", ["lower"] = "inferiore", ["top"] = "superiore", ["bottom"] = "inferiore",
            ["front"] = "anteriore", ["rear"] = "posteriore", ["back"] = "posteriore", ["nose"] = "muso", ["wing"] = "ala", ["wings"] = "ali",
            ["body"] = "fusoliera", ["side"] = "laterale", ["center"] = "centrale", ["centre"] = "centrale", ["middle"] = "centro",
            ["missile"] = "missile", ["missiles"] = "missili", ["missilerack"] = "lanciamissili", ["rack"] = "lanciamissili",
            ["torpedo"] = "torpedini", ["remote"] = "telecomandata", ["manned"] = "presidiata", ["pylon"] = "pilone", ["inner"] = "interno",
            ["outer"] = "esterno", ["chin"] = "mento", ["tail"] = "coda", ["belly"] = "ventre", ["dorsal"] = "dorsale",
            ["ventral"] = "ventrale", ["pdc"] = "difesa ravvicinata", ["fixed"] = "fissa", ["mount"] = "supporto", ["class"] = "classe",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["turret"] = "Geschützturm", ["turrets"] = "Geschütztürme", ["weapon"] = "Waffe", ["weapons"] = "Waffen", ["gun"] = "Kanone", ["guns"] = "Kanonen",
            ["left"] = "links", ["right"] = "rechts", ["upper"] = "oben", ["lower"] = "unten", ["top"] = "oben", ["bottom"] = "unten",
            ["front"] = "vorne", ["rear"] = "hinten", ["back"] = "hinten", ["nose"] = "Nase", ["wing"] = "Flügel", ["wings"] = "Flügel",
            ["body"] = "Rumpf", ["side"] = "Seite", ["center"] = "Mitte", ["centre"] = "Mitte", ["middle"] = "Mitte",
            ["missile"] = "Rakete", ["missiles"] = "Raketen", ["missilerack"] = "Raketenwerfer", ["rack"] = "Raketenwerfer",
            ["torpedo"] = "Torpedos", ["remote"] = "fernbedient", ["manned"] = "besetzt", ["pylon"] = "Pylon", ["inner"] = "innen",
            ["outer"] = "außen", ["chin"] = "Kinn", ["tail"] = "Heck", ["belly"] = "Bauch", ["dorsal"] = "Rücken",
            ["ventral"] = "Unterseite", ["pdc"] = "Nahbereichsverteidigung", ["fixed"] = "fest", ["mount"] = "Halterung", ["class"] = "Klasse",
        },
    };

    /// <summary>Traduit un libellé d'emplacement (ex. « turret top ») dans la langue donnée — repli sur le français si la langue est inconnue.</summary>
    public static string Translate(string label, string? lang)
    {
        if (string.IsNullOrWhiteSpace(label)) return label;
        var words = WordsByLang.TryGetValue(lang ?? "", out var dict) ? dict : WordsByLang["fr"];
        // « missile rack » -> un seul mot avant la traduction.
        var text = Regex.Replace(label, @"missile\s+rack", "missilerack", RegexOptions.IgnoreCase);
        var translated = Regex.Replace(text, @"[A-Za-z]+", m => words.TryGetValue(m.Value, out var tr) ? tr : m.Value);
        return translated.Length > 0 ? char.ToUpper(translated[0]) + translated[1..] : translated;
    }

    /// <summary>Compatibilité : traduction française (comportement historique, voir Translate).</summary>
    public static string French(string label) => Translate(label, "fr");
}
