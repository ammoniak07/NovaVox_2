using System.Text.Json.Nodes;
using NovaVox.Core.GameLog;
using static NovaVox.Core.Json.JsonHelpers;

namespace NovaVox.Core.Config;

public sealed class AiConfig
{
    public static readonly string[] SupportedLanguages = { "fr", "en", "nl", "es", "it", "de" };
    public const string DefaultUiLanguage = "fr";
    public const double DefaultTriggerCooldown = 3.0;
    public const double DefaultPiperLengthScale = 1.0;
    public const double DefaultPiperNoiseScale = 0.667;
    public const bool DefaultRadioEffect = false;
    public const string DefaultFrenchNumberStyle = "france";
    public const string DefaultGeminiModel = "gemini-3.6-flash";
    public const string DefaultGeminiName = "Gemini";
    public const string DefaultResponseLength = "normal";
    public const string DefaultUiTheme = "dark";
    /// <summary>Voir GameTelemetryClient.DefaultHost/DefaultPort (NovaVox.Core.Telemetry) — dupliqués ici en constantes simples pour ne pas faire dépendre AiConfig du client lui-même.</summary>
    public const string DefaultTelemetryHost = "127.0.0.1";
    public const int DefaultTelemetryPort = 2942;
    /// <summary>Palettes disponibles pour le sélecteur de thème (en-tête) — une ResourceDictionary par id dans NovaVox.App/Resources (Theme.<Id>.xaml, voir ThemeManager).</summary>
    public static readonly string[] ValidThemes = { "dark", "light", "military", "cyberpunk", "amber", "ocean" };

