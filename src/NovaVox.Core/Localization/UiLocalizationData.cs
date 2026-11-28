namespace NovaVox.Core.Localization;

/// <summary>Catalogues de données du noyau : noms de thèmes (ThemeManager), libellés de dégâts/armes (CombatLabels, WeaponPenetration.FrenchName), libellés de schémas.</summary>
internal static class UiLocalizationData
{
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Entries =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["fr"] = new Dictionary<string, string>
            {
                ["theme.dark"] = "🌙 Sombre",
                ["theme.light"] = "☀ Clair",
                ["theme.military"] = "🪖 Militaire",
                ["theme.cyberpunk"] = "💜 Cyberpunk",
                ["theme.amber"] = "🟠 Ambre",
                ["theme.ocean"] = "🌊 Océan",
            },
            ["en"] = new Dictionary<string, string>
            {
                ["theme.dark"] = "🌙 Dark",
                ["theme.light"] = "☀ Light",
                ["theme.military"] = "🪖 Military",
                ["theme.cyberpunk"] = "💜 Cyberpunk",
                ["theme.amber"] = "🟠 Amber",
                ["theme.ocean"] = "🌊 Ocean",
            },
            ["nl"] = new Dictionary<string, string>
            {
                ["theme.dark"] = "🌙 Donker",
                ["theme.light"] = "☀ Licht",
                ["theme.military"] = "🪖 Militair",
                ["theme.cyberpunk"] = "💜 Cyberpunk",
                ["theme.amber"] = "🟠 Amber",
                ["theme.ocean"] = "🌊 Oceaan",
            },
            ["es"] = new Dictionary<string, string>
            {
                ["theme.dark"] = "🌙 Oscuro",
                ["theme.light"] = "☀ Claro",
                ["theme.military"] = "🪖 Militar",
                ["theme.cyberpunk"] = "💜 Cyberpunk",
                ["theme.amber"] = "🟠 Ámbar",
                ["theme.ocean"] = "🌊 Océano",
            },
            ["it"] = new Dictionary<string, string>
            {
                ["theme.dark"] = "🌙 Scuro",
                ["theme.light"] = "☀ Chiaro",
                ["theme.military"] = "🪖 Militare",
                ["theme.cyberpunk"] = "💜 Cyberpunk",
                ["theme.amber"] = "🟠 Ambra",
                ["theme.ocean"] = "🌊 Oceano",
            },
            ["de"] = new Dictionary<string, string>
            {
                ["theme.dark"] = "🌙 Dunkel",
                ["theme.light"] = "☀ Hell",
                ["theme.military"] = "🪖 Militär",
                ["theme.cyberpunk"] = "💜 Cyberpunk",
                ["theme.amber"] = "🟠 Amber",
                ["theme.ocean"] = "🌊 Ozean",
            },
        };
}
