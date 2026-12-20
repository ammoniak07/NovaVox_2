namespace NovaVox.Core.Speech;

/// <summary>
/// Sons personnalisés des alertes télémétrie (missile entrant, tir reçu —
/// voir VehicleAnnunciator.hit/misl). Contrairement à <see cref="OrbGags"/>
/// (qui tire un son au hasard parmi ceux d'un préfixe), ici l'utilisateur
/// choisit un fichier précis par alerte dans les réglages — un seul dossier
/// partagé, pas de convention de préfixe de nom de fichier.
/// </summary>
public static class TelemetryAlertSounds
{
    /// <summary>Dossier (à côté de NOVAVOX.exe) où déposer les sons d'alerte.</summary>
    public const string FolderName = "sons_alertes";

    public static readonly string[] Extensions = { ".wav", ".mp3" };

    /// <summary>Fichiers son disponibles dans le dossier (triés par nom), vide s'il n'y en a pas.</summary>
    public static IReadOnlyList<string> ListFiles(string baseDirectory)
    {
        var folder = Path.Combine(baseDirectory, FolderName);
        if (!Directory.Exists(folder)) return Array.Empty<string>();
        try
        {
            return Directory.EnumerateFiles(folder)
                .Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(f => Path.GetFileName(f) ?? "")
                .Where(f => f.Length > 0)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>Texte d'aide déposé dans le dossier sons_alertes.</summary>
    public const string Readme =
        "Sons des alertes télémétrie\r\n" +
        "============================\r\n\r\n" +
        "Dépose ici tes sons (WAV ou MP3), puis choisis-les dans\r\n" +
        "Réglages > Télémétrie > Alertes, dans les listes déroulantes\r\n" +
        "« Missile entrant » et « Tir reçu ».\r\n\r\n" +
        "Contrairement aux gags de la bulle, ici tu choisis un fichier précis\r\n" +
        "pour chaque alerte : pas de tirage au sort.\r\n\r\n" +
        "Sons libres de droits : pixabay.com (effets sonores) ou freesound.org (licence CC0).\r\n";
}