    public string UiLanguage { get; set; } = DefaultUiLanguage;
    /// <summary>Thème de couleurs de l'interface WPF — un des id de <see cref="ValidThemes"/> (sélecteur d'en-tête, n'existait pas côté Python, ajout propre à ce portage).</summary>
    public string UiTheme { get; set; } = DefaultUiTheme;
    /// <summary>Affiche ou masque la carte "Journal système" (colonne droite) de la fenêtre principale — n'existait pas côté Python, ajout propre à ce portage.</summary>
    public bool ShowSystemLog { get; set; } = true;
    public string? Voice { get; set; }
    public bool ConfirmCommands { get; set; }
    public double TriggerCooldown { get; set; } = DefaultTriggerCooldown;
    public string UserName { get; set; } = "";
    public string? PiperVoice { get; set; }
    public double PiperLengthScale { get; set; } = DefaultPiperLengthScale;
    public double PiperNoiseScale { get; set; } = DefaultPiperNoiseScale;
    public bool RadioEffect { get; set; } = DefaultRadioEffect;
    /// <summary>"france" (soixante-dix/quatre-vingt-dix) ou "belgique" (septante/nonante) — voir FrenchNumberExpander.</summary>
    public string FrenchNumberStyle { get; set; } = DefaultFrenchNumberStyle;
    public bool GameLogEnabled { get; set; }
    public bool GameLogAnnounceEvents { get; set; } = true;
    /// <summary>Catégories d'annonces (voir AnnouncementCategories) à ne pas lire à voix haute — toujours affichées dans le journal.</summary>
    public HashSet<string> MutedAnnouncementCategories { get; set; } = new();
    public string GameLogPlayerHandle { get; set; } = "";
    /// <summary>Chemin manuel vers Game.log — vide par défaut (détection automatique, voir GameLogPaths.FindGameLogPath), à renseigner quand Star Citizen est installé ailleurs qu'un des emplacements standards.</summary>
    public string GameLogCustomPath { get; set; } = "";
    /// <summary>Dossier "logbackups" manuel — vide par défaut (dérivé automatiquement du Game.log courant, voir GameLogBackups.FindBackupsFolder), à renseigner si les archives sont ailleurs (ex. copiées sur un autre disque).</summary>
    public string GameLogBackupsCustomPath { get; set; } = "";
    public Dictionary<string, string> GameLogPhrases { get; set; } = new();
    public Dictionary<string, string> GameLogHudOverrides { get; set; } = new();
    public HashSet<string> GameLogHudOverridesHidden { get; set; } = new();
    /// <summary>Corrections pour UNE notification précise (texte exact du jeu, ex. "Contrat accepté : Livraison à Lorville") — prioritaires sur le gabarit commun de GameLogHudOverrides. Dictionnaire séparé : jamais regroupé par MergeLegacyNameTemplateOverrides.</summary>
    public Dictionary<string, string> GameLogHudExactOverrides { get; set; } = new();
    public Dictionary<string, string> GameLogDestinationAliases { get; set; } = new();
    public bool GeminiEnabled { get; set; } = true;
    /// <summary>Recherche de contexte sur le wiki Star Citizen (starcitizen.tools) avant de répondre — pertinent seulement pour ce jeu, décoché automatiquement par le sélecteur "Mode de jeu" (en-tête) sur "Autre jeu".</summary>
    public bool GeminiWikiEnabled { get; set; } = true;
    public string GeminiApiKey { get; set; } = "";
    public string GeminiModel { get; set; } = DefaultGeminiModel;
    public string GeminiName { get; set; } = DefaultGeminiName;
    public string GeminiResponseLength { get; set; } = DefaultResponseLength;
    public string GeminiCustomContext { get; set; } = "";
    public int GeminiRequestCount { get; set; }
    public string GeminiRequestDay { get; set; } = "";
    /// <summary>Aide-mémoire vaisseaux (Réglages > 🚀 Vaisseaux) : nom de vaisseau -> repère -> description (ex. "Tourelle dorsale" -> "sur le dessus, accès par l'échelle centrale"). Le vaisseau affiché dans l'overlay est désigné par ActiveShipCheatSheet.</summary>
    public Dictionary<string, Dictionary<string, string>> ShipCheatSheets { get; set; } = new();
    /// <summary>Couleur (hex, ex. "#2DD4FF") de chaque repère de ShipCheatSheets, indépendante d'un repère à l'autre — nom de vaisseau -> repère -> couleur. Une entrée absente (repère jamais recoloré, ou config antérieure à cette fonctionnalité) retombe sur ShipCheatSheetPointRowVm.DefaultColor côté UI/overlay.</summary>
    public Dictionary<string, Dictionary<string, string>> ShipCheatSheetColors { get; set; } = new();
    /// <summary>Nom du vaisseau (clé de ShipCheatSheets) actuellement affiché dans l'overlay — vide ou absent de ShipCheatSheets = rien affiché.</summary>
    public string ActiveShipCheatSheet { get; set; } = "";
    /// <summary>Schémas de fabrication reçus (Réglages > 📐 Schémas) — ajoutés automatiquement à la détection d'une notification HUD "Schémas reçu : {nom}" dans le Game.log (voir GameLogAnnouncer), ou manuellement depuis le panneau.</summary>
    public List<string> SchemasReceived { get; set; } = new();
    public HashSet<string> SchemasUnseen { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Date de départ (format "yyyy-MM-dd", vide = aucun filtre) pour "🔍 Scanner les archives" (panneau "📐 Schémas") : ignore toute notification antérieure — utile après un wipe des schémas en jeu, pour ne recharger que ce qui a été obtenu depuis. Voir GameLogBackups.ScanForReceivedSchemas.</summary>
    public string SchemaScanStartDate { get; set; } = "";
    /// <summary>Temps total passé (secondes) dans chaque vaisseau, nom de vaisseau -> secondes — voir ShipTimeTracker (suivi en direct, panneau "📊 Statistiques") et GameLogBackups.ScanForStats (complété depuis les archives).</summary>
    public Dictionary<string, double> ShipTimeSeconds { get; set; } = new();
    /// <summary>Temps de jeu total (secondes), déduit de la dernière activité connue du Game.log (voir GameLogState.LastLineTimestamp) plutôt que de l'horloge de la machine — n'avance que tant que le jeu écrit réellement dans son journal. Panneau "📊 Statistiques".</summary>
    public double PlayTimeSeconds { get; set; }
    /// <summary>Total aUEC envoyés à d'autres joueurs, cumulé depuis les notifications HUD "Vous avez envoyé : ... aUEC" (voir GameLogAnnouncer.TryExtractAuecSent). Panneau "📊 Statistiques".</summary>
    public double AuecSent { get; set; }
    /// <summary>Nombre de visites par destination (nom résolu, voir GameLogDestinations.ResolveDestinationLabel), déduit des changements de zone (ZoneChange). Panneau "📊 Statistiques".</summary>
    public Dictionary<string, int> DestinationVisitCounts { get; set; } = new();
    /// <summary>Nombre de sessions de jeu où chaque pseudo a été dans le même groupe que le joueur local (voir GameLogAnnouncer.TryExtractGroupMember) — classement "joueurs les plus groupés", panneau "📊 Statistiques".</summary>
    public Dictionary<string, int> GroupPlayerCounts { get; set; } = new();
    /// <summary>Noms des archives Game.log déjà prises en compte dans les statistiques ci-dessus (voir GameLogBackups.ScanForStats/GameLogBackupStatsResult) — une archive une fois roulée par le jeu n'est jamais réécrite, donc son nom suffit à ne jamais la recompter sur un scan ultérieur.</summary>
    public HashSet<string> StatsScannedBackupFiles { get; set; } = new();
    public List<TimeInterval> StatsLiveIntervals { get; set; } = new();
    /// <summary>
    /// Pseudos actuellement connus comme connectés au groupe (voir
    /// GameLogAnnouncer.BuildHudAnnouncement) — vérifié en vrai Game.log
    /// (remontée utilisateur, 02/10/2026) : dès qu'UN membre rejoint/quitte
    /// le groupe, le jeu réémet une notification HUD "Groupe : {nom} s'est
    /// connecté." pour TOUS les membres déjà connus comme connectés, pas
    /// seulement celui qui vient de bouger — sans ce suivi, chaque
    /// changement de composition du groupe réannonçait à voix haute tous
    /// les membres déjà annoncés. Un pseudo déjà présent ici n'est donc
    /// réannoncé "connecté" que s'il a d'abord été retiré par un "s'est
    /// déconnecté" correspondant (vraie déconnexion, ou lui-même supprimé
    /// une fois s'il n'y figurait pas déjà — jamais réannoncé en double).
    /// </summary>
    public HashSet<string> ConnectedGroupMembers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Télémétrie officielle du jeu (service gRPC local que Star Citizen
    /// peut héberger, Options > Comms, FOIP, VR &amp; Head Tracking > Game
    /// Telemetry) — voir NovaVox.Core.Telemetry.GameTelemetryClient.
    /// </summary>
    public bool TelemetryEnabled { get; set; }
    /// <summary>Phrase de passe du service ("Game Telemetry Passphrase" en jeu) — stockée dans secrets.json, jamais dans ai_config.json ni un export (comme GeminiApiKey).</summary>
    public string TelemetryPassphrase { get; set; } = "";
    public string TelemetryHost { get; set; } = DefaultTelemetryHost;
    public int TelemetryPort { get; set; } = DefaultTelemetryPort;
    /// <summary>Annonce vocale "c'est quoi ma mission" (voir Réglages > Télémétrie) et la commande qui lit le contrat suivi.</summary>
    public bool TelemetryAnnounceMission { get; set; } = true;
    /// <summary>Annonce vocale quand le CrimeStat change.</summary>
    public bool TelemetryAnnounceCrimeStat { get; set; } = true;
    /// <summary>Annonce vocale de la destination/ETA au début d'un saut quantique.</summary>
    public bool TelemetryAnnounceQuantumEta { get; set; } = true;
    /// <summary>Annonce vocale à mi-parcours d'un saut quantique (jamais pour un trajet de moins de 30 secondes).</summary>
    public bool TelemetryAnnounceQuantumHalfway { get; set; } = true;
    /// <summary>Annonce vocale du compte à rebours avant la fin d'un saut quantique ("Sortie du saut quantique dans 10/5 secondes").</summary>
    public bool TelemetryAnnounceQuantumExitCountdown { get; set; } = true;
    /// <summary>Nombre de secondes avant la sortie du saut auquel se déclenche la 1ère annonce (voir AnnounceTelemetryQuantumExitCountdown) — 10 par défaut, d'où le nom des réglages associés.</summary>
    public double TelemetryQuantumExitCountdown10Seconds { get; set; } = 10.0;
    /// <summary>Phrase personnalisée pour la 1ère annonce — vide = texte par défaut localisé (log.telemetry.quantumTravelExitCountdown), avec le nombre de secondes en paramètre {0}.</summary>
    public string TelemetryQuantumExitCountdown10Phrase { get; set; } = "";
    /// <summary>Avance de déclenchement (secondes) pour la 1ère annonce — le compte à rebours démarre réellement à TelemetryQuantumExitCountdown10Seconds + cette avance, pour que le chiffre {0} soit prononcé au bon moment malgré le temps de parole du début de la phrase.</summary>
    public double TelemetryQuantumExitCountdown10LeadSeconds { get; set; }
    /// <summary>Durée minimale du trajet (secondes) pour la 1ère annonce — en dessous, le trajet est trop court pour que ça ait un sens.</summary>
    public double TelemetryQuantumExitCountdown10MinTripSeconds { get; set; } = 20.0;
    /// <summary>Nombre de secondes avant la sortie du saut auquel se déclenche la 2e annonce — 5 par défaut.</summary>
    public double TelemetryQuantumExitCountdown5Seconds { get; set; } = 5.0;
    /// <summary>Phrase personnalisée pour la 2e annonce — même logique que TelemetryQuantumExitCountdown10Phrase.</summary>
    public string TelemetryQuantumExitCountdown5Phrase { get; set; } = "";
    /// <summary>Avance de déclenchement (secondes) pour la 2e annonce — même logique que TelemetryQuantumExitCountdown10LeadSeconds.</summary>
    public double TelemetryQuantumExitCountdown5LeadSeconds { get; set; }
    /// <summary>Durée minimale du trajet (secondes) pour la 2e annonce.</summary>
    public double TelemetryQuantumExitCountdown5MinTripSeconds { get; set; } = 10.0;
    /// <summary>Annonce vocale "Sortie du saut quantique" à la toute fin du trajet.</summary>
    public bool TelemetryAnnounceQuantumExit { get; set; } = true;
    /// <summary>Avertissement vocal quand un bouclier passe sous le seuil critique.</summary>
    public bool TelemetryAnnounceShieldCritical { get; set; } = true;
    /// <summary>Annonce vocale "Missile en approche" quand l'annonciateur MISL passe à l'état actif (voir VehicleAnnunciator.misl).</summary>
    public bool TelemetryAnnounceMissileIncoming { get; set; } = true;
    /// <summary>Phrase personnalisée pour l'alerte missile — vide = texte par défaut localisé (log.telemetry.missileIncoming).</summary>
    public string TelemetryMissileIncomingPhrase { get; set; } = "";
    /// <summary>Joue un son personnalisé (voir TelemetryAlertSounds, dossier sons_alertes) à l'approche d'un missile, indépendamment de la phrase.</summary>
    public bool TelemetryMissileIncomingSoundEnabled { get; set; }
    /// <summary>Fichier choisi (nom simple, dans le dossier sons_alertes) pour l'alerte missile — vide = aucun son choisi.</summary>
    public string TelemetryMissileIncomingSoundFile { get; set; } = "";
    /// <summary>Volume du son d'alerte missile (0.1 à 1.5, même échelle que AudioConfig.TtsVolume), réglable indépendamment du volume général de la voix.</summary>
    public double TelemetryMissileIncomingSoundVolume { get; set; } = 1.0;
    /// <summary>Délai minimum (secondes) entre deux annonces "Missile en approche" — évite le spam quand l'annonciateur MISL clignote en continu (plusieurs missiles rapprochés).</summary>
    public double TelemetryMissileIncomingAlertCooldownSeconds { get; set; } = 8.0;
    /// <summary>Annonce vocale "On s'fait tirer dessus" quand l'annonciateur HIT passe à l'état actif (voir VehicleAnnunciator.hit).</summary>
    public bool TelemetryAnnounceHit { get; set; } = true;
    /// <summary>Phrase personnalisée pour l'alerte tir reçu — vide = texte par défaut localisé (log.telemetry.hitIncoming).</summary>
    public string TelemetryHitPhrase { get; set; } = "";
    /// <summary>Joue un son personnalisé (voir TelemetryAlertSounds, dossier sons_alertes) quand on se fait tirer dessus, indépendamment de la phrase.</summary>
    public bool TelemetryHitSoundEnabled { get; set; }
    /// <summary>Fichier choisi (nom simple, dans le dossier sons_alertes) pour l'alerte tir reçu — vide = aucun son choisi.</summary>
    public string TelemetryHitSoundFile { get; set; } = "";
    /// <summary>Volume du son d'alerte tir reçu (0.1 à 1.5, même échelle que AudioConfig.TtsVolume), réglable indépendamment du volume général de la voix.</summary>
    public double TelemetryHitSoundVolume { get; set; } = 1.0;
    /// <summary>Délai minimum (secondes) entre deux annonces "On s'fait tirer dessus" — évite le spam quand l'annonciateur HIT clignote en continu pendant un tir soutenu.</summary>
    public double TelemetryHitAlertCooldownSeconds { get; set; } = 8.0;
    /// <summary>Change automatiquement de profil de commandes selon la position du joueur (à pied/EVA/poste pilote/tourelle/autre poste) — voir MainWindow.ApplyProfileSwitchFromActorState. Nécessite la télémétrie officielle du jeu.</summary>
    public bool TelemetryAutoSwitchProfile { get; set; }
    /// <summary>Profil à activer quand le joueur est à pied ("" = ne jamais en changer pour cette position).</summary>
    public string TelemetryProfileOnFoot { get; set; } = "";
    /// <summary>Profil à activer quand le joueur est en EVA ("" = ne jamais en changer pour cette position).</summary>
    public string TelemetryProfileEva { get; set; } = "";
    /// <summary>Profil à activer quand le joueur est assis au poste pilote ("" = ne jamais en changer pour cette position).</summary>
    public string TelemetryProfilePilot { get; set; } = "";
    /// <summary>Profil à activer quand le joueur est en tourelle ("" = ne jamais en changer pour cette position).</summary>
    public string TelemetryProfileGunner { get; set; } = "";
    /// <summary>Profil à activer quand le joueur est assis au poste capitaine ("" = ne jamais en changer pour cette position).</summary>
    public string TelemetryProfileCaptain { get; set; } = "";
    /// <summary>Profil à activer quand le joueur est assis au poste missiles ("" = ne jamais en changer pour cette position).</summary>
    public string TelemetryProfileMissileOnly { get; set; } = "";
    /// <summary>Profil à activer quand le joueur occupe un autre poste (copilote, ingénieur...) ("" = ne jamais en changer pour cette position).</summary>
    public string TelemetryProfileOtherSeat { get; set; } = "";
    /// <summary>Mode debug/dev : affiche le contenu brut de chaque frame de télémétrie reçue (voir Réglages > Télémétrie > Avancé) — à activer seulement pour diagnostiquer un souci, jamais utile en jeu normal.</summary>
    public bool TelemetryDebugMode { get; set; }

    /// <summary>Alerte vocale générique "donnée critique" (voir TelemetryCriticalDataPoints.All et MainWindow.AnnounceTelemetryCriticalDataPoints) : clé de donnée -> activée. Clé absente = désactivée.</summary>
    public Dictionary<string, bool> TelemetryCriticalAlertEnabled { get; set; } = new();
    /// <summary>Seuil (0.0 à 1.0) en dessous duquel une donnée est jugée critique — clé de donnée -> seuil. Clé absente = TelemetryCriticalDataPoints.DefaultThreshold.</summary>
    public Dictionary<string, double> TelemetryCriticalAlertThreshold { get; set; } = new();
    /// <summary>Phrase personnalisée par donnée — vide/absente = texte par défaut localisé (DefaultPhraseLocalizationKey), avec le pourcentage actuel en paramètre {0}.</summary>
    public Dictionary<string, string> TelemetryCriticalAlertPhrase { get; set; } = new();
}

/// <summary>
/// Port de load_ai_config/save_ai_config (app.py). Les ensembles de valeurs
/// valides qui appartiennent à d'autres sous-systèmes (modèles Gemini
/// connus, voix Piper connues, longueurs de réponse) sont passés en
/// paramètre plutôt que dupliqués ici, pour rester la seule source de
/// vérité une fois ces sous-systèmes portés.
/// </summary>
public sealed class AiConfigStore
{
    private readonly string _path;
    private readonly string _secretsPath;

    /// <summary>
    /// Fichier à part pour la clé API Gemini, à côté de ai_config.json mais
    /// JAMAIS inclus dans l'export de configuration (voir ConfigArchive) :
    /// partager son export pour aider quelqu'un ne donne plus sa clé.
    /// </summary>
    public const string SecretsFileName = "secrets.json";

    public AiConfigStore(string baseDir)
    {
        _path = Path.Combine(baseDir, "ai_config.json");
        _secretsPath = Path.Combine(baseDir, SecretsFileName);
    }

    private string? LoadSecretApiKey()
    {
        try
        {
            if (!File.Exists(_secretsPath)) return null;
            return ParseFile(_secretsPath) is JsonObject secrets ? GetString(secrets["gemini_api_key"]).Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    private string? LoadSecretTelemetryPassphrase()
    {
        try
        {
            if (!File.Exists(_secretsPath)) return null;
            return ParseFile(_secretsPath) is JsonObject secrets ? GetString(secrets["telemetry_passphrase"]).Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    public AiConfig Load(
        IReadOnlyCollection<string>? knownGeminiModels = null,
        IReadOnlyCollection<string>? knownPiperVoices = null,
        IReadOnlyCollection<string>? knownResponseLengths = null)
    {
        var config = new AiConfig();
        var secretApiKey = LoadSecretApiKey();
        config.GeminiApiKey = secretApiKey ?? "";
        var secretTelemetryPassphrase = LoadSecretTelemetryPassphrase();
        config.TelemetryPassphrase = secretTelemetryPassphrase ?? "";
        if (!File.Exists(_path)) return config;
        var apiKeyMigrated = false;
        var hudOverridesMigrated = false;
        var destinationAliasesMigrated = false;
        var schemasMigrated = false;
        try
        {
            var data = ParseFile(_path) as JsonObject;
            if (data is null) return config;

            config.UiLanguage = GetStringOrNull(data["ui_language"]) is { } lang && AiConfig.SupportedLanguages.Contains(lang)
                ? lang : AiConfig.DefaultUiLanguage;
            config.UiTheme = GetStringOrNull(data["ui_theme"]) is { } theme && AiConfig.ValidThemes.Contains(theme)
                ? theme : AiConfig.DefaultUiTheme;
            config.ShowSystemLog = GetBool(data["ui_show_system_log"], true);
            config.Voice = GetStringOrNull(data["voice"]);
            config.ConfirmCommands = GetBool(data["confirm_commands"]);
            config.TriggerCooldown = GetDouble(data["trigger_cooldown"]) ?? AiConfig.DefaultTriggerCooldown;
            config.UserName = GetString(data["user_name"]);

            var piperVoice = GetStringOrNull(data["piper_voice"]);
            config.PiperVoice = knownPiperVoices is null || (piperVoice is not null && knownPiperVoices.Contains(piperVoice))
                ? piperVoice : null;

            config.PiperLengthScale = Math.Clamp(
                GetDouble(data["piper_length_scale"]) ?? AiConfig.DefaultPiperLengthScale, 0.5, 2.0);
            config.PiperNoiseScale = Math.Clamp(
                GetDouble(data["piper_noise_scale"]) ?? AiConfig.DefaultPiperNoiseScale, 0.0, 1.5);
            config.RadioEffect = GetBool(data["radio_effect"], AiConfig.DefaultRadioEffect);
            config.FrenchNumberStyle = GetStringOrNull(data["french_number_style"]) == "belgique" ? "belgique" : AiConfig.DefaultFrenchNumberStyle;
            config.GeminiEnabled = GetBool(data["gemini_enabled"], true);
            config.GeminiWikiEnabled = GetBool(data["gemini_wiki_enabled"], true);
            config.GameLogEnabled = GetBool(data["game_log_enabled"]);
            config.GameLogAnnounceEvents = GetBool(data["game_log_announce_events"], true);
            config.MutedAnnouncementCategories = ToStringList(data["muted_announcement_categories"] as JsonArray).ToHashSet();
            config.GameLogPlayerHandle = GetString(data["game_log_player_handle"]).Trim();
            config.GameLogCustomPath = GetString(data["game_log_custom_path"]).Trim();
            config.GameLogBackupsCustomPath = GetString(data["game_log_backups_custom_path"]).Trim();
            config.GameLogPhrases = ToStringDict(data["game_log_phrases"] as JsonObject);
            config.GameLogHudOverrides = ToStringDict(data["game_log_hud_overrides"] as JsonObject);
            // Nettoie les corrections HUD enregistrées avant le regroupement par
            // gabarit ({name}...) — sans ça, une correction faite du temps où la
            // clé était le texte brut (nom de joueur ou de mission inclus) reste
            // un doublon séparé pour toujours, jamais fusionné avec la forme
            // canonique. Persisté tout de suite (pas seulement en mémoire) :
            // sinon ai_config.json sur disque garde les anciennes entrées tant
            // qu'aucun autre réglage n'a par ailleurs déclenché une sauvegarde.
            config.GameLogHudOverridesHidden = ToStringList(data["game_log_hud_overrides_hidden"] as JsonArray).ToHashSet();
            config.GameLogHudExactOverrides = ToStringDict(data["game_log_hud_exact_overrides"] as JsonObject);
            hudOverridesMigrated = GameLogAnnouncer.MergeLegacyNameTemplateOverrides(
                config.GameLogHudOverrides, config.GameLogHudExactOverrides, config.GameLogHudOverridesHidden);
            config.GameLogDestinationAliases = ToStringDict(data["game_log_destination_aliases"] as JsonObject);
            // Nettoie les alias de destinations qui ne faisaient que dupliquer un
            // lieu déjà dans le catalogue intégré ou résoluble par l'algorithme
            // de point de saut (GameLogDestinations.KnownLocationAliases /
            // PruneAliasesCoveredByCatalog) — accumulés avant que
            // MaybeRegisterDestinationAlias n'arrête d'en recréer pour ces
            // lieux-là. Fusionne aussi les doublons qui ne différaient que par
            // un numéro d'instance aléatoire final (CollapseInstanceSuffixedAliases).
            // Ne PAS court-circuiter avec ||: les deux doivent s'exécuter.
            // Persisté tout de suite, comme la fusion des corrections HUD ci-dessus.
            var destinationAliasesPruned = GameLogDestinations.PruneAliasesCoveredByCatalog(config.GameLogDestinationAliases);
            var destinationAliasesCollapsed = GameLogDestinations.CollapseInstanceSuffixedAliases(config.GameLogDestinationAliases);
            destinationAliasesMigrated = destinationAliasesPruned || destinationAliasesCollapsed;

            // Clé dans secrets.json (jamais exportée). Une ancienne clé encore
            // présente dans ai_config.json (version précédente, ou ancien
            // export importé) y est déplacée puis retirée de ai_config.json.
            var legacyApiKey = GetString(data["gemini_api_key"]).Trim();
            config.GeminiApiKey = !string.IsNullOrEmpty(secretApiKey) ? secretApiKey : legacyApiKey;
            apiKeyMigrated = data.ContainsKey("gemini_api_key");
            var model = GetString(data["gemini_model"]).Trim();
            if (model.Length == 0) model = AiConfig.DefaultGeminiModel;
            if (knownGeminiModels is not null && !knownGeminiModels.Contains(model))
                model = AiConfig.DefaultGeminiModel; // modèle retiré/renommé côté Google depuis
            config.GeminiModel = model;

            var name = GetString(data["gemini_name"]).Trim();
            config.GeminiName = name.Length == 0 ? AiConfig.DefaultGeminiName : name;

            var responseLength = GetStringOrNull(data["gemini_response_length"]);
            config.GeminiResponseLength = knownResponseLengths is null || (responseLength is not null && knownResponseLengths.Contains(responseLength))
                ? responseLength ?? AiConfig.DefaultResponseLength : AiConfig.DefaultResponseLength;

            config.GeminiCustomContext = GetString(data["gemini_custom_context"]);
            config.GeminiRequestCount = Math.Max(0, GetInt(data["gemini_request_count"]) ?? 0);
            config.GeminiRequestDay = GetString(data["gemini_request_day"]).Trim();

            config.ShipCheatSheets = ToNestedStringDict(data["ship_cheat_sheets"] as JsonObject);
            config.ShipCheatSheetColors = ToNestedStringDict(data["ship_cheat_sheet_colors"] as JsonObject);
            config.ActiveShipCheatSheet = GetString(data["active_ship_cheat_sheet"]).Trim();

            config.SchemasReceived = ToStringList(data["schemas_received"] as JsonArray);
            // Nettoie les noms enregistrés avant que le scan rétroactif des
            // archives Game.log (GameLogBackups) n'applique le même
            // nettoyage que la détection en direct — voir
            // MigrateLegacySchemaNames pour le symptôme (balises d'emphase
            // ou ":" final jamais retirés, donc plus aucune correspondance
            // avec la base locale de schémas : nom affiché brut, sans
            // fabricant ni description). Persisté tout de suite, comme les
            // deux migrations ci-dessus.
            schemasMigrated = GameLogAnnouncer.MigrateLegacySchemaNames(config.SchemasReceived);

            config.SchemasUnseen = new HashSet<string>(
                ToStringList(data["schemas_unseen"] as JsonArray), StringComparer.OrdinalIgnoreCase);

            var scanStartDate = GetString(data["schema_scan_start_date"]).Trim();
            config.SchemaScanStartDate = DateOnly.TryParse(scanStartDate, System.Globalization.CultureInfo.InvariantCulture, out _) ? scanStartDate : "";

            config.ShipTimeSeconds = ToStringDoubleDict(data["ship_time_seconds"] as JsonObject);
            config.PlayTimeSeconds = Math.Max(0, GetDouble(data["play_time_seconds"]) ?? 0);
            config.AuecSent = Math.Max(0, GetDouble(data["auec_sent"]) ?? 0);
            config.DestinationVisitCounts = ToStringIntDict(data["destination_visit_counts"] as JsonObject);
            config.GroupPlayerCounts = ToStringIntDict(data["group_player_counts"] as JsonObject);
            // Renommé de "ship_time_scanned_backup_files" : ce même ensemble couvre
            // désormais toutes les statistiques du scan d'archives (temps par
            // vaisseau, temps de jeu, aUEC, destinations), pas seulement les
            // vaisseaux — lu depuis les deux noms pour ne pas perdre une
            // progression de scan déjà enregistrée sous l'ancien nom.
            config.StatsScannedBackupFiles = ToStringList(data["stats_scanned_backup_files"] as JsonArray).ToHashSet();
            if (config.StatsScannedBackupFiles.Count == 0)
                config.StatsScannedBackupFiles = ToStringList(data["ship_time_scanned_backup_files"] as JsonArray).ToHashSet();
            config.StatsLiveIntervals = ToIntervals(data["stats_live_intervals"] as JsonArray);
            config.ConnectedGroupMembers = new HashSet<string>(
                ToStringList(data["connected_group_members"] as JsonArray), StringComparer.OrdinalIgnoreCase);

            config.TelemetryEnabled = GetBool(data["telemetry_enabled"]);
            config.TelemetryHost = GetString(data["telemetry_host"]).Trim() is { Length: > 0 } host ? host : AiConfig.DefaultTelemetryHost;
            var port = GetInt(data["telemetry_port"]) ?? AiConfig.DefaultTelemetryPort;
            config.TelemetryPort = port is >= 1024 and <= 65535 ? port : AiConfig.DefaultTelemetryPort;
            config.TelemetryAnnounceMission = GetBool(data["telemetry_announce_mission"], true);
            config.TelemetryAnnounceCrimeStat = GetBool(data["telemetry_announce_crime_stat"], true);
            config.TelemetryAnnounceQuantumEta = GetBool(data["telemetry_announce_quantum_eta"], true);
            config.TelemetryAnnounceQuantumHalfway = GetBool(data["telemetry_announce_quantum_halfway"], true);
            config.TelemetryAnnounceQuantumExitCountdown = GetBool(data["telemetry_announce_quantum_exit_countdown"], true);
            config.TelemetryQuantumExitCountdown10Seconds = Math.Clamp(GetDouble(data["telemetry_quantum_exit_countdown_10_seconds"]) ?? 10.0, 1.0, 30.0);
            config.TelemetryQuantumExitCountdown10Phrase = GetString(data["telemetry_quantum_exit_countdown_10_phrase"]);
            config.TelemetryQuantumExitCountdown10LeadSeconds = Math.Clamp(GetDouble(data["telemetry_quantum_exit_countdown_10_lead_seconds"]) ?? 0.0, 0.0, 10.0);
            config.TelemetryQuantumExitCountdown10MinTripSeconds = Math.Clamp(GetDouble(data["telemetry_quantum_exit_countdown_10_min_trip_seconds"]) ?? 20.0, 10.0, 60.0);
            config.TelemetryQuantumExitCountdown5Seconds = Math.Clamp(GetDouble(data["telemetry_quantum_exit_countdown_5_seconds"]) ?? 5.0, 1.0, 30.0);
            config.TelemetryQuantumExitCountdown5Phrase = GetString(data["telemetry_quantum_exit_countdown_5_phrase"]);
            config.TelemetryQuantumExitCountdown5LeadSeconds = Math.Clamp(GetDouble(data["telemetry_quantum_exit_countdown_5_lead_seconds"]) ?? 0.0, 0.0, 10.0);
            config.TelemetryQuantumExitCountdown5MinTripSeconds = Math.Clamp(GetDouble(data["telemetry_quantum_exit_countdown_5_min_trip_seconds"]) ?? 10.0, 5.0, 30.0);
            config.TelemetryAnnounceQuantumExit = GetBool(data["telemetry_announce_quantum_exit"], true);
            config.TelemetryAnnounceShieldCritical = GetBool(data["telemetry_announce_shield_critical"], true);
            config.TelemetryAnnounceMissileIncoming = GetBool(data["telemetry_announce_missile_incoming"], true);
            config.TelemetryMissileIncomingPhrase = GetString(data["telemetry_missile_incoming_phrase"]);
            config.TelemetryMissileIncomingSoundEnabled = GetBool(data["telemetry_missile_incoming_sound_enabled"]);
            config.TelemetryMissileIncomingSoundFile = GetString(data["telemetry_missile_incoming_sound_file"]);
            config.TelemetryMissileIncomingSoundVolume = Math.Clamp(GetDouble(data["telemetry_missile_incoming_sound_volume"]) ?? 1.0, 0.1, 1.5);
            config.TelemetryMissileIncomingAlertCooldownSeconds = Math.Clamp(GetDouble(data["telemetry_missile_incoming_alert_cooldown_seconds"]) ?? 8.0, 0.0, 60.0);
            config.TelemetryAnnounceHit = GetBool(data["telemetry_announce_hit"], true);
            config.TelemetryHitPhrase = GetString(data["telemetry_hit_phrase"]);
            config.TelemetryHitSoundEnabled = GetBool(data["telemetry_hit_sound_enabled"]);
            config.TelemetryHitSoundFile = GetString(data["telemetry_hit_sound_file"]);
            config.TelemetryHitSoundVolume = Math.Clamp(GetDouble(data["telemetry_hit_sound_volume"]) ?? 1.0, 0.1, 1.5);
            config.TelemetryHitAlertCooldownSeconds = Math.Clamp(GetDouble(data["telemetry_hit_alert_cooldown_seconds"]) ?? 8.0, 0.0, 60.0);
            config.TelemetryAutoSwitchProfile = GetBool(data["telemetry_auto_switch_profile"]);
            config.TelemetryProfileOnFoot = GetString(data["telemetry_profile_on_foot"]);
            config.TelemetryProfileEva = GetString(data["telemetry_profile_eva"]);
            config.TelemetryProfilePilot = GetString(data["telemetry_profile_pilot"]);
            config.TelemetryProfileGunner = GetString(data["telemetry_profile_gunner"]);
            config.TelemetryProfileCaptain = GetString(data["telemetry_profile_captain"]);
            config.TelemetryProfileMissileOnly = GetString(data["telemetry_profile_missile_only"]);
            config.TelemetryProfileOtherSeat = GetString(data["telemetry_profile_other_seat"]);
            config.TelemetryCriticalAlertEnabled = ToStringBoolDict(data["telemetry_critical_alert_enabled"] as JsonObject);
            config.TelemetryCriticalAlertThreshold = ToStringDoubleDict(data["telemetry_critical_alert_threshold"] as JsonObject);
            config.TelemetryCriticalAlertPhrase = ToStringDict(data["telemetry_critical_alert_phrase"] as JsonObject);
        }
        catch
        {
            return new AiConfig { GeminiApiKey = secretApiKey ?? "", TelemetryPassphrase = secretTelemetryPassphrase ?? "" };
        }
        if (hudOverridesMigrated || destinationAliasesMigrated || schemasMigrated || apiKeyMigrated) Save(config);
        return config;
    }

    public void Save(AiConfig config)
    {
        var data = new JsonObject
        {
            ["ui_language"] = config.UiLanguage,
            ["ui_theme"] = config.UiTheme,
            ["ui_show_system_log"] = config.ShowSystemLog,
            ["voice"] = config.Voice,
            ["confirm_commands"] = config.ConfirmCommands,
            ["trigger_cooldown"] = config.TriggerCooldown,
            ["user_name"] = config.UserName,
            ["piper_voice"] = config.PiperVoice,
            ["piper_length_scale"] = config.PiperLengthScale,
            ["piper_noise_scale"] = config.PiperNoiseScale,
            ["radio_effect"] = config.RadioEffect,
            ["french_number_style"] = config.FrenchNumberStyle,
            ["game_log_enabled"] = config.GameLogEnabled,
            ["game_log_announce_events"] = config.GameLogAnnounceEvents,
            ["muted_announcement_categories"] = FromStringList(config.MutedAnnouncementCategories.ToList()),
            ["game_log_player_handle"] = config.GameLogPlayerHandle,
            ["game_log_custom_path"] = config.GameLogCustomPath,
            ["game_log_backups_custom_path"] = config.GameLogBackupsCustomPath,
            ["game_log_phrases"] = FromStringDict(config.GameLogPhrases),
            ["game_log_hud_overrides"] = FromStringDict(config.GameLogHudOverrides),
            ["game_log_hud_overrides_hidden"] = FromStringList(config.GameLogHudOverridesHidden.ToList()),
            ["game_log_hud_exact_overrides"] = FromStringDict(config.GameLogHudExactOverrides),
            ["game_log_destination_aliases"] = FromStringDict(config.GameLogDestinationAliases),
            ["gemini_enabled"] = config.GeminiEnabled,
            ["gemini_wiki_enabled"] = config.GeminiWikiEnabled,
            ["gemini_model"] = config.GeminiModel,
            ["gemini_name"] = config.GeminiName,
            ["gemini_response_length"] = config.GeminiResponseLength,
            ["gemini_custom_context"] = config.GeminiCustomContext,
            ["gemini_request_count"] = config.GeminiRequestCount,
            ["gemini_request_day"] = config.GeminiRequestDay,
            ["ship_cheat_sheets"] = FromNestedStringDict(config.ShipCheatSheets),
            ["ship_cheat_sheet_colors"] = FromNestedStringDict(config.ShipCheatSheetColors),
            ["active_ship_cheat_sheet"] = config.ActiveShipCheatSheet,
            ["schemas_received"] = FromStringList(config.SchemasReceived),
            ["schemas_unseen"] = FromStringList(config.SchemasUnseen.ToList()),
            ["schema_scan_start_date"] = config.SchemaScanStartDate,
            ["ship_time_seconds"] = FromStringDoubleDict(config.ShipTimeSeconds),
            ["play_time_seconds"] = config.PlayTimeSeconds,
            ["auec_sent"] = config.AuecSent,
            ["destination_visit_counts"] = FromStringIntDict(config.DestinationVisitCounts),
            ["group_player_counts"] = FromStringIntDict(config.GroupPlayerCounts),
            ["stats_scanned_backup_files"] = FromStringList(config.StatsScannedBackupFiles.ToList()),
            ["stats_live_intervals"] = FromIntervals(config.StatsLiveIntervals),
            ["connected_group_members"] = FromStringList(config.ConnectedGroupMembers.ToList()),
            ["telemetry_enabled"] = config.TelemetryEnabled,
            ["telemetry_host"] = config.TelemetryHost,
            ["telemetry_port"] = config.TelemetryPort,
            ["telemetry_announce_mission"] = config.TelemetryAnnounceMission,
            ["telemetry_announce_crime_stat"] = config.TelemetryAnnounceCrimeStat,
            ["telemetry_announce_quantum_eta"] = config.TelemetryAnnounceQuantumEta,
            ["telemetry_announce_quantum_halfway"] = config.TelemetryAnnounceQuantumHalfway,
            ["telemetry_announce_quantum_exit_countdown"] = config.TelemetryAnnounceQuantumExitCountdown,
            ["telemetry_quantum_exit_countdown_10_seconds"] = config.TelemetryQuantumExitCountdown10Seconds,
            ["telemetry_quantum_exit_countdown_10_phrase"] = config.TelemetryQuantumExitCountdown10Phrase,
            ["telemetry_quantum_exit_countdown_10_lead_seconds"] = config.TelemetryQuantumExitCountdown10LeadSeconds,
            ["telemetry_quantum_exit_countdown_10_min_trip_seconds"] = config.TelemetryQuantumExitCountdown10MinTripSeconds,
            ["telemetry_quantum_exit_countdown_5_seconds"] = config.TelemetryQuantumExitCountdown5Seconds,
            ["telemetry_quantum_exit_countdown_5_phrase"] = config.TelemetryQuantumExitCountdown5Phrase,
            ["telemetry_quantum_exit_countdown_5_lead_seconds"] = config.TelemetryQuantumExitCountdown5LeadSeconds,
            ["telemetry_quantum_exit_countdown_5_min_trip_seconds"] = config.TelemetryQuantumExitCountdown5MinTripSeconds,
            ["telemetry_announce_quantum_exit"] = config.TelemetryAnnounceQuantumExit,
            ["telemetry_announce_shield_critical"] = config.TelemetryAnnounceShieldCritical,
            ["telemetry_announce_missile_incoming"] = config.TelemetryAnnounceMissileIncoming,
            ["telemetry_missile_incoming_phrase"] = config.TelemetryMissileIncomingPhrase,
            ["telemetry_missile_incoming_sound_enabled"] = config.TelemetryMissileIncomingSoundEnabled,
            ["telemetry_missile_incoming_sound_file"] = config.TelemetryMissileIncomingSoundFile,
            ["telemetry_missile_incoming_sound_volume"] = config.TelemetryMissileIncomingSoundVolume,
            ["telemetry_missile_incoming_alert_cooldown_seconds"] = config.TelemetryMissileIncomingAlertCooldownSeconds,
            ["telemetry_announce_hit"] = config.TelemetryAnnounceHit,
            ["telemetry_hit_phrase"] = config.TelemetryHitPhrase,
            ["telemetry_hit_sound_enabled"] = config.TelemetryHitSoundEnabled,
            ["telemetry_hit_sound_file"] = config.TelemetryHitSoundFile,
            ["telemetry_hit_sound_volume"] = config.TelemetryHitSoundVolume,
            ["telemetry_hit_alert_cooldown_seconds"] = config.TelemetryHitAlertCooldownSeconds,
            ["telemetry_auto_switch_profile"] = config.TelemetryAutoSwitchProfile,
            ["telemetry_profile_on_foot"] = config.TelemetryProfileOnFoot,
            ["telemetry_profile_eva"] = config.TelemetryProfileEva,
            ["telemetry_profile_pilot"] = config.TelemetryProfilePilot,
            ["telemetry_profile_gunner"] = config.TelemetryProfileGunner,
            ["telemetry_profile_captain"] = config.TelemetryProfileCaptain,
            ["telemetry_profile_missile_only"] = config.TelemetryProfileMissileOnly,
            ["telemetry_profile_other_seat"] = config.TelemetryProfileOtherSeat,
            ["telemetry_critical_alert_enabled"] = FromStringBoolDict(config.TelemetryCriticalAlertEnabled),
            ["telemetry_critical_alert_threshold"] = FromStringDoubleDict(config.TelemetryCriticalAlertThreshold),
            ["telemetry_critical_alert_phrase"] = FromStringDict(config.TelemetryCriticalAlertPhrase),
        };
        File.WriteAllText(_path, data.ToJsonString(WriteOptions));
        File.WriteAllText(_secretsPath, new JsonObject
        {
            ["gemini_api_key"] = config.GeminiApiKey,
            ["telemetry_passphrase"] = config.TelemetryPassphrase,
        }.ToJsonString(WriteOptions));
    }

    private static Dictionary<string, string> ToStringDict(JsonObject? obj)
    {
        var result = new Dictionary<string, string>();
        if (obj is null) return result;
        foreach (var (key, value) in obj)
            result[key] = GetString(value);
        return result;
    }

    private static JsonObject FromStringDict(Dictionary<string, string> dict)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in dict)
            obj[key] = value;
        return obj;
    }

    private static Dictionary<string, double> ToStringDoubleDict(JsonObject? obj)
    {
        var result = new Dictionary<string, double>();
        if (obj is null) return result;
        foreach (var (key, value) in obj)
        {
            var seconds = GetDouble(value);
            if (seconds is > 0) result[key] = seconds.Value;
        }
        return result;
    }

    private static JsonObject FromStringDoubleDict(Dictionary<string, double> dict)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in dict)
            obj[key] = value;
        return obj;
    }

    private static Dictionary<string, bool> ToStringBoolDict(JsonObject? obj)
    {
        var result = new Dictionary<string, bool>();
        if (obj is null) return result;
        foreach (var (key, value) in obj)
            result[key] = GetBool(value);
        return result;
    }

    private static JsonObject FromStringBoolDict(Dictionary<string, bool> dict)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in dict)
            obj[key] = value;
        return obj;
    }

    private static Dictionary<string, int> ToStringIntDict(JsonObject? obj)
    {
        var result = new Dictionary<string, int>();
        if (obj is null) return result;
        foreach (var (key, value) in obj)
        {
            var count = GetInt(value);
            if (count is > 0) result[key] = count.Value;
        }
        return result;
    }

    private static JsonObject FromStringIntDict(Dictionary<string, int> dict)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in dict)
            obj[key] = value;
        return obj;
    }

    private static Dictionary<string, Dictionary<string, string>> ToNestedStringDict(JsonObject? obj)
    {
        var result = new Dictionary<string, Dictionary<string, string>>();
        if (obj is null) return result;
        foreach (var (key, value) in obj)
            result[key] = ToStringDict(value as JsonObject);
        return result;
    }

    private static JsonObject FromNestedStringDict(Dictionary<string, Dictionary<string, string>> dict)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in dict)
            obj[key] = FromStringDict(value);
        return obj;
    }

    private static List<TimeInterval> ToIntervals(JsonArray? array)
    {
        var result = new List<TimeInterval>();
        if (array is null) return result;
        foreach (var item in array)
        {
            if (item is not JsonObject obj) continue;
            if (DateTimeOffset.TryParse(GetString(obj["start"]), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var start)
                && DateTimeOffset.TryParse(GetString(obj["end"]), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var end))
                result.Add(new TimeInterval(start, end));
        }
        return result;
    }

    private static JsonArray FromIntervals(List<TimeInterval> intervals)
    {
        var array = new JsonArray();
        foreach (var interval in intervals)
            array.Add(new JsonObject
            {
                ["start"] = interval.Start.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                ["end"] = interval.End.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            });
        return array;
    }

    private static List<string> ToStringList(JsonArray? array)
    {
        var result = new List<string>();
        if (array is null) return result;
        foreach (var item in array)
        {
            var value = GetStringOrNull(item);
            if (!string.IsNullOrEmpty(value)) result.Add(value);
        }
        return result;
    }

    private static JsonArray FromStringList(List<string> list)
    {
        // JsonValue.Create(value) (overload dédiée string), PAS array.Add(value) directement
        // -- ce dernier résout vers JsonArray.Add<T>(T) (générique), qui construit la valeur
        // via le chemin générique JsonValue.Create<T> plutôt que l'overload dédiée "string" :
        // ce chemin générique exige un TypeInfoResolver sur JsonSerializerOptions (absent ici,
        // voir WriteOptions) même pour un type aussi simple qu'une string, et plantait Save()
        // dès qu'une LISTE de chaînes (SchemasReceived, StatsScannedBackupFiles,
        // ConnectedGroupMembers...) contenait ne serait-ce qu'un élément -- jamais remarqué
        // jusqu'ici faute de test exerçant cette sauvegarde avec un contenu réel (voir
        // ConfigStoreTests.AiConfig_ConnectedGroupMembersRoundTripsAndIgnoresCase).
        var array = new JsonArray();
        foreach (var value in list)
            array.Add(JsonValue.Create(value));
        return array;
    }
}
