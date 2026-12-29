using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Threading;
using NAudio.Wave;
using NovaVox.App.Gemini;
using NovaVox.App.Hotkeys;
using NovaVox.App.Input;
using NovaVox.App.Install;
using NovaVox.App.Overlay;
using NovaVox.App.Speech;
using NovaVox.App.ViewModels;
using NovaVox.App.Voice;
using NovaVox.Core;
using NovaVox.Core.Commands;
using NovaVox.Core.Config;
using NovaVox.Core.GameLog;
using NovaVox.Core.Gemini;
using NovaVox.Core.Hotkeys;
using NovaVox.Core.Localization;
using NovaVox.Core.Speech;
using NovaVox.Core.Telemetry;
using NovaVox.Core.Tts;
using NovaVox.Core.Update;
using Sc.Game.Telemetry.V1;

namespace NovaVox.App;

public partial class MainWindow : Window
{
    private readonly WindowConfigStore _windowConfigStore = new(NovaVoxPaths.BaseDirectory);
    private readonly AppState _state = new(NovaVoxPaths.BaseDirectory);
    private readonly DispatcherTimer _commandsSaveTimer;
    private bool _savingCommands;
    // Journalisent (fichier Log/ seulement, jamais le panneau) un résumé
    // des réglages Audio/IA/Overlay après chaque modification — sur le
    // même principe de "temporisation" que _commandsSaveTimer : beaucoup
    // de curseurs (volume, gain...) déclenchent une sauvegarde à CHAQUE
    // valeur pendant un glisser, donc une trace à chaque appel spammerait
    // le journal. Une seule ligne récapitulative ~600ms après la dernière
    // modification, plutôt qu'une par crantage de curseur.
    private readonly DispatcherTimer _audioSettingsLogTimer;
    private readonly DispatcherTimer _aiSettingsLogTimer;
    private readonly DispatcherTimer _overlaySettingsLogTimer;
    private VoiceOrchestrator? _voiceOrchestrator;
    private bool _restoring = true;

    /// <summary>
    /// true jusqu'à la fin de LoadSettingsIntoControls (voir OnLoaded). Doit
    /// démarrer à true, pas false : les Slider avec un Minimum &gt; 0 sans
    /// Value= explicite dans le XAML (MicGainSlider, TtsVolumeSlider,
    /// PiperLengthScaleSlider) coercent leur Value par défaut (0) au
    /// Minimum dès InitializeComponent(), dans le constructeur — donc AVANT
    /// que LoadSettingsIntoControls ait pu mettre ce garde-fou à true. Avec
    /// un défaut à false, ce ValueChanged de coercition passait le garde et
    /// écrasait aussitôt la vraie valeur chargée depuis le disque par le
    /// Minimum du curseur (ex. le volume de la voix retombait à 0,1 à
    /// chaque lancement, quel que soit le réglage précédent).
    /// </summary>
    private bool _loadingSettings = true;

    /// <summary>true tant que la configuration obligatoire du premier lancement (modèle Vosk + moteur Piper) n'est pas terminée — voir StartFirstLaunchSetupIfNeeded/MaybeCompleteFirstLaunchSetup.</summary>
    private bool _firstLaunchSetupActive;

    /// <summary>
    /// true quand les boutons Assistant/Vaisseaux/Game.log de la barre du
    /// haut sont réduits à leur seule icône (fenêtre trop étroite pour
    /// tout afficher) — voir UpdateHeaderButtonsCompactMode/SetHeaderButtonLabel.
    /// </summary>
    private bool _headerButtonsCompact;

    private readonly VoskModelInstaller _voskInstaller = new();
    private readonly PiperInstaller _piperInstaller = new();
    private readonly ObservableCollection<VoskModelRowVm> _voskModelRows = new();
    private readonly ObservableCollection<PiperVoiceRowVm> _piperVoiceRows = new();
    private const int MaxLogParagraphs = 300;
    private PiperTtsEngine? _testTts;

    private GeminiClient? _chatGeminiClient;
    private readonly ObservableCollection<GeminiMessageVm> _geminiMessages = new();

    private const int MicGateMax = 4000; // doit correspondre au Maximum de MicGateSlider
    private readonly MicLevelMonitor _micLevelMonitor = new();

    /// <summary>Télémétrie officielle du jeu (service gRPC local, voir Réglages > 📡 Télémétrie) — voir InitializeTelemetry/OnTelemetryFrame.</summary>
    private GameTelemetryClient? _telemetryClient;
    /// <summary>Dernière valeur connue de CrimeStat (voir OnTelemetryFrame) — pour ne parler qu'un VRAI changement, jamais à chaque frame (~20/s) tant que la valeur ne bouge pas.</summary>
    private uint? _lastTelemetryCrimeStat;
    /// <summary>Dernier état de voyage quantique connu (voir OnTelemetryFrame) — l'annonce ETA ne doit se déclencher qu'à la bascule vers "en voyage", jamais à chaque frame tant qu'on y reste déjà.</summary>
    private QuantumTravelState? _lastTelemetryQuantumState;
    /// <summary>ETA relevé à l'instant précis où le voyage quantique en cours a débuté (voir AnnounceTelemetryQuantumTravelStart) — sert de durée totale de référence pour détecter la moitié du trajet, puisque la télémétrie ne fournit qu'un ETA qui diminue en direct, jamais la durée totale. Remis à null dès qu'on quitte l'état "en voyage".</summary>
    private float? _telemetryQuantumTravelTotalEtaSeconds;
    /// <summary>Annonce "mi-parcours" déjà faite pour le voyage quantique en cours — pour ne la dire qu'une seule fois par trajet (voir AnnounceTelemetryQuantumHalfway).</summary>
    private bool _telemetryQuantumHalfwayAnnounced;
    /// <summary>Dernier état de voyage quantique connu, propre à AnnounceTelemetryQuantumExitCountdown — suivi indépendant de _lastTelemetryQuantumState pour détecter la bascule hors de "en voyage" (arrivée) sans dépendre de l'ordre d'appel des deux méthodes.</summary>
    private QuantumTravelState? _lastTelemetryQuantumStateForExit;
    /// <summary>Annonces "Sortie du saut quantique dans 10/5 secondes" déjà faites pour le voyage en cours — chacune une seule fois par trajet (voir AnnounceTelemetryQuantumExitCountdown).</summary>
    private bool _telemetryQuantumExit10sAnnounced;
    private bool _telemetryQuantumExit5sAnnounced;
    /// <summary>Le joueur est-il actuellement assis au poste pilote (voir UpdateOrbPilotGate) ? null tant que c'est inconnu (télémétrie désactivée ou aucune frame Actor reçue) — jamais interprété comme "pas pilote" (voir ApplyOrbPilotVisibility), pour ne pas masquer la bulle à tort faute de données.</summary>
    private bool? _telemetryActorPiloting;
    /// <summary>Dernière position connue du joueur (voir ApplyProfileSwitchFromActorState) — ne redéclenche un changement de profil qu'à une vraie bascule de position, jamais à chaque frame.</summary>
    private ActorSeatCategory? _lastActorSeatCategory;
    /// <summary>Dernière position journalisée (voir LogActorSeatTransition) — indépendante de _lastActorSeatCategory (qui ne bouge pas si le changement de profil automatique est désactivé) pour que ce journal fonctionne même sans cette option activée.</summary>
    private ActorSeatCategory? _lastLoggedActorSeatCategory;
    /// <summary>Dernier état des portes journalisé (voir LogDoorStateTransition) — permet de diagnostiquer si le jeu envoie bien une valeur différente d'UNSPECIFIED/une valeur qui change réellement, sans se battre avec le rafraîchissement ~20/s du Mode debug (Réglages > 📡 Télémétrie).</summary>
    private (VehicleDoorState.Types.DoorOpenState Open, VehicleDoorState.Types.DoorLockState Lock)? _lastLoggedDoorState;
    /// <summary>Visage (face) de bouclier déjà annoncé comme critique récemment, pour ne pas spammer la même alerte à chaque frame tant qu'il reste sous le seuil — voir OnTelemetryFrame.</summary>
    private readonly HashSet<int> _telemetryShieldCriticalFacesAnnounced = new();
    /// <summary>Mode de vol (NAV/SCM/STEALTH) à la frame précédente — voir AnnounceTelemetryShieldCritical, pour ignorer la remontée du bouclier juste après la sortie du mode NAV.</summary>
    private VehicleMasterMode? _lastTelemetryMasterModeForShields;
    /// <summary>Le MISL/HIT de VehicleAnnunciator était-il actif à la frame précédente — voir AnnounceTelemetryMissileIncoming/AnnounceTelemetryHit. null tant qu'aucune frame Annunciators n'a été reçue (jamais interprété comme une bascule à annoncer).</summary>
    private bool? _lastTelemetryMislActive;
    private bool? _lastTelemetryHitActive;
    /// <summary>Horodatage (UTC) de la dernière annonce "Missile en approche"/"On s'fait tirer dessus" effectivement jouée — sert au délai minimum entre deux annonces (TelemetryMissileIncomingAlertCooldownSeconds/TelemetryHitAlertCooldownSeconds), pour éviter le spam quand l'annonciateur clignote en continu.</summary>
    private DateTime? _lastTelemetryMissileAnnouncedAt;
    private DateTime? _lastTelemetryHitAnnouncedAt;
    /// <summary>Clés (TelemetryCriticalDataPoints.All) déjà annoncées comme critiques tant qu'elles restent sous leur seuil — voir AnnounceTelemetryCriticalDataPoint. Redevient annonçable dès que la donnée repasse au-dessus du seuil.</summary>
    private readonly HashSet<string> _telemetryCriticalAlertedKeys = new();
    /// <summary>Pont télémétrie -> Game.log (voir GameLogAnnouncer.TelemetryDestinationHint) : dernier nom de destination de saut quantique vu par la télémétrie, passé à OnGameLogEvent pour compléter un ID brut non reconnu du Game.log pour la même sélection.</summary>
    private TelemetryDestinationHint? _lastTelemetryQuantumDestinationHint;
    /// <summary>
    /// Clé d'alias (voir GameLogDestinations.DestinationAliasKey) de la
    /// dernière sélection de cible QT du Game.log encore non reconnue, avec
    /// l'instant (secondes Unix) où elle a été vue — voir OnGameLogEvent et
    /// TryResolvePendingGameLogDestinationFromTelemetry. Contrairement à
    /// _lastTelemetryQuantumDestinationHint (fenêtre de quelques secondes),
    /// ceci couvre le délai bien plus long et variable entre le choix d'une
    /// destination (ex. sur la starmap) et l'engagement réel du saut
    /// quantique, pendant lequel la télémétrie ne connaît pas encore de
    /// destination (voir VehicleQuantumTravel.destination : non renseigné
    /// hors alignement/voyage).
    /// </summary>
    private (string Key, double Ts)? _pendingUnresolvedGameLogDestination;
    /// <summary>Au-delà de ce délai (secondes), une sélection non reconnue encore en attente est abandonnée plutôt que faussement associée à une télémétrie bien plus tardive — voir TryResolvePendingGameLogDestinationFromTelemetry.</summary>
    private const double PendingUnresolvedDestinationMaxAgeSeconds = 300.0;

    private GameLogWatcher? _gameLogWatcher;
    private readonly ObservableCollection<GameLogPhraseRowVm> _gameLogPhraseRows = new();
    private readonly ObservableCollection<HudOverrideRowVm> _hudOverrideRows = new();
    private readonly ObservableCollection<DestinationAliasRowVm> _destinationAliasRows = new();

    private readonly ObservableCollection<SchemaRowVm> _schemaRows = new();

    /// <summary>Suivi en direct du temps passé dans le vaisseau actuellement occupé (panneau "📊 Statistiques") — voir ShipTimeTracker, OnGameLogEvent, _shipTimeFlushTimer.</summary>
    private readonly ShipTimeTracker _shipTimeTracker = new();
    private readonly ObservableCollection<ShipTimeRowVm> _shipTimeRows = new();
    private readonly ObservableCollection<DestinationVisitRowVm> _destinationVisitRows = new();
    private readonly ObservableCollection<GroupPlayerRowVm> _groupPlayerRows = new();
    private readonly DispatcherTimer _shipTimeFlushTimer;
    /// <summary>Dernier GameLogState.LastLineTimestamp connu au dernier flush du temps de jeu (voir FlushLiveStats) — null tant qu'aucune ligne du Game.log n'a encore été lue depuis le dernier démarrage de la surveillance, pour ne jamais créditer l'écart entre deux sessions de surveillance comme du temps de jeu.</summary>
    private DateTimeOffset? _playTimeAnchor;
    private int _liveSessionNumber;
    private readonly HashSet<string> _groupedThisSession = new(StringComparer.OrdinalIgnoreCase);

    private readonly ObservableCollection<ShipCheatSheetPointRowVm> _shipCheatSheetPointRows = new();
    /// <summary>Vaisseau actuellement édité dans Réglages > 🚀 Vaisseaux — aussi celui affiché dans l'overlay (AiConfig.ActiveShipCheatSheet), voir ShipCheatSheetCombo_SelectionChanged.</summary>
    private string? _selectedShipCheatSheetName;

    /// <summary>
    /// Mis à true uniquement par le "Quitter" du menu tray (voir
    /// App.QuitApplication) : sans ça, le bouton X de la fenêtre masque
    /// juste la fenêtre au lieu de fermer l'application — port du
    /// comportement tray_state de _wire_main_window_events (app.py).
    /// </summary>
    public bool IsQuitting { get; set; }

    private OverlayWindow? _overlayWindow;
    private OrbWindow? _orbWindow;
    /// <summary>Option "Lire" des commandes : touches physiques du joueur (voir KeyPressListener).</summary>
    private readonly KeyPressListener _keyPressListener = new();
    private DateTime _lastKeyReadAt = DateTime.MinValue;
    private VoiceCommandRow? _lastKeyReadRow;
    private bool _orbMoveMode;
    private bool _orbMicActive;

    public MainWindow()
    {
        InitializeComponent();
        HookOverlayOptionsVisibility();
        MinWidth = WindowConfigStore.MinSize.W;
        MinHeight = WindowConfigStore.MinSize.H;

        // Dès que le HWND existe (avant même l'affichage de la fenêtre, pour
        // éviter un flash de barre de titre blanche) : la sombrit pour
        // suivre le thème de l'appli plutôt que le blanc par défaut de Windows.
        SourceInitialized += (_, _) => DarkTitleBar.Apply(new WindowInteropHelper(this).Handle);

        _commandsSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _commandsSaveTimer.Tick += async (_, _) =>
        {
            _commandsSaveTimer.Stop();
            if (_savingCommands)
            {
                // Une sauvegarde est déjà en cours d'écriture sur le disque :
                // on retente un peu plus tard plutôt que d'en lancer une
                // deuxième en parallèle sur les mêmes fichiers.
                _commandsSaveTimer.Start();
                return;
            }
            _savingCommands = true;
            try
            {
                // Écriture sur un thread de fond : avec beaucoup de commandes
                // configurées, sérialiser + écrire commands.json et le profil
                // prenait assez longtemps pour geler l'UI pendant la frappe.
                await _state.SaveCommandsAsync();
                var count = _state.Commands.Count(r => !r.IsTitle);
                var titles = _state.Commands.Count(r => r.IsTitle);
                AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.settings.commandsSaved"), count, titles), "diagnostic");
            }
            catch (Exception ex)
            {
                AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.settings.commandsSaveFailed"), ex.Message), "erreur");
            }
            finally
            {
                _savingCommands = false;
            }
        };

        _audioSettingsLogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _audioSettingsLogTimer.Tick += (_, _) =>
        {
            _audioSettingsLogTimer.Stop();
            AppendLog(AudioSettingsLogSummary(), "diagnostic");
        };
        _aiSettingsLogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _aiSettingsLogTimer.Tick += (_, _) =>
        {
            _aiSettingsLogTimer.Stop();
            AppendLog(AiSettingsLogSummary(), "diagnostic");
        };
        _overlaySettingsLogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _overlaySettingsLogTimer.Tick += (_, _) =>
        {
            _overlaySettingsLogTimer.Stop();
            AppendLog(OverlaySettingsLogSummary(), "diagnostic");
        };

        // Clôt (et recrédite) périodiquement l'intervalle en cours du vaisseau
        // actuellement suivi et le temps de jeu écoulé, sans attendre une
        // notification de sortie ni la fermeture de NovaVox — sinon une
        // session qui reste dans le même vaisseau (ou le jeu resté ouvert
        // sans interruption) jusqu'à la fermeture de NovaVox (ou un simple
        // crash du jeu) n'aurait jamais aucun temps crédité du tout. Perte
        // maximale en cas d'arrêt brutal : l'intervalle entre deux
        // déclenchements (voir Interval ci-dessous).
        _shipTimeFlushTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _shipTimeFlushTimer.Tick += (_, _) =>
        {
            FlushLiveStats();
        };
        _shipTimeFlushTimer.Start();

        Loaded += OnLoaded;
        Closing += OnClosing;
        SizeChanged += (_, _) => SaveWindowConfig();
        LocationChanged += (_, _) => SaveWindowConfig();

        _micLevelMonitor.LevelChanged += (_, rms) => Dispatcher.BeginInvoke(() => UpdateMicLevelMeter(rms));
        _micLevelMonitor.ErrorOccurred += (_, msg) => Dispatcher.BeginInvoke(() => AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.mic.levelMeterUnavailable"), msg), "warning"));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var bounds = _windowConfigStore.Load(VirtualScreenBounds());
        Width = bounds.Width;
        Height = bounds.Height;
        if (bounds.X is not null && bounds.Y is not null)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = bounds.X.Value;
            Top = bounds.Y.Value;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        _restoring = false;

        InitializeCommandsList();
        InitializeProfiles();
        BuildVirtualKeyboard();
        InitializeOverlay();
        InitializeOrb();
        InitializeKeyPressReading();
        LoadSettingsIntoControls();
        ApplyUiTranslations();
        InitializeVoiceOrchestrator();
        InitializeTelemetry();
        InitializeVoskCatalog();
        InitializePiperCatalog();
        InitializeGeminiChat();
        InitializeGameLog();
        RegisterLiveSchemaNameAliases();
        InitializeSchemas();
        InitializeStats();
        InitializeShipCheatSheets();
        LoadAppLogoImage();
        AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.app.started"), "info");
        InitializeThemeCombo(); // peut corriger _state.Ai.UiTheme (voir la méthode) : avant LoadPanelsBackgroundImage, qui en dépend
        ThemeManager.Apply(_state.Ai.UiTheme);
        LoadPanelsBackgroundImage();
        SyncTitleBarColor();

        var version = VersionUtil.GetAppVersion(Path.Combine(NovaVoxPaths.BaseDirectory, "patch_maj.txt"));
        VersionText.Text = $"NovaVox v{version}";
        FooterVersionButton.Content = $"v{version}";

        StartFirstLaunchSetupIfNeeded();
        _ = CheckForUpdateAtStartupAsync();
    }

    /// <summary>
    /// Un modèle Vosk ET le moteur Piper sont nécessaires pour utiliser
    /// NovaVox (reconnaissance + synthèse vocale) : si l'un des deux manque
    /// encore, ouvre directement les réglages (onglet Sons, déjà celui par
    /// défaut) avec un bandeau d'explication, et retire la possibilité de
    /// fermer ce recouvrement tant que les deux ne sont pas installés —
    /// pour ne pas laisser l'utilisateur découvrir cette étape par hasard.
    /// </summary>
    private void StartFirstLaunchSetupIfNeeded()
    {
        if (IsFirstLaunchSetupComplete()) return;

        _firstLaunchSetupActive = true;
        FirstLaunchBanner.Visibility = Visibility.Visible;
        CloseSettingsButton.Visibility = Visibility.Collapsed;
        SettingsOverlay.Visibility = Visibility.Visible;
        StartMicLevelMonitorIfIdle();
    }

    private bool IsFirstLaunchSetupComplete() =>
        _voskInstaller.IsModelFolderValid(_state.Audio.ModelPath) && _piperInstaller.IsEngineInstalled;

    /// <summary>À appeler après tout succès d'installation (modèle Vosk ou moteur Piper) : referme la configuration obligatoire du premier lancement dès que les deux prérequis sont réunis.</summary>
    private void MaybeCompleteFirstLaunchSetup()
    {
        if (!_firstLaunchSetupActive || !IsFirstLaunchSetupComplete()) return;

        _firstLaunchSetupActive = false;
        FirstLaunchBanner.Visibility = Visibility.Collapsed;
        CloseSettingsButton.Visibility = Visibility.Visible;
        SettingsOverlay.Visibility = Visibility.Collapsed;
        _micLevelMonitor.Stop();
        AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.app.initialSetupDone"), "success");
    }

    private void FooterVersionButton_Click(object sender, RoutedEventArgs e)
    {
        BuildPatchNotesContent();
        PatchNotesOverlay.Visibility = Visibility.Visible;
    }

    private void ClosePatchNotes_Click(object sender, RoutedEventArgs e) => PatchNotesOverlay.Visibility = Visibility.Collapsed;

    /// <summary>Port du rendu de renderPatchNotes (script.js) : un bloc par version (badge "vX.Y.Z" + "ACTUELLE" pour la plus récente), puces et sous-puces.</summary>
    private void BuildPatchNotesContent()
    {
        PatchNotesContent.Children.Clear();
        var patchNotesPath = Path.Combine(NovaVoxPaths.BaseDirectory, "patch_maj.txt");
        var versions = VersionUtil.ParsePatchNotes(VersionUtil.GetPatchNotes(patchNotesPath));

        if (versions.Count == 0)
        {
            PatchNotesContent.Children.Add(new TextBlock
            {
                Text = UiLocalization.T(_state.Ai.UiLanguage, "patchnotes.none"),
                Foreground = (Brush)FindResource("MutedBrush"),
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        for (var i = 0; i < versions.Count; i++)
        {
            var version = versions[i];
            var card = new Border
            {
                Background = (Brush)FindResource("PanelAltBrush"),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 12),
            };
            var content = new StackPanel();

            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(MakePatchNoteBadge($"v{version.Version}", (Brush)FindResource("AccentBrush")));
            if (i == 0)
            {
                var latestBadge = MakePatchNoteBadge(UiLocalization.T(_state.Ai.UiLanguage, "patchnotes.currentBadge"), (Brush)FindResource("SuccessBrush"));
                latestBadge.Margin = new Thickness(8, 0, 0, 0);
                header.Children.Add(latestBadge);
            }
            content.Children.Add(header);

            foreach (var item in version.Items)
            {
                content.Children.Add(MakePatchNoteLine(item.Text, "•", (Brush)FindResource("AccentBrush"), (Brush)FindResource("TextBrush"), new Thickness(0, 8, 0, 0), 13));
                foreach (var sub in item.Subs)
                    content.Children.Add(MakePatchNoteLine(sub, "◦", (Brush)FindResource("MutedBrush"), (Brush)FindResource("MutedBrush"), new Thickness(24, 4, 0, 0), 12));
            }

            card.Child = content;
            PatchNotesContent.Children.Add(card);
        }
    }

    private static Border MakePatchNoteBadge(string text, Brush foreground) => new()
    {
        Style = (Style)Application.Current.FindResource("CountBadgeStyle"),
        Child = new TextBlock { Text = text, Foreground = foreground, FontWeight = FontWeights.Bold, FontSize = 12 },
    };

    private static StackPanel MakePatchNoteLine(string text, string bullet, Brush bulletBrush, Brush textBrush, Thickness margin, double fontSize)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = margin };
        line.Children.Add(new TextBlock { Text = bullet, Foreground = bulletBrush, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top, FontSize = fontSize });
        line.Children.Add(new TextBlock { Text = text, Foreground = textBrush, TextWrapping = TextWrapping.Wrap, FontSize = fontSize, MaxWidth = 540 });
        return line;
    }

    /// <summary>Ouvre un lien (Discord, mail...) dans le navigateur/l'application par défaut du système plutôt que dans l'appli elle-même.</summary>
    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    // ------------------------------------------------------------ Commandes

    private void InitializeCommandsList()
    {
        foreach (var row in _state.Commands) HookRow(row);
        _state.Commands.CollectionChanged += (_, args) =>
        {
            if (args.NewItems is not null)
                foreach (VoiceCommandRow row in args.NewItems) HookRow(row);
            ScheduleCommandsSave();
            UpdateCommandCount();
            RefreshCommandsVisibility();
        };
        CommandsList.ItemsSource = _state.Commands;
        UpdateCommandCount();
        RefreshCommandsVisibility();
    }

    private void HookRow(VoiceCommandRow row) => row.PropertyChanged += (_, _) => ScheduleCommandsSave();

    private void UpdateCommandCount() => CommandCountText.Text = _state.Commands.Count(r => !r.IsTitle).ToString();

    private void CommandsSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        CommandsSearchPlaceholder.Visibility = CommandsSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshCommandsVisibility();
    }

    private void ToggleTitleCollapsed_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is null || !row.IsTitle) return;
        row.IsCollapsed = !row.IsCollapsed;
        RefreshCommandsVisibility();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, row.IsCollapsed ? "log.commands.groupCollapsed" : "log.commands.groupExpanded"), row.Phrase), "info");
    }

    /// <summary>
    /// Recalcule VoiceCommandRow.RowVisible pour chaque ligne — jamais
    /// _state.Commands lui-même (glisser-déposer/ordre intacts) : filtre
    /// texte (phrase/touche/synonymes, insensible casse+accents) et repli
    /// de groupe par titre (implicite : un titre "gouverne" les commandes
    /// jusqu'au titre suivant, il n'y a pas de hiérarchie dans le modèle).
    /// La recherche prend le pas sur le repli tant qu'elle est active : un
    /// groupe replié reste consultable via la recherche.
    /// </summary>
    private void RefreshCommandsVisibility()
    {
        var query = NormalizeForSearch(CommandsSearchBox.Text.Trim());
        if (query.Length == 0)
        {
            VoiceCommandRow? currentTitle = null;
            foreach (var row in _state.Commands)
            {
                if (row.IsTitle) { currentTitle = row; row.RowVisible = true; }
                else row.RowVisible = currentTitle is null || !currentTitle.IsCollapsed;
            }
            return;
        }

        // Premier passage : un titre reste visible s'il correspond
        // lui-même, ou si au moins une de ses commandes correspond.
        var titleHasMatch = new Dictionary<VoiceCommandRow, bool>();
        VoiceCommandRow? title = null;
        foreach (var row in _state.Commands)
        {
            if (row.IsTitle) { title = row; titleHasMatch[row] = RowMatchesSearch(row, query); }
            else if (title is not null && RowMatchesSearch(row, query)) titleHasMatch[title] = true;
        }

        title = null;
        foreach (var row in _state.Commands)
        {
            if (row.IsTitle) { title = row; row.RowVisible = titleHasMatch.TryGetValue(row, out var has) && has; }
            else row.RowVisible = RowMatchesSearch(row, query) || (title is not null && RowMatchesSearch(title, query));
        }
    }

    private static bool RowMatchesSearch(VoiceCommandRow row, string normalizedQuery)
    {
        if (NormalizeForSearch(row.Phrase).Contains(normalizedQuery, StringComparison.Ordinal)) return true;
        if (row.IsTitle) return false;
        if (NormalizeForSearch(row.Keys).Contains(normalizedQuery, StringComparison.Ordinal)) return true;
        foreach (var syn in row.Synonyms)
            if (NormalizeForSearch(syn).Contains(normalizedQuery, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>Minuscules + accents retirés, pour qu'une recherche tapée sans accents trouve quand même « Éjecter », etc.</summary>
    private static string NormalizeForSearch(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var formD = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var c in formD)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private void ScheduleCommandsSave()
    {
        _commandsSaveTimer.Stop();
        _commandsSaveTimer.Start();
    }

    // ---------------------------------------- Journalisation des réglages
    // Enveloppent _state.SaveXxx() : la sauvegarde elle-même reste
    // immédiate (comportement inchangé), seule la LIGNE DE JOURNAL est
    // temporisée (voir les 3 DispatcherTimer déclarés dans le
    // constructeur) pour ne pas spammer Log/ à chaque crantage d'un
    // curseur pendant un glisser.

    private void SaveAudioAndLog()
    {
        _state.SaveAudio();
        _audioSettingsLogTimer.Stop();
        _audioSettingsLogTimer.Start();
    }

    private void SaveAiAndLog()
    {
        _state.SaveAi();
        _aiSettingsLogTimer.Stop();
        _aiSettingsLogTimer.Start();
    }

    private void SaveOverlayAndLog()
    {
        _state.SaveOverlay();
        _overlaySettingsLogTimer.Stop();
        _overlaySettingsLogTimer.Start();
    }

    private string AudioSettingsLogSummary()
    {
        var a = _state.Audio;
        return "[Réglages] Audio : " +
            $"entrée={a.InputDevice ?? "défaut"} gain={a.MicGain:F2} porte={a.MicGate} " +
            $"mode_écoute={a.ListenMode} touche_écoute={a.ListenHotkey ?? "aucune"} touche_profil={a.ProfileCycleHotkey ?? "aucune"} " +
            $"clavier={a.KbLayout} aec={a.AecEnabled} sortie={a.OutputDevice ?? "défaut"} volume_tts={a.TtsVolume:F2} " +
            $"modèle_vosk={a.ModelPath ?? "aucun"}";
    }

    private string AiSettingsLogSummary()
    {
        var ai = _state.Ai;
        // Clé API Gemini jamais journalisée en clair (secret utilisateur) : seule sa présence l'est.
        return "[Réglages] IA : " +
            $"langue={ai.UiLanguage} thème={ai.UiTheme} voix_reconnue={ai.Voice ?? "aucune"} " +
            $"confirmer_commandes={ai.ConfirmCommands} délai_déclenchement={ai.TriggerCooldown:F1} " +
            $"pseudo={ai.UserName} voix_piper={ai.PiperVoice ?? "aucune"} vitesse_piper={ai.PiperLengthScale:F2} " +
            $"expressivité_piper={ai.PiperNoiseScale:F2} effet_radio={ai.RadioEffect} " +
            $"gamelog_actif={ai.GameLogEnabled} gamelog_annonce={ai.GameLogAnnounceEvents} pseudo_rsi={ai.GameLogPlayerHandle} " +
            $"gemini_actif={ai.GeminiEnabled} gemini_modèle={ai.GeminiModel} gemini_clé={(ai.GeminiApiKey.Length > 0 ? "définie" : "vide")} " +
            $"gemini_nom={ai.GeminiName} gemini_longueur_réponse={ai.GeminiResponseLength} " +
            $"gemini_contexte={(ai.GeminiCustomContext.Length > 0 ? $"défini ({ai.GeminiCustomContext.Length} car.)" : "vide")} " +
            $"télémétrie_active={ai.TelemetryEnabled} télémétrie_hôte={ai.TelemetryHost}:{ai.TelemetryPort} " +
            $"télémétrie_phrase={(ai.TelemetryPassphrase.Length > 0 ? "définie" : "vide")}";
    }

    private string OverlaySettingsLogSummary()
    {
        var o = _state.Overlay;
        var visibleRows = string.Join(",", o.VisibleRows.Where(kv => kv.Value).Select(kv => kv.Key));
        return "[Réglages] Overlay : " +
            $"activé={o.Enabled} position=({o.X?.ToString() ?? "?"},{o.Y?.ToString() ?? "?"}) " +
            $"couleur_fond={o.BgColor} opacité_fond={o.BgOpacity} couleur_texte={o.TextColor} opacité_texte={o.TextOpacity} " +
            $"lignes_visibles={visibleRows}";
    }

    private void AddCommand_Click(object sender, RoutedEventArgs e)
    {
        var lang = _state.Ai.UiLanguage;
        _state.Commands.Insert(0, new VoiceCommandRow { Phrase = UiLocalization.T(lang, "commands.row.defaultPhrase"), Keys = "n", Lang = lang });
        AppendLog(UiLocalization.T(lang, "log.commands.created"), "diagnostic");
    }

    private void AddTitle_Click(object sender, RoutedEventArgs e)
    {
        var lang = _state.Ai.UiLanguage;
        _state.Commands.Insert(0, new VoiceCommandRow { IsTitle = true, Phrase = UiLocalization.T(lang, "commands.row.defaultGroupTitle"), Lang = lang });
        AppendLog(UiLocalization.T(lang, "log.commands.titleCreated"), "diagnostic");
    }

    private static VoiceCommandRow? RowFromSender(object sender) =>
        (sender as FrameworkElement)?.DataContext as VoiceCommandRow;

    private void DeleteRow_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is null) return;
        _state.Commands.Remove(row);
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, row.IsTitle ? "log.commands.titleDeleted" : "log.commands.commandDeleted"), row.Phrase), "diagnostic");
    }

    private void SpeakCommand_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is null || string.IsNullOrWhiteSpace(row.Phrase)) return;
        EnsureTestTts();
        _testTts!.Speak(row.Phrase);
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.commands.testPhrase"), row.Phrase), "diagnostic");
    }

    private void ToggleSynonyms_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is not null) row.SynonymsExpanded = !row.SynonymsExpanded;
    }

    private void AddSynonym_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is null) return;
        var value = InputDialog.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "dialogs.synonymPrompt"), row.Phrase), lang: _state.Ai.UiLanguage);
        if (string.IsNullOrWhiteSpace(value)) return;
        var trimmed = value.Trim();
        if (row.Synonyms.Any(s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase))) return;
        row.Synonyms.Add(trimmed);
        row.SynonymsExpanded = true;
        ScheduleCommandsSave();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.commands.synonymAdded"), row.Phrase, trimmed), "diagnostic");
    }

    /// <summary>Tag résolu via RelativeSource AncestorType=ListBoxItem (voir DataTemplate imbriqué du XAML) : la commande parente, alors que le DataContext du bouton lui-même est le synonyme (une simple chaîne).</summary>
    private void EditSynonym_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: VoiceCommandRow row, DataContext: string current }) return;
        var idx = row.Synonyms.IndexOf(current);
        if (idx < 0) return;
        var updated = InputDialog.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "dialogs.editSynonymPrompt"), row.Phrase), current, lang: _state.Ai.UiLanguage);
        if (string.IsNullOrWhiteSpace(updated)) return;
        row.Synonyms[idx] = updated.Trim();
        ScheduleCommandsSave();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.commands.synonymEdited"), row.Phrase, current, updated.Trim()), "diagnostic");
    }

    private void DeleteSynonym_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: VoiceCommandRow row, DataContext: string current }) return;
        row.Synonyms.Remove(current);
        ScheduleCommandsSave();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.commands.synonymDeleted"), row.Phrase, current), "diagnostic");
    }

    // --------------------------------------- Réordonnancement par glisser

    private Point _dragStartPoint;
    private VoiceCommandRow? _dragCandidateRow;

    // Pendant un DragDrop.DoDragDrop, WPF ne défile plus la ListBox tout
    // seul (ni molette, ni défilement automatique) : impossible d'atteindre
    // une ligne hors de la zone visible en glissant. On simule donc un
    // défilement automatique quand le curseur reste près du bord haut/bas
    // pendant le survol, via un DispatcherTimer (molette normale hors
    // glisser reste inchangée, gérée nativement par le ScrollViewer interne).
    private const double DragAutoScrollEdge = 40;
    private const double DragAutoScrollStep = 18;
    private ScrollViewer? _dragScrollViewer;
    private DispatcherTimer? _dragScrollTimer;
    private int _dragScrollDirection;

    /// <summary>Aperçu semi-transparent de la ligne glissée, qui suit le curseur — même principe que le fantôme de l'overlay (OverlayWindow.ShowDragGhost), réutilisant directement sa fenêtre (OverlayDragGhostWindow), mais alimenté en position via DragWheelScrollHook plutôt qu'un MouseMove WPF normal (voir son commentaire : DoDragDrop n'en délivre plus pendant sa boucle modale).</summary>
    private OverlayDragGhostWindow? _commandDragGhost;

    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
        _dragCandidateRow = (sender as FrameworkElement)?.DataContext as VoiceCommandRow;
    }

    private void CommandsList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidateRow is null) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var row = _dragCandidateRow;
        _dragCandidateRow = null; // évite de redéclencher DoDragDrop tant que le glisser en cours n'est pas terminé
        _dragScrollViewer ??= FindVisualChild<ScrollViewer>(CommandsList);
        var scrollViewer = _dragScrollViewer;
        // ContainerFromItem plutôt que FindAncestor(e.OriginalSource) : garantit
        // le conteneur de LA ligne réellement saisie (row), sans dépendre d'où
        // exactement se trouve le curseur à cet instant précis du glisser.
        ShowCommandDragGhost(CommandsList.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem, PointToScreen(pos));
        using var dragHook = new DragWheelScrollHook(
            onWheelDelta: delta =>
            {
                // Même sens que le défilement standard d'un ScrollViewer : molette
                // vers l'avant (delta > 0) fait remonter le contenu.
                scrollViewer?.ScrollToVerticalOffset(scrollViewer.VerticalOffset - delta / 120.0 * DragAutoScrollStep);
            },
            onMouseMove: MoveCommandDragGhostTo);
        try
        {
            DragDrop.DoDragDrop(CommandsList, row, DragDropEffects.Move);
        }
        finally
        {
            CloseCommandDragGhost();
            StopDragAutoScroll();
        }
    }

    /// <summary>
    /// Instantané (RenderTargetBitmap) de la ligne au moment où le glisser
    /// commence — même technique que OverlayWindow.ShowDragGhost (celle qui
    /// a effectivement réglé le même souci de fantôme vide côté overlay,
    /// voir son commentaire) : rendre directement UNIQUEMENT l'élément
    /// (RenderTargetBitmap.Render(item)) donnait un instantané vide pour
    /// toute ligne sauf la toute première de la liste (même avec un
    /// Dispatcher.Invoke à DispatcherPriority.Render avant — insuffisant à
    /// lui seul, confirmé en conditions réelles) ; capturer la FENÊTRE
    /// ENTIÈRE (déjà pleinement composée, étant ce qui est RÉELLEMENT
    /// affiché à l'écran) puis RECADRER sur la ligne via TransformToAncestor
    /// est fiable dans tous les cas.
    /// Positionné tout de suite sur <paramref name="initialScreenPos"/>
    /// (calculée depuis l'évènement MouseMove WPF normal qui a déclenché ce
    /// glisser, avant que DoDragDrop ne coupe ces évènements) avant Show() :
    /// sans ça, la fenêtre apparaîtrait un instant à sa position par défaut
    /// (0,0) avant le premier rapport de position du crochet bas niveau.
    /// </summary>
    private void ShowCommandDragGhost(ListBoxItem? item, Point initialScreenPos)
    {
        if (item is null) return;

        var windowWidth = Math.Max(1.0, ActualWidth);
        var windowHeight = Math.Max(1.0, ActualHeight);
        var fullBitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(windowWidth), (int)Math.Ceiling(windowHeight), 96, 96, PixelFormats.Pbgra32);
        fullBitmap.Render(this);

        var topLeft = item.TransformToAncestor(this).Transform(new Point(0, 0));
        var x = Math.Clamp((int)Math.Round(topLeft.X), 0, fullBitmap.PixelWidth - 1);
        var y = Math.Clamp((int)Math.Round(topLeft.Y), 0, fullBitmap.PixelHeight - 1);
        var w = Math.Clamp((int)Math.Ceiling(item.ActualWidth), 1, fullBitmap.PixelWidth - x);
        var h = Math.Clamp((int)Math.Ceiling(item.ActualHeight), 1, fullBitmap.PixelHeight - y);
        var cropped = new CroppedBitmap(fullBitmap, new Int32Rect(x, y, w, h));

        _commandDragGhost = new OverlayDragGhostWindow();
        _commandDragGhost.SetImage(cropped);
        MoveCommandDragGhostTo((int)initialScreenPos.X, (int)initialScreenPos.Y);
        _commandDragGhost.Show();
    }

    /// <summary>
    /// <paramref name="screenX"/>/<paramref name="screenY"/> en pixels
    /// physiques (comme DragWheelScrollHook.onMouseMove/PointToScreen les
    /// fournissent déjà) — repositionne en pixels physiques D'ÉCRAN
    /// (SetWindowPos, voir OverlayDragGhostWindow.MoveToPhysical), PAS via
    /// Window.Left/Top (qui exigerait de deviner le DPI du moniteur sous le
    /// curseur) : décalait le fantôme dès que le glisser se déroulait sur
    /// un AUTRE moniteur que celui de MainWindow, à mise à l'échelle
    /// différente (signalé en conditions réelles : 125 % sur l'écran
    /// principal, 100 % sur le second).
    /// </summary>
    private void MoveCommandDragGhostTo(int screenX, int screenY)
    {
        _commandDragGhost?.MoveToPhysical(screenX + 18, screenY + 18);
    }

    private void CloseCommandDragGhost()
    {
        _commandDragGhost?.Close();
        _commandDragGhost = null;
    }

    private void CommandsList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => _dragCandidateRow = null;

    private void CommandsList_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(VoiceCommandRow)))
        {
            e.Effects = DragDropEffects.None;
            ClearDropIndicators();
            StopDragAutoScroll();
            e.Handled = true;
            return;
        }
        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        UpdateDragAutoScroll(e.GetPosition(CommandsList));

        var targetItem = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        ClearDropIndicators();
        if (targetItem?.DataContext is not VoiceCommandRow targetRow) return;

        // Ligne d'accent en haut/bas de la ligne survolée selon la moitié où
        // se trouve le curseur : seul visuel indiquant où la ligne glissée
        // atterrira, absent jusqu'ici (voir drag-over-top/bottom, script.js).
        if (e.GetPosition(targetItem).Y < targetItem.ActualHeight / 2) targetRow.IsDropTargetTop = true;
        else targetRow.IsDropTargetBottom = true;
    }

    private void CommandsList_DragLeave(object sender, DragEventArgs e)
    {
        ClearDropIndicators();
        StopDragAutoScroll();
    }

    /// <summary>Démarre/arrête/ajuste le défilement automatique selon la proximité du curseur avec le haut ou le bas de la liste visible.</summary>
    private void UpdateDragAutoScroll(Point posInList)
    {
        _dragScrollViewer ??= FindVisualChild<ScrollViewer>(CommandsList);
        var scrollViewer = _dragScrollViewer;
        if (scrollViewer is null) return;

        int direction;
        if (posInList.Y < DragAutoScrollEdge) direction = -1;
        else if (posInList.Y > CommandsList.ActualHeight - DragAutoScrollEdge) direction = 1;
        else direction = 0;

        if (direction == 0)
        {
            StopDragAutoScroll();
            return;
        }
        if (_dragScrollTimer is not null && _dragScrollDirection == direction) return;

        StopDragAutoScroll();
        _dragScrollDirection = direction;
        _dragScrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _dragScrollTimer.Tick += (_, _) =>
            scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset + _dragScrollDirection * DragAutoScrollStep);
        _dragScrollTimer.Start();
    }

    private void StopDragAutoScroll()
    {
        _dragScrollTimer?.Stop();
        _dragScrollTimer = null;
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            var nested = FindVisualChild<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    private void ClearDropIndicators()
    {
        foreach (var row in _state.Commands)
        {
            row.IsDropTargetTop = false;
            row.IsDropTargetBottom = false;
        }
    }

    private void CommandsList_Drop(object sender, DragEventArgs e)
    {
        ClearDropIndicators();
        StopDragAutoScroll();
        if (e.Data.GetData(typeof(VoiceCommandRow)) is not VoiceCommandRow draggedRow) return;
        var targetItem = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (targetItem?.DataContext is not VoiceCommandRow targetRow || ReferenceEquals(targetRow, draggedRow)) return;

        var fromIndex = _state.Commands.IndexOf(draggedRow);
        var toIndex = _state.Commands.IndexOf(targetRow);
        if (fromIndex < 0 || toIndex < 0) return;

        // insertIndex : position (dans la liste ACTUELLE, avant retrait de
        // l'élément glissé) où il doit atterrir — avant la ligne survolée si
        // le curseur est dans sa moitié haute, après sinon.
        var before = e.GetPosition(targetItem).Y < targetItem.ActualHeight / 2;
        var insertIndex = before ? toIndex : toIndex + 1;
        // ObservableCollection.Move retire d'abord l'élément (ce qui décale
        // tout ce qui suit fromIndex d'un cran), puis l'insère à newIndex
        // DANS la liste déjà réduite : compenser ce décalage si la cible
        // était après le point de départ.
        var newIndex = insertIndex > fromIndex ? insertIndex - 1 : insertIndex;
        if (newIndex == fromIndex) return;
        _state.Commands.Move(fromIndex, newIndex);
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    // ------------------------------------------------- Clavier interactif
    //
    // Port de la modale #keyboardModal (gui/index.html/script.js) :
    // sélection d'une combinaison clavier/souris pour la touche d'une
    // commande, par clic sur le clavier virtuel OU détection physique
    // ("Détecter"). kbState côté Python == (_kbModifiers, _kbMainKey) ici.

    private readonly HashSet<string> _kbModifiers = new();
    private string? _kbMainKey;
    private CancellationTokenSource? _kbCaptureCts;
    private CancellationTokenSource? _kbMouseCaptureCts;
    private Action<string, bool, int, double>? _kbOnConfirm;
    private readonly List<(string Value, bool IsModifier, Button Button)> _kbKeyButtons = new();

    private void BuildVirtualKeyboard()
    {
        BuildKeyboardRows(VirtualKeyboardLayout.MainRows, KbMainPanel);
        BuildKeyboardRows(VirtualKeyboardLayout.NavRows, KbNavPanel);
        BuildKeyboardRows(VirtualKeyboardLayout.NumpadRows, KbNumpadPanel);
        BuildKeyboardRow(VirtualKeyboardLayout.MouseRow, KbMousePanel);
        UpdateKbLayoutButtonHighlight();
        RefreshKeyboardHighlight();
    }

    private void BuildKeyboardRows(VirtualKey[][] rows, StackPanel container)
    {
        foreach (var row in rows)
        {
            var rowPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            BuildKeyboardRow(row, rowPanel);
            container.Children.Add(rowPanel);
        }
    }

    private void BuildKeyboardRow(IEnumerable<VirtualKey> row, StackPanel container)
    {
        foreach (var key in row)
        {
            if (key.Ghost)
            {
                container.Children.Add(new Border { Width = 34, Height = 30, Margin = new Thickness(2) });
                continue;
            }
            var width = key.Wider ? 96.0 : key.Wide ? 62.0 : key.Spacebar ? 150.0 : 34.0;
            var btn = new Button
            {
                Content = key.Label,
                Width = width,
                Height = 30,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                FontSize = 11,
            };
            var value = key.Value;
            var isModifier = key.IsModifier;
            btn.Click += (_, _) => OnVirtualKeyClick(value, isModifier);
            container.Children.Add(btn);
            _kbKeyButtons.Add((value, isModifier, btn));
        }
    }

    private void OnVirtualKeyClick(string value, bool isModifier)
    {
        if (isModifier)
        {
            if (!_kbModifiers.Remove(value)) _kbModifiers.Add(value);
        }
        else
        {
            _kbMainKey = _kbMainKey == value ? null : value;
        }
        RefreshKeyboardHighlight();
    }

    private string SelectedKbLayoutKey() =>
        _state.Audio.KbLayout is "azerty_fr" or "azerty_be" or "qwerty" ? _state.Audio.KbLayout : "azerty_fr";

    private void RefreshKeyboardHighlight()
    {
        var accent = (Brush)FindResource("AccentBrush");
        var panelAlt = (Brush)FindResource("PanelAltBrush");
        var bg = (Brush)FindResource("BgBrush");
        var text = (Brush)FindResource("TextBrush");

        foreach (var (value, isModifier, btn) in _kbKeyButtons)
        {
            var active = isModifier ? _kbModifiers.Contains(value) : _kbMainKey == value;
            btn.Background = active ? accent : panelAlt;
            btn.Foreground = active ? bg : text;
        }

        var layoutKey = SelectedKbLayoutKey();
        var parts = VirtualKeyboardLayout.ModifierOrder.Where(_kbModifiers.Contains).ToList();
        if (_kbMainKey is not null) parts.Add(_kbMainKey);
        KbSelectedValueText.Text = parts.Count > 0
            ? string.Join(" + ", parts.Select(p => VirtualKeyboardLayout.DisplayLabel(p, layoutKey)))
            : "—";
        KbConfirmButton.IsEnabled = parts.Count > 0;
    }

    private void RefreshKeyboardLabels()
    {
        var layoutKey = SelectedKbLayoutKey();
        foreach (var (value, _, btn) in _kbKeyButtons)
            btn.Content = VirtualKeyboardLayout.DisplayLabel(value, layoutKey);
    }

    private void UpdateKbLayoutButtonHighlight()
    {
        var layoutKey = SelectedKbLayoutKey();
        var accent = (Brush)FindResource("AccentBrush");
        var panelAlt = (Brush)FindResource("PanelAltBrush");
        var bg = (Brush)FindResource("BgBrush");
        var text = (Brush)FindResource("TextBrush");
        foreach (var (btn, tag) in new[] { (KbLayoutFrButton, "azerty_fr"), (KbLayoutBeButton, "azerty_be"), (KbLayoutQwertyButton, "qwerty") })
        {
            var active = tag == layoutKey;
            btn.Background = active ? accent : panelAlt;
            btn.Foreground = active ? bg : text;
        }
    }

    private void KbLayoutButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        _state.Audio.KbLayout = tag;
        SaveAudioAndLog();
        SelectComboItemByTag(KbLayoutCombo, tag);
        RefreshKeyboardLabels();
        UpdateKbLayoutButtonHighlight();
        RefreshKeyboardHighlight();
    }

    private void ParseKeysIntoState(string? value)
    {
        _kbModifiers.Clear();
        _kbMainKey = null;
        foreach (var part in (value ?? "").Split('+').Select(p => p.Trim().ToLowerInvariant()).Where(p => p.Length > 0))
        {
            if (VirtualKeyboardLayout.ModifierOrder.Contains(part)) _kbModifiers.Add(part);
            else _kbMainKey = part;
        }
    }

    private static int ParseIntOr(string text, int fallback) => int.TryParse(text, out var v) ? v : fallback;

    private static double ParseDoubleOr(string text, double fallback)
    {
        if (double.TryParse(text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.CurrentCulture, out var v)) return v;
        if (double.TryParse(text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v)) return v;
        return fallback;
    }

    /// <summary>Ouvre le clavier interactif pré-rempli avec la touche/les options actuelles d'une commande — équivalent de openKeyboard(cb, seedValue) côté Python pour ce cas d'usage précis.</summary>
    private void OpenKeyboardForCommand(VoiceCommandRow row)
    {
        _kbCaptureCts?.Cancel();
        _kbMouseCaptureCts?.Cancel();

        ParseKeysIntoState(row.Keys);

        KbHoldCheckbox.IsChecked = row.Hold;
        var repeatEnabled = row.RepeatCount > 1;
        KbRepeatCheckbox.IsChecked = repeatEnabled;
        KbRepeatFields.Visibility = repeatEnabled ? Visibility.Visible : Visibility.Collapsed;
        KbRepeatCountBox.Text = (repeatEnabled ? row.RepeatCount : 3).ToString();
        KbRepeatDelayBox.Text = row.RepeatDelay.ToString(System.Globalization.CultureInfo.CurrentCulture);

        _kbOnConfirm = (combo, hold, repeatCount, repeatDelay) =>
        {
            row.Keys = combo;
            row.Hold = hold;
            row.RepeatCount = repeatCount;
            row.RepeatDelay = repeatDelay;
            _state.SaveCommands();
            var lang = _state.Ai.UiLanguage;
            AppendLog(string.Format(UiLocalization.T(lang, "log.commands.keySet"), row.Phrase, combo) +
                (hold ? UiLocalization.T(lang, "log.commands.keySet.held") : "") +
                (repeatCount > 1 ? string.Format(UiLocalization.T(lang, "log.commands.keySet.repeated"), repeatCount, repeatDelay) : "") + ".", "diagnostic");
        };

        UpdateKbLayoutButtonHighlight();
        RefreshKeyboardHighlight();
        KeyboardOverlay.Visibility = Visibility.Visible;
    }

    private void CommandKeysButton_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is not null) OpenKeyboardForCommand(row);
    }

    // ----------------------------------- Étapes supplémentaires (ExtraStep)

    private void ToggleExtraSteps_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is not null) row.ExtraStepsExpanded = !row.ExtraStepsExpanded;
    }

    private void AddExtraStep_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is null) return;
        if (row.ExtraSteps.Count >= CommandStore.MaxCommandExtraSteps)
        {
            MessageBox.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.maxExtraSteps"), CommandStore.MaxCommandExtraSteps), "NovaVox");
            return;
        }
        OpenKeyboardForExtraStep(row, existingIndex: null);
    }

    private void EditExtraStep_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: VoiceCommandRow row, DataContext: ExtraStep step }) return;
        var idx = row.ExtraSteps.IndexOf(step);
        if (idx >= 0) OpenKeyboardForExtraStep(row, idx);
    }

    private void DeleteExtraStep_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: VoiceCommandRow row, DataContext: ExtraStep step }) return;
        row.ExtraSteps.Remove(step);
        ScheduleCommandsSave();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.commands.extraStepDeleted"), row.Phrase), "diagnostic");
    }

    /// <summary>
    /// Réutilise le clavier interactif de la touche principale (Hold/Répéter
    /// masqués : une étape n'a ni l'un ni l'autre, voir ExtraStep) pour
    /// choisir la ou les touches de l'étape, puis demande le délai avant
    /// qu'elle ne soit jouée via une simple boîte de dialogue (pas de champ
    /// dédié dans le clavier, pour rester une modification contenue).
    /// </summary>
    private void OpenKeyboardForExtraStep(VoiceCommandRow row, int? existingIndex)
    {
        _kbCaptureCts?.Cancel();
        _kbMouseCaptureCts?.Cancel();

        var existing = existingIndex is int existingIdx ? row.ExtraSteps[existingIdx] : null;
        ParseKeysIntoState(existing?.Keys ?? "");

        KbHoldCheckbox.IsChecked = false;
        KbRepeatCheckbox.IsChecked = false;
        KbRepeatFields.Visibility = Visibility.Collapsed;
        KbHoldCheckbox.Visibility = Visibility.Collapsed;
        KbRepeatSection.Visibility = Visibility.Collapsed;

        _kbOnConfirm = (combo, _, _, _) =>
        {
            var defaultDelay = existing?.DelayBefore ?? CommandStore.DefaultExtraStepDelay;
            var delayText = InputDialog.Show(this, UiLocalization.T(_state.Ai.UiLanguage, "dialogs.extraStepDelayPrompt"), defaultDelay.ToString(System.Globalization.CultureInfo.CurrentCulture), lang: _state.Ai.UiLanguage);
            var delay = delayText is null ? defaultDelay : Math.Max(0.0, ParseDoubleOr(delayText, defaultDelay));
            var step = new ExtraStep { Keys = combo, DelayBefore = delay };
            if (existingIndex is int idx) row.ExtraSteps[idx] = step; else row.ExtraSteps.Add(step);
            row.ExtraStepsExpanded = true;
            ScheduleCommandsSave();
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, existingIndex is null ? "log.commands.extraStepAdded" : "log.commands.extraStepEdited"), combo, delay, row.Phrase), "diagnostic");
        };

        UpdateKbLayoutButtonHighlight();
        RefreshKeyboardHighlight();
        KeyboardOverlay.Visibility = Visibility.Visible;
    }

    private void CloseKeyboard_Click(object sender, RoutedEventArgs e) => CloseKeyboardOverlay();

    private void KbCancel_Click(object sender, RoutedEventArgs e) => CloseKeyboardOverlay();

    private void CloseKeyboardOverlay()
    {
        _kbCaptureCts?.Cancel();
        _kbMouseCaptureCts?.Cancel();
        _kbOnConfirm = null;
        KeyboardOverlay.Visibility = Visibility.Collapsed;
        // Au cas où une étape supplémentaire (OpenKeyboardForExtraStep) les
        // avait masqués et que l'utilisateur a annulé au lieu de confirmer
        // (KbConfirm_Click ne passe pas par ici, voir sa propre restauration) :
        // la prochaine ouverture (touche principale d'une commande) doit les
        // retrouver visibles.
        KbHoldCheckbox.Visibility = Visibility.Visible;
        KbRepeatSection.Visibility = Visibility.Visible;
    }

    private void KbClear_Click(object sender, RoutedEventArgs e)
    {
        _kbModifiers.Clear();
        _kbMainKey = null;
        RefreshKeyboardHighlight();
    }

    private void KbConfirm_Click(object sender, RoutedEventArgs e)
    {
        var parts = VirtualKeyboardLayout.ModifierOrder.Where(_kbModifiers.Contains).ToList();
        if (_kbMainKey is not null) parts.Add(_kbMainKey);
        if (parts.Count == 0) return;
        var combo = string.Join("+", parts);

        var hold = KbHoldCheckbox.IsChecked == true;
        var repeatEnabled = KbRepeatCheckbox.IsChecked == true;
        var repeatCount = repeatEnabled ? Math.Max(2, ParseIntOr(KbRepeatCountBox.Text, 3)) : 1;
        var repeatDelay = Math.Max(0.0, ParseDoubleOr(KbRepeatDelayBox.Text, 0.1));

        var onConfirm = _kbOnConfirm;
        _kbCaptureCts?.Cancel();
        _kbMouseCaptureCts?.Cancel();
        _kbOnConfirm = null;
        KeyboardOverlay.Visibility = Visibility.Collapsed;
        // Restaure Hold/Répéter avant d'invoquer le callback (pas après) :
        // au cas où celui-ci rouvrirait immédiatement le clavier (pas le
        // cas actuellement, mais évite une dépendance à l'ordre).
        KbHoldCheckbox.Visibility = Visibility.Visible;
        KbRepeatSection.Visibility = Visibility.Visible;
        onConfirm?.Invoke(combo, hold, repeatCount, repeatDelay);
    }

    private void KbRepeatCheckbox_Changed(object sender, RoutedEventArgs e) =>
        KbRepeatFields.Visibility = KbRepeatCheckbox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Port de onKeyCapture/startKeyCapture (script.js), via HotkeyCapture.CaptureKeyComboAsync (détection physique clavier).</summary>
    private async void KbCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        if (_kbCaptureCts is not null)
        {
            _kbCaptureCts.Cancel();
            return;
        }
        _kbCaptureCts = new CancellationTokenSource();
        var lang = _state.Ai.UiLanguage;
        KbCaptureButton.Content = UiLocalization.T(lang, "kb.capture.capturing");
        try
        {
            var result = await HotkeyCapture.CaptureKeyComboAsync(_kbCaptureCts.Token);
            if (result.Ok && result.MainKey is not null)
            {
                _kbModifiers.Clear();
                foreach (var m in result.Modifiers ?? Array.Empty<string>()) _kbModifiers.Add(m);
                _kbMainKey = result.MainKey;
                RefreshKeyboardHighlight();
            }
            else if (result.Reason == CaptureFailureReason.Timeout)
            {
                AppendLog(UiLocalization.T(lang, "log.kb.noKeyDetected"), "warning");
            }
        }
        catch (OperationCanceledException)
        {
            // Annulé via le bouton recliqué : rien à faire.
        }
        finally
        {
            _kbCaptureCts = null;
            KbCaptureButton.Content = UiLocalization.T(lang, "kb.capture.idle");
        }
    }

    /// <summary>Port de capture_mouse_button/onCaptureMouseButton (app.py/script.js), via HotkeyCapture.CaptureMouseClickAsync.</summary>
    private async void KbMouseCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        if (_kbMouseCaptureCts is not null)
        {
            _kbMouseCaptureCts.Cancel();
            return;
        }
        _kbMouseCaptureCts = new CancellationTokenSource();
        var lang = _state.Ai.UiLanguage;
        KbMouseCaptureButton.Content = UiLocalization.T(lang, "kb.mouseCapture.capturing");
        try
        {
            var result = await HotkeyCapture.CaptureMouseClickAsync(_kbMouseCaptureCts.Token);
            if (result.Ok && result.KeyName is not null)
            {
                _kbMainKey = result.KeyName;
                RefreshKeyboardHighlight();
            }
            else if (result.Reason == CaptureFailureReason.Timeout)
            {
                AppendLog(UiLocalization.T(lang, "log.kb.noClickDetected"), "warning");
            }
        }
        catch (OperationCanceledException)
        {
            // Annulé via le bouton recliqué : rien à faire.
        }
        finally
        {
            _kbMouseCaptureCts = null;
            KbMouseCaptureButton.Content = UiLocalization.T(lang, "kb.mouseCapture.idle");
        }
    }

    // ------------------------------------------------------------- Profils

    private void InitializeProfiles()
    {
        ProfileCombo.ItemsSource = _state.Profiles;
        SelectActiveProfileInCombo();
    }

    private void SelectActiveProfileInCombo()
    {
        ProfileCombo.SelectionChanged -= ProfileCombo_SelectionChanged;
        var active = _state.Profiles.FirstOrDefault(p => p.Id == _state.CommandStore.ActiveProfileId);
        ProfileCombo.SelectedItem = active;
        ProfileCombo.SelectionChanged += ProfileCombo_SelectionChanged;
        _overlayWindow?.SetProfile(active?.Name);
        _overlayWindow?.SetProfileContext(active?.Id, _state.Profiles.Select(p => (p.Id, p.Name)).ToList());

        // Tout changement de profil passe par _state.SwitchProfile, qui
        // appelle ReloadProfiles (Profiles.Clear() puis Add()) — ce Clear()
        // réinitialise au passage la sélection affichée des 5 sélecteurs de
        // Réglages > 📡 Télémétrie > Changement de profil automatique (ils
        // partagent la même ObservableCollection comme ItemsSource), même si
        // leurs handlers ignorent maintenant ce null transitoire pour ne
        // plus écraser la config (voir TelemetryProfilePilotCombo_SelectionChanged
        // et consorts) : sans ce réaffichage, ils resteraient visuellement
        // vides après coup alors que la config, elle, reste correcte.
        LoadTelemetryProfileSwitchCombos();
    }

    private void ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not ProfileInfo profile) return;
        if (profile.Id == _state.CommandStore.ActiveProfileId) return;
        _state.SwitchProfile(profile.Id);
        CommandsList.ItemsSource = null;
        InitializeCommandsList();
        // SwitchProfile -> ReloadProfiles vide _state.Profiles et le
        // reremplit avec de nouvelles instances ProfileInfo : le
        // SelectedItem actuel (l'ancienne instance, cliquée par
        // l'utilisateur) ne fait donc plus partie de la collection, et
        // WPF le remet à null — d'où la case qui restait vide après un
        // changement de profil. Repointe explicitement vers la nouvelle
        // instance correspondante.
        SelectActiveProfileInCombo();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.profile.active"), profile.Name), "info");
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = InputDialog.Show(this, UiLocalization.T(_state.Ai.UiLanguage, "dialogs.newProfileNamePrompt"), UiLocalization.T(_state.Ai.UiLanguage, "dialogs.newProfileDefaultName"), lang: _state.Ai.UiLanguage);
        if (string.IsNullOrWhiteSpace(name)) return;
        var id = _state.CommandStore.NewProfileId();
        _state.CommandStore.WriteProfile(id, name.Trim(), new(), _state.GameMode.CurrentMode);
        _state.SwitchProfile(id);
        CommandsList.ItemsSource = null;
        InitializeCommandsList();
        SelectActiveProfileInCombo();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.profile.created"), name.Trim()), "success");
    }

    private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not ProfileInfo profile) return;
        var defaultName = string.Format(UiLocalization.T(_state.Ai.UiLanguage, "dialogs.duplicateProfileDefaultName"), profile.Name);
        var name = InputDialog.Show(this, UiLocalization.T(_state.Ai.UiLanguage, "dialogs.duplicateProfilePrompt"), defaultName, lang: _state.Ai.UiLanguage);
        if (string.IsNullOrWhiteSpace(name)) return;
        var (_, commands, gameMode) = _state.CommandStore.ReadProfile(profile.Id);
        var id = _state.CommandStore.NewProfileId();
        _state.CommandStore.WriteProfile(id, name.Trim(), commands, gameMode);
        _state.SwitchProfile(id);
        CommandsList.ItemsSource = null;
        InitializeCommandsList();
        SelectActiveProfileInCombo();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.profile.duplicated"), profile.Name, name.Trim()), "success");
    }

    private void RenameProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not ProfileInfo profile) return;
        var name = InputDialog.Show(this, UiLocalization.T(_state.Ai.UiLanguage, "dialogs.renameProfilePrompt"), profile.Name, lang: _state.Ai.UiLanguage);
        if (string.IsNullOrWhiteSpace(name)) return;
        var (_, commands, gameMode) = _state.CommandStore.ReadProfile(profile.Id);
        var oldName = profile.Name;
        _state.CommandStore.WriteProfile(profile.Id, name.Trim(), commands, gameMode);
        _state.ReloadProfiles();
        SelectActiveProfileInCombo();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.profile.renamed"), oldName, name.Trim()), "success");
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not ProfileInfo profile) return;
        if (_state.Profiles.Count <= 1)
        {
            MessageBox.Show(this, UiLocalization.T(_state.Ai.UiLanguage, "msgbox.cannotDeleteLastProfile"), "NovaVox");
            return;
        }
        if (MessageBox.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.deleteProfileConfirm"), profile.Name), "NovaVox", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;

        var wasActive = profile.Id == _state.CommandStore.ActiveProfileId;
        File.Delete(_state.CommandStore.ProfilePath(profile.Id));
        _state.ReloadProfiles();

        if (wasActive && _state.Profiles.Count > 0)
            _state.SwitchProfile(_state.Profiles[0].Id);

        CommandsList.ItemsSource = null;
        InitializeCommandsList();
        SelectActiveProfileInCombo();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.profile.deleted"), profile.Name), "success");
    }

    private static (int X, int Y, int W, int H)? VirtualScreenBounds()
    {
        try
        {
            return (
                (int)SystemParameters.VirtualScreenLeft,
                (int)SystemParameters.VirtualScreenTop,
                (int)SystemParameters.VirtualScreenWidth,
                (int)SystemParameters.VirtualScreenHeight);
        }
        catch (Exception ex)
        {
            AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Fenêtre] Lecture des dimensions de l'écran virtuel échouée ({ex.Message}).", "diagnostic");
            return null;
        }
    }

    private void SaveWindowConfig()
    {
        // Sauvegarde redondante à chaque redimensionnement/déplacement
        // plutôt que de dépendre uniquement de la fermeture (voir
        // _on_resized/_on_moved, app.py) : la dernière taille/position
        // connue reste sur le disque même si "Closing" ne se déclenche
        // pas de façon fiable. Ignorée pendant la restauration initiale
        // pour ne pas réécrire une valeur transitoire.
        if (_restoring || WindowState != WindowState.Normal) return;
        try
        {
            _windowConfigStore.Save((int)Width, (int)Height, (int)Left, (int)Top);
        }
        catch
        {
            // Confort seulement, jamais bloquant.
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        SaveWindowConfig();
        if (!IsQuitting)
        {
            // Icône tray présente : la croix masque la fenêtre au lieu de
            // fermer l'application (voir _on_closing, app.py).
            e.Cancel = true;
            Hide();
            return;
        }
        // Crédite le vaisseau en cours et le temps de jeu écoulé jusqu'à la fermeture, sans attendre le prochain tick de _shipTimeFlushTimer.
        FlushLiveStats();
        _voiceOrchestrator?.Dispose();
        _telemetryClient?.Dispose();
        _testTts?.Dispose();
        _micLevelMonitor.Dispose();
        _gameLogWatcher?.Dispose();
        _overlayWindow?.Close();
        _orbWindow?.Close();
        _keyPressListener.Dispose();
        _joystickReadTimer?.Stop();
    }

    // ------------------------------------------------------------ Réglages

    private string DefaultDeviceLabel => UiLocalization.T(_state.Ai.UiLanguage, "settings.sons.defaultDevice");

    private void LoadSettingsIntoControls()
    {
        _loadingSettings = true;
        try
        {
            var audio = _state.Audio;
            InputDeviceCombo.Items.Clear();
            InputDeviceCombo.Items.Add(DefaultDeviceLabel);
            for (int i = 0; i < WaveInEvent.DeviceCount; i++)
                InputDeviceCombo.Items.Add(WaveInEvent.GetCapabilities(i).ProductName);
            InputDeviceCombo.SelectedItem = audio.InputDevice ?? DefaultDeviceLabel;

            OutputDeviceCombo.Items.Clear();
            OutputDeviceCombo.Items.Add(DefaultDeviceLabel);
            foreach (var name in AudioDevices.ListOutputDeviceNames())
                OutputDeviceCombo.Items.Add(name);
            OutputDeviceCombo.SelectedItem = audio.OutputDevice ?? DefaultDeviceLabel;

            MicGainSlider.Value = audio.MicGain;
            MicGateSlider.Value = audio.MicGate;
            // La case ne montre jamais l'encodage brut "joy:{...}" (illisible) :
            // une touche joystick n'existe que via ListenHotkeyValueText / le
            // bouton "🕹 Bouton joystick" ci-dessous (voir listenHotkeyDisplayLabel, script.js).
            ListenHotkeyBox.Text = JoystickHotkeyCodec.Decode(audio.ListenHotkey) is null ? audio.ListenHotkey ?? "" : "";
            UpdateListenHotkeyDisplay();
            SelectRadioForTag(ListenAlwaysRadio, ListenToggleRadio, ListenPttRadio, audio.ListenMode);
            SelectComboItemByTag(KbLayoutCombo, audio.KbLayout);
            TtsVolumeSlider.Value = audio.TtsVolume;
            AecEnabledCheckbox.IsChecked = audio.AecEnabled;

            var ai = _state.Ai;
            GameModeCombo.SelectedIndex = _state.GameMode.CurrentMode == GameModeConfig.StarCitizen ? 0 : 1;
            GeminiEnabledCheckbox.IsChecked = ai.GeminiEnabled;
            GeminiWikiEnabledCheckbox.IsChecked = ai.GeminiWikiEnabled;
            GeminiApiKeyBox.Text = ai.GeminiApiKey;
            if (GeminiModelCombo.ItemsSource is null) GeminiModelCombo.ItemsSource = GeminiModels.AvailableModels;
            GeminiModelCombo.SelectedItem = GeminiModels.AvailableModels.FirstOrDefault(m => m.Id == ai.GeminiModel) ?? GeminiModels.AvailableModels[0];
            GeminiNameBox.Text = ai.GeminiName;
            UserNameBox.Text = ai.UserName;
            SelectComboItemByTag(GeminiResponseLengthCombo, ai.GeminiResponseLength);
            GeminiContextBox.Text = ai.GeminiCustomContext;
            ConfirmCommandsCheckbox.IsChecked = ai.ConfirmCommands;
            RadioEffectCheckbox.IsChecked = ai.RadioEffect;
            SelectComboItemByTag(FrenchNumberStyleCombo, ai.FrenchNumberStyle);
            PiperLengthScaleSlider.Value = ai.PiperLengthScale;
            PiperNoiseScaleSlider.Value = ai.PiperNoiseScale;

            GameLogEnabledCheckbox.IsChecked = ai.GameLogEnabled;
            GameLogAnnounceCheckbox.IsChecked = ai.GameLogAnnounceEvents;
            BuildAnnouncementCategoryCheckboxes();
            PlayerHandleBox.Text = ai.GameLogPlayerHandle;
            GameLogPathBox.Text = ai.GameLogCustomPath;
            GameLogBackupsPathBox.Text = ai.GameLogBackupsCustomPath;
            // Section "Avancé" repliée par défaut, sauf si un chemin y est déjà renseigné.
            GameLogAdvancedCheckbox.IsChecked = !string.IsNullOrWhiteSpace(ai.GameLogCustomPath) || !string.IsNullOrWhiteSpace(ai.GameLogBackupsCustomPath);

            var overlay = _state.Overlay;
            OverlayEnabledCheckbox.IsChecked = overlay.Enabled;
            LoadOrbSettings();
            OverlayBgColorBox.Text = overlay.BgColor;
            OverlayBgColorSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(overlay.BgColor)!);
            OverlayBgOpacitySlider.Value = overlay.BgOpacity;
            OverlayTextColorBox.Text = overlay.TextColor;
            OverlayTextColorSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(overlay.TextColor)!);
            OverlayTextOpacitySlider.Value = overlay.TextOpacity;
            OverlayScaleSlider.Value = overlay.Scale;
            OverlayBaseWidthSlider.Value = overlay.BaseWidth;
            ShipSheetOverlayVisibleCheckbox.IsChecked = overlay.VisibleRows.GetValueOrDefault("shipSheet", true);
            SelectComboItemByTag(UiLanguageCombo, ai.UiLanguage);
            ShowSystemLogCheckbox.IsChecked = ai.ShowSystemLog;
            ApplyShowSystemLog(ai.ShowSystemLog);

            AutolaunchCheckbox.IsChecked = NovaVox.App.Autolaunch.StarCitizenAutolaunch.IsEnabled();

            TelemetryEnabledCheckbox.IsChecked = ai.TelemetryEnabled;
            TelemetryPassphraseBox.Text = ai.TelemetryPassphrase;
            TelemetryHostBox.Text = ai.TelemetryHost;
            TelemetryPortBox.Text = ai.TelemetryPort.ToString(CultureInfo.InvariantCulture);
            // Section "Avancé" repliée par défaut, sauf si hôte/port diffèrent déjà des valeurs par défaut.
            TelemetryAdvancedCheckbox.IsChecked = ai.TelemetryHost != AiConfig.DefaultTelemetryHost || ai.TelemetryPort != AiConfig.DefaultTelemetryPort;
            TelemetryAnnounceMissionCheckbox.IsChecked = ai.TelemetryAnnounceMission;
            TelemetryAnnounceCrimeStatCheckbox.IsChecked = ai.TelemetryAnnounceCrimeStat;
            TelemetryAnnounceQuantumEtaCheckbox.IsChecked = ai.TelemetryAnnounceQuantumEta;
            TelemetryAnnounceQuantumHalfwayCheckbox.IsChecked = ai.TelemetryAnnounceQuantumHalfway;
            TelemetryAnnounceQuantumExitCountdownCheckbox.IsChecked = ai.TelemetryAnnounceQuantumExitCountdown;
            TelemetryQuantumExitCountdown10SecondsSlider.Value = ai.TelemetryQuantumExitCountdown10Seconds;
            TelemetryQuantumExitCountdown10PhraseBox.Text = EffectiveTelemetryQuantumExitCountdown10Phrase;
            TelemetryQuantumExitCountdown10LeadSlider.Value = ai.TelemetryQuantumExitCountdown10LeadSeconds;
            TelemetryQuantumExitCountdown10MinTripSlider.Value = ai.TelemetryQuantumExitCountdown10MinTripSeconds;
            TelemetryQuantumExitCountdown5SecondsSlider.Value = ai.TelemetryQuantumExitCountdown5Seconds;
            TelemetryQuantumExitCountdown5PhraseBox.Text = EffectiveTelemetryQuantumExitCountdown5Phrase;
            TelemetryQuantumExitCountdown5LeadSlider.Value = ai.TelemetryQuantumExitCountdown5LeadSeconds;
            TelemetryQuantumExitCountdown5MinTripSlider.Value = ai.TelemetryQuantumExitCountdown5MinTripSeconds;
            TelemetryAnnounceQuantumExitCheckbox.IsChecked = ai.TelemetryAnnounceQuantumExit;
            TelemetryAnnounceShieldCriticalCheckbox.IsChecked = ai.TelemetryAnnounceShieldCritical;
            TelemetryAnnounceMissileIncomingCheckbox.IsChecked = ai.TelemetryAnnounceMissileIncoming;
            TelemetryAnnounceHitCheckbox.IsChecked = ai.TelemetryAnnounceHit;
            TelemetryMissileIncomingPhraseBox.Text = EffectiveTelemetryMissileIncomingPhrase;
            TelemetryHitPhraseBox.Text = EffectiveTelemetryHitPhrase;
            TelemetryMissileIncomingSoundCheckbox.IsChecked = ai.TelemetryMissileIncomingSoundEnabled;
            TelemetryHitSoundCheckbox.IsChecked = ai.TelemetryHitSoundEnabled;
            TelemetryMissileIncomingSoundVolumeSlider.Value = ai.TelemetryMissileIncomingSoundVolume;
            TelemetryHitSoundVolumeSlider.Value = ai.TelemetryHitSoundVolume;
            TelemetryMissileIncomingCooldownSlider.Value = ai.TelemetryMissileIncomingAlertCooldownSeconds;
            TelemetryHitCooldownSlider.Value = ai.TelemetryHitAlertCooldownSeconds;
            LoadTelemetryAlertSoundsCombos();
            RefreshTelemetryCriticalAlertsPanel();
            TelemetryAutoSwitchProfileCheckbox.IsChecked = ai.TelemetryAutoSwitchProfile;
            LoadTelemetryProfileSwitchCombos();
            TelemetryDebugModeCheckbox.IsChecked = ai.TelemetryDebugMode;
        }
        finally
        {
            _loadingSettings = false;
        }
        UpdateMicGateMarker();
    }

    private static void SelectRadioForTag(RadioButton always, RadioButton toggle, RadioButton ptt, string mode)
    {
        switch (mode)
        {
            case "toggle_key": toggle.IsChecked = true; break;
            case "push_to_talk": ptt.IsChecked = true; break;
            default: always.IsChecked = true; break;
        }
    }

    private static void SelectComboItemByTag(ComboBox combo, string? tag)
    {
        foreach (var obj in combo.Items)
        {
            if (obj is ComboBoxItem item && (string)item.Tag == tag)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private void MicGainSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings) return;
        _state.Audio.MicGain = e.NewValue;
        SaveAudioAndLog();
    }

    private void MicGateSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateMicGateMarker(); // même pendant le chargement des réglages, pour refléter la valeur restaurée
        if (_loadingSettings) return;
        _state.Audio.MicGate = (int)e.NewValue;
        SaveAudioAndLog();
    }

    private void InputDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var selected = InputDeviceCombo.SelectedItem as string;
        _state.Audio.InputDevice = selected == DefaultDeviceLabel ? null : selected;
        SaveAudioAndLog();
        // Redémarre le mètre de niveau léger avec le nouveau périphérique
        // (sans effet si l'écoute complète tourne déjà : elle alimente
        // alors le mètre elle-même via VoiceOrchestrator.MicLevelChanged).
        StartMicLevelMonitorIfIdle();
    }

    private void MicLevelMeterTrack_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateMicGateMarker();

    /// <summary>Reflète en direct le niveau capté sur la piste du mètre — appelé depuis MicLevelMonitor (réglages ouverts, écoute complète arrêtée) ou VoiceOrchestrator.MicLevelChanged (écoute complète active).</summary>
    private void UpdateMicLevelMeter(long rms)
    {
        var pct = Math.Clamp(rms / (double)MicGateMax, 0.0, 1.0);
        MicLevelFillBar.Width = MicLevelMeterTrack.ActualWidth * pct;
    }

    /// <summary>Repositionne le repère rouge du seuil de sensibilité sur la piste du mètre et met à jour l'étiquette numérique.</summary>
    private void UpdateMicGateMarker()
    {
        var pct = Math.Clamp(MicGateSlider.Value / MicGateMax, 0.0, 1.0);
        MicGateMarkerLine.Margin = new Thickness(MicLevelMeterTrack.ActualWidth * pct, 0, 0, 0);
        MicGateValueText.Text = MicGateSlider.Value > 0
            ? ((int)MicGateSlider.Value).ToString()
            : UiLocalization.T(_state.Ai.UiLanguage, "settings.sons.mic.gateDisabled");
    }

    /// <summary>
    /// Démarre le mètre de niveau léger (MicLevelMonitor) tant que les
    /// réglages sont ouverts ET que l'écoute complète ne tourne pas déjà
    /// (elle alimente alors le même mètre via VoiceOrchestrator.MicLevelChanged
    /// — les deux ne doivent jamais capter le micro en même temps).
    /// </summary>
    private void StartMicLevelMonitorIfIdle()
    {
        if (SettingsOverlay.Visibility != Visibility.Visible) return;
        if (_voiceOrchestrator?.IsListening == true) return;
        var deviceNumber = AudioDevices.ResolveInputDeviceNumber(_state.Audio.InputDevice);
        _micLevelMonitor.Start(deviceNumber);
    }

    private void OutputDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        var selected = OutputDeviceCombo.SelectedItem as string;
        _state.Audio.OutputDevice = selected == DefaultDeviceLabel ? null : selected;
        SaveAudioAndLog();
        ApplyLiveVoiceSettings();
    }

    private void ListenMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        if (sender is RadioButton { Tag: string tag })
        {
            _state.Audio.ListenMode = tag;
            SaveAudioAndLog();
            _voiceOrchestrator?.UpdateListenHotkeySettings();
        }
    }

    private void ListenHotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var value = ListenHotkeyBox.Text.Trim();
        // Vider la case ne doit jamais effacer une touche déjà réglée (ex. un
        // bouton joystick capturé, que cette case ne montre pas) : le seul
        // moyen d'effacer est le bouton "Effacer" (voir onClearListenHotkey, script.js).
        if (value.Length == 0) return;
        _state.Audio.ListenHotkey = value.ToLowerInvariant();
        SaveAudioAndLog();
        UpdateListenHotkeyDisplay();
        _voiceOrchestrator?.UpdateListenHotkeySettings();
    }

    private void UpdateListenHotkeyDisplay()
    {
        var lang = _state.Ai.UiLanguage;
        var hotkey = _state.Audio.ListenHotkey;
        if (string.IsNullOrEmpty(hotkey)) { ListenHotkeyValueText.Text = UiLocalization.T(lang, "settings.sons.hotkey.none"); return; }
        var joyInfo = JoystickHotkeyCodec.Decode(hotkey);
        ListenHotkeyValueText.Text = joyInfo is not null
            ? string.Format(UiLocalization.T(lang, "settings.sons.hotkey.joystickButtonFormat"), joyInfo.Button)
            : hotkey;
    }

    private void ClearListenHotkey_Click(object sender, RoutedEventArgs e)
    {
        _state.Audio.ListenHotkey = null;
        SaveAudioAndLog();
        ListenHotkeyBox.Text = "";
        UpdateListenHotkeyDisplay();
        _voiceOrchestrator?.UpdateListenHotkeySettings();
        AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.hotkey.cleared"), "info");
    }

    private CancellationTokenSource? _joystickCaptureCts;

    /// <summary>Port de capture_joystick_button/onCaptureJoystick (app.py/script.js) : capture le prochain bouton pressé sur une manette (VirPil et autres périphériques DirectInput compris).</summary>
    private async void CaptureJoystickButton_Click(object sender, RoutedEventArgs e)
    {
        if (_joystickCaptureCts is not null)
        {
            _joystickCaptureCts.Cancel();
            return;
        }
        if (_voiceOrchestrator is null) return;

        _joystickCaptureCts = new CancellationTokenSource();
        CaptureJoystickButton.Content = UiLocalization.T(_state.Ai.UiLanguage, "settings.sons.hotkey.joystickCapturing");
        AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.hotkey.pressJoystickButton"), "info");
        try
        {
            CaptureResult result;
            try
            {
                result = await _voiceOrchestrator.CaptureJoystickButtonAsync(_joystickCaptureCts.Token);
            }
            catch (OperationCanceledException)
            {
                // Task.Delay observe l'annulation immédiatement (avant la
                // prochaine vérification en tête de boucle côté HotkeyCapture) :
                // à traiter comme un résultat "annulé" normal, pas une erreur.
                result = new CaptureResult(false, Reason: CaptureFailureReason.Cancelled);
            }
            if (result.Ok && result.JoystickHotkey is not null)
            {
                _state.Audio.ListenHotkey = result.JoystickHotkey;
                SaveAudioAndLog();
                UpdateListenHotkeyDisplay();
                _voiceOrchestrator?.UpdateListenHotkeySettings();
                AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.hotkey.set"), ListenHotkeyValueText.Text), "success");
            }
            else
            {
                var message = UiLocalization.T(_state.Ai.UiLanguage, result.Reason switch
                {
                    CaptureFailureReason.NoDevice => "log.joystick.noDevice",
                    CaptureFailureReason.Timeout => "log.joystick.noButtonDetected",
                    CaptureFailureReason.Cancelled => "log.joystick.cancelled",
                    _ => "log.joystick.captureError",
                });
                AppendLog(message, result.Reason == CaptureFailureReason.Cancelled ? "info" : "error");
            }
        }
        finally
        {
            _joystickCaptureCts = null;
            CaptureJoystickButton.Content = UiLocalization.T(_state.Ai.UiLanguage, "settings.sons.hotkey.joystickButton");
        }
    }

    private void KbLayoutCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (KbLayoutCombo.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            _state.Audio.KbLayout = tag;
            SaveAudioAndLog();
            RefreshKeyboardLabels();
            UpdateKbLayoutButtonHighlight();
            RefreshKeyboardHighlight();
        }
    }

    private void TtsVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings) return;
        _state.Audio.TtsVolume = e.NewValue;
        SaveAudioAndLog();
        ApplyLiveVoiceSettings();
    }

    private void AecEnabledCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Audio.AecEnabled = AecEnabledCheckbox.IsChecked ?? false;
        SaveAudioAndLog();
    }

    private void GeminiEnabledCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GeminiEnabled = GeminiEnabledCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void GeminiWikiEnabledCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GeminiWikiEnabled = GeminiWikiEnabledCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void GeminiApiKeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GeminiApiKey = GeminiApiKeyBox.Text.Trim();
        SaveAiAndLog();
    }

    private void GeminiModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GeminiModelCombo.SelectedItem is not GeminiModelInfo model) return;
        GeminiModelDescText.Text = model.Description;
        if (_loadingSettings) return;
        _state.Ai.GeminiModel = model.Id;
        SaveAiAndLog();
    }

    private void GeminiNameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var value = GeminiNameBox.Text.Trim();
        _state.Ai.GeminiName = value.Length == 0 ? AiConfig.DefaultGeminiName : value;
        SaveAiAndLog();
        RefreshGeminiAssistantLabel();
    }

    /// <summary>Prénom transmis dans le prompt système de Gemini (GeminiPrompt.BuildSystemPrompt) — voir AiConfig.UserName. Vide = pas de mention dans le prompt.</summary>
    private void UserNameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.UserName = UserNameBox.Text.Trim();
        SaveAiAndLog();
    }

    private void GeminiResponseLengthCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (GeminiResponseLengthCombo.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            _state.Ai.GeminiResponseLength = tag;
            SaveAiAndLog();
        }
    }

    private void GeminiContextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GeminiCustomContext = GeminiContextBox.Text;
        SaveAiAndLog();
    }

    private void ConfirmCommandsCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.ConfirmCommands = ConfirmCommandsCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void ShowSystemLogCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var show = ShowSystemLogCheckbox.IsChecked ?? false;
        _state.Ai.ShowSystemLog = show;
        SaveAiAndLog();
        ApplyShowSystemLog(show);
    }

    /// <summary>
    /// Affiche/masque la carte JOURNAL SYSTÈME (colonne droite) et sa
    /// colonne de grille — MinWidth doit aussi être remis à 0, sinon la
    /// colonne réserve encore sa largeur minimale même à Width=0.
    /// COMMANDES récupère alors tout l'espace libéré (seule colonne * restante).
    /// </summary>
    private void ApplyShowSystemLog(bool show)
    {
        JournalColumnPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        JournalGapColumn.Width = show ? new GridLength(16) : new GridLength(0);
        JournalColumn.Width = show ? new GridLength(2, GridUnitType.Star) : new GridLength(0);
        JournalColumn.MinWidth = show ? 190 : 0;
    }

    private void RadioEffectCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.RadioEffect = RadioEffectCheckbox.IsChecked ?? false;
        SaveAiAndLog();
        ApplyLiveVoiceSettings();
    }

    private void FrenchNumberStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (FrenchNumberStyleCombo.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            _state.Ai.FrenchNumberStyle = tag;
            SaveAiAndLog();
            ApplyLiveVoiceSettings();
        }
    }

    private void PiperLengthScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings) return;
        _state.Ai.PiperLengthScale = e.NewValue;
        SaveAiAndLog();
        ApplyLiveVoiceSettings();
    }

    private void PiperNoiseScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings) return;
        _state.Ai.PiperNoiseScale = e.NewValue;
        SaveAiAndLog();
        ApplyLiveVoiceSettings();
    }

    private void GameLogEnabledCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GameLogEnabled = GameLogEnabledCheckbox.IsChecked ?? false;
        SaveAiAndLog();
        if (_state.Ai.GameLogEnabled) StartGameLogWatcher(); else StopGameLogWatcher();
        RefreshGameLogStatus();
    }

    /// <summary>
    /// Mode de jeu (en-tête, à côté de "Assistant Gemini") : bascule d'un
    /// coup tout ce qui n'a de sens que pour Star Citizen — touche
    /// d'activation vocale, transparence de l'overlay, Game.log, wiki
    /// Gemini, thème de couleurs, ligne Zone de l'overlay, image de fond,
    /// ET le profil de commandes actif (celui mémorisé la dernière fois
    /// que ce mode était sélectionné, voir AppState.SwitchGameMode).
    /// "Autre jeu" masque aussi le point d'entrée Game.log (bouton
    /// d'en-tête + onglet Réglages) et la case wiki Gemini, qui n'ont plus
    /// lieu d'être affichés.
    /// </summary>
    private void GameModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (GameModeCombo.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        var starCitizen = tag == "sc";

        _state.SwitchGameMode(starCitizen ? GameModeConfig.StarCitizen : GameModeConfig.Other);

        if (_state.Ai.GameLogEnabled) StartGameLogWatcher(); else StopGameLogWatcher();
        RefreshGameLogStatus();
        RefreshGameSpecificButtonsVisibility();
        _overlayWindow?.LoadFromConfig();
        _voiceOrchestrator?.UpdateListenHotkeySettings();
        ThemeManager.Apply(_state.Ai.UiTheme);
        // InitializeThemeCombo (pas juste SelectThemeComboItem) : les thèmes
        // proposés dépendent du mode de jeu (ThemeManager.AvailableThemesFor),
        // donc la LISTE elle-même doit être reconstruite ici, pas seulement
        // la sélection — et elle corrige au passage le thème enregistré s'il
        // n'est plus valide pour le nouveau mode. LoadPanelsBackgroundImage
        // doit donc venir APRÈS (le fond dépend du thème final, potentiellement
        // corrigé par InitializeThemeCombo).
        InitializeThemeCombo();
        LoadPanelsBackgroundImage();
        SyncTitleBarColor();

        // Le profil de commandes actif a pu changer (SwitchGameMode) : la
        // liste elle-même, son sélecteur et Réglages doivent tous refléter
        // le nouvel état — même séquence que ProfileCombo_SelectionChanged.
        CommandsList.ItemsSource = null;
        InitializeCommandsList();
        SelectActiveProfileInCombo();
        LoadSettingsIntoControls();
        ApplyUiTranslations();
        InitializeVoskCatalog();
        InitializePiperCatalog();

        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gameMode.changed"), starCitizen ? "Star Citizen" : UiLocalization.T(_state.Ai.UiLanguage, "settings.general.gameMode.other")), "info");
    }

    private void BuildAnnouncementCategoryCheckboxes()
    {
        AnnouncementCategoriesPanel.Children.Clear();
        foreach (var (id, label) in AnnouncementCategories.All)
        {
            var checkbox = new CheckBox { Content = label, Tag = id, Margin = new Thickness(0, 4, 0, 0), IsChecked = !_state.Ai.MutedAnnouncementCategories.Contains(id) };
            checkbox.Click += AnnouncementCategoryCheckbox_Click;
            AnnouncementCategoriesPanel.Children.Add(checkbox);
        }
    }

    private void AnnouncementCategoryCheckbox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: string id } checkbox) return;
        if (checkbox.IsChecked == true) _state.Ai.MutedAnnouncementCategories.Remove(id);
        else _state.Ai.MutedAnnouncementCategories.Add(id);
        SaveAiAndLog();
    }

    private void GameLogAnnounceCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GameLogAnnounceEvents = GameLogAnnounceCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void PlayerHandleBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GameLogPlayerHandle = PlayerHandleBox.Text.Trim();
        SaveAiAndLog();
    }

    /// <summary>
    /// Chemin manuel vers Game.log (Réglages > 🛰 Game.log) : GameLogPaths.FindGameLogPath
    /// ne teste que les emplacements d'installation standards sur chaque
    /// disque — insuffisant pour une installation Star Citizen dans un
    /// dossier personnalisé. Prioritaire sur la détection automatique dès
    /// que renseigné (voir StartGameLogWatcher), vide = comportement
    /// inchangé.
    /// </summary>
    private void GameLogPathBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GameLogCustomPath = GameLogPathBox.Text.Trim();
        SaveAiAndLog();
        RegisterLiveSchemaNameAliases(); // nouvelle installation -> peut-être un global.ini différent
        // La surveillance déjà démarrée ne reprend pas le nouveau chemin
        // toute seule (elle tourne dans son propre fil) : on la relance si
        // elle était active, comme un changement de pseudo RSI le ferait
        // implicitement au prochain redémarrage sinon.
        if (_state.Ai.GameLogEnabled)
        {
            StopGameLogWatcher();
            StartGameLogWatcher();
        }
    }

    private void GameLogPathBrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiLocalization.T(_state.Ai.UiLanguage, "filedialog.selectGameLog"),
            Filter = UiLocalization.T(_state.Ai.UiLanguage, "filedialog.gameLogFilter"),
        };
        if (dialog.ShowDialog(this) != true) return;

        GameLogPathBox.Text = dialog.FileName;
        _state.Ai.GameLogCustomPath = dialog.FileName;
        SaveAiAndLog();
        RegisterLiveSchemaNameAliases(); // nouvelle installation -> peut-être un global.ini différent
        if (_state.Ai.GameLogEnabled)
        {
            StopGameLogWatcher();
            StartGameLogWatcher();
        }
    }

    /// <summary>
    /// Dossier logbackups manuel (Réglages > 🛰 Game.log) :
    /// GameLogBackups.FindBackupsFolder ne cherche qu'un dossier
    /// "logbackups" voisin du Game.log — insuffisant si les archives ont
    /// été déplacées/copiées ailleurs (ex. autre disque). Prioritaire sur
    /// la détection automatique dès que renseigné (voir
    /// ScanSchemaBackups_Click/GameLogBackups.ResolveBackupsFolder), vide =
    /// comportement inchangé.
    /// </summary>
    private void GameLogBackupsPathBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.GameLogBackupsCustomPath = GameLogBackupsPathBox.Text.Trim();
        SaveAiAndLog();
    }

    private void GameLogBackupsPathBrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = UiLocalization.T(_state.Ai.UiLanguage, "filedialog.selectLogBackupsFolder"),
        };
        if (dialog.ShowDialog(this) != true) return;

        GameLogBackupsPathBox.Text = dialog.FolderName;
        _state.Ai.GameLogBackupsCustomPath = dialog.FolderName;
        SaveAiAndLog();
    }

    private void UiLanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (UiLanguageCombo.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            _state.Ai.UiLanguage = tag;
            SaveAiAndLog();
            ApplyUiTranslations();
            // Les modèles Vosk et voix Piper proposés/téléchargeables sont liés à
            // la langue de l'interface (VoskModelCatalog.ModelsForLanguage,
            // PiperVoiceCatalog.VoicesForLanguage) : sans ce rafraîchissement,
            // les deux listes restaient celles de l'ancienne langue jusqu'au
            // prochain redémarrage de l'appli.
            InitializeVoskCatalog();
            InitializePiperCatalog();
            // Les descriptions déjà affichées dans 📐 Schémas restent dans
            // l'ancienne langue sinon (SchemaDatabase.Find ne re-traduit que lors
            // de la prochaine détection/ajout) — reconstruit chaque ligne pour
            // refléter tout de suite la nouvelle langue.
            for (var i = 0; i < _schemaRows.Count; i++)
                _schemaRows[i] = SchemaRowVm.Create(_schemaRows[i].Name, _state.Ai.UiLanguage, _schemaRows[i].IsNew);
            // Chaque ligne remplacée ci-dessus repart de RowVisible=true (nouvelle
            // instance) : réapplique le filtre de recherche actif pour ne pas
            // réafficher des schémas qu'une recherche en cours masquait.
            RefreshSchemasSearchVisibility();
        }
    }

    /// <summary>
    /// Applique la traduction (UiLocalization) à tous les éléments d'interface
    /// couverts par la localisation .NET (voir UiLocalization pour la liste) :
    /// appelée à l'initialisation (OnLoaded) et à chaque changement de langue.
    /// Couvre désormais aussi l'onglet Réglages > 🔊 Sons en entier. Ne touche
    /// toujours pas au texte des lignes de commandes ni au contenu des
    /// panneaux Gemini/Game.log (onglets), ni aux messages du journal
    /// système — non couverts pour l'instant, à étendre progressivement.
    /// </summary>
    /// <summary>Langue de l'interface — exposée pour TrayIconService (App.xaml.cs), construit avant que cette fenêtre ne soit affichée.</summary>
    public string UiLanguage => _state.Ai.UiLanguage;

    private void ApplyUiTranslations()
    {
        var lang = _state.Ai.UiLanguage;
        string T(string key) => UiLocalization.T(lang, key);

        // Sans ça, les contrôles WPF natifs qui tirent leur propre texte des
        // ressources .NET (ex. le filigrane "Select a date"/"Sélectionner une
        // date" du DatePicker, les boutons standards d'un MessageBox) suivent
        // la langue du système Windows plutôt que celle choisie ici.
        var culture = UiLocalization.CultureFor(lang);
        System.Threading.Thread.CurrentThread.CurrentUICulture = culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;

        (Application.Current as App)?.SetTrayLanguage(lang);
        if (_testTts is not null) _testTts.Lang = lang;

        TopbarSubtitleText.Text = T("topbar.subtitle");
        RefreshGeminiAssistantLabel();
        SetHeaderButtonLabel(GameLogHeaderButton, T("topbar.gamelog"));
        SetHeaderButtonLabel(ShipCheatSheetHeaderButton, T("topbar.ships"));
        SetHeaderButtonLabel(SchemasHeaderButton, T("topbar.schemas"));
        SetHeaderButtonLabel(StatsHeaderButton, T("topbar.stats"));
        PenetrationHeaderButton.Content = _headerButtonsCompact ? "🎯" : T("topbar.penetration");
        PenetrationHeaderButton.ToolTip = T("topbar.penetration.tooltip");
        SettingsButton.ToolTip = T("topbar.settings");
        ThemeCombo.ToolTip = T("topbar.theme");
        InitializeThemeCombo(); // réaffiche les libellés de thème (ThemeManager.AvailableThemes) dans la nouvelle langue
        SettingsTitleText.Text = T("settings.title");
        SonsSettingsTab.Header = T("settings.tab.sons");
        VoiceSettingsTab.Header = T("settings.tab.voice");
        GeminiSettingsTab.Header = T("settings.tab.gemini");
        GameLogSettingsTab.Header = T("settings.tab.gamelog");
        UiLanguageLabelText.Text = T("settings.language.label");
        VoskModelLabelText.Text = T("settings.model.label");
        ShowSystemLogCheckbox.Content = T("settings.showlog");
        GameModeLabelText.Text = T("settings.gameMode.label");
        ThemeLabelText.Text = T("topbar.theme");
        KbCancelButton.Content = T("kb.cancel");
        KbConfirmButton.Content = T("kb.confirm");

        ListenToggleButton.Content = T(_voiceOrchestrator?.IsListening == true ? "engage.stop" : "engage.start");
        RefreshListenStatusText(); // relit _listenIndicatorState (pas l'état visuel de l'anneau) dans la nouvelle langue

        // Onglet 🔊 Sons.
        BrowseModelButton.Content = T("settings.sons.browseFolder");
        ModelPathText.Text = string.IsNullOrEmpty(_state.Audio.ModelPath)
            ? T("settings.sons.noModelSelected")
            : _state.Audio.ModelPath;
        if (InputDeviceCombo.Items.Count > 0 && InputDeviceCombo.Items[0] is string)
        {
            var wasDefaultIn = InputDeviceCombo.SelectedIndex == 0;
            InputDeviceCombo.Items[0] = DefaultDeviceLabel;
            if (wasDefaultIn) InputDeviceCombo.SelectedIndex = 0;
        }
        if (OutputDeviceCombo.Items.Count > 0 && OutputDeviceCombo.Items[0] is string)
        {
            var wasDefaultOut = OutputDeviceCombo.SelectedIndex == 0;
            OutputDeviceCombo.Items[0] = DefaultDeviceLabel;
            if (wasDefaultOut) OutputDeviceCombo.SelectedIndex = 0;
        }
        MicSectionLabelText.Text = T("settings.sons.mic.label");
        MicGainLabelText.Text = T("settings.sons.mic.gain");
        MicGateLabelText.Text = T("settings.sons.mic.gateThreshold");
        MicGateHintText.Text = T("settings.sons.mic.gateHint");
        UpdateMicGateMarker(); // réévalue "Désactivé"/valeur numérique dans la nouvelle langue
        ListenModeLabelText.Text = T("settings.sons.listenMode.label");
        ListenAlwaysRadio.Content = T("settings.sons.listenMode.always");
        ListenToggleRadio.Content = T("settings.sons.listenMode.toggle");
        ListenPttRadio.Content = T("settings.sons.listenMode.ptt");
        ListenHotkeyLabelText.Text = T("settings.sons.hotkey.label");
        CaptureJoystickButton.Content = T("settings.sons.hotkey.joystickButton");
        ClearListenHotkeyButton.Content = T("settings.sons.hotkey.clear");
        ListenHotkeyKeyboardHintText.Text = T("settings.sons.hotkey.keyboardHint");
        UpdateListenHotkeyDisplay(); // réévalue "Non définie"/touche dans la nouvelle langue
        KbLayoutLabelText.Text = T("settings.sons.kbLayout.label");
        VoiceOutputSectionLabelText.Text = T("settings.sons.voice.label");
        OutputDeviceLabelText.Text = T("settings.sons.voice.outputDevice");
        TtsVolumeLabelText.Text = T("settings.sons.voice.volume");
        NumberStyleLabelText.Text = T("settings.sons.voice.numberStyle");
        AecEnabledCheckbox.Content = T("settings.sons.voice.aec");
        foreach (var row in _voskModelRows) row.Lang = lang;

        // Onglet 🔊 Voix.
        FrenchNumberStyleFranceItem.Content = T("settings.voice.numberStyle.france");
        FrenchNumberStyleBelgiumItem.Content = T("settings.voice.numberStyle.belgium");
        ConfirmCommandsCheckbox.Content = T("settings.voice.confirmCommands");
        RadioEffectCheckbox.Content = T("settings.voice.radioEffect");
        PiperEngineLabelText.Text = T("settings.voice.piperEngineLabel");
        PiperVoicesLabelText.Text = T("settings.voice.piperVoicesLabel");
        PiperSpeedLabelText.Text = T("settings.voice.piperSpeed");
        PiperExpressivityLabelText.Text = T("settings.voice.piperExpressivity");
        foreach (var row in _piperVoiceRows) row.Lang = lang;
        RefreshPiperEngineStatus();

        // Onglet 🌟 IA Gemini.
        GeminiEnabledCheckbox.Content = T("settings.gemini.enable");
        GeminiWikiEnabledCheckbox.Content = T("settings.gemini.wikiEnable");
        GeminiWikiEnabledCheckbox.ToolTip = T("settings.gemini.wikiEnable.tooltip");
        GeminiApiKeyLabelText.Text = T("settings.gemini.apiKey");
        GeminiModelLabelText.Text = T("settings.gemini.model");
        GeminiNameLabelText.Text = T("settings.gemini.assistantName");
        UserNameLabelText.Text = T("settings.gemini.userName");
        UserNameBox.ToolTip = T("settings.gemini.userName.tooltip");
        GeminiResponseLengthLabelText.Text = T("settings.gemini.responseLength");
        GeminiResponseLengthShortItem.Content = T("settings.gemini.responseLength.short");
        GeminiResponseLengthNormalItem.Content = T("settings.gemini.responseLength.normal");
        GeminiResponseLengthLongItem.Content = T("settings.gemini.responseLength.long");
        GeminiContextLabelText.Text = T("settings.gemini.customContext");

        // Onglet 🛰 Game.log (réglages).
        GameLogEnabledCheckbox.Content = T("settings.gamelog.enable");
        GameLogAnnounceCheckbox.Content = T("settings.gamelog.announce");
        GameLogAnnounceCategoriesHintText.Text = T("settings.gamelog.categoriesHint");
        PlayerHandleLabelText.Text = T("settings.gamelog.playerHandle");
        GameLogAdvancedCheckbox.Content = T("settings.gamelog.advanced");
        GameLogPathLabelText.Text = T("settings.gamelog.pathLabel");
        GameLogPathHintText.Text = T("settings.gamelog.pathHint");
        GameLogPathBox.ToolTip = T("settings.gamelog.pathTooltip");
        GameLogPathBrowseButton.Content = T("settings.gamelog.browse");
        GameLogBackupsPathLabelText.Text = T("settings.gamelog.backupsPathLabel");
        GameLogBackupsPathHintText.Text = T("settings.gamelog.backupsPathHint");
        GameLogBackupsPathBox.ToolTip = T("settings.gamelog.backupsPathTooltip");
        GameLogBackupsPathBrowseButton.Content = T("settings.gamelog.browse");

        // Onglet 📡 Télémétrie.
        TelemetrySettingsTab.Header = T("settings.tab.telemetry");
        TelemetryIntroText.Text = T("settings.telemetry.intro");
        TelemetryEnabledCheckbox.Content = T("settings.telemetry.enable");
        TelemetryStatusLabelText.Text = T("settings.telemetry.statusLabel");
        TelemetryPassphraseLabelText.Text = T("settings.telemetry.passphrase");
        TelemetryPassphraseHintText.Text = T("settings.telemetry.passphraseHint");
        TelemetryAdvancedCheckbox.Content = T("settings.telemetry.advanced");
        TelemetryHostLabelText.Text = T("settings.telemetry.host");
        TelemetryPortLabelText.Text = T("settings.telemetry.port");
        TelemetryAnnouncesLabelText.Text = T("settings.telemetry.announcesLabel");
        TelemetryAnnounceMissionCheckbox.Content = T("settings.telemetry.announceMission");
        TelemetryAnnounceCrimeStatCheckbox.Content = T("settings.telemetry.announceCrimeStat");
        TelemetryAnnounceQuantumEtaCheckbox.Content = T("settings.telemetry.announceQuantumEta");
        TelemetryAnnounceQuantumHalfwayCheckbox.Content = T("settings.telemetry.announceQuantumHalfway");
        TelemetryAnnounceQuantumExitCountdownCheckbox.Content = T("settings.telemetry.announceQuantumExitCountdown");
        TelemetryQuantumExitCountdown10SecondsLabelText.Text = T("settings.telemetry.quantumExitCountdown10Seconds");
        TelemetryQuantumExitCountdown10PhraseBox.Text = EffectiveTelemetryQuantumExitCountdown10Phrase;
        TelemetryQuantumExitCountdown10PhraseSpeakButton.ToolTip = T("settings.telemetry.speakPhraseTooltip");
        TelemetryQuantumExitCountdown10LeadLabelText.Text = T("settings.telemetry.quantumExitCountdown10Lead");
        TelemetryQuantumExitCountdown10MinTripLabelText.Text = T("settings.telemetry.quantumExitCountdown10MinTrip");
        TelemetryQuantumExitCountdown5SecondsLabelText.Text = T("settings.telemetry.quantumExitCountdown5Seconds");
        TelemetryQuantumExitCountdown5PhraseBox.Text = EffectiveTelemetryQuantumExitCountdown5Phrase;
        TelemetryQuantumExitCountdown5PhraseSpeakButton.ToolTip = T("settings.telemetry.speakPhraseTooltip");
        TelemetryQuantumExitCountdown5LeadLabelText.Text = T("settings.telemetry.quantumExitCountdown5Lead");
        TelemetryQuantumExitCountdown5MinTripLabelText.Text = T("settings.telemetry.quantumExitCountdown5MinTrip");
        TelemetryAnnounceQuantumExitCheckbox.Content = T("settings.telemetry.announceQuantumExit");
        TelemetryAnnounceShieldCriticalCheckbox.Content = T("settings.telemetry.announceShieldCritical");
        TelemetryAnnounceMissileIncomingCheckbox.Content = T("settings.telemetry.announceMissileIncoming");
        TelemetryAnnounceHitCheckbox.Content = T("settings.telemetry.announceHit");
        TelemetryMissileIncomingPhraseBox.Text = EffectiveTelemetryMissileIncomingPhrase;
        TelemetryHitPhraseBox.Text = EffectiveTelemetryHitPhrase;
        TelemetryMissileIncomingPhraseSpeakButton.ToolTip = T("settings.telemetry.speakPhraseTooltip");
        TelemetryHitPhraseSpeakButton.ToolTip = T("settings.telemetry.speakPhraseTooltip");
        TelemetryAlertSoundsLabelText.Text = T("settings.telemetry.alertSoundsLabel");
        TelemetryAlertSoundsHintText.Text = T("settings.telemetry.alertSoundsHint");
        TelemetryMissileIncomingSoundCheckbox.Content = T("settings.telemetry.missileIncomingSoundCheckbox");
        TelemetryHitSoundCheckbox.Content = T("settings.telemetry.hitSoundCheckbox");
        TelemetryMissileIncomingSoundListenButton.ToolTip = T("settings.telemetry.listenSoundTooltip");
        TelemetryHitSoundListenButton.ToolTip = T("settings.telemetry.listenSoundTooltip");
        TelemetryMissileIncomingSoundVolumeLabelText.Text = T("settings.telemetry.alertSoundVolume");
        TelemetryHitSoundVolumeLabelText.Text = T("settings.telemetry.alertSoundVolume");
        TelemetryMissileIncomingCooldownLabelText.Text = T("settings.telemetry.alertCooldownLabel");
        TelemetryHitCooldownLabelText.Text = T("settings.telemetry.alertCooldownLabel");
        TelemetryAlertSoundsRefreshButton.Content = T("settings.telemetry.alertSoundsRefresh");
        TelemetryAlertSoundsFolderButton.Content = T("settings.telemetry.alertSoundsOpenFolder");
        LoadTelemetryAlertSoundsCombos();
        TelemetryCriticalAlertsLabelText.Text = T("settings.telemetry.criticalAlertsLabel");
        TelemetryCriticalAlertsHintText.Text = T("settings.telemetry.criticalAlertsHint");
        RefreshTelemetryCriticalAlertsPanel();
        TelemetryProfileSwitchLabelText.Text = T("settings.telemetry.profileSwitchLabel");
        TelemetryAutoSwitchProfileCheckbox.Content = T("settings.telemetry.autoSwitchProfile");
        TelemetryProfileSwitchHintText.Text = T("settings.telemetry.profileSwitchHint");
        TelemetryProfileOnFootLabelText.Text = T("settings.telemetry.profileOnFoot");
        TelemetryProfileEvaLabelText.Text = T("settings.telemetry.profileEva");
        TelemetryProfilePilotLabelText.Text = T("settings.telemetry.profilePilot");
        TelemetryProfileGunnerLabelText.Text = T("settings.telemetry.profileGunner");
        TelemetryProfileCaptainLabelText.Text = T("settings.telemetry.profileCaptain");
        TelemetryProfileMissileOnlyLabelText.Text = T("settings.telemetry.profileMissileOnly");
        TelemetryProfileOtherSeatLabelText.Text = T("settings.telemetry.profileOtherSeat");
        TelemetryDebugLabelText.Text = T("settings.telemetry.debugLabel");
        TelemetryDebugModeCheckbox.Content = T("settings.telemetry.debugMode");
        TelemetryDebugHintText.Text = T("settings.telemetry.debugHint");
        OpenTelemetryVariablesWindowButton.Content = T("settings.telemetry.openVariablesWindow");
        UpdateTelemetryStatusDisplay(_telemetryClient?.State ?? TelemetryConnectionState.Disconnected);

        // Onglet ⬡ NovaVox (général).
        AutolaunchCheckbox.Content = T("settings.general.autolaunch");
        InterfaceSectionLabelText.Text = T("settings.general.interfaceSection");
        GameModeScItem.Content = T("settings.general.gameMode.sc");
        GameModeOtherItem.Content = T("settings.general.gameMode.other");
        KbLayoutAzertyFrItem.Content = T("settings.general.kbLayout.azertyFr");
        KbLayoutAzertyBeItem.Content = T("settings.general.kbLayout.azertyBe");
        ConfigSectionLabelText.Text = T("settings.general.configSection");
        ExportConfigButton.Content = T("settings.general.exportConfig");
        ExportConfigAllProfilesButton.Content = T("settings.general.exportConfigAllProfiles");
        ImportConfigButton.Content = T("settings.general.importConfig");
        UpdateSectionLabelText.Text = T("settings.general.updateSection");
        CheckForUpdateButton.Content = T("settings.general.checkForUpdate");
        DangerZoneLabelText.Text = T("settings.general.dangerZone");
        ResetApplicationButton.Content = T("settings.general.resetApplication");

        // Onglet 🙏 Crédits.
        CreditsDeveloperText.Text = T("settings.credits.developer");
        CreditsSiteLabelRun.Text = T("settings.credits.siteLabel");
        CreditsLibrariesLabelText.Text = T("settings.credits.librariesSection");
        CreditsVoskText.Text = T("settings.credits.vosk");
        CreditsPiperText.Text = T("settings.credits.piper");
        CreditsNAudioText.Text = T("settings.credits.naudio");
        CreditsVorticeText.Text = T("settings.credits.vortice");
        CreditsNotifyIconText.Text = T("settings.credits.notifyIcon");
        CreditsDataLabelText.Text = T("settings.credits.dataSection");
        CreditsScunpackedText.Text = T("settings.credits.scunpacked");
        CreditsScWikiText.Text = T("settings.credits.scWiki");
        CreditsMediaPipeText.Text = T("settings.credits.mediaPipe");

        // Onglet 🖥 Overlay.
        OverlayInGameLabelText.Text = T("settings.overlay.inGameSection");
        OverlayEnabledCheckbox.Content = T("settings.overlay.enable");
        ToggleOverlayEditButton.Content = T(_overlayEditMode ? "settings.overlay.lockOverlay" : "settings.overlay.moveOverlay");
        OverlayAppearanceLabelText.Text = T("settings.overlay.appearance");
        OverlayBgLabelText.Text = T("settings.overlay.background");
        OverlayBgColorSwatch.ToolTip = T("settings.overlay.chooseColor");
        OverlayBgOpacityLabelText.Text = T("settings.overlay.opacity");
        OverlayTextLabelText.Text = T("settings.overlay.text");
        OverlayTextColorSwatch.ToolTip = T("settings.overlay.chooseColor");
        OverlayTextOpacityLabelText.Text = T("settings.overlay.opacity");
        OverlayScaleLabelText.Text = T("settings.overlay.scale");
        OverlayWidthLabelText.Text = T("settings.overlay.width");
        OrbTitleText.Text = T("settings.orb.title");
        OrbIntroText.Text = T("settings.orb.intro");
        OrbEnabledCheckbox.Content = T("settings.orb.enable");
        ToggleOrbMoveButton.Content = T(_orbMoveMode ? "settings.orb.lockOrb" : "settings.orb.moveOrb");
        OrbAvatarShapeLabelText.Text = T("settings.orb.avatarShape");
        OrbStyleBubbleRadio.Content = T("settings.orb.style.bubble");
        OrbStyleBubbleRadio.ToolTip = T("settings.orb.style.bubble.tooltip");
        OrbStyleHeadRadio.Content = T("settings.orb.style.head");
        OrbStyleHeadRadio.ToolTip = T("settings.orb.style.head.tooltip");
        OrbStyleCatRadio.Content = T("settings.orb.style.cat");
        OrbStyleCatRadio.ToolTip = T("settings.orb.style.cat.tooltip");
        OrbHeadFaceLabelText.Text = T("settings.orb.head.face");
        OrbHeadMaleRadio.Content = T("settings.orb.head.male");
        OrbHeadMaleRadio.ToolTip = T("settings.orb.head.male.tooltip");
        OrbHeadFemaleRadio.Content = T("settings.orb.head.female");
        OrbHeadFemaleRadio.ToolTip = T("settings.orb.head.female.tooltip");
        OrbHeadBanuRadio.Content = T("settings.orb.head.banu");
        OrbHeadBanuRadio.ToolTip = T("settings.orb.head.banu.tooltip");
        OrbHeadPointsCheckbox.Content = T("settings.orb.head.points");
        OrbHeadPointsCheckbox.ToolTip = T("settings.orb.head.points.tooltip");
        OrbHeadFaceOnlyCheckbox.Content = T("settings.orb.head.faceOnly");
        OrbHeadFaceOnlyCheckbox.ToolTip = T("settings.orb.head.faceOnly.tooltip");
        OrbSizeLabelText.Text = T("settings.orb.size");
        OrbRestSizeLabelText.Text = T("settings.orb.restSize");
        OrbRestSizeRow.ToolTip = T("settings.orb.restSize.tooltip");
        OrbOpacityLabelText.Text = T("settings.overlay.opacity");
        OrbIdleColorLabelText.Text = T("settings.orb.color.idle");
        OrbIdleColorSwatch.ToolTip = T("settings.overlay.chooseColor");
        OrbSpeakingColorLabelText.Text = T("settings.orb.color.speaking");
        OrbSpeakingColorSwatch.ToolTip = T("settings.overlay.chooseColor");
        OrbThinkingColorLabelText.Text = T("settings.orb.color.thinking");
        OrbThinkingColorSwatch.ToolTip = T("settings.overlay.chooseColor");
        OrbListeningColorLabelText.Text = T("settings.orb.color.listening");
        OrbListeningColorSwatch.ToolTip = T("settings.overlay.chooseColor");
        OrbInactiveColorLabelText.Text = T("settings.orb.color.inactive");
        OrbInactiveColorRow.ToolTip = T("settings.orb.color.inactive.tooltip");
        OrbInactiveColorSwatch.ToolTip = T("settings.overlay.chooseColor");
        OrbDepthSectionLabelText.Text = T("settings.orb.depthSection");
        OrbDepthCheckbox.Content = T("settings.orb.depth");
        OrbDepthCheckbox.ToolTip = T("settings.orb.depth.tooltip");
        OrbFarDistanceLabelText.Text = T("settings.orb.farDistance");
        OrbSpatialSoundCheckbox.Content = T("settings.orb.spatialSound");
        OrbSpatialSoundCheckbox.ToolTip = T("settings.orb.spatialSound.tooltip");
        OrbMovementSectionLabelText.Text = T("settings.orb.movementSection");
        OrbRoamCheckbox.Content = T("settings.orb.roam");
        OrbRoamCheckbox.ToolTip = T("settings.orb.roam.tooltip");
        OrbRoamSpeedMinLabelText.Text = T("settings.orb.roamSpeedMin");
        OrbRoamSpeedMinRow.ToolTip = T("settings.orb.roamSpeed.tooltip");
        OrbRoamSpeedMaxLabelText.Text = T("settings.orb.roamSpeedMax");
        OrbRoamSpeedMaxRow.ToolTip = T("settings.orb.roamSpeed.tooltip");
        OrbZonesButton.Content = T("settings.orb.zonesButton");
        OrbZonesButton.ToolTip = T("settings.orb.zonesButton.tooltip");
        OrbHideAtRestCheckbox.Content = T("settings.orb.hideAtRest");
        OrbHideAtRestCheckbox.ToolTip = T("settings.orb.hideAtRest.tooltip");
        OrbHideWithoutPilotSeatCheckbox.Content = T("settings.orb.hideWithoutPilotSeat");
        OrbHideWithoutPilotSeatCheckbox.ToolTip = T("settings.orb.hideWithoutPilotSeat.tooltip");
        OrbHumourSectionLabelText.Text = T("settings.orb.humourSection");
        OrbGagsCheckbox.Content = T("settings.orb.gags");
        OrbGagsCheckbox.ToolTip = T("settings.orb.gags.tooltip");
        OrbGagFrequencyLabelText.Text = T("settings.orb.gagFrequency");
        OrbGagTestButton.Content = T("settings.orb.gagTest");
        OrbGagTestButton.ToolTip = T("settings.orb.gagTest.tooltip");
        OrbGagTestAllButton.Content = T("settings.orb.gagTestAll");
        OrbGagTestAllButton.ToolTip = T("settings.orb.gagTestAll.tooltip");
        OrbGagSoundsLabelText.Text = T("settings.orb.gagSounds");
        OrbGagFolderButton.Content = T("settings.orb.gagFolder");
        OrbGagFolderButton.ToolTip = T("settings.orb.gagFolder.tooltip");
        OrbGagRefreshButton.Content = T("settings.orb.gagRefresh");
        OrbGagRefreshButton.ToolTip = T("settings.orb.gagRefresh.tooltip");
        OrbBubbleEffectsLabelText.Text = T("settings.orb.bubbleEffectsSection");
        OrbCoreCheckbox.Content = T("settings.orb.core");
        OrbCoreCheckbox.ToolTip = T("settings.orb.core.tooltip");
        OrbWaveCheckbox.Content = T("settings.orb.wave");
        OrbWaveCheckbox.ToolTip = T("settings.orb.wave.tooltip");
        OrbRingsCheckbox.Content = T("settings.orb.rings");
        OrbRingsCheckbox.ToolTip = T("settings.orb.rings.tooltip");
        OrbRingsInsideCheckbox.Content = T("settings.orb.ringsInside");
        OrbRingsInsideCheckbox.ToolTip = T("settings.orb.ringsInside.tooltip");
        OrbThinkingCheckbox.Content = T("settings.orb.thinkingNetwork");
        OrbThinkingCheckbox.ToolTip = T("settings.orb.thinkingNetwork.tooltip");
        OrbMouthCheckbox.Content = T("settings.orb.mouth");
        OrbMouthCheckbox.ToolTip = T("settings.orb.mouth.tooltip");
        OrbEarsCheckbox.Content = T("settings.orb.ears");
        OrbEarsCheckbox.ToolTip = T("settings.orb.ears.tooltip");
        OrbEffectsSectionLabelText.Text = T("settings.orb.effectsSection");
        OrbReactionsCheckbox.Content = T("settings.orb.reactions");
        OrbReactionsCheckbox.ToolTip = T("settings.orb.reactions.tooltip");
        OrbCaptionCheckbox.Content = T("settings.orb.caption");
        if (OrbHumourPanel.Visibility == Visibility.Visible) RefreshGagSoundsPanel();
        UpdateOrbZonesText();
        OrbGagMinutesValueText.Text = string.Format(T("settings.orb.gagFrequency.value"), (int)Math.Round(OrbGagMinutesSlider.Value));

        // Zone des commandes et journal système.
        ProfileLabelText.Text = T("commands.profile.label");
        NewProfileButton.Content = T("commands.profile.new");
        DuplicateProfileButton.Content = T("commands.profile.duplicate");
        RenameProfileButton.Content = T("commands.profile.rename");
        DeleteProfileButton.Content = T("commands.profile.delete");
        CommandsListTitleText.Text = T("commands.list.title");
        AddCommandButton.Content = T("commands.list.addCommand");
        AddTitleButton.Content = T("commands.list.addTitle");
        CommandsSearchBox.ToolTip = T("commands.list.searchTooltip");
        CommandsSearchPlaceholder.Text = T("commands.list.searchPlaceholder");
        SystemLogTitleText.Text = T("commands.log.title");
        ClearLogButton.Content = T("commands.log.clear");
        foreach (var row in _state.Commands) row.Lang = lang;

        // Recouvrement 🛰 Game.log — Entrées.
        GameLogEntriesTitleText.Text = T("gamelog.entries.title");
        GameLogSearchPlaceholder.Text = T("gamelog.entries.searchPlaceholder");
        GameLogPhrasesTitleText.Text = T("gamelog.phrases.title");
        GameLogPhrasesIntroText.Text = T("gamelog.phrases.intro");
        GameLogHudTitleText.Text = T("gamelog.hud.title");
        GameLogHudIntroText.Text = T("gamelog.hud.intro");
        ShowHiddenHudOverridesCheckbox.ToolTip = T("gamelog.hud.showHidden.tooltip");
        RefreshHiddenHudOverridesCount();
        GameLogAliasTitleText.Text = T("gamelog.alias.title");
        GameLogAliasIntroText.Text = T("gamelog.alias.intro");
        foreach (var row in _gameLogPhraseRows) row.Lang = lang;
        foreach (var row in _hudOverrideRows) row.Lang = lang;
        foreach (var row in _destinationAliasRows) row.Lang = lang;

        // Recouvrement 🚀 Aide-mémoire vaisseaux.
        ShipCheatSheetTitleText.Text = T("shipsheet.title");
        ShipCheatSheetIntroText.Text = T("shipsheet.intro");
        ShipCheatSheetShownLabelText.Text = T("shipsheet.shownLabel");
        DeleteShipCheatSheetButton.Content = T("shipsheet.deleteShip");
        NewShipNameBox.ToolTip = T("shipsheet.newShipTooltip");
        AddShipCheatSheetButton.Content = T("shipsheet.addShip");
        ShipSheetOverlayVisibleCheckbox.Content = T("shipsheet.showInOverlay");
        ShipCheatSheetLandmarksTitleText.Text = T("shipsheet.landmarksTitle");
        AddShipCheatSheetPointButton.Content = T("shipsheet.addLandmark");
        foreach (var row in _shipCheatSheetPointRows) row.Lang = lang;

        // Recouvrement 📐 Schémas reçus.
        SchemasTitleText.Text = T("schemas.title");
        SchemasIntroText.Text = T("schemas.intro") + " " + NovaVox.Core.Combat.CombatDatabase.DataVersionLabelFor(lang) + ".";
        NewSchemaNameBox.ToolTip = T("schemas.newNameTooltip");
        AddSchemaButton.Content = T("schemas.add");
        ScanSchemaBackupsButton.Content = T("schemas.scanBackups");
        ScanSchemaBackupsButton.ToolTip = T("schemas.scanBackups.tooltip");
        DeleteAllSchemasButton.Content = T("schemas.deleteAll");
        DeleteAllSchemasButton.ToolTip = T("schemas.deleteAll.tooltip");
        SchemaScanStartLabelText.Text = T("schemas.scanStartLabel");
        SchemaScanStartDatePicker.ToolTip = T("schemas.scanStartDate.tooltip");
        ClearSchemaScanStartDateButton.Content = T("schemas.clearScanStartDate");
        ClearSchemaScanStartDateButton.ToolTip = T("schemas.clearScanStartDate.tooltip");
        SchemaScanProgressText.Text = T("schemas.scanInProgress");
        SchemasSearchPlaceholder.Text = T("schemas.searchPlaceholder");
        SchemaCategoryCombo.ToolTip = T("schemas.categoryFilter.tooltip");
        SchemaSubcategoryCombo.ToolTip = T("schemas.subcategoryFilter.tooltip");
        SchemasEmptyText.Text = T("schemas.empty");
        SchemasNoSearchResultText.Text = T("schemas.noSearchResult");
        foreach (var row in _schemaRows) row.Lang = lang;
        SchemaCategoryCombo.ItemsSource = BuildSchemaCategoryComboItems();
        SchemaCategoryCombo.SelectedIndex = 0;
        _orbWindow?.SetLanguage(lang);
        _overlayWindow?.SetLanguage(lang);

        // Recouvrement 📊 Statistiques.
        StatsTitleText.Text = T("stats.title");
        StatsIntroText.Text = T("stats.intro");
        StatsPlayTimeLabelText.Text = T("stats.playTimeLabel");
        StatsAuecLabelText.Text = T("stats.auecLabel");
        ScanStatsBackupsButton.Content = T("stats.loadBackups");
        ScanStatsBackupsButton.ToolTip = T("stats.loadBackups.tooltip");
        DeleteAllStatsButton.Content = T("stats.deleteAll");
        DeleteAllStatsButton.ToolTip = T("stats.deleteAll.tooltip");
        StatsScanProgressText.Text = T("schemas.scanInProgress");
        StatsShipsTab.Header = T("topbar.ships");
        StatsEmptyText.Text = T("stats.ships.empty");
        StatsDestinationsTab.Header = T("stats.destinationsTab");
        DestinationsEmptyText.Text = T("stats.destinations.empty");
        StatsPlayersTab.Header = T("stats.playersTab");
        GroupPlayersEmptyText.Text = T("stats.players.empty");
        foreach (var row in _shipTimeRows) row.Lang = lang;
        foreach (var row in _destinationVisitRows) row.Lang = lang;
        foreach (var row in _groupPlayerRows) row.Lang = lang;
        RefreshPlayTimeAndAuecDisplay();

        // Sélecteur de couleurs (popup partagé).
        ColorPickerPresetsLabelText.Text = T("colorpicker.presetsLabel");

        // Clavier interactif.
        KbTitleText.Text = T("kb.title");
        KbSelectionLabelText.Text = T("kb.selectionLabel");
        KbCaptureButton.Content = T("kb.capture.idle");
        KbLayoutLabelText2.Text = T("kb.layoutLabel");
        KbLayoutHintText.Text = T("kb.layoutHint");
        KbHoldCheckbox.Content = T("kb.hold");
        KbRepeatCheckbox.Content = T("kb.repeat");
        KbRepeatCountLabelText.Text = T("kb.repeatCount");
        KbRepeatDelayLabelText.Text = T("kb.repeatDelay");
        KbMouseLabelText.Text = T("kb.mouseLabel");
        KbMouseCaptureButton.Content = T("kb.mouseCapture.idle");
        KbClearButton.Content = T("kb.clear");

        // Notes de mise à jour / toast de mise à jour.
        PatchNotesTitleText.Text = T("patchnotes.title");
        UpdateToastTitleText.Text = T("updatetoast.title");
        UpdateToastDownloadButton.Content = T("updatetoast.download");
    }

    /// <summary>
    /// "🌟 Assistant Gemini" (bouton d'en-tête + titre de la fenêtre de
    /// discussion) reprend le nom personnalisé donné à l'assistant
    /// (Réglages > IA Gemini > GeminiNameBox) à la place de "Gemini" —
    /// appelée à chaque changement de langue (ApplyUiTranslations) et à
    /// chaque modification du nom (GeminiNameBox_LostFocus). Simple
    /// remplacement de sous-chaîne : "Gemini" apparaît tel quel, comme mot
    /// entier, dans les 6 traductions de topbar.gemini.
    /// </summary>
    private void RefreshGeminiAssistantLabel()
    {
        var name = string.IsNullOrWhiteSpace(_state.Ai.GeminiName) ? AiConfig.DefaultGeminiName : _state.Ai.GeminiName;
        var label = UiLocalization.T(_state.Ai.UiLanguage, "topbar.gemini").Replace("Gemini", name);
        SetHeaderButtonLabel(GeminiHeaderButton, label);
        GeminiChatTitleText.Text = label; // titre de la fenêtre de discussion : toujours complet, jamais réduit
    }

    /// <summary>
    /// Applique fullLabel (ex. "🌟 Assistant Gemini") à un bouton de la
    /// barre du haut, réduit à son seul emoji (avant le premier espace) si
    /// _headerButtonsCompact — voir UpdateHeaderButtonsCompactMode. Le
    /// texte complet reste toujours disponible via l'infobulle.
    /// </summary>
    private void SetHeaderButtonLabel(Button button, string fullLabel)
    {
        button.ToolTip = fullLabel;
        button.Content = _headerButtonsCompact ? fullLabel.Split(' ')[0] : fullLabel;
    }

    /// <summary>
    /// Réduit les boutons Assistant Gemini/Vaisseaux/Game.log/Schémas/Pénétration/Statistiques de la
    /// barre du haut à leur seule icône quand la fenêtre est trop étroite
    /// pour tout afficher confortablement — au-delà, la rangée de boutons
    /// défile horizontalement (ScrollViewer, voir MainWindow.xaml) plutôt
    /// que de forcer la fenêtre à s'agrandir ou de recouvrir le logo/titre.
    /// Deux seuils différents pour compacter/étendre (hystérésis) : sans
    /// ça, un redimensionnement qui s'arrête pile sur la limite ferait
    /// osciller les boutons en boucle entre les deux états.
    /// </summary>
    private void UpdateHeaderButtonsCompactMode(double windowWidth)
    {
        const double CompactBelowWidth = 1100;
        const double ExpandAboveWidth = 1100;
        var shouldBeCompact = _headerButtonsCompact ? windowWidth < ExpandAboveWidth : windowWidth < CompactBelowWidth;
        if (shouldBeCompact == _headerButtonsCompact) return;
        _headerButtonsCompact = shouldBeCompact;

        RefreshGeminiAssistantLabel();
        var lang = _state.Ai.UiLanguage;
        SetHeaderButtonLabel(GameLogHeaderButton, UiLocalization.T(lang, "topbar.gamelog"));
        SetHeaderButtonLabel(ShipCheatSheetHeaderButton, UiLocalization.T(lang, "topbar.ships"));
        SetHeaderButtonLabel(SchemasHeaderButton, UiLocalization.T(lang, "topbar.schemas"));
        SetHeaderButtonLabel(StatsHeaderButton, UiLocalization.T(lang, "topbar.stats"));
        // Pénétration garde son infobulle explicative : seul le texte du bouton change.
        PenetrationHeaderButton.Content = _headerButtonsCompact ? "🎯" : UiLocalization.T(lang, "topbar.penetration");
    }

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateHeaderButtonsCompactMode(e.NewSize.Width);

    private void AutolaunchCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var enabled = AutolaunchCheckbox.IsChecked ?? false;
        var ok = NovaVox.App.Autolaunch.StarCitizenAutolaunch.SetEnabled(enabled);
        if (!ok)
        {
            AutolaunchCheckbox.IsChecked = !enabled; // échec (ex. session non compilée) : annule visuellement
            MessageBox.Show(
                this,
                UiLocalization.T(_state.Ai.UiLanguage, "msgbox.autolaunchUnavailable"),
                "NovaVox");
        }
    }

    private void ResetApplication_Click(object sender, RoutedEventArgs e)
    {
        // Réinitialisation complète (commandes/voix/micro...) : reportée à
        // une passe dédiée (mise à jour/installateur, tâche à part) — pour
        // l'instant, seul un rappel est affiché plutôt que de supprimer
        // silencieusement des fichiers sans filet de sécurité.
        MessageBox.Show(
            this,
            UiLocalization.T(_state.Ai.UiLanguage, "msgbox.resetNotAvailable"),
            "NovaVox");
    }

    // --------------------------------------------------------------- Voix

    private void InitializeVoiceOrchestrator()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _voiceOrchestrator = new VoiceOrchestrator(_state, hwnd);
        _voiceOrchestrator.Log += (_, e) => Dispatcher.BeginInvoke(() => AppendLog(e.Message, e.Kind));
        _voiceOrchestrator.ListeningChanged += (_, listening) => Dispatcher.BeginInvoke(() =>
        {
            ListenToggleButton.Content = UiLocalization.T(_state.Ai.UiLanguage, listening ? "engage.stop" : "engage.start");
            SetListenIndicator(listening); // met aussi à jour StatusLabelText/StatusText (voir RefreshListenStatusText)
            _overlayWindow?.SetListening(listening);
            _orbWindow?.SetListeningActive(listening);
            // L'écoute complète et le mètre de niveau léger ne doivent jamais
            // capter le micro en même temps : l'une alimente le mètre pendant
            // que l'autre est à l'arrêt (voir StartMicLevelMonitorIfIdle).
            if (listening) _micLevelMonitor.Stop();
            else StartMicLevelMonitorIfIdle();
        });
        _voiceOrchestrator.MicLevelChanged += (_, rms) => Dispatcher.BeginInvoke(() =>
        {
            UpdateMicLevelMeter(rms);
            // Bulle : ne réagit qu'à la voix au-dessus du seuil de sensibilité, pas au bruit de fond.
            var gate = Math.Max(0, MicGateSlider.Value);
            _orbWindow?.SetMicLevel(_orbMicActive ? Math.Clamp((rms - gate) / (double)Math.Max(1, MicGateMax - gate), 0, 1) : 0);
        });
        _voiceOrchestrator.MicActiveChanged += (_, active) => Dispatcher.BeginInvoke(() =>
        {
            _overlayWindow?.SetMicActive(active);
            _orbMicActive = active;
            if (!active) _orbWindow?.SetMicLevel(0);
        });
        _voiceOrchestrator.CommandExecuted += (_, keys) => Dispatcher.BeginInvoke(() => StatusText.Text = $"Commande : {keys}");
        _voiceOrchestrator.CommandTriggered += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            _overlayWindow?.SetPhrase(e.Phrase);
            _overlayWindow?.SetLastCommand($"{e.Phrase} ({e.KeysLabel})");
            _overlayWindow?.FlashCommand();
        });
        _voiceOrchestrator.TelemetryVoiceQuery += (_, kind) => Dispatcher.BeginInvoke(() => OnTelemetryVoiceQuery(kind));

        ModelPathText.Text = string.IsNullOrEmpty(_state.Audio.ModelPath)
            ? UiLocalization.T(_state.Ai.UiLanguage, "settings.sons.noModelSelected")
            : _state.Audio.ModelPath;
    }

    // ---------------------------------------------------------- Télémétrie

    /// <summary>
    /// Service gRPC local officiel du jeu (voir Réglages > 📡 Télémétrie,
    /// NovaVox.Core.Telemetry.GameTelemetryClient) — créé une seule fois au
    /// lancement, Start()/Stop() au gré de TelemetryEnabledCheckbox plutôt
    /// que recréé à chaque bascule (Host/Port/Passphrase relus à chaque
    /// tentative de connexion, voir GameTelemetryClient).
    /// </summary>
    private void InitializeTelemetry()
    {
        _telemetryClient = new GameTelemetryClient
        {
            Host = _state.Ai.TelemetryHost,
            Port = _state.Ai.TelemetryPort,
            Passphrase = _state.Ai.TelemetryPassphrase,
        };
        _telemetryClient.StateChanged += (_, state) => Dispatcher.BeginInvoke(() => UpdateTelemetryStatusDisplay(state));
        _telemetryClient.FrameReceived += (_, frame) => Dispatcher.BeginInvoke(() => OnTelemetryFrame(frame));
        UpdateTelemetryStatusDisplay(TelemetryConnectionState.Disconnected);
        if (_state.Ai.TelemetryEnabled) _telemetryClient.Start();
    }

    private void UpdateTelemetryStatusDisplay(TelemetryConnectionState state)
    {
        var lang = _state.Ai.UiLanguage;
        TelemetryStatusText.Text = UiLocalization.T(lang, state switch
        {
            TelemetryConnectionState.Connected => "settings.telemetry.status.connected",
            TelemetryConnectionState.Connecting => "settings.telemetry.status.connecting",
            TelemetryConnectionState.Unauthenticated => "settings.telemetry.status.unauthenticated",
            TelemetryConnectionState.Unavailable => "settings.telemetry.status.unavailable",
            _ => "settings.telemetry.status.disconnected",
        });
        TelemetryStatusText.Foreground = state switch
        {
            TelemetryConnectionState.Connected => (Brush)FindResource("SuccessBrush"),
            TelemetryConnectionState.Unauthenticated => (Brush)FindResource("DangerBrush"),
            _ => (Brush)FindResource("MutedBrush"),
        };
    }

    private void TelemetryEnabledCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryEnabled = TelemetryEnabledCheckbox.IsChecked ?? false;
        SaveAiAndLog();
        if (_state.Ai.TelemetryEnabled) _telemetryClient?.Start();
        else _telemetryClient?.Stop();
    }

    private void TelemetryPassphraseBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryPassphrase = TelemetryPassphraseBox.Text.Trim();
        SaveAiAndLog();
        // Pas besoin de forcer une reconnexion : si un flux est déjà ouvert avec
        // l'ancienne phrase, il continue jusqu'à sa prochaine coupure naturelle ;
        // sinon (Unauthenticated/Unavailable), la boucle de reconnexion de
        // GameTelemetryClient relit cette propriété au prochain essai.
        if (_telemetryClient is not null) _telemetryClient.Passphrase = _state.Ai.TelemetryPassphrase;
    }

    private void TelemetryHostBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var value = TelemetryHostBox.Text.Trim();
        _state.Ai.TelemetryHost = value.Length == 0 ? AiConfig.DefaultTelemetryHost : value;
        TelemetryHostBox.Text = _state.Ai.TelemetryHost;
        SaveAiAndLog();
        RestartTelemetryConnectionIfEnabled();
    }

    private void TelemetryPortBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var port = int.TryParse(TelemetryPortBox.Text.Trim(), out var parsed) && parsed is >= 1024 and <= 65535
            ? parsed : AiConfig.DefaultTelemetryPort;
        _state.Ai.TelemetryPort = port;
        TelemetryPortBox.Text = port.ToString(CultureInfo.InvariantCulture);
        SaveAiAndLog();
        RestartTelemetryConnectionIfEnabled();
    }

    /// <summary>Hôte/port changés : contrairement à la phrase de passe, rien côté jeu ne ferme le flux ouvert vers l'ancienne adresse — on force donc une reconnexion immédiate vers la nouvelle.</summary>
    private void RestartTelemetryConnectionIfEnabled()
    {
        if (_telemetryClient is null) return;
        _telemetryClient.Host = _state.Ai.TelemetryHost;
        _telemetryClient.Port = _state.Ai.TelemetryPort;
        if (!_state.Ai.TelemetryEnabled) return;
        _telemetryClient.Stop();
        _telemetryClient.Start();
    }

    private void TelemetryAnnounceMissionCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceMission = TelemetryAnnounceMissionCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryAnnounceCrimeStatCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceCrimeStat = TelemetryAnnounceCrimeStatCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryAnnounceQuantumEtaCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceQuantumEta = TelemetryAnnounceQuantumEtaCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryAnnounceQuantumHalfwayCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceQuantumHalfway = TelemetryAnnounceQuantumHalfwayCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryAnnounceQuantumExitCountdownCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceQuantumExitCountdown = TelemetryAnnounceQuantumExitCountdownCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryQuantumExitCountdown10SecondsSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TelemetryQuantumExitCountdown10SecondsValueText.Text = $"{(int)Math.Round(e.NewValue)} s";
        if (_loadingSettings) return;
        _state.Ai.TelemetryQuantumExitCountdown10Seconds = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryQuantumExitCountdown10PhraseBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var text = TelemetryQuantumExitCountdown10PhraseBox.Text.Trim();
        var defaultText = UiLocalization.T(_state.Ai.UiLanguage, "log.telemetry.quantumTravelExitCountdown");
        _state.Ai.TelemetryQuantumExitCountdown10Phrase = text == defaultText ? "" : text;
        SaveAiAndLog();
    }

    /// <summary>Fait dire le texte actuellement tapé dans la case, avec le nombre de secondes actuellement réglé sur le curseur (même pas encore enregistrés), pour pouvoir l'essayer avant de valider.</summary>
    private void TelemetryQuantumExitCountdown10PhraseSpeakButton_Click(object sender, RoutedEventArgs e)
    {
        var text = TelemetryQuantumExitCountdown10PhraseBox.Text.Trim();
        if (text.Length == 0) return;
        EnsureTestTts();
        _testTts!.Speak(FormatPercentPhrase(text, (int)Math.Round(TelemetryQuantumExitCountdown10SecondsSlider.Value)));
    }

    private void TelemetryQuantumExitCountdown5SecondsSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TelemetryQuantumExitCountdown5SecondsValueText.Text = $"{(int)Math.Round(e.NewValue)} s";
        if (_loadingSettings) return;
        _state.Ai.TelemetryQuantumExitCountdown5Seconds = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryQuantumExitCountdown5PhraseBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var text = TelemetryQuantumExitCountdown5PhraseBox.Text.Trim();
        var defaultText = UiLocalization.T(_state.Ai.UiLanguage, "log.telemetry.quantumTravelExitCountdown");
        _state.Ai.TelemetryQuantumExitCountdown5Phrase = text == defaultText ? "" : text;
        SaveAiAndLog();
    }

    private void TelemetryQuantumExitCountdown5PhraseSpeakButton_Click(object sender, RoutedEventArgs e)
    {
        var text = TelemetryQuantumExitCountdown5PhraseBox.Text.Trim();
        if (text.Length == 0) return;
        EnsureTestTts();
        _testTts!.Speak(FormatPercentPhrase(text, (int)Math.Round(TelemetryQuantumExitCountdown5SecondsSlider.Value)));
    }

    private void TelemetryQuantumExitCountdown10LeadSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TelemetryQuantumExitCountdown10LeadValueText.Text = $"{(int)Math.Round(e.NewValue)} s";
        if (_loadingSettings) return;
        _state.Ai.TelemetryQuantumExitCountdown10LeadSeconds = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryQuantumExitCountdown5LeadSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TelemetryQuantumExitCountdown5LeadValueText.Text = $"{(int)Math.Round(e.NewValue)} s";
        if (_loadingSettings) return;
        _state.Ai.TelemetryQuantumExitCountdown5LeadSeconds = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryQuantumExitCountdown10MinTripSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TelemetryQuantumExitCountdown10MinTripValueText.Text = $"{(int)Math.Round(e.NewValue)} s";
        if (_loadingSettings) return;
        _state.Ai.TelemetryQuantumExitCountdown10MinTripSeconds = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryQuantumExitCountdown5MinTripSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TelemetryQuantumExitCountdown5MinTripValueText.Text = $"{(int)Math.Round(e.NewValue)} s";
        if (_loadingSettings) return;
        _state.Ai.TelemetryQuantumExitCountdown5MinTripSeconds = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryAnnounceQuantumExitCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceQuantumExit = TelemetryAnnounceQuantumExitCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryAnnounceShieldCriticalCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceShieldCritical = TelemetryAnnounceShieldCriticalCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryAnnounceMissileIncomingCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceMissileIncoming = TelemetryAnnounceMissileIncomingCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryAnnounceHitCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAnnounceHit = TelemetryAnnounceHitCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryMissileIncomingSoundCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryMissileIncomingSoundEnabled = TelemetryMissileIncomingSoundCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryHitSoundCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryHitSoundEnabled = TelemetryHitSoundCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    private void TelemetryMissileIncomingSoundCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryMissileIncomingSoundFile = TelemetryMissileIncomingSoundCombo.SelectedItem as string == TelemetryAlertSoundsNoneLabel
            ? "" : TelemetryMissileIncomingSoundCombo.SelectedItem as string ?? "";
        SaveAiAndLog();
    }

    private void TelemetryHitSoundCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryHitSoundFile = TelemetryHitSoundCombo.SelectedItem as string == TelemetryAlertSoundsNoneLabel
            ? "" : TelemetryHitSoundCombo.SelectedItem as string ?? "";
        SaveAiAndLog();
    }

    /// <summary>Enregistre la phrase personnalisée tapée pour l'alerte missile — vide si elle redevient identique au texte par défaut localisé, pour continuer à suivre la langue si l'utilisateur ne personnalise plus rien.</summary>
    private void TelemetryMissileIncomingPhraseBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var text = TelemetryMissileIncomingPhraseBox.Text.Trim();
        var defaultText = UiLocalization.T(_state.Ai.UiLanguage, "log.telemetry.missileIncoming");
        _state.Ai.TelemetryMissileIncomingPhrase = text == defaultText ? "" : text;
        SaveAiAndLog();
    }

    private void TelemetryHitPhraseBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var text = TelemetryHitPhraseBox.Text.Trim();
        var defaultText = UiLocalization.T(_state.Ai.UiLanguage, "log.telemetry.hitIncoming");
        _state.Ai.TelemetryHitPhrase = text == defaultText ? "" : text;
        SaveAiAndLog();
    }

    /// <summary>Fait dire le texte actuellement tapé dans la case (même pas encore enregistré, pour pouvoir l'essayer avant de valider).</summary>
    private void TelemetryMissileIncomingPhraseSpeakButton_Click(object sender, RoutedEventArgs e)
    {
        var text = TelemetryMissileIncomingPhraseBox.Text.Trim();
        if (text.Length == 0) return;
        EnsureTestTts();
        _testTts!.Speak(text);
    }

    private void TelemetryHitPhraseSpeakButton_Click(object sender, RoutedEventArgs e)
    {
        var text = TelemetryHitPhraseBox.Text.Trim();
        if (text.Length == 0) return;
        EnsureTestTts();
        _testTts!.Speak(text);
    }

    /// <summary>Joue le fichier actuellement sélectionné dans la liste au volume actuellement réglé sur le curseur (même pas encore enregistré), pour l'écouter avant de valider son choix (indépendant de la case "activer le son").</summary>
    private void TelemetryMissileIncomingSoundListenButton_Click(object sender, RoutedEventArgs e)
    {
        if (TelemetryMissileIncomingSoundCombo.SelectedItem is not string file || file == TelemetryAlertSoundsNoneLabel) return;
        var path = Path.Combine(TelemetryAlertSoundsFolder, file);
        if (!File.Exists(path)) return;
        _ = SoundEffectPlayer.PlayFile(path, TelemetryMissileIncomingSoundVolumeSlider.Value, _state.Audio.OutputDevice);
    }

    private void TelemetryHitSoundListenButton_Click(object sender, RoutedEventArgs e)
    {
        if (TelemetryHitSoundCombo.SelectedItem is not string file || file == TelemetryAlertSoundsNoneLabel) return;
        var path = Path.Combine(TelemetryAlertSoundsFolder, file);
        if (!File.Exists(path)) return;
        _ = SoundEffectPlayer.PlayFile(path, TelemetryHitSoundVolumeSlider.Value, _state.Audio.OutputDevice);
    }

    private void TelemetryMissileIncomingSoundVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryMissileIncomingSoundVolume = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryHitSoundVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryHitSoundVolume = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryMissileIncomingCooldownSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TelemetryMissileIncomingCooldownValueText.Text = $"{(int)Math.Round(e.NewValue)} s";
        if (_loadingSettings) return;
        _state.Ai.TelemetryMissileIncomingAlertCooldownSeconds = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryHitCooldownSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TelemetryHitCooldownValueText.Text = $"{(int)Math.Round(e.NewValue)} s";
        if (_loadingSettings) return;
        _state.Ai.TelemetryHitAlertCooldownSeconds = e.NewValue;
        SaveAiAndLog();
    }

    private void TelemetryAlertSoundsRefreshButton_Click(object sender, RoutedEventArgs e) => LoadTelemetryAlertSoundsCombos();

    private void TelemetryAlertSoundsFolderButton_Click(object sender, RoutedEventArgs e)
    {
        EnsureTelemetryAlertSoundsFolder();
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{TelemetryAlertSoundsFolder}\"") { UseShellExecute = true }); }
        catch (Exception ex) { AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.orb.cannotOpenSoundsFolder"), ex.Message), "warning"); }
    }

    private static string TelemetryAlertSoundsFolder => Path.Combine(NovaVoxPaths.BaseDirectory, TelemetryAlertSounds.FolderName);

    /// <summary>Texte affiché en première position des deux listes déroulantes pour "aucun son choisi" — jamais confondu avec un vrai nom de fichier (voir LoadTelemetryAlertSoundsCombos).</summary>
    private string TelemetryAlertSoundsNoneLabel => UiLocalization.T(_state.Ai.UiLanguage, "settings.telemetry.alertSounds.none");

    /// <summary>Crée le dossier sons_alertes (avec son mode d'emploi) s'il n'existe pas encore.</summary>
    private static void EnsureTelemetryAlertSoundsFolder()
    {
        try
        {
            Directory.CreateDirectory(TelemetryAlertSoundsFolder);
            var readme = Path.Combine(TelemetryAlertSoundsFolder, "LISEZMOI.txt");
            if (!File.Exists(readme)) File.WriteAllText(readme, TelemetryAlertSounds.Readme);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Dossier impossible à créer (droits) : les alertes restent sans son personnalisé.
        }
    }

    /// <summary>Remplit les deux listes déroulantes avec les fichiers du dossier sons_alertes (+ une entrée "aucun"), en resélectionnant le fichier déjà enregistré s'il existe toujours.</summary>
    private void LoadTelemetryAlertSoundsCombos()
    {
        EnsureTelemetryAlertSoundsFolder();
        var ai = _state.Ai;
        var files = TelemetryAlertSounds.ListFiles(NovaVoxPaths.BaseDirectory);
        var items = new List<string> { TelemetryAlertSoundsNoneLabel };
        items.AddRange(files);
        TelemetryMissileIncomingSoundCombo.ItemsSource = items;
        TelemetryHitSoundCombo.ItemsSource = items;
        TelemetryMissileIncomingSoundCombo.SelectedItem = ai.TelemetryMissileIncomingSoundFile.Length > 0 && files.Contains(ai.TelemetryMissileIncomingSoundFile)
            ? ai.TelemetryMissileIncomingSoundFile : TelemetryAlertSoundsNoneLabel;
        TelemetryHitSoundCombo.SelectedItem = ai.TelemetryHitSoundFile.Length > 0 && files.Contains(ai.TelemetryHitSoundFile)
            ? ai.TelemetryHitSoundFile : TelemetryAlertSoundsNoneLabel;
    }

    /// <summary>Construit une ligne (case activer, curseur de seuil + repère %, phrase personnalisée, bouton d'écoute) par donnée de TelemetryCriticalDataPoints.All — même principe que RefreshGagSoundsPanel.</summary>
    private void RefreshTelemetryCriticalAlertsPanel()
    {
        var lang = _state.Ai.UiLanguage;
        var ai = _state.Ai;
        TelemetryCriticalAlertsPanel.Children.Clear();
        foreach (var info in TelemetryCriticalDataPoints.All)
        {
            var key = info.Key;
            var defaultPhrase = UiLocalization.T(lang, info.DefaultPhraseLocalizationKey);
            var enabled = ai.TelemetryCriticalAlertEnabled.TryGetValue(key, out var en) && en;
            var threshold = ai.TelemetryCriticalAlertThreshold.TryGetValue(key, out var t) ? t : TelemetryCriticalDataPoints.DefaultThreshold;
            var customPhrase = ai.TelemetryCriticalAlertPhrase.TryGetValue(key, out var p) ? p : "";

            var container = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };

            var headerRow = new StackPanel { Orientation = Orientation.Horizontal };
            var checkbox = new CheckBox { Content = UiLocalization.T(lang, info.LabelLocalizationKey), IsChecked = enabled, VerticalAlignment = VerticalAlignment.Center, Width = 140 };
            var percentText = new TextBlock { Text = $"{(int)Math.Round(threshold * 100)}%", Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("MutedBrush"), Width = 36 };
            var slider = new Slider { Minimum = 0.05, Maximum = 0.9, Value = threshold, Width = 160, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            headerRow.Children.Add(checkbox);
            headerRow.Children.Add(percentText);
            headerRow.Children.Add(slider);
            container.Children.Add(headerRow);

            var phraseRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 4, 0, 0) };
            var phraseBox = new TextBox { Width = 260, Text = customPhrase.Trim().Length > 0 ? customPhrase : defaultPhrase };
            var speakButton = new Button { Content = "🔊", Margin = new Thickness(6, 0, 0, 0), ToolTip = UiLocalization.T(lang, "settings.telemetry.speakPhraseTooltip") };
            phraseRow.Children.Add(phraseBox);
            phraseRow.Children.Add(speakButton);
            container.Children.Add(phraseRow);

            checkbox.Checked += (_, _) => { if (_loadingSettings) return; ai.TelemetryCriticalAlertEnabled[key] = true; SaveAiAndLog(); };
            checkbox.Unchecked += (_, _) => { if (_loadingSettings) return; ai.TelemetryCriticalAlertEnabled[key] = false; SaveAiAndLog(); };
            slider.ValueChanged += (_, _) =>
            {
                percentText.Text = $"{(int)Math.Round(slider.Value * 100)}%";
                if (_loadingSettings) return;
                ai.TelemetryCriticalAlertThreshold[key] = slider.Value;
                SaveAiAndLog();
            };
            phraseBox.LostFocus += (_, _) =>
            {
                if (_loadingSettings) return;
                var text = phraseBox.Text.Trim();
                ai.TelemetryCriticalAlertPhrase[key] = text == defaultPhrase ? "" : text;
                SaveAiAndLog();
            };
            speakButton.Click += (_, _) =>
            {
                var text = phraseBox.Text.Trim();
                if (text.Length == 0) return;
                EnsureTestTts();
                _testTts!.Speak(FormatPercentPhrase(text, (int)Math.Round(slider.Value * 100)));
            };

            TelemetryCriticalAlertsPanel.Children.Add(container);
        }
    }

    private void TelemetryDebugModeCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryDebugMode = TelemetryDebugModeCheckbox.IsChecked ?? false;
        SaveAiAndLog();
        if (!_state.Ai.TelemetryDebugMode) TelemetryDebugTextBox.Text = "";
    }

    /// <summary>Fenêtre « Mode debug » améliorée (une ligne par variable, recherche, copie) : une seule instance, ramenée au premier plan si déjà ouverte — voir NovaVox.App.Debug.TelemetryVariablesWindow.</summary>
    private NovaVox.App.Debug.TelemetryVariablesWindow? _telemetryVariablesWindow;

    private void OpenTelemetryVariablesWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_telemetryVariablesWindow is not null)
        {
            if (_telemetryVariablesWindow.WindowState == WindowState.Minimized) _telemetryVariablesWindow.WindowState = WindowState.Normal;
            _telemetryVariablesWindow.Activate();
            return;
        }
        _telemetryVariablesWindow = new NovaVox.App.Debug.TelemetryVariablesWindow(_state.Ai.UiLanguage);
        _telemetryVariablesWindow.Closed += (_, _) => _telemetryVariablesWindow = null;
        _telemetryVariablesWindow.Show();
    }

    /// <summary>
    /// Remplit les 7 sélecteurs de profil (un par position du joueur) avec
    /// les profils du mode de jeu courant (_state.Profiles, comme
    /// ProfileCombo) et resélectionne le profil déjà enregistré pour
    /// chacun — aucune sélection si vide/profil supprimé depuis (= "ne
    /// jamais changer pour cette position").
    /// </summary>
    private void LoadTelemetryProfileSwitchCombos()
    {
        var ai = _state.Ai;
        TelemetryProfileOnFootCombo.ItemsSource = _state.Profiles;
        TelemetryProfileEvaCombo.ItemsSource = _state.Profiles;
        TelemetryProfilePilotCombo.ItemsSource = _state.Profiles;
        TelemetryProfileGunnerCombo.ItemsSource = _state.Profiles;
        TelemetryProfileCaptainCombo.ItemsSource = _state.Profiles;
        TelemetryProfileMissileOnlyCombo.ItemsSource = _state.Profiles;
        TelemetryProfileOtherSeatCombo.ItemsSource = _state.Profiles;
        TelemetryProfileOnFootCombo.SelectedItem = _state.Profiles.FirstOrDefault(p => p.Id == ai.TelemetryProfileOnFoot);
        TelemetryProfileEvaCombo.SelectedItem = _state.Profiles.FirstOrDefault(p => p.Id == ai.TelemetryProfileEva);
        TelemetryProfilePilotCombo.SelectedItem = _state.Profiles.FirstOrDefault(p => p.Id == ai.TelemetryProfilePilot);
        TelemetryProfileGunnerCombo.SelectedItem = _state.Profiles.FirstOrDefault(p => p.Id == ai.TelemetryProfileGunner);
        TelemetryProfileCaptainCombo.SelectedItem = _state.Profiles.FirstOrDefault(p => p.Id == ai.TelemetryProfileCaptain);
        TelemetryProfileMissileOnlyCombo.SelectedItem = _state.Profiles.FirstOrDefault(p => p.Id == ai.TelemetryProfileMissileOnly);
        TelemetryProfileOtherSeatCombo.SelectedItem = _state.Profiles.FirstOrDefault(p => p.Id == ai.TelemetryProfileOtherSeat);
    }

    private void TelemetryAutoSwitchProfileCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Ai.TelemetryAutoSwitchProfile = TelemetryAutoSwitchProfileCheckbox.IsChecked ?? false;
        SaveAiAndLog();
    }

    /// <summary>
    /// Les 5 handlers ci-dessous ignorent une sélection NULL : ces combos
    /// n'offrent aucun élément "(aucun)" (voir LoadTelemetryProfileSwitchCombos)
    /// — une sélection null ne vient donc jamais d'un vrai choix utilisateur,
    /// mais UNIQUEMENT du rafraîchissement transitoire de leur ItemsSource
    /// partagé (_state.Profiles) par ReloadProfiles (Profiles.Clear() avant
    /// Add()), qui réinitialise brièvement la sélection de CHAQUE ComboBox
    /// qui y est lié — y compris ces 5-ci, qui n'ont pas la protection
    /// détacher/rattacher de SelectActiveProfileInCombo. Sans ce garde, un
    /// Clear() (déclenché par n'importe quel changement de profil, y
    /// compris le changement AUTOMATIQUE lui-même via SwitchProfile) effaçait
    /// silencieusement la position concernée vers "" à chaque bascule.
    /// </summary>
    private void TelemetryProfileOnFootCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (TelemetryProfileOnFootCombo.SelectedItem is not ProfileInfo profile) return;
        _state.Ai.TelemetryProfileOnFoot = profile.Id;
        SaveAiAndLog();
    }

    private void TelemetryProfileEvaCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (TelemetryProfileEvaCombo.SelectedItem is not ProfileInfo profile) return;
        _state.Ai.TelemetryProfileEva = profile.Id;
        SaveAiAndLog();
    }

    private void TelemetryProfilePilotCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (TelemetryProfilePilotCombo.SelectedItem is not ProfileInfo profile) return;
        _state.Ai.TelemetryProfilePilot = profile.Id;
        SaveAiAndLog();
    }

    private void TelemetryProfileGunnerCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (TelemetryProfileGunnerCombo.SelectedItem is not ProfileInfo profile) return;
        _state.Ai.TelemetryProfileGunner = profile.Id;
        SaveAiAndLog();
    }

    private void TelemetryProfileCaptainCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (TelemetryProfileCaptainCombo.SelectedItem is not ProfileInfo profile) return;
        _state.Ai.TelemetryProfileCaptain = profile.Id;
        SaveAiAndLog();
    }

    private void TelemetryProfileMissileOnlyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (TelemetryProfileMissileOnlyCombo.SelectedItem is not ProfileInfo profile) return;
        _state.Ai.TelemetryProfileMissileOnly = profile.Id;
        SaveAiAndLog();
    }

    private void TelemetryProfileOtherSeatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings) return;
        if (TelemetryProfileOtherSeatCombo.SelectedItem is not ProfileInfo profile) return;
        _state.Ai.TelemetryProfileOtherSeat = profile.Id;
        SaveAiAndLog();
    }

    /// <summary>
    /// Appelé (sur le thread UI, voir InitializeTelemetry) à chaque frame
    /// reçue du jeu, ~20 fois par seconde tant que le flux est ouvert — voir
    /// GameTelemetryClient.FrameReceived. Chaque fonctionnalité ci-dessous
    /// ignore silencieusement la frame si sa donnée n'y est pas présente
    /// (sous-frame optionnelle absente, voir TelemetryStreamResponse).
    /// </summary>
    private void OnTelemetryFrame(TelemetryStreamResponse frame)
    {
        UpdateOverlayFromTelemetryLocation(frame);
        UpdateOverlayFromTelemetryFps(frame);
        UpdateOverlayFromTelemetryQuantum(frame);
        UpdateOverlayFromTelemetryVehicleInfo(frame);
        UpdateOverlayFromTelemetryVehicleComponents(frame);
        UpdateOverlayFromTelemetryAnnunciators(frame);
        UpdateOverlayFromTelemetryPower(frame);
        UpdateOverlayFromTelemetryShields(frame);
        UpdateOverlayFromTelemetryMasterMode(frame);
        UpdateOverlayFromTelemetryGForce(frame);
        UpdateOverlayFromTelemetryBoost(frame);
        UpdateOverlayFromTelemetryFuel(frame);
        UpdateOverlayFromTelemetryFlightInstruments(frame);
        UpdateOverlayFromTelemetryForceFeedback(frame);
        UpdateOverlayFromTelemetryIfcsToggles(frame);
        UpdateOverlayFromTelemetryActorStatus(frame);
        UpdateOverlayFromTelemetryActorVitals(frame);
        UpdateOverlayFromTelemetryEnvironment(frame);
        UpdateOverlayFromTelemetryWeapons(frame);
        UpdateOverlayContextualVisibility(frame);
        LogActorSeatTransition(frame);
        LogDoorStateTransition(frame);
        UpdateOrbPilotGate(frame);
        ApplyProfileSwitchFromActorState(frame);
        AnnounceTelemetryCrimeStatChange(frame);
        AnnounceTelemetryQuantumTravelStart(frame);
        AnnounceTelemetryQuantumHalfway(frame);
        AnnounceTelemetryQuantumExitCountdown(frame);
        AnnounceTelemetryShieldCritical(frame);
        AnnounceTelemetryMissileIncoming(frame);
        AnnounceTelemetryHit(frame);
        AnnounceTelemetryCriticalDataPoints(frame);
        UpdateTelemetryQuantumDestinationHint(frame);
        UpdateTelemetryDebugDump(frame);
        _telemetryVariablesWindow?.UpdateFrame(frame);
    }

    /// <summary>
    /// Alimente le pont télémétrie -> Game.log (voir
    /// GameLogAnnouncer.TelemetryDestinationHint et OnGameLogEvent) :
    /// mémorise le dernier nom de destination QT vu, dès qu'il est
    /// disponible (spoolage/calibration ou voyage en cours, voir
    /// VehicleQuantumTravel.destination), pas seulement à la bascule vers
    /// "en voyage" comme AnnounceTelemetryQuantumTravelStart — pour
    /// capturer le nom le plus tôt possible après la sélection, au plus
    /// près du moment où le Game.log loggue sa propre ligne pour la même
    /// sélection. Actif même si TelemetryAnnounceQuantumEta est désactivé :
    /// ce pont ne concerne pas les annonces vocales de la télémétrie.
    /// </summary>
    private void UpdateTelemetryQuantumDestinationHint(TelemetryStreamResponse frame)
    {
        var destination = frame.Vehicle?.State?.QuantumTravel?.Destination?.DisplayName;
        if (string.IsNullOrEmpty(destination)) return;
        _lastTelemetryQuantumDestinationHint = new TelemetryDestinationHint(
            destination, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
        TryResolvePendingGameLogDestinationFromTelemetry(destination);
    }

    /// <summary>
    /// Résout rétroactivement la dernière sélection de cible QT du Game.log
    /// restée non reconnue (_pendingUnresolvedGameLogDestination), dès que
    /// la télémétrie révèle enfin un nom de destination — typiquement en
    /// alignement, quand le joueur engage réellement le saut quantique,
    /// souvent bien après avoir choisi la destination (ex. sur la
    /// starmap) : voir VehicleQuantumTravel.destination, non renseigné
    /// avant. Sans effet si rien n'est en attente, si c'est devenu trop
    /// vieux (le joueur a sans doute fini par engager vers AUTRE CHOSE
    /// depuis), ou si l'alias a déjà été renommé à la main entre-temps (ne
    /// jamais écraser un choix du joueur).
    /// </summary>
    private void TryResolvePendingGameLogDestinationFromTelemetry(string telemetryDisplayName)
    {
        if (_pendingUnresolvedGameLogDestination is not { } pending) return;
        var nowUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        if (nowUnixSeconds - pending.Ts > PendingUnresolvedDestinationMaxAgeSeconds)
        {
            _pendingUnresolvedGameLogDestination = null;
            return;
        }
        if (_state.Ai.GameLogDestinationAliases.TryGetValue(pending.Key, out var existing) && !GameLogDestinations.IsUneditedAlias(pending.Key, existing))
        {
            _pendingUnresolvedGameLogDestination = null;
            return;
        }

        _state.Ai.GameLogDestinationAliases[pending.Key] = telemetryDisplayName;
        _pendingUnresolvedGameLogDestination = null;
        SaveAiAndLog();

        var row = _destinationAliasRows.FirstOrDefault(r => r.RawKey == pending.Key);
        if (row is not null)
        {
            row.CustomName = telemetryDisplayName;
            row.IsNew = false;
            row.IsDirty = false;
        }

        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.destinationResolvedByTelemetry"), telemetryDisplayName), "success");
    }

    /// <summary>
    /// Mode debug (Réglages > Télémétrie > Mode debug) : remplace le contenu
    /// de TelemetryDebugTextBox par le JSON complet de la dernière frame
    /// reçue, ~20 fois par seconde — frame.ToString() vient de
    /// Google.Protobuf (JsonFormatter.ToDiagnosticString), donc tous les
    /// champs présents s'affichent sans code de sérialisation à maintenir
    /// ici. Ignoré (pas de ToString() inutile) quand le mode est désactivé.
    /// </summary>
    private void UpdateTelemetryDebugDump(TelemetryStreamResponse frame)
    {
        if (!_state.Ai.TelemetryDebugMode) return;
        TelemetryDebugTextBox.Text = $"[{DateTime.Now:HH:mm:ss.fff}]{Environment.NewLine}{frame}";
    }

    /// <summary>
    /// Zone/juridiction/armistice EN DIRECT (voir ActorLocation, ~20
    /// fois/seconde tant que connecté) plutôt que déduits du Game.log —
    /// plus fiable (ne dépend pas du format du texte du jeu) et sans le
    /// délai d'écriture du Game.log. Ignoré silencieusement si la
    /// sous-frame n'est pas présente (hors du jeu, personnage pas encore
    /// chargé...) : l'overlay garde alors sa dernière valeur connue, comme
    /// pour la voie Game.log.
    /// </summary>
    private void UpdateOverlayFromTelemetryLocation(TelemetryStreamResponse frame)
    {
        var location = frame.Actor?.State?.Location;
        if (location is null) return;
        if (location.Hierarchy.Count > 0) _overlayWindow?.SetZone(location.Hierarchy[^1].DisplayName);
        if (location.Jurisdiction is not null) _overlayWindow?.SetJuridiction(location.Jurisdiction.DisplayName);
        _overlayWindow?.SetArmistice(location.ArmisticeZone);
    }

    /// <summary>
    /// Images/seconde du client EN DIRECT (voir GameDebugInfo.fps) — absente
    /// de la frame tant que "server.game.telemetry.debug.displayinfo" n'est
    /// pas activé en jeu (même configuration que le diagnostic réseau
    /// vocal, voir AskConnectionDiagnostics) ; l'overlay garde alors sa
    /// dernière valeur connue plutôt que d'afficher un zéro trompeur.
    /// </summary>
    private void UpdateOverlayFromTelemetryFps(TelemetryStreamResponse frame)
    {
        var debug = frame.Game?.Debug;
        if (debug is null) return;
        _overlayWindow?.SetFps(debug.Fps);
    }

    /// <summary>Chronomètre du saut quantique en cours (ligne "quantum" de l'overlay) — null (tiret neutre) dès qu'on n'est pas/plus en voyage.</summary>
    private void UpdateOverlayFromTelemetryQuantum(TelemetryStreamResponse frame)
    {
        var travel = frame.Vehicle?.State?.QuantumTravel;
        var eta = travel is { State: QuantumTravelState.Traveling, HasEtaSeconds: true } ? (float?)travel.EtaSeconds : null;
        _overlayWindow?.SetQuantum(eta);
    }

    // ===== Tableau de bord télémétrie complet (16 lignes groupées, voir le plan
    // approuvé) : chaque méthode lit une sous-frame avec garde null (ignorée
    // silencieusement si absente — l'overlay garde alors sa dernière valeur
    // connue, comme le reste de cette section) et compose soit un texte déjà
    // prêt (OverlayWindow reste agnostique du schéma protobuf), soit une liste
    // de OverlayChip pour les lignes à pastilles (vehicleComponents/
    // annunciators/power/ifcsToggles). Échelles confirmées dans types.proto :
    // la plupart des ratios "santé/niveau/carburant" sont 0.0-1.0 (×100 pour
    // un pourcentage), sauf *_balance, speed, heading, altitude, température,
    // pression, heart_rate, atmospheric_density qui sont déjà dans leur unité
    // naturelle.

    /// <summary>Aligne "LIBELLÉ   valeur" sur colonnes fixes (police monospace du panneau) — voir TelemetryValueMonoStyle/TelemetryPanelHeaderStyle (OverlayWindow.xaml).</summary>
    private static string TelemetryLine(string label, string value) => string.Format("{0,-10}{1}", label, value);

    private void UpdateOverlayFromTelemetryVehicleInfo(TelemetryStreamResponse frame)
    {
        var v = frame.Vehicle?.State;
        if (v is null) return;
        var lines = new List<string>();
        if (!string.IsNullOrEmpty(v.Name)) lines.Add(v.Name);
        var sub = new List<string>();
        if (!string.IsNullOrEmpty(v.Manufacturer)) sub.Add(v.Manufacturer);
        if (v.HasHealth) sub.Add($"{v.Health * 100:0}%");
        if (sub.Count > 0) lines.Add(string.Join(" · ", sub));
        _overlayWindow?.SetVehicleInfo(string.Join("\n", lines));
    }

    /// <summary>Pastille colorée pour une Availability IFCS (enabled/active) — vert si active, jaune si réglable mais inactive, gris sinon.</summary>
    private static OverlayChip AvailabilityChip(string label, Availability? availability) => new(
        label,
        availability switch
        {
            { Active: true } => OverlayChip.ColorOn,
            { Enabled: true } => OverlayChip.ColorMinor,
            _ => OverlayChip.ColorOff,
        });

    private static OverlayChip BoolChip(string label, bool value) => new(label, value ? OverlayChip.ColorOn : OverlayChip.ColorOff);

    private static string DeploymentColor(VehicleComponentDeploymentState state) => state switch
    {
        VehicleComponentDeploymentState.Deployed => OverlayChip.ColorOn,
        VehicleComponentDeploymentState.Retracted => OverlayChip.ColorOff,
        VehicleComponentDeploymentState.Deploying or VehicleComponentDeploymentState.Retracting => OverlayChip.ColorMinor,
        _ => OverlayChip.ColorUnknown,
    };

    private void UpdateOverlayFromTelemetryVehicleComponents(TelemetryStreamResponse frame)
    {
        var state = frame.Vehicle?.State;
        if (state is null) return;
        var flightState = state.Flight?.State;
        var chips = new List<OverlayChip>();
        if (flightState is { HasGear: true }) chips.Add(new("TRAIN", DeploymentColor(flightState.Gear)));
        if (flightState is { HasVtol: true }) chips.Add(new("VTOL", DeploymentColor(flightState.Vtol)));
        if (flightState is { HasTransformation: true }) chips.Add(new("TRANSFO", DeploymentColor(flightState.Transformation)));
        if (state.Doors is { } doors)
        {
            // Pas de pastille pour lock_state (verrouillé/déverrouillé) :
            // confirmé en jeu (voir LogDoorStateTransition) que le jeu
            // n'envoie qu'une valeur initiale pour ce champ, jamais mise à
            // jour quand on verrouille/déverrouille réellement — l'afficher
            // induirait en erreur (info figée qui a l'air à jour). open_state
            // (ouvert/fermé), lui, suit bien l'état réel.
            var open = doors.OpenState == VehicleDoorState.Types.DoorOpenState.Opened;
            chips.Add(new(open ? "PORTE OUVERTE" : "PORTE FERMÉE", open ? OverlayChip.ColorMinor : OverlayChip.ColorOff));
        }
        chips.Add(BoolChip("FEUX", state.LightsEnabled));
        _overlayWindow?.SetVehicleComponents(chips);
    }

    private static string AnnunciatorColor(VehicleAnnunciator.Types.AnnunciatorState state) => state switch
    {
        VehicleAnnunciator.Types.AnnunciatorState.Nominal => OverlayChip.ColorNominal,
        VehicleAnnunciator.Types.AnnunciatorState.Off => OverlayChip.ColorOff,
        VehicleAnnunciator.Types.AnnunciatorState.MinorFlashing or VehicleAnnunciator.Types.AnnunciatorState.MinorOn => OverlayChip.ColorMinor,
        VehicleAnnunciator.Types.AnnunciatorState.MajorFlashing or VehicleAnnunciator.Types.AnnunciatorState.MajorOn => OverlayChip.ColorMajor,
        _ => OverlayChip.ColorUnknown,
    };

    private void UpdateOverlayFromTelemetryAnnunciators(TelemetryStreamResponse frame)
    {
        var a = frame.Vehicle?.State?.Annunciators;
        if (a is null) return;
        _overlayWindow?.SetAnnunciators(new List<OverlayChip>
        {
            new("PWR", AnnunciatorColor(a.Pwr)),
            new("WPN", AnnunciatorColor(a.Wpn)),
            new("THR", AnnunciatorColor(a.Thr)),
            new("SHLD", AnnunciatorColor(a.Shld)),
            new("COOL", AnnunciatorColor(a.Cool)),
            new("QDRV", AnnunciatorColor(a.Qdrv)),
            new("RADR", AnnunciatorColor(a.Radr)),
            new("PROX", AnnunciatorColor(a.Prox)),
            new("HIT", AnnunciatorColor(a.Hit)),
            new("MISL", AnnunciatorColor(a.Misl)),
        });
    }

    private void UpdateOverlayFromTelemetryPower(TelemetryStreamResponse frame)
    {
        var p = frame.Vehicle?.State?.Power;
        if (p is null) return;
        _overlayWindow?.SetPower(new List<OverlayChip>
        {
            BoolChip("RÉACT", p.Powerplants),
            BoolChip("MOT", p.Engines),
            BoolChip("ARMES", p.Weapons),
            BoolChip("REFROID", p.Coolers),
            BoolChip("VIE", p.LifeSupport),
            BoolChip("GRAV", p.GravityGenerators),
            BoolChip("CAPT", p.Sensors),
            BoolChip("BLD-GÉN", p.ShieldGenerators),
            BoolChip("BLD-ÉM", p.ShieldEmitters),
        });
    }

    /// <summary>Niveau global + santé par face (ordre avant/arrière/gauche/droite ou bulle — voir TelemetryShieldFaceLabel pour l'équivalent parlé).</summary>
    private void UpdateOverlayFromTelemetryShields(TelemetryStreamResponse frame)
    {
        var s = frame.Vehicle?.State?.Shields;
        if (s is null) return;
        var lines = new List<string> { TelemetryLine("NIVEAU", $"{s.Level * 100:0}%") };
        if (s.Faces.Count > 0) lines.Add(string.Join(" / ", s.Faces.Select(f => $"{f * 100:0}%")));
        _overlayWindow?.SetShields(string.Join("\n", lines));
    }

    private void UpdateOverlayFromTelemetryMasterMode(TelemetryStreamResponse frame)
    {
        var m = frame.Vehicle?.State?.MasterMode;
        if (m is null) return;
        var mode = m.Mode switch
        {
            VehicleMasterMode.Navigation => "NAV",
            VehicleMasterMode.Scm => "SCM",
            VehicleMasterMode.Stealth => "STEALTH",
            _ => "—",
        };
        _overlayWindow?.SetMasterMode(m.Spooled ? $"{mode} (SPOOL)" : mode);
    }

    private void UpdateOverlayFromTelemetryGForce(TelemetryStreamResponse frame)
    {
        var gauge = frame.Vehicle?.State?.Flight?.Instruments?.GMeter;
        if (gauge is null) return;
        _overlayWindow?.SetGForce(gauge.Current, gauge.Max);
    }

    private void UpdateOverlayFromTelemetryBoost(TelemetryStreamResponse frame)
    {
        var boost = frame.Vehicle?.State?.Flight?.Instruments?.Boost;
        if (boost is null) return;
        var outputLabel = boost.Engaged ? TelemetryLine("SORTIE", $"{boost.Output * 100:0}%") : TelemetryLine("SORTIE", "OFF");
        var reservesLabel = TelemetryLine("RÉSERVES", $"{boost.Reserves * 100:0}%");
        _overlayWindow?.SetBoost(outputLabel, boost.Engaged ? boost.Output : 0, reservesLabel, boost.Reserves, boost.Critical);
    }

    private void UpdateOverlayFromTelemetryFuel(TelemetryStreamResponse frame)
    {
        var instruments = frame.Vehicle?.State?.Flight?.Instruments;
        if (instruments is null) return;
        var h2Label = TelemetryLine("H2", $"{instruments.HydrogenFuel * 100:0}%");
        string? quantumLabel = null;
        double? quantumRatio = null;
        if (instruments.HasQuantumFuel)
        {
            quantumLabel = TelemetryLine("QUANTIQUE", $"{instruments.QuantumFuel * 100:0}%");
            quantumRatio = instruments.QuantumFuel;
        }
        _overlayWindow?.SetFuel(h2Label, instruments.HydrogenFuel, quantumLabel, quantumRatio);
    }

    private void UpdateOverlayFromTelemetryFlightInstruments(TelemetryStreamResponse frame)
    {
        var instruments = frame.Vehicle?.State?.Flight?.Instruments;
        if (instruments is null) return;
        var parts = new List<string> { $"{instruments.Speed:0} m/s", $"Cap {instruments.Heading:0}°" };
        if (instruments.HasAltitude) parts.Add($"Alt {instruments.Altitude:0}m");
        _overlayWindow?.SetFlightInstruments(string.Join(" · ", parts));
    }

    /// <summary>Simplifié (recul tir + stick shaker uniquement) : les 6 valeurs résistance/amortissement par axe restent disponibles dans le dump debug JSON pour qui en a besoin.</summary>
    private void UpdateOverlayFromTelemetryForceFeedback(TelemetryStreamResponse frame)
    {
        var ff = frame.ForceFeedback;
        if (ff is null) return;
        _overlayWindow?.SetForceFeedback($"Recul {ff.Gunfire * 100:0}% · Stick-shaker {ff.StickShaker * 100:0}%");
    }

    private void UpdateOverlayFromTelemetryIfcsToggles(TelemetryStreamResponse frame)
    {
        var s = frame.Vehicle?.State?.Flight?.Settings;
        if (s is null) return;
        _overlayWindow?.SetIfcsToggles(new List<OverlayChip>
        {
            AvailabilityChip("COUPLED", s.IfcsCoupled),
            AvailabilityChip("ESP", s.IfcsEsp),
            AvailabilityChip("G-COMP", s.IfcsGravityCompensation),
            AvailabilityChip("G-SAFE", s.IfcsGSafe),
            AvailabilityChip("CRUISE", s.IfcsCruiseMode),
            BoolChip("SPACEBRK", s.IfcsSpacebreakEnablesBoost),
            AvailabilityChip("SPD-LIM", s.IfcsSpeedLimiter),
            AvailabilityChip("PROX-AST", s.IfcsProximityAssist),
            AvailabilityChip("PROX-LAND", s.IfcsProximityAssistLanding),
            AvailabilityChip("STAB", s.IfcsStability),
            AvailabilityChip("CORE", s.IfcsCore),
            BoolChip("HUD-SCM", s.AdvancedHudEnabledScm),
            BoolChip("HUD-NAV", s.AdvancedHudEnabledNav),
            BoolChip("HUD-LBL", s.AdvancedHudLabels),
            BoolChip("COURSE", s.CoursePrediction),
            AvailabilityChip("WIND", s.IfcsWindCompensation),
            BoolChip("G-SAFE-DIS", s.IfcsGSafeDisabledByBoost),
            AvailabilityChip("CMD-BEHAV", s.IfcsCommandBehaviour),
            BoolChip("LT-AMP", s.FlightLightAmplification),
        });
    }

    private void UpdateOverlayFromTelemetryActorStatus(TelemetryStreamResponse frame)
    {
        var a = frame.Actor?.State;
        if (a is null) return;
        var locomotion = a.Locomotion switch
        {
            ActorLocomotionState.OnFoot => "À PIED",
            ActorLocomotionState.Eva => "EVA",
            ActorLocomotionState.Seated => a.CrewRole switch
            {
                ActorCrewRole.Pilot => "PILOTE",
                ActorCrewRole.Gunner => "TOURELLE",
                _ => "ASSIS",
            },
            _ => "—",
        };
        _overlayWindow?.SetActorStatus($"{locomotion}\n{a.UecBalance:N0} aUEC");
    }

    private void UpdateOverlayFromTelemetryActorVitals(TelemetryStreamResponse frame)
    {
        var v = frame.Actor?.Vitals;
        if (v is null) return;
        static double? Pct(Gauge g) => g.Max > 0 ? g.Current / g.Max * 100 : null;
        _overlayWindow?.SetActorVitals(Pct(v.Health), Pct(v.Oxygen), Pct(v.Hunger), Pct(v.Thirst), v.HeartRate);
    }

    /// <summary>
    /// Vert (sûr) entre -40°C et +50°C, orange (vigilance, combinaison
    /// recommandée) jusqu'à -60°C/+70°C, rouge (danger) au-delà — seuils
    /// donnés par l'utilisateur, pas une valeur officielle du jeu.
    /// </summary>
    private static string EnvironmentTemperatureColor(float celsius) => celsius switch
    {
        < -60f or > 70f => OverlayChip.ColorMajor,
        < -40f or > 50f => OverlayChip.ColorMinor,
        _ => OverlayChip.ColorNominal,
    };

    /// <summary>
    /// Vert sous 50, orange de 50 à 175 (inclus), rouge au-delà — seuils
    /// donnés par l'utilisateur, pas une valeur officielle du jeu (l'unité
    /// exacte de ambient_radiation_rate n'est pas documentée par le SDK).
    /// </summary>
    private static string EnvironmentRadiationColor(float rate) => rate switch
    {
        > 175f => OverlayChip.ColorMajor,
        >= 50f => OverlayChip.ColorMinor,
        _ => OverlayChip.ColorNominal,
    };

    private void UpdateOverlayFromTelemetryEnvironment(TelemetryStreamResponse frame)
    {
        var e = frame.Actor?.Environment;
        if (e is null) return;
        var chips = new List<OverlayChip>
        {
            new($"TEMP. {e.ExternalTemperature:0}°C", EnvironmentTemperatureColor(e.ExternalTemperature)),
            new($"RADIATION {e.AmbientRadiationRate:0.00}", EnvironmentRadiationColor(e.AmbientRadiationRate)),
            new(e.BreathableAtmosphere ? "RESPIRABLE" : "NON RESPIRABLE", e.BreathableAtmosphere ? OverlayChip.ColorNominal : OverlayChip.ColorMajor),
        };
        _overlayWindow?.SetEnvironment(chips);
    }

    /// <summary>
    /// Couleur d'une pastille d'arme individuelle (WeaponState) : grise si
    /// exclue du preset actif (choix voulu, pas une panne), rouge si non
    /// alimentée, orange si alimentée mais pas encore prête à tirer
    /// (sécurité, calibrage...), verte sinon.
    /// </summary>
    private static string WeaponStateColor(WeaponState w) => w switch
    {
        { ContainedInPreset: false } => OverlayChip.ColorOff,
        { IsPowered: false } => OverlayChip.ColorMajor,
        { ReadyToFire: false } => OverlayChip.ColorMinor,
        _ => OverlayChip.ColorNominal,
    };

    private void UpdateOverlayFromTelemetryWeapons(TelemetryStreamResponse frame)
    {
        var w = frame.Weapons;
        if (w is null) return;
        var lines = new List<string> { TelemetryLine("PRESET", w.PresetIndex.ToString()) };
        foreach (var cm in w.Countermeasures)
        {
            var label = cm.Type == Countermeasures.Types.CountermeasureType.Decoy ? "LEURRES" : "BROUILLAGE";
            lines.Add(TelemetryLine(label, cm.Amount.ToString()));
        }
        _overlayWindow?.SetWeapons(string.Join("\n", lines));
        _overlayWindow?.SetWeaponsList(w.Weapons.Select(x => new OverlayChip(x.Name.ToUpperInvariant(), WeaponStateColor(x))).ToList());
        if (w.Settings is { } s)
        {
            _overlayWindow?.SetWeaponsSettings(new List<OverlayChip>
            {
                BoolChip("CONV-FALLBK", s.FallbackConvergenceDistance),
                BoolChip("MAG-UI", s.MagnifiedUi),
                BoolChip("PRE-LINES", s.PrecisionLines),
                BoolChip("STAGGER", s.StaggeredFire),
                BoolChip("LAG-PIPS", s.UseLagPips),
                BoolChip("1-PIP", s.UseSinglePips),
                BoolChip("FADE-PIPS", s.UseFadingPips),
                BoolChip("GIMBALS", s.GimbalsLocked),
            });
        }
    }

    /// <summary>Visibilité contextuelle du tableau de bord selon le poste (voir OverlayWindow.SetSeatContext/SeatRelevance) — réutilise ClassifyActorSeat, déjà utilisée pour le changement de profil automatique.</summary>
    private void UpdateOverlayContextualVisibility(TelemetryStreamResponse frame)
    {
        _overlayWindow?.SetSeatContext(ClassifyActorSeat(frame.Actor?.State));
    }

    /// <summary>
    /// Position simplifiée du joueur (à pied/EVA/poste pilote/tourelle/autre poste), déduite d'ActorState.Locomotion+CrewRole — voir UpdateOrbPilotGate et ApplyProfileSwitchFromActorState. null si la télémétrie n'a pas encore livré cette donnée.
    /// Public (pas private) : OverlayWindow (namespace NovaVox.App.Overlay) s'en sert pour la visibilité contextuelle du tableau de bord télémétrie — voir OverlayWindow.SetSeatContext, lui-même public comme les autres SetXxx de cette fenêtre (internal entraînerait CS0051, SetSeatContext étant public).
    /// </summary>
    public enum ActorSeatCategory { OnFoot, Eva, Pilot, Gunner, Captain, MissileOnly, OtherSeat }

    private static ActorSeatCategory? ClassifyActorSeat(ActorState? state) => state?.Locomotion switch
    {
        ActorLocomotionState.OnFoot => ActorSeatCategory.OnFoot,
        ActorLocomotionState.Eva => ActorSeatCategory.Eva,
        ActorLocomotionState.Seated => state.CrewRole switch
        {
            ActorCrewRole.Pilot => ActorSeatCategory.Pilot,
            ActorCrewRole.Gunner => ActorSeatCategory.Gunner,
            _ => ClassifyOtherSeat(state.SeatName),
        },
        _ => null,
    };

    /// <summary>
    /// Distingue le poste capitaine et le poste missiles d'un poste
    /// "autre" générique — ActorCrewRole ne distingue que Pilot/Gunner/Crew
    /// (tous les autres postes valent "Crew"), donc seul le nom technique
    /// du siège (ActorState.SeatName) permet cette distinction plus fine,
    /// ex. "RSI_Polaris_Seat_Captain_1001796829952" ou
    /// "RSI_Polaris_Seat_Bridge_MissileOnly..." (mots-clés identiques d'un
    /// vaisseau à l'autre d'après les relevés in-jeu) — tout le reste
    /// (co-pilote, ingénieur, poste non reconnu...) retombe sur OtherSeat.
    /// </summary>
    private static ActorSeatCategory ClassifyOtherSeat(string seatName)
    {
        if (seatName.Contains("Captain", StringComparison.OrdinalIgnoreCase)) return ActorSeatCategory.Captain;
        if (seatName.Contains("MissileOnly", StringComparison.OrdinalIgnoreCase)) return ActorSeatCategory.MissileOnly;
        return ActorSeatCategory.OtherSeat;
    }

    /// <summary>
    /// Journalise (toujours visible dans le journal système, pas seulement
    /// en Mode debug) chaque VRAIE bascule de position détectée par la
    /// télémétrie (locomotion/poste bruts + catégorie déduite) — pour
    /// diagnostiquer un changement de profil automatique ou un masquage de
    /// bulle qui ne réagit pas, sans devoir lire le dump JSON complet du
    /// Mode debug. Indépendante de TelemetryAutoSwitchProfile : fonctionne
    /// même si cette option est désactivée.
    /// </summary>
    private void LogActorSeatTransition(TelemetryStreamResponse frame)
    {
        var state = frame.Actor?.State;
        if (state is null) return;
        var category = ClassifyActorSeat(state);
        if (category == _lastLoggedActorSeatCategory) return;
        _lastLoggedActorSeatCategory = category;
        var categoryText = category?.ToString() ?? "inconnue";
        AppendLog($"[Télémétrie] Position détectée : locomotion={state.Locomotion}, poste={state.CrewRole}, siège=\"{state.SeatName}\" -> catégorie = {categoryText}.", "info");
    }

    /// <summary>
    /// Journalise (log normal, toujours visible, indépendant du Mode debug)
    /// chaque changement d'état des portes du vaisseau — voir
    /// UpdateOverlayFromTelemetryVehicleComponents pour l'affichage dans
    /// l'overlay lui-même. Sert surtout à diagnostiquer si le jeu envoie
    /// réellement une valeur différente d'UNSPECIFIED (0) pour lock_state
    /// quand on verrouille/déverrouille : le JSON brut du Mode debug
    /// (Réglages > 📡 Télémétrie) se rafraîchit ~20 fois par seconde, ce qui
    /// rend quasi impossible d'y faire défiler/copier quoi que ce soit — ce
    /// journal-ci, lui, n'ajoute une ligne qu'à un VRAI changement, comme
    /// LogActorSeatTransition ci-dessus pour la position du joueur.
    /// </summary>
    private void LogDoorStateTransition(TelemetryStreamResponse frame)
    {
        var doors = frame.Vehicle?.State?.Doors;
        if (doors is null) return;
        var state = (doors.OpenState, doors.LockState);
        if (_lastLoggedDoorState == state) return;
        _lastLoggedDoorState = state;
        AppendLog($"[Télémétrie] État des portes détecté : open_state={doors.OpenState}, lock_state={doors.LockState}.", "info");
    }

    /// <summary>
    /// Masque/réaffiche la bulle de Nova selon Réglages > Bulle > "Masquer
    /// hors du siège pilote" (OrbConfig.HideWithoutPilotSeat) — voir
    /// ApplyOrbPilotVisibility. Ne retient que le passage pilote/pas-pilote,
    /// pour ne réévaluer l'affichage qu'à une vraie bascule (pas à chaque
    /// frame, ~20/s).
    /// </summary>
    private void UpdateOrbPilotGate(TelemetryStreamResponse frame)
    {
        var category = ClassifyActorSeat(frame.Actor?.State);
        if (category is null) return;
        var piloting = category == ActorSeatCategory.Pilot;
        if (_telemetryActorPiloting == piloting) return;
        _telemetryActorPiloting = piloting;
        ApplyOrbPilotVisibility();
    }

    /// <summary>
    /// S'ajoute (jamais à la place) aux conditions d'affichage déjà en place
    /// pour la bulle (OrbConfig.Enabled, mode déplacement _orbMoveMode) — ne
    /// fait rien tant que l'état du joueur est inconnu
    /// (_telemetryActorPiloting == null, ex. télémétrie désactivée ou
    /// aucune frame Actor reçue), pour ne jamais masquer la bulle à tort
    /// faute de données.
    /// </summary>
    private void ApplyOrbPilotVisibility()
    {
        if (_orbWindow is null || !_state.Orb.Enabled || _orbMoveMode) return;
        var shouldHide = _state.Orb.HideWithoutPilotSeat && _telemetryActorPiloting == false;
        if (shouldHide) { if (_orbWindow.IsVisible) _orbWindow.Hide(); }
        else { if (!_orbWindow.IsVisible) _orbWindow.Show(); }
    }

    /// <summary>
    /// Change automatiquement de profil de commandes selon la position du
    /// joueur (Réglages > 📡 Télémétrie > Changement de profil automatique)
    /// — ne réagit qu'à une vraie bascule de position (jamais à chaque
    /// frame, ~20/s), et seulement si un profil est réellement configuré
    /// pour cette position et existe toujours parmi les profils du mode de
    /// jeu courant (il a pu être supprimé depuis). _lastActorSeatCategory
    /// est mis à jour MÊME si l'option est désactivée (contrairement à
    /// avant) : sinon, l'activer en cours de partie ne déclencherait un
    /// changement qu'à la PROCHAINE bascule de position, jamais pour la
    /// position déjà occupée au moment de l'activation. Chaque cas où
    /// aucun changement n'a lieu est journalisé avec sa raison, pour
    /// diagnostiquer sans deviner (position sans profil assigné, profil
    /// assigné introuvable, ou déjà actif).
    /// </summary>
    private void ApplyProfileSwitchFromActorState(TelemetryStreamResponse frame)
    {
        var category = ClassifyActorSeat(frame.Actor?.State);
        if (category is null || category == _lastActorSeatCategory) return;
        _lastActorSeatCategory = category;
        if (!_state.Ai.TelemetryAutoSwitchProfile) return;

        var profileId = category switch
        {
            ActorSeatCategory.OnFoot => _state.Ai.TelemetryProfileOnFoot,
            ActorSeatCategory.Eva => _state.Ai.TelemetryProfileEva,
            ActorSeatCategory.Pilot => _state.Ai.TelemetryProfilePilot,
            ActorSeatCategory.Gunner => _state.Ai.TelemetryProfileGunner,
            ActorSeatCategory.Captain => _state.Ai.TelemetryProfileCaptain,
            ActorSeatCategory.MissileOnly => _state.Ai.TelemetryProfileMissileOnly,
            ActorSeatCategory.OtherSeat => _state.Ai.TelemetryProfileOtherSeat,
            _ => "",
        };
        if (string.IsNullOrEmpty(profileId))
        {
            AppendLog($"[Télémétrie] Aucun profil assigné à la position \"{category}\" (Réglages > 📡 Télémétrie > Changement de profil automatique) — profil inchangé.", "info");
            return;
        }
        if (profileId == _state.CommandStore.ActiveProfileId) return;
        var profile = _state.Profiles.FirstOrDefault(p => p.Id == profileId);
        if (profile is null)
        {
            AppendLog($"[Télémétrie] Le profil assigné à la position \"{category}\" est introuvable parmi les profils actuels (supprimé, ou mode de jeu différent) — profil inchangé.", "warning");
            return;
        }

        _state.SwitchProfile(profileId);
        CommandsList.ItemsSource = null;
        InitializeCommandsList();
        SelectActiveProfileInCombo();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.profile.active"), profile.Name), "info");
    }

    /// <summary>Annonce vocale un vrai changement de CrimeStat (jamais à la première frame reçue : _lastTelemetryCrimeStat vaut alors null, donc "inconnu -> valeur actuelle" n'est pas un changement à annoncer, juste l'état de départ).</summary>
    private void AnnounceTelemetryCrimeStatChange(TelemetryStreamResponse frame)
    {
        var actorState = frame.Actor?.State;
        if (actorState is null) return;
        var crimeStat = actorState.CrimeStat;
        var previous = _lastTelemetryCrimeStat;
        _lastTelemetryCrimeStat = crimeStat;
        if (previous is null || previous == crimeStat || !_state.Ai.TelemetryAnnounceCrimeStat) return;

        var lang = _state.Ai.UiLanguage;
        var text = string.Format(UiLocalization.T(lang, "log.telemetry.crimeStatChanged"), crimeStat);
        AppendLog(text, crimeStat > previous ? "warning" : "info");
        EnsureTestTts();
        _testTts!.Speak(text);
    }

    /// <summary>Annonce la destination/ETA seulement à la BASCULE vers "en voyage" (jamais à chaque frame tant qu'on y reste déjà) — voir QuantumTravelState.</summary>
    private void AnnounceTelemetryQuantumTravelStart(TelemetryStreamResponse frame)
    {
        var travel = frame.Vehicle?.State?.QuantumTravel;
        if (travel is null)
        {
            _lastTelemetryQuantumState = null;
            _telemetryQuantumTravelTotalEtaSeconds = null;
            _telemetryQuantumHalfwayAnnounced = false;
            return;
        }
        var previous = _lastTelemetryQuantumState;
        _lastTelemetryQuantumState = travel.State;
        if (travel.State != QuantumTravelState.Traveling)
        {
            _telemetryQuantumTravelTotalEtaSeconds = null;
            _telemetryQuantumHalfwayAnnounced = false;
            return;
        }
        if (previous == QuantumTravelState.Traveling) return;

        _telemetryQuantumTravelTotalEtaSeconds = travel.HasEtaSeconds ? travel.EtaSeconds : null;
        _telemetryQuantumHalfwayAnnounced = false;
        if (!_state.Ai.TelemetryAnnounceQuantumEta) return;

        var lang = _state.Ai.UiLanguage;
        var destination = travel.Destination?.DisplayName;
        string text;
        if (destination is not null && travel.HasEtaSeconds)
            text = string.Format(UiLocalization.T(lang, "log.telemetry.quantumTravelStartedWithDestinationAndEta"), destination, FormatEtaSeconds(travel.EtaSeconds, lang));
        else if (destination is not null)
            text = string.Format(UiLocalization.T(lang, "log.telemetry.quantumTravelStartedWithDestination"), destination);
        else
            text = UiLocalization.T(lang, "log.telemetry.quantumTravelStarted");

        AppendLog(text, "info");
        EnsureTestTts();
        _testTts!.Speak(text);
    }

    private static string FormatEtaSeconds(float seconds, string lang)
    {
        var total = Math.Max(0, (int)Math.Round(seconds));
        var minutes = total / 60;
        var secs = total % 60;
        var secondWord = UiLocalization.T(lang, secs == 1 ? "log.telemetry.unit.second.one" : "log.telemetry.unit.second.many");
        if (minutes <= 0) return string.Format(UiLocalization.T(lang, "log.telemetry.etaSecondsOnly"), secs, secondWord);

        var minuteWord = UiLocalization.T(lang, minutes == 1 ? "log.telemetry.unit.minute.one" : "log.telemetry.unit.minute.many");
        return string.Format(UiLocalization.T(lang, "log.telemetry.etaMinutesSeconds"), minutes, minuteWord, secs, secondWord);
    }

    /// <summary>Durée minimale d'un trajet pour que l'annonce "mi-parcours" ait lieu — en dessous, le trajet est trop court pour que ça ait un sens.</summary>
    private const float TelemetryQuantumHalfwayMinTripSeconds = 30f;

    /// <summary>
    /// Annonce une seule fois la moitié d'un trajet de voyage quantique, en comparant l'ETA en
    /// direct à la moitié de l'ETA relevé au tout début du trajet
    /// (_telemetryQuantumTravelTotalEtaSeconds, posé par AnnounceTelemetryQuantumTravelStart)
    /// — la télémétrie ne fournit pas de durée totale, seulement un ETA qui diminue en direct.
    /// </summary>
    private void AnnounceTelemetryQuantumHalfway(TelemetryStreamResponse frame)
    {
        var travel = frame.Vehicle?.State?.QuantumTravel;
        if (travel is null || travel.State != QuantumTravelState.Traveling) return;
        if (_telemetryQuantumHalfwayAnnounced) return;
        if (_telemetryQuantumTravelTotalEtaSeconds is not { } total || total < TelemetryQuantumHalfwayMinTripSeconds) return;
        if (!travel.HasEtaSeconds || travel.EtaSeconds > total / 2f) return;

        _telemetryQuantumHalfwayAnnounced = true;
        if (!_state.Ai.TelemetryAnnounceQuantumHalfway) return;

        var lang = _state.Ai.UiLanguage;
        var destination = travel.Destination?.DisplayName;
        var text = destination is not null
            ? string.Format(UiLocalization.T(lang, "log.telemetry.quantumTravelHalfwayWithDestination"), destination)
            : UiLocalization.T(lang, "log.telemetry.quantumTravelHalfway");

        AppendLog(text, "info");
        EnsureTestTts();
        _testTts!.Speak(text);
    }

    /// <summary>
    /// Annonce le compte à rebours avant la fin d'un saut quantique ("Sortie du saut
    /// quantique dans 10/5 secondes", une seule fois chacune par trajet) en comparant l'ETA
    /// en direct à ces deux seuils, puis l'arrivée elle-même ("Sortie du saut quantique") à
    /// la bascule hors de l'état "en voyage" — deux réglages séparés (compte à rebours /
    /// arrivée) pour pouvoir les activer indépendamment.
    /// </summary>
    private void AnnounceTelemetryQuantumExitCountdown(TelemetryStreamResponse frame)
    {
        var travel = frame.Vehicle?.State?.QuantumTravel;
        if (travel is null)
        {
            _lastTelemetryQuantumStateForExit = null;
            _telemetryQuantumExit10sAnnounced = false;
            _telemetryQuantumExit5sAnnounced = false;
            return;
        }

        var previous = _lastTelemetryQuantumStateForExit;
        _lastTelemetryQuantumStateForExit = travel.State;

        if (travel.State != QuantumTravelState.Traveling)
        {
            if (previous == QuantumTravelState.Traveling && _state.Ai.TelemetryAnnounceQuantumExit)
            {
                var lang = _state.Ai.UiLanguage;
                var text = UiLocalization.T(lang, "log.telemetry.quantumTravelExited");
                AppendLog(text, "info");
                EnsureTestTts();
                _testTts!.Speak(text);
            }
            _telemetryQuantumExit10sAnnounced = false;
            _telemetryQuantumExit5sAnnounced = false;
            return;
        }

        if (!travel.HasEtaSeconds) return;

        var total = _telemetryQuantumTravelTotalEtaSeconds;
        var seconds10 = _state.Ai.TelemetryQuantumExitCountdown10Seconds;
        var seconds5 = _state.Ai.TelemetryQuantumExitCountdown5Seconds;

        if (!_telemetryQuantumExit10sAnnounced && travel.EtaSeconds <= seconds10 + _state.Ai.TelemetryQuantumExitCountdown10LeadSeconds)
        {
            _telemetryQuantumExit10sAnnounced = true;
            if (_state.Ai.TelemetryAnnounceQuantumExitCountdown && total is { } total10 && total10 >= _state.Ai.TelemetryQuantumExitCountdown10MinTripSeconds)
            {
                var text = FormatPercentPhrase(EffectiveTelemetryQuantumExitCountdown10Phrase, (int)Math.Round(seconds10));
                AppendLog(text, "info");
                EnsureTestTts();
                _testTts!.Speak(text);
            }
        }

        if (!_telemetryQuantumExit5sAnnounced && travel.EtaSeconds <= seconds5 + _state.Ai.TelemetryQuantumExitCountdown5LeadSeconds)
        {
            _telemetryQuantumExit5sAnnounced = true;
            if (_state.Ai.TelemetryAnnounceQuantumExitCountdown && total is { } total5 && total5 >= _state.Ai.TelemetryQuantumExitCountdown5MinTripSeconds)
            {
                var text = FormatPercentPhrase(EffectiveTelemetryQuantumExitCountdown5Phrase, (int)Math.Round(seconds5));
                AppendLog(text, "info");
                EnsureTestTts();
                _testTts!.Speak(text);
            }
        }
    }

    /// <summary>Texte effectivement annoncé/testé pour la 1ère annonce du compte à rebours quantique — la phrase personnalisée si renseignée, sinon le texte par défaut localisé, avec le nombre de secondes en paramètre {0}.</summary>
    private string EffectiveTelemetryQuantumExitCountdown10Phrase =>
        _state.Ai.TelemetryQuantumExitCountdown10Phrase.Trim() is { Length: > 0 } custom ? custom : UiLocalization.T(_state.Ai.UiLanguage, "log.telemetry.quantumTravelExitCountdown");

    /// <summary>Texte effectivement annoncé/testé pour la 2e annonce — même logique que EffectiveTelemetryQuantumExitCountdown10Phrase.</summary>
    private string EffectiveTelemetryQuantumExitCountdown5Phrase =>
        _state.Ai.TelemetryQuantumExitCountdown5Phrase.Trim() is { Length: > 0 } custom ? custom : UiLocalization.T(_state.Ai.UiLanguage, "log.telemetry.quantumTravelExitCountdown");

    /// <summary>Seuil de bouclier "critique" (ratio 0.0-1.0 d'une face) — voir VehicleShields.faces.</summary>
    private const double TelemetryShieldCriticalThreshold = 0.15;

    /// <summary>
    /// Avertit une seule fois par face tant qu'elle reste sous le seuil
    /// (_telemetryShieldCriticalFacesAnnounced), pour ne pas répéter la même
    /// alerte ~20 fois par seconde — elle redevient annonçable dès que
    /// cette face repasse au-dessus du seuil (bouclier régénéré).
    /// </summary>
    private void AnnounceTelemetryShieldCritical(TelemetryStreamResponse frame)
    {
        var shields = frame.Vehicle?.State?.Shields;
        if (shields is null)
        {
            _telemetryShieldCriticalFacesAnnounced.Clear();
            _lastTelemetryMasterModeForShields = null;
            return;
        }
        var mode = frame.Vehicle?.State?.MasterMode?.Mode;
        var previousMode = _lastTelemetryMasterModeForShields;
        _lastTelemetryMasterModeForShields = mode;
        // En mode NAV, le bouclier est désactivé par le jeu (niveau à 0) : ce n'est pas une alerte, juste l'état normal du mode.
        if (mode == VehicleMasterMode.Navigation)
        {
            _telemetryShieldCriticalFacesAnnounced.Clear();
            return;
        }
        if (!_state.Ai.TelemetryAnnounceShieldCritical) return;

        // À la sortie du mode NAV, le bouclier se réactive et remonte progressivement depuis 0 : il traverse
        // brièvement le seuil "critique" le temps de remonter, sans qu'il s'agisse d'une vraie alerte.
        var justLeftNav = previousMode == VehicleMasterMode.Navigation;

        var lang = _state.Ai.UiLanguage;
        for (var i = 0; i < shields.Faces.Count; i++)
        {
            if (shields.Faces[i] > TelemetryShieldCriticalThreshold)
            {
                _telemetryShieldCriticalFacesAnnounced.Remove(i);
                continue;
            }
            if (justLeftNav)
            {
                _telemetryShieldCriticalFacesAnnounced.Add(i); // pré-marquée sans l'annoncer : juste réactivée, pas réellement critique.
                continue;
            }
            if (!_telemetryShieldCriticalFacesAnnounced.Add(i)) continue; // déjà annoncée, toujours sous le seuil.

            var faceLabel = TelemetryShieldFaceLabel(shields.Faces.Count, i, lang);
            var text = string.Format(UiLocalization.T(lang, "log.telemetry.shieldCritical"), faceLabel);
            AppendLog(text, "warning");
            EnsureTestTts();
            _testTts!.Speak(text);
        }
    }

    /// <summary>Ordre des faces du bouclier, voir VehicleShields.faces : 1 (bulle), 2 (avant/arrière) ou 4 (par quadrant, avant/arrière/gauche/droite).</summary>
    private static string TelemetryShieldFaceLabel(int faceCount, int index, string lang) => faceCount switch
    {
        1 => UiLocalization.T(lang, "log.telemetry.shieldFace.bubble"),
        2 => UiLocalization.T(lang, index == 0 ? "log.telemetry.shieldFace.front" : "log.telemetry.shieldFace.back"),
        _ => UiLocalization.T(lang, index switch
        {
            0 => "log.telemetry.shieldFace.front",
            1 => "log.telemetry.shieldFace.back",
            2 => "log.telemetry.shieldFace.left",
            _ => "log.telemetry.shieldFace.right",
        }),
    };

    /// <summary>Un annonciateur MISL/HIT (AnnunciatorState) est-il dans un état d'alerte active, qu'il clignote ou reste fixe ?</summary>
    private static bool IsAnnunciatorActive(VehicleAnnunciator.Types.AnnunciatorState state) => state is
        VehicleAnnunciator.Types.AnnunciatorState.MinorFlashing or
        VehicleAnnunciator.Types.AnnunciatorState.MinorOn or
        VehicleAnnunciator.Types.AnnunciatorState.MajorFlashing or
        VehicleAnnunciator.Types.AnnunciatorState.MajorOn;

    /// <summary>Joue le son choisi pour une alerte (dossier sons_alertes, voir TelemetryAlertSounds) si la case est cochée et qu'un fichier a bien été sélectionné, à son propre volume (indépendant du volume général de la voix).</summary>
    private void PlayTelemetryAlertSound(bool enabled, string fileName, double volume)
    {
        if (!enabled || fileName.Length == 0) return;
        var path = Path.Combine(TelemetryAlertSoundsFolder, fileName);
        if (!File.Exists(path)) return;
        _ = SoundEffectPlayer.PlayFile(path, volume, _state.Audio.OutputDevice);
    }

    /// <summary>Texte effectivement annoncé/testé pour l'alerte missile — la phrase personnalisée si l'utilisateur en a renseigné une (Réglages > 📡 Télémétrie > Alertes), sinon le texte par défaut localisé.</summary>
    private string EffectiveTelemetryMissileIncomingPhrase =>
        _state.Ai.TelemetryMissileIncomingPhrase.Trim() is { Length: > 0 } custom ? custom : UiLocalization.T(_state.Ai.UiLanguage, "log.telemetry.missileIncoming");

    /// <summary>Texte effectivement annoncé/testé pour l'alerte tir reçu — même logique que EffectiveTelemetryMissileIncomingPhrase.</summary>
    private string EffectiveTelemetryHitPhrase =>
        _state.Ai.TelemetryHitPhrase.Trim() is { Length: > 0 } custom ? custom : UiLocalization.T(_state.Ai.UiLanguage, "log.telemetry.hitIncoming");

    /// <summary>Annonce vocale/son "Missile en approche" à la bascule du MISL vers un état actif (jamais à la première frame reçue, ni tant qu'il reste actif d'une frame à l'autre — voir _lastTelemetryMislActive).</summary>
    private void AnnounceTelemetryMissileIncoming(TelemetryStreamResponse frame)
    {
        var annunciators = frame.Vehicle?.State?.Annunciators;
        if (annunciators is null)
        {
            _lastTelemetryMislActive = null;
            return;
        }
        var active = IsAnnunciatorActive(annunciators.Misl);
        var previous = _lastTelemetryMislActive;
        _lastTelemetryMislActive = active;
        if (previous is null or true || !active) return;

        var now = DateTime.UtcNow;
        if (_lastTelemetryMissileAnnouncedAt is { } lastMissile && now - lastMissile < TimeSpan.FromSeconds(_state.Ai.TelemetryMissileIncomingAlertCooldownSeconds)) return;
        _lastTelemetryMissileAnnouncedAt = now;

        if (_state.Ai.TelemetryAnnounceMissileIncoming)
        {
            var text = EffectiveTelemetryMissileIncomingPhrase;
            AppendLog(text, "warning");
            EnsureTestTts();
            _testTts!.Speak(text);
        }
        PlayTelemetryAlertSound(_state.Ai.TelemetryMissileIncomingSoundEnabled, _state.Ai.TelemetryMissileIncomingSoundFile, _state.Ai.TelemetryMissileIncomingSoundVolume);
    }

    /// <summary>Annonce vocale/son "On s'fait tirer dessus" à la bascule du HIT vers un état actif — même logique que AnnounceTelemetryMissileIncoming.</summary>
    private void AnnounceTelemetryHit(TelemetryStreamResponse frame)
    {
        var annunciators = frame.Vehicle?.State?.Annunciators;
        if (annunciators is null)
        {
            _lastTelemetryHitActive = null;
            return;
        }
        var active = IsAnnunciatorActive(annunciators.Hit);
        var previous = _lastTelemetryHitActive;
        _lastTelemetryHitActive = active;
        if (previous is null or true || !active) return;

        var now = DateTime.UtcNow;
        if (_lastTelemetryHitAnnouncedAt is { } lastHit && now - lastHit < TimeSpan.FromSeconds(_state.Ai.TelemetryHitAlertCooldownSeconds)) return;
        _lastTelemetryHitAnnouncedAt = now;

        if (_state.Ai.TelemetryAnnounceHit)
        {
            var text = EffectiveTelemetryHitPhrase;
            AppendLog(text, "warning");
            EnsureTestTts();
            _testTts!.Speak(text);
        }
        PlayTelemetryAlertSound(_state.Ai.TelemetryHitSoundEnabled, _state.Ai.TelemetryHitSoundFile, _state.Ai.TelemetryHitSoundVolume);
    }

    private static float? GaugeRatio(Gauge? gauge) => gauge is { Max: > 0 } ? gauge.Current / gauge.Max : null;

    /// <summary>string.Format tolérant à une phrase personnalisée mal formée (ex. une accolade seule tapée par erreur) — se rabat sur le texte tel quel plutôt que de lever une exception en jeu.</summary>
    private static string FormatPercentPhrase(string phrase, int percent)
    {
        try { return string.Format(phrase, percent); }
        catch (FormatException) { return phrase; }
    }

    /// <summary>Lit les 7 données couvertes par l'alerte générique (voir TelemetryCriticalDataPoints.All) et déclenche l'alerte pour chacune — le bouclier a sa propre alerte dédiée (AnnounceTelemetryShieldCritical) et n'est pas repris ici.</summary>
    private void AnnounceTelemetryCriticalDataPoints(TelemetryStreamResponse frame)
    {
        var instruments = frame.Vehicle?.State?.Flight?.Instruments;
        AnnounceTelemetryCriticalDataPoint("hydrogenFuel", instruments?.HydrogenFuel);
        AnnounceTelemetryCriticalDataPoint("quantumFuel", instruments is { HasQuantumFuel: true } i ? i.QuantumFuel : null);
        AnnounceTelemetryCriticalDataPoint("boostReserves", instruments?.Boost?.Reserves);
        var vitals = frame.Actor?.Vitals;
        AnnounceTelemetryCriticalDataPoint("health", GaugeRatio(vitals?.Health));
        AnnounceTelemetryCriticalDataPoint("oxygen", GaugeRatio(vitals?.Oxygen));
        AnnounceTelemetryCriticalDataPoint("hunger", GaugeRatio(vitals?.Hunger));
        AnnounceTelemetryCriticalDataPoint("thirst", GaugeRatio(vitals?.Thirst));
    }

    /// <summary>
    /// Annonce une seule fois une donnée passée sous son seuil (comme
    /// AnnounceTelemetryShieldCritical, généralisé à n'importe quelle clé de
    /// TelemetryCriticalDataPoints.All) — redevient annonçable dès qu'elle
    /// repasse au-dessus du seuil. "ratio" à null (donnée indisponible pour
    /// ce vaisseau/cette frame) efface l'état mémorisé plutôt que d'annoncer.
    /// </summary>
    private void AnnounceTelemetryCriticalDataPoint(string key, float? ratio)
    {
        if (ratio is null || !_state.Ai.TelemetryCriticalAlertEnabled.TryGetValue(key, out var enabled) || !enabled)
        {
            _telemetryCriticalAlertedKeys.Remove(key);
            return;
        }
        var threshold = _state.Ai.TelemetryCriticalAlertThreshold.TryGetValue(key, out var t) ? t : TelemetryCriticalDataPoints.DefaultThreshold;
        if (ratio > threshold)
        {
            _telemetryCriticalAlertedKeys.Remove(key);
            return;
        }
        if (!_telemetryCriticalAlertedKeys.Add(key)) return; // déjà annoncée, toujours sous le seuil.

        var percent = (int)Math.Round(ratio.Value * 100);
        var info = TelemetryCriticalDataPoints.All.First(d => d.Key == key);
        var defaultPhrase = UiLocalization.T(_state.Ai.UiLanguage, info.DefaultPhraseLocalizationKey);
        var custom = _state.Ai.TelemetryCriticalAlertPhrase.TryGetValue(key, out var p) ? p.Trim() : "";
        var text = FormatPercentPhrase(custom.Length > 0 ? custom : defaultPhrase, percent);
        AppendLog(text, "warning");
        EnsureTestTts();
        _testTts!.Speak(text);
    }

    /// <summary>
    /// Réponse aux deux questions intégrées de télémétrie ("c'est quoi ma
    /// mission" / "comment est ma connexion", voir TelemetryVoiceTriggers)
    /// reconnues par VoiceCommandDispatcher — TelemetryVoiceQuery
    /// (VoiceOrchestrator) relaie VoiceActionKind.AskMissionStatus/
    /// AskConnectionDiagnostics jusqu'ici, où la réponse est construite à
    /// partir de la dernière frame reçue (_telemetryClient.LatestFrame) et
    /// prononcée, exactement comme les annonces automatiques ci-dessus.
    /// </summary>
    private void OnTelemetryVoiceQuery(VoiceActionKind kind)
    {
        var text = kind == VoiceActionKind.AskMissionStatus ? BuildMissionStatusSpeech() : BuildConnectionDiagnosticsSpeech();
        AppendLog(text, "info");
        EnsureTestTts();
        _testTts!.Speak(text);
    }

    private string BuildMissionStatusSpeech()
    {
        var lang = _state.Ai.UiLanguage;
        var frame = _telemetryClient?.LatestFrame;
        if (frame is null) return UiLocalization.T(lang, "log.telemetry.voice.notConnected");

        var details = frame.Actor?.State?.TrackedContract?.Details;
        if (details is null) return UiLocalization.T(lang, "log.telemetry.voice.noMission");

        var objective = details.CurrentObjective?.Text;
        return objective is not null
            ? string.Format(UiLocalization.T(lang, "log.telemetry.voice.missionStatusWithObjective"), details.Title, details.ObjectivesCompleted, details.ObjectivesTotal, objective)
            : string.Format(UiLocalization.T(lang, "log.telemetry.voice.missionStatus"), details.Title, details.ObjectivesCompleted, details.ObjectivesTotal);
    }

    /// <summary>Absent de la frame tant que "server.game.telemetry.debug.displayinfo" n'est pas activé en jeu — voir GameDebugInfo.</summary>
    private string BuildConnectionDiagnosticsSpeech()
    {
        var lang = _state.Ai.UiLanguage;
        var frame = _telemetryClient?.LatestFrame;
        if (frame is null) return UiLocalization.T(lang, "log.telemetry.voice.notConnected");

        var network = frame.Game?.Debug?.Network;
        if (network is null) return UiLocalization.T(lang, "log.telemetry.voice.debugInfoDisabled");

        var pingMs = (int)MathF.Round(network.PingMs);
        var lossPercent = MathF.Round(network.PacketLossPercent, 1);
        var server = frame.Game?.Debug?.Server;
        return server is not null
            ? string.Format(UiLocalization.T(lang, "log.telemetry.voice.connectionStatusWithServer"), pingMs, lossPercent, (int)MathF.Round(server.Fps))
            : string.Format(UiLocalization.T(lang, "log.telemetry.voice.connectionStatus"), pingMs, lossPercent);
    }

    // ------------------------------------------------------- Journal système

    /// <summary>
    /// Port de appendLog(msg, kind) (gui/script.js) : kind = "info" | "success" | "error" | "warning",
    /// plus "diagnostic" (propre au port .NET) : écrit dans Log/*.txt comme
    /// tout le reste, mais jamais affiché dans le journal système — pour
    /// les détails techniques verbeux (génération/lecture Piper, position
    /// de l'overlay...) utiles en cas de bug mais qui n'ont rien à faire
    /// dans le journal visible au quotidien.
    /// RichTextBox plutôt qu'un ItemsControl lié à une collection : seul un
    /// contrôle de texte permet à l'utilisateur de sélectionner/copier le
    /// journal, tout en gardant la couleur par kind (via des Run colorés).
    /// </summary>
    private void AppendLog(string message, string kind = "info")
    {
        AppLog.Append(NovaVoxPaths.BaseDirectory, message, kind);
        if (kind == "diagnostic") return;

        var brush = kind switch
        {
            "success" => (Brush)FindResource("SuccessBrush"),
            "error" => (Brush)FindResource("DangerBrush"),
            "warning" => (Brush)FindResource("AmberBrush"),
            _ => (Brush)FindResource("TextBrush"),
        };

        var paragraph = new Paragraph { Margin = new Thickness(0, 1, 0, 1) };
        paragraph.Inlines.Add(new Run($"{DateTime.Now:HH:mm:ss}  ") { Foreground = (Brush)FindResource("MutedBrush") });
        paragraph.Inlines.Add(new Run(message) { Foreground = brush, FontWeight = kind is "success" or "error" ? FontWeights.SemiBold : FontWeights.Normal });

        LogList.Document.Blocks.Add(paragraph);
        while (LogList.Document.Blocks.Count > MaxLogParagraphs) LogList.Document.Blocks.Remove(LogList.Document.Blocks.FirstBlock);
        LogList.ScrollToEnd();
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e) => LogList.Document.Blocks.Clear();

    private async void ListenToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_voiceOrchestrator is null) return;

        // VoiceOrchestrator.Start() charge le modèle Vosk de façon synchrone
        // (VoskModelCache.GetOrLoad -> new Model(...), plusieurs secondes au
        // premier chargement ou après un changement de modèle) et ouvre le
        // micro : appelé directement ici, ça bloquait tout le thread WPF
        // (fenêtre figée) le temps que l'écoute démarre. Les évènements de
        // VoiceOrchestrator sont déjà remontés via Dispatcher.BeginInvoke
        // (voir InitializeVoiceOrchestrator), donc Start()/Stop() peuvent
        // tourner sur un thread d'arrière-plan sans risque pour l'UI.
        ListenToggleButton.IsEnabled = false;
        try
        {
            if (_voiceOrchestrator.IsListening)
            {
                // ListeningChanged(false), déclenché par Stop(), remet l'indicateur
                // et le bouton à l'état arrêté (SetListenIndicator) une fois fait.
                await Task.Run(() => _voiceOrchestrator.Stop());
            }
            else
            {
                SetListenIndicator(null); // chargement : anneau orange + bouton rouge sombre + texte "Chargement..."
                var started = await Task.Run(() => _voiceOrchestrator.Start());
                if (!started)
                {
                    // Start() a échoué avant d'émettre ListeningChanged (pas de modèle
                    // sélectionné, exception...) : personne d'autre ne sort l'indicateur
                    // de l'état "chargement", il faut le faire ici.
                    SetListenIndicator(false);
                }
            }
        }
        finally
        {
            ListenToggleButton.IsEnabled = true;
        }
    }

    // État courant de l'indicateur d'écoute (voir SetListenIndicator), gardé
    // à part pour que RefreshListenStatusText/ApplyUiTranslations puissent
    // retraduire StatusLabelText/StatusText sans redeviner l'état à partir
    // de la couleur/visibilité de l'anneau.
    private bool? _listenIndicatorState = false; // false = arrêté par défaut, jamais null tant que SetListenIndicator(null) (chargement) n'a pas été appelé explicitement

    /// <summary>
    /// Indicateur d'écoute (remplace le simple point de couleur d'origine) :
    /// null = chargement (anneau orange tournant autour du point), true =
    /// écoute active (anneau bleu tournant), false = arrêté (anneau masqué,
    /// rien ne tourne). Le point de statut, lui, reste toujours affiché.
    /// Pilote aussi la couleur du bouton Engager/Couper l'écoute (rouge
    /// sombre tant qu'on n'est pas à l'arrêt) et le texte StatusLabelText/
    /// StatusText correspondant (voir RefreshListenStatusText), traduit
    /// dans la langue courante de l'interface.
    /// </summary>
    private void SetListenIndicator(bool? listening)
    {
        _listenIndicatorState = listening;

        if (listening is null || listening == true)
        {
            StatusSpinner.Stroke = (Brush)FindResource(listening is null ? "AmberBrush" : "AccentBrush");
            StatusSpinner.Visibility = Visibility.Visible;
            StatusSpinnerRotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, TimeSpan.FromSeconds(10)) { RepeatBehavior = RepeatBehavior.Forever });
            ListenToggleButton.Background = (Brush)FindResource("ListenBusyBrush");
        }
        else
        {
            StatusSpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            StatusSpinner.Visibility = Visibility.Collapsed;
            ListenToggleButton.ClearValue(Button.BackgroundProperty);
        }

        RefreshListenStatusText();
    }

    private void RefreshListenStatusText()
    {
        var lang = _state.Ai.UiLanguage;
        var (labelKey, subKey) = _listenIndicatorState switch
        {
            null => ("status.loading.label", "status.loading.sub"),
            true => ("status.active.label", "status.active.sub"),
            _ => ("status.idle.label", "status.idle.sub"),
        };
        StatusLabelText.Text = UiLocalization.T(lang, labelKey);
        StatusText.Text = UiLocalization.T(lang, subKey);
    }

    private void BrowseModel_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = UiLocalization.T(_state.Ai.UiLanguage, "filedialog.selectVoskModelFolder") };
        if (dialog.ShowDialog(this) != true) return;

        _state.Audio.ModelPath = dialog.FolderName;
        SaveAudioAndLog();
        ModelPathText.Text = dialog.FolderName;
    }

    // ------------------------------------------------------------- Thème

    /// <summary>
    /// Construit une seule fois la liste déroulante à partir de
    /// ThemeManager.AvailableThemes (id + libellé), puis sélectionne la
    /// palette du thème actuel sans déclencher ThemeCombo_SelectionChanged
    /// (détache/rattache le gestionnaire, même mécanique que
    /// SelectActiveProfileInCombo/ProfileCombo) — nécessaire ici car ce
    /// combo est aussi resélectionné depuis GameModeCombo_SelectionChanged,
    /// en dehors de toute fenêtre _loadingSettings.
    /// </summary>
    private void InitializeThemeCombo()
    {
        var allowedThemes = ThemeManager.AvailableThemesFor(_state.GameMode.CurrentMode).ToList();

        ThemeCombo.SelectionChanged -= ThemeCombo_SelectionChanged;
        ThemeCombo.Items.Clear();
        foreach (var (id, labelKey) in allowedThemes)
            ThemeCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T(_state.Ai.UiLanguage, labelKey), Tag = id });
        ThemeCombo.SelectionChanged += ThemeCombo_SelectionChanged;

        // Le thème enregistré peut ne plus être proposé pour ce mode (ex. un
        // profil resté sur un thème retiré depuis) : on retombe sur le
        // premier thème disponible plutôt que de laisser le sélecteur vide.
        if (allowedThemes.All(t => t.Id != _state.Ai.UiTheme))
        {
            _state.Ai.UiTheme = allowedThemes[0].Id;
            SaveAiAndLog();
            ThemeManager.Apply(_state.Ai.UiTheme);
        }
        SelectThemeComboItem(_state.Ai.UiTheme);
    }

    private void SelectThemeComboItem(string theme)
    {
        ThemeCombo.SelectionChanged -= ThemeCombo_SelectionChanged;
        foreach (ComboBoxItem item in ThemeCombo.Items)
        {
            if (item.Tag as string != theme) continue;
            ThemeCombo.SelectedItem = item;
            break;
        }
        ThemeCombo.SelectionChanged += ThemeCombo_SelectionChanged;
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeCombo.SelectedItem is not ComboBoxItem { Tag: string newTheme } || newTheme == _state.Ai.UiTheme) return;

        _state.Ai.UiTheme = newTheme;
        SaveAiAndLog();
        ThemeManager.Apply(newTheme);
        SyncTitleBarColor();
        LoadPanelsBackgroundImage(); // le fond dépend du thème actif, voir BackgroundSuffixByTheme
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.theme.changed"), UiLocalization.T(_state.Ai.UiLanguage, ThemeManager.AvailableThemes.FirstOrDefault(t => t.Id == newTheme).LabelKey)), "diagnostic");
    }

    /// <summary>Colore la barre de titre native exactement comme le fond de l'en-tête de l'appli, au lieu du gris générique — voir DarkTitleBar.ApplyCaptionColor.</summary>
    private void SyncTitleBarColor()
    {
        if (Application.Current?.Resources["PanelColor"] is not Color color) return;
        DarkTitleBar.ApplyCaptionColor(new WindowInteropHelper(this).Handle, color);
    }

    // ----------------------------------------------------------- Réglages

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        SettingsOverlay.Visibility = Visibility.Visible;
        StartMicLevelMonitorIfIdle();
    }

    private void CloseSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_firstLaunchSetupActive) return; // bouton masqué, mais défense en profondeur
        SettingsOverlay.Visibility = Visibility.Collapsed;
        _micLevelMonitor.Stop();
    }

    // --------------------------------------------------- Assistant Gemini (discussion)

    private void InitializeGeminiChat()
    {
        _chatGeminiClient = new GeminiClient(_state.Ai, _state.AiConfigStore) { GameLogStateProvider = () => _gameLogWatcher?.GetState() };
        _chatGeminiClient.UserMessageAdded += (_, question) => Dispatcher.BeginInvoke(() =>
        {
            _geminiMessages.Add(new GeminiMessageVm { Role = "user", Text = question });
            GeminiChatScrollViewer.ScrollToEnd();
        });
        _chatGeminiClient.Log += (_, e) => Dispatcher.BeginInvoke(() => AppendLog(e.Message, e.Kind));
        _chatGeminiClient.ReplyReceived += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            _geminiMessages.Add(new GeminiMessageVm { Role = e.IsError ? "error" : "assistant", Text = e.Reply });
            GeminiChatScrollViewer.ScrollToEnd();
            if (!e.IsError && (GeminiSpeakCheckbox.IsChecked ?? true))
            {
                EnsureTestTts();
                _testTts!.Speak(e.Reply);
            }
        });
        GeminiChatList.ItemsSource = _geminiMessages;
    }

    private void OpenGeminiChat_Click(object sender, RoutedEventArgs e)
    {
        GeminiWakeHintText.Text = string.IsNullOrEmpty(_state.Ai.GeminiApiKey)
            ? UiLocalization.T(_state.Ai.UiLanguage, "gemini.noApiKeyHint")
            : string.Format(UiLocalization.T(_state.Ai.UiLanguage, "gemini.wakeHint"), _state.Ai.GeminiName);
        GeminiOverlay.Visibility = Visibility.Visible;
    }

    private void CloseGeminiChat_Click(object sender, RoutedEventArgs e) => GeminiOverlay.Visibility = Visibility.Collapsed;

    private async void GeminiSend_Click(object sender, RoutedEventArgs e) => await SendGeminiChatMessageAsync();

    private async void GeminiChatInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) await SendGeminiChatMessageAsync();
    }

    private async Task SendGeminiChatMessageAsync()
    {
        var question = GeminiChatInput.Text.Trim();
        if (question.Length == 0 || _chatGeminiClient is null) return;
        GeminiChatInput.Text = "";
        await _chatGeminiClient.AskTextAsync(question, GeminiSpeakCheckbox.IsChecked ?? true);
    }

    // ------------------------------------------------------------------ Game.log

    private void InitializeGameLog()
    {
        var lang = _state.Ai.UiLanguage;
        foreach (var key in GameLogPhraseCatalog.OrderedKeys)
        {
            var meta = GameLogPhraseCatalog.Meta[key];
            var hint = meta.Placeholders.Count == 0 ? "" : string.Format(UiLocalization.T(lang, "gamelog.phrase.variablesHint"), string.Join(", ", meta.Placeholders.Select(p => "{" + p + "}")));
            var row = new GameLogPhraseRowVm
            {
                Key = key,
                Label = meta.Label + hint,
                PlaceholderHint = hint,
                Text = _state.Ai.GameLogPhrases.GetValueOrDefault(key, GameLogPhraseCatalog.Defaults[key]),
                Lang = lang,
            };
            HookGameLogPhraseRow(row);
            _gameLogPhraseRows.Add(row);
        }
        GameLogPhrasesList.ItemsSource = _gameLogPhraseRows;

        foreach (var (rawText, customText) in _state.Ai.GameLogHudOverrides)
        {
            var row = new HudOverrideRowVm { RawText = rawText, CustomText = customText, IsHidden = _state.Ai.GameLogHudOverridesHidden.Contains(rawText), Lang = lang };
            HookHudOverrideRow(row);
            _hudOverrideRows.Add(row);
        }
        foreach (var (exactText, customText) in _state.Ai.GameLogHudExactOverrides)
        {
            var row = new HudOverrideRowVm { RawText = exactText, CustomText = customText, IsExact = true, IsHidden = _state.Ai.GameLogHudOverridesHidden.Contains(exactText), Lang = lang };
            HookHudOverrideRow(row);
            InsertExactHudOverrideRow(row);
        }
        GameLogHudOverridesList.ItemsSource = _hudOverrideRows;
        RefreshHiddenHudOverridesCount();
        RefreshGameLogSearchVisibility();

        foreach (var (rawKey, customName) in _state.Ai.GameLogDestinationAliases)
        {
            var row = new DestinationAliasRowVm { RawKey = rawKey, CustomName = customName, Lang = lang };
            HookDestinationAliasRow(row);
            _destinationAliasRows.Add(row);
        }
        GameLogDestinationAliasesList.ItemsSource = _destinationAliasRows;

        RefreshGameLogStatus();
        RefreshGameSpecificButtonsVisibility();
        if (_state.Ai.GameLogEnabled) StartGameLogWatcher();
    }

    // Attachés APRÈS la construction complète de la ligne (initialiseur
    // d'objet déjà passé) : seule une modification faite ensuite par
    // l'utilisateur via le TextBox lié marque la ligne comme non
    // enregistrée (cadre rouge, voir MainWindow.xaml) — la valeur posée
    // à la création (texte déjà enregistré, ou détecté brut) ne compte pas.
    private void HookGameLogPhraseRow(GameLogPhraseRowVm row) =>
        row.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(GameLogPhraseRowVm.Text)) row.IsDirty = true; };

    private void HookHudOverrideRow(HudOverrideRowVm row) =>
        row.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(HudOverrideRowVm.CustomText)) row.IsDirty = true; };

    private void HookDestinationAliasRow(DestinationAliasRowVm row) =>
        row.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DestinationAliasRowVm.CustomName)) row.IsDirty = true; };

    // ------------------------------------------------------------------ Schémas

    /// <summary>
    /// Lit le global.ini LOCAL du joueur (voir GameLogLocalization) pour
    /// reconnaître les schémas quelle que soit la traduction communautaire
    /// installée (SCEFRA via Multitool, ou une autre) — complète les alias
    /// figés de SchemaNameAliases.fr.json, qui ne couvrent qu'une
    /// traduction précise déjà constatée. Appelée au démarrage, AVANT
    /// InitializeSchemas, pour que les fiches affichent fabricant/
    /// description dès le premier affichage. Sans effet si le joueur n'a
    /// pas de global.ini personnalisé (jeu non trouvé, ou traduction
    /// jamais installée — fichier alors absent à cet emplacement).
    /// </summary>
    private void RegisterLiveSchemaNameAliases()
    {
        var customPath = _state.Ai.GameLogCustomPath;
        var liveLogPath = string.IsNullOrWhiteSpace(customPath) ? GameLogPaths.FindGameLogPath() : customPath;
        var globalIniPath = GameLogLocalization.FindGlobalIniPath(liveLogPath);
        if (globalIniPath is null)
        {
            GameLogDestinations.RegisterLiveLocationNames(new Dictionary<string, string>());
            AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.globalIniMissing"), "warning");
            return;
        }

        var values = GameLogLocalization.ReadKeyedValues(globalIniPath, SchemaDatabase.LocalizationKeysOfInterest);
        SchemaDatabase.RegisterLiveNameAliases(values);
        // Descriptions des schémas dans la langue de la traduction installée,
        // et noms de tous les objets du jeu (fiche d'un schéma plus récent que la base).
        SchemaDatabase.RegisterLiveDescriptions(GameLogLocalization.ReadKeyedValues(globalIniPath,
            key => key.StartsWith("item_Desc", StringComparison.OrdinalIgnoreCase) || key.StartsWith("item_Name", StringComparison.OrdinalIgnoreCase)));

        // Même fichier : noms de toutes les destinations du jeu (stations,
        // bases minières, avant-postes...) dans la langue installée.
        GameLogDestinations.RegisterLiveLocationNames(GameLogLocalization.ReadKeyedValues(globalIniPath, GameLogDestinations.IsLiveLocationKey));
        // Notifications que le jeu envoie parfois non traduites ("@Badge_ORS_T1_Title").
        GameLogAnnouncer.RegisterLiveHudKeys(GameLogLocalization.ReadKeyedValues(globalIniPath, GameLogAnnouncer.IsLiveHudKey));
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.globalIniLoaded"), GameLogDestinations.LiveLocationNameCount, globalIniPath),
            GameLogDestinations.LiveLocationNameCount > 0 ? "success" : "warning");
    }

    internal static IEnumerable<string> OrderSchemasNewestFirst(IEnumerable<string> received, ICollection<string> unseen)
    {
        var newestFirst = received.Reverse().ToList();
        return newestFirst.Where(unseen.Contains).Concat(newestFirst.Where(n => !unseen.Contains(n)));
    }

    private void InitializeSchemas()
    {
        // La version du jeu dont viennent la base des schémas et les recettes
        // (même extraction que 🎯 Pénétration) est déjà ajoutée à
        // SchemasIntroText par ApplyUiTranslations (appelée avant cette
        // méthode au démarrage, et à chaque changement de langue).
        // Les plus récents en haut : SchemasReceived est dans l'ordre de
        // réception (plus ancien d'abord), donc on le parcourt à l'envers, et
        // les schémas pas encore vus ("nouveau") passent avant tous les autres.
        // Schémas reçus sous forme de clé brute ("@item_Name...", global.ini
        // plus ancien que le patch) : remplacés par leur nom dès qu'il est connu.
        SchemaDatabase.ResolveRawKeyNames(_state.Ai.SchemasReceived, _state.Ai.SchemasUnseen);
        foreach (var name in OrderSchemasNewestFirst(_state.Ai.SchemasReceived, _state.Ai.SchemasUnseen))
            _schemaRows.Add(SchemaRowVm.Create(name, _state.Ai.UiLanguage, _state.Ai.SchemasUnseen.Contains(name)));
        SchemasList.ItemsSource = _schemaRows;
        SchemaCategoryCombo.ItemsSource = BuildSchemaCategoryComboItems();
        SchemaCategoryCombo.SelectedIndex = 0;
        RefreshSchemasEmptyState();

        if (DateOnly.TryParse(_state.Ai.SchemaScanStartDate, System.Globalization.CultureInfo.InvariantCulture, out var startDate))
            SchemaScanStartDatePicker.SelectedDate = startDate.ToDateTime(TimeOnly.MinValue);
    }

    private void RefreshSchemasEmptyState() =>
        SchemasEmptyText.Visibility = _schemaRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OpenSchemas_Click(object sender, RoutedEventArgs e) => SchemasOverlay.Visibility = Visibility.Visible;

    /// <summary>Tableau « 🎯 Pénétration » : une seule fenêtre à la fois, ramenée au premier plan si déjà ouverte.</summary>
    private NovaVox.App.Combat.WeaponPenetrationWindow? _penetrationWindow;

    private void OpenPenetration_Click(object sender, RoutedEventArgs e)
    {
        if (_penetrationWindow is not null)
        {
            if (_penetrationWindow.WindowState == WindowState.Minimized) _penetrationWindow.WindowState = WindowState.Normal;
            _penetrationWindow.Activate();
            return;
        }
        _penetrationWindow = new NovaVox.App.Combat.WeaponPenetrationWindow(_state.Ai.UiLanguage);
        _penetrationWindow.Closed += (_, _) => _penetrationWindow = null;
        _penetrationWindow.Show();
    }

    private void CloseSchemas_Click(object sender, RoutedEventArgs e) => SchemasOverlay.Visibility = Visibility.Collapsed;

    private void AddSchema_Click(object sender, RoutedEventArgs e) => AddSchema(NewSchemaNameBox.Text);

    private void NewSchemaNameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) AddSchema(NewSchemaNameBox.Text);
    }

    /// <summary>
    /// Autocomplétion de l'ajout manuel (voir SchemaDatabase.SearchNames) :
    /// rafraîchit les suggestions à chaque frappe, ouvre le popup s'il y en
    /// a, le referme sinon (texte vide ou aucune correspondance).
    /// </summary>
    private void NewSchemaNameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var suggestions = SchemaDatabase.SearchNames(NewSchemaNameBox.Text);
        if (suggestions.Count == 0)
        {
            SchemaSuggestionsPopup.IsOpen = false;
            return;
        }
        SchemaSuggestionsList.ItemsSource = suggestions;
        SchemaSuggestionsList.SelectedIndex = 0;
        SchemaSuggestionsPopup.IsOpen = true;
    }

    /// <summary>
    /// Navigation clavier dans les suggestions (avant NewSchemaNameBox_KeyDown,
    /// qui ajoute le texte tel quel sur Entrée quand le popup est fermé) :
    /// Haut/Bas change la sélection, Échap referme le popup sans rien
    /// ajouter, Entrée ajoute directement la suggestion sélectionnée — pas
    /// besoin d'une deuxième Entrée pour confirmer.
    /// </summary>
    private void NewSchemaNameBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!SchemaSuggestionsPopup.IsOpen) return;

        switch (e.Key)
        {
            case System.Windows.Input.Key.Down:
                SchemaSuggestionsList.SelectedIndex = Math.Min(SchemaSuggestionsList.SelectedIndex + 1, SchemaSuggestionsList.Items.Count - 1);
                e.Handled = true;
                break;
            case System.Windows.Input.Key.Up:
                SchemaSuggestionsList.SelectedIndex = Math.Max(SchemaSuggestionsList.SelectedIndex - 1, 0);
                e.Handled = true;
                break;
            case System.Windows.Input.Key.Escape:
                SchemaSuggestionsPopup.IsOpen = false;
                e.Handled = true;
                break;
            case System.Windows.Input.Key.Enter:
                if (SchemaSuggestionsList.SelectedItem is string selected)
                {
                    SchemaSuggestionsPopup.IsOpen = false;
                    AddSchema(selected);
                    e.Handled = true; // empêche NewSchemaNameBox_KeyDown de traiter la même touche
                }
                break;
        }
    }

    /// <summary>
    /// Clic sur une suggestion — PreviewMouseLeftButtonUp plutôt que Click/MouseUp
    /// simple : avec StaysOpen="False", le Popup peut se refermer sur le
    /// mouse-down avant que l'évènement de clic n'ait fini de remonter,
    /// d'où la version "preview" (tunneling, déclenchée plus tôt) pour ne
    /// jamais rater le clic.
    /// </summary>
    private void SchemaSuggestionsList_PreviewMouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(SchemaSuggestionsList, source) is not ListBoxItem { Content: string selected }) return;

        SchemaSuggestionsPopup.IsOpen = false;
        AddSchema(selected);
    }

    private void AddSchema(string rawName)
    {
        var name = rawName.Trim();
        if (name.Length == 0) return;
        if (_state.Ai.SchemasReceived.Any(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase))) return;

        _state.Ai.SchemasReceived.Add(name);
        _state.Ai.SchemasUnseen.Add(name);
        _schemaRows.Insert(0, SchemaRowVm.Create(name, _state.Ai.UiLanguage, isNew: true));
        RefreshSchemasEmptyState();
        RefreshSchemasSearchVisibility();
        SaveAiAndLog();
        NewSchemaNameBox.Text = "";
    }

    private void SchemaRow_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SchemaRowVm { IsNew: true } row) return;
        row.IsNew = false;
        _state.Ai.SchemasUnseen.Remove(row.Name);
        SaveAiAndLog();
    }

    private void DeleteSchema_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SchemaRowVm row) return;
        _state.Ai.SchemasReceived.RemoveAll(s => string.Equals(s, row.Name, StringComparison.OrdinalIgnoreCase));
        _state.Ai.SchemasUnseen.Remove(row.Name);
        _schemaRows.Remove(row);
        RefreshSchemasEmptyState();
        SaveAiAndLog();
    }

    /// <summary>Vide toute la liste d'un coup, après confirmation — pas de retour en arrière possible une fois enregistré.</summary>
    private void DeleteAllSchemas_Click(object sender, RoutedEventArgs e)
    {
        if (_schemaRows.Count == 0) return;
        if (MessageBox.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.deleteAllSchemasConfirm"), _schemaRows.Count), "NovaVox", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;

        _state.Ai.SchemasReceived.Clear();
        _state.Ai.SchemasUnseen.Clear();
        _schemaRows.Clear();
        RefreshSchemasEmptyState();
        RefreshSchemasSearchVisibility();
        SaveAiAndLog();
    }

    /// <summary>Persiste la date de départ du scan d'archives (voir ScanSchemaBackups_Click) dès qu'elle change.</summary>
    private void SchemaScanStartDatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
    {
        _state.Ai.SchemaScanStartDate = SchemaScanStartDatePicker.SelectedDate?.ToString("yyyy-MM-dd") ?? "";
        SaveAiAndLog();
    }

    private void ClearSchemaScanStartDate_Click(object sender, RoutedEventArgs e) => SchemaScanStartDatePicker.SelectedDate = null;

    private void SchemasSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SchemasSearchPlaceholder.Visibility = SchemasSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshSchemasSearchVisibility();
    }

    /// <summary>
    /// Filtre la liste des schémas sur une recherche (nom/fabricant-type/
    /// description) — même mécanique que RefreshGameLogSearchVisibility
    /// (RowVisible par ligne, jamais _schemaRows lui-même).
    /// </summary>
    private string AllSchemaCategoriesLabel => UiLocalization.T(_state.Ai.UiLanguage, "schemas.allCategories");

    private string AllSchemaSubcategoriesLabel => UiLocalization.T(_state.Ai.UiLanguage, "schemas.allSubcategories");

    /// <summary>Items du filtre catégorie : Content traduit pour l'affichage, Tag = constante française stable (clé de comparaison/filtre, null pour « Toutes catégories »).</summary>
    private List<ComboBoxItem> BuildSchemaCategoryComboItems()
    {
        var lang = _state.Ai.UiLanguage;
        var items = new List<ComboBoxItem> { new() { Content = AllSchemaCategoriesLabel, Tag = null } };
        items.AddRange(SchemaCategories.All.Select(c => new ComboBoxItem { Content = SchemaCategories.Translate(c, lang), Tag = c }));
        return items;
    }

    /// <summary>
    /// Le filtre "partie du corps" n'apparaît que pour une catégorie qui en a
    /// (Armure, Vêtement), et ne propose que les parties réellement présentes
    /// dans la liste des schémas reçus.
    /// </summary>
    private void SchemaCategoryCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var category = (SchemaCategoryCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        if (category is not null && SchemaCategories.SubcategoriesByCategory.TryGetValue(category, out var parts))
        {
            var present = _schemaRows.Where(r => r.Category == category).Select(r => r.Subcategory).ToHashSet();
            var lang = _state.Ai.UiLanguage;
            var items = new List<ComboBoxItem> { new() { Content = AllSchemaSubcategoriesLabel, Tag = null } };
            items.AddRange(parts.Where(p => present.Contains(p)).Select(p => new ComboBoxItem { Content = SchemaCategories.Translate(p, lang), Tag = p }));
            SchemaSubcategoryCombo.ItemsSource = items;
            SchemaSubcategoryCombo.SelectedIndex = 0;
            SchemaSubcategoryCombo.Visibility = Visibility.Visible;
        }
        else
        {
            SchemaSubcategoryCombo.Visibility = Visibility.Collapsed;
            SchemaSubcategoryCombo.ItemsSource = null;
        }
        RefreshSchemasSearchVisibility();
    }

    private void SchemaSubcategoryCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshSchemasSearchVisibility();

    private void RefreshSchemasSearchVisibility()
    {
        var query = NormalizeForSearch(SchemasSearchBox.Text.Trim());
        var category = (SchemaCategoryCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        var subcategory = category is not null && SchemaSubcategoryCombo.Visibility == Visibility.Visible
            ? (SchemaSubcategoryCombo.SelectedItem as ComboBoxItem)?.Tag as string : null;
        foreach (var row in _schemaRows)
            row.RowVisible = (category is null || row.Category == category)
                && (subcategory is null || row.Subcategory == subcategory)
                && (query.Length == 0
                    || NormalizeForSearch(row.DisplayName).Contains(query, StringComparison.Ordinal)
                    || NormalizeForSearch(row.CategoryLabel).Contains(query, StringComparison.Ordinal)
                    || NormalizeForSearch(row.Subtitle).Contains(query, StringComparison.Ordinal)
                    || NormalizeForSearch(row.Stats).Contains(query, StringComparison.Ordinal)
                    || NormalizeForSearch(row.Description).Contains(query, StringComparison.Ordinal));

        SchemasNoSearchResultText.Visibility = _schemaRows.Count > 0 && (query.Length > 0 || category is not null) && _schemaRows.All(r => !r.RowVisible)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Relit tous les Game.log archivés (dossier "logbackups", voisin du
    /// Game.log en cours — ou l'emplacement manuel de Réglages > 🛰
    /// Game.log s'il est renseigné, voir GameLogBackups.ResolveBackupsFolder)
    /// pour retrouver des schémas reçus lors de sessions passées, jamais
    /// vus par la surveillance en direct (NovaVox pas encore lancé à
    /// l'époque, ou lancé après coup). N'ajoute que les noms pas déjà dans
    /// la liste.
    /// </summary>
    private async void ScanSchemaBackups_Click(object sender, RoutedEventArgs e)
    {
        if (!ScanSchemaBackupsButton.IsEnabled) return; // scan déjà en cours

        var customBackupsPath = _state.Ai.GameLogBackupsCustomPath;
        var customPath = _state.Ai.GameLogCustomPath;
        var liveLogPath = string.IsNullOrWhiteSpace(customPath) ? GameLogPaths.FindGameLogPath() : customPath;
        var backupsFolder = GameLogBackups.ResolveBackupsFolder(customBackupsPath, liveLogPath);
        if (backupsFolder is null)
        {
            var message = string.IsNullOrWhiteSpace(customBackupsPath)
                ? UiLocalization.T(_state.Ai.UiLanguage, "msgbox.noBackupsFolder")
                : string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.customBackupsFolderNotFound"), customBackupsPath);
            MessageBox.Show(this, message, "NovaVox");
            return;
        }

        ScanSchemaBackupsButton.IsEnabled = false;
        SchemaScanProgressBar.Value = 0;
        SchemaScanProgressText.Text = "Scan en cours...";
        SchemaScanProgressPanel.Visibility = Visibility.Visible;

        // Date de départ optionnelle (voir SchemaScanStartDatePicker) : interprétée comme
        // minuit UTC de ce jour-là, cohérent avec les horodatages du Game.log (toujours en
        // UTC, "Z") — simple et suffisant pour un filtre après un wipe, pas besoin de plus
        // de précision qu'une journée.
        var minTimestamp = DateOnly.TryParse(_state.Ai.SchemaScanStartDate, System.Globalization.CultureInfo.InvariantCulture, out var startDate)
            ? new DateTimeOffset(startDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
            : (DateTimeOffset?)null;

        // IProgress<T>.Report capture le SynchronizationContext courant (thread UI) à la
        // création : les mises à jour arrivent donc déjà sur le bon thread, pas besoin de
        // Dispatcher.Invoke. Le scan lui-même (lecture de potentiellement des centaines
        // d'archives) tourne sur un thread de pool via Task.Run pour ne jamais geler l'UI.
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            SchemaScanProgressBar.Value = p.Total > 0 ? p.Done * 100.0 / p.Total : 100;
            SchemaScanProgressText.Text = $"Scan en cours... {p.Done} / {p.Total} archive(s)";
        });

        try
        {
            var found = await Task.Run(() => GameLogBackups.ScanForReceivedSchemas(backupsFolder, minTimestamp, progress));
            var added = new List<string>();
            foreach (var name in found)
            {
                if (_state.Ai.SchemasReceived.Any(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase))) continue;
                _state.Ai.SchemasReceived.Add(name);
                _state.Ai.SchemasUnseen.Add(name);
                added.Add(name);
            }

            if (added.Count == 0)
            {
                MessageBox.Show(this, UiLocalization.T(_state.Ai.UiLanguage, "msgbox.noNewSchemasFound"), "NovaVox");
                return;
            }

            foreach (var name in added)
                _schemaRows.Insert(0, SchemaRowVm.Create(name, _state.Ai.UiLanguage, isNew: true));
            RefreshSchemasEmptyState();
            RefreshSchemasSearchVisibility();
            SaveAiAndLog();
            MessageBox.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.newSchemasFound"), added.Count), "NovaVox");
        }
        finally
        {
            SchemaScanProgressPanel.Visibility = Visibility.Collapsed;
            ScanSchemaBackupsButton.IsEnabled = true;
        }
    }

    // ------------------------------------------------------- Statistiques

    private void InitializeStats()
    {
        StatsList.ItemsSource = _shipTimeRows;
        DestinationsList.ItemsSource = _destinationVisitRows;
        GroupPlayersList.ItemsSource = _groupPlayerRows;
        RefreshShipTimeStats();
        RefreshDestinationStats();
        RefreshGroupPlayerStats();
        RefreshPlayTimeAndAuecDisplay();
    }

    private void RefreshShipTimeStats()
    {
        _shipTimeRows.Clear();
        foreach (var (ship, seconds) in _state.Ai.ShipTimeSeconds.OrderByDescending(kv => kv.Value))
            _shipTimeRows.Add(new ShipTimeRowVm { ShipName = ship, TotalSeconds = seconds, Lang = _state.Ai.UiLanguage });
        StatsEmptyText.Visibility = _shipTimeRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshDestinationStats()
    {
        _destinationVisitRows.Clear();
        foreach (var (destination, count) in _state.Ai.DestinationVisitCounts.OrderByDescending(kv => kv.Value))
            _destinationVisitRows.Add(new DestinationVisitRowVm { DestinationName = destination, VisitCount = count, Lang = _state.Ai.UiLanguage });
        DestinationsEmptyText.Visibility = _destinationVisitRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshGroupPlayerStats()
    {
        _groupPlayerRows.Clear();
        foreach (var (player, count) in _state.Ai.GroupPlayerCounts.OrderByDescending(kv => kv.Value))
            _groupPlayerRows.Add(new GroupPlayerRowVm { PlayerName = player, JoinCount = count, Lang = _state.Ai.UiLanguage });
        GroupPlayersEmptyText.Visibility = _groupPlayerRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshPlayTimeAndAuecDisplay()
    {
        StatsPlayTimeText.Text = ShipTimeRowVm.FormatDuration(_state.Ai.PlayTimeSeconds, _state.Ai.UiLanguage);
        StatsAuecSentText.Text = $"{_state.Ai.AuecSent.ToString("#,##0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))} aUEC";
    }

    private void OpenStats_Click(object sender, RoutedEventArgs e)
    {
        // Les statistiques en cours (vaisseau occupé, temps de jeu) doivent
        // être à jour dès l'ouverture du panneau, sans attendre le prochain
        // déclenchement de _shipTimeFlushTimer (jusqu'à 60s de retard sinon).
        FlushLiveStats();
        StatsOverlay.Visibility = Visibility.Visible;
    }

    private void CloseStats_Click(object sender, RoutedEventArgs e) => StatsOverlay.Visibility = Visibility.Collapsed;

    /// <summary>Crédite <paramref name="seconds"/> au total de <paramref name="ship"/>, persiste, et rafraîchit la liste si le panneau est actuellement ouvert.</summary>
    private void CreditShipTime(string ship, double seconds)
    {
        _state.Ai.ShipTimeSeconds[ship] = _state.Ai.ShipTimeSeconds.GetValueOrDefault(ship) + seconds;
        SaveAiAndLog();
        if (StatsOverlay.Visibility == Visibility.Visible) RefreshShipTimeStats();
    }

    /// <summary>
    /// Crédite le temps de jeu et le temps du vaisseau occupé depuis le
    /// dernier appel, en heure du Game.log (dernière ligne lue) plutôt qu'en
    /// heure de la machine : jeu fermé, plus aucune ligne, plus rien n'est
    /// crédité. Chaque intervalle crédité est mémorisé dans
    /// AiConfig.StatsLiveIntervals pour que "Charger les archives" ne le
    /// recompte pas quand le jeu archivera cette session.
    /// </summary>
    private void FlushLiveStats()
    {
        SyncLiveSession();
        var state = _gameLogWatcher?.GetState();
        if (state?.LastLineTimestamp is not { } ts) return;

        if (_shipTimeTracker.Flush(ts) is { } closed)
            CreditShipTime(closed.Ship, closed.Seconds);

        var anchor = _playTimeAnchor ?? state.FirstLineTimestamp ?? ts;
        _playTimeAnchor = ts;
        var elapsed = (ts - anchor).TotalSeconds;
        if (elapsed <= 0) return;

        _state.Ai.PlayTimeSeconds += elapsed;
        StatsLiveIntervals.Add(_state.Ai.StatsLiveIntervals, anchor, ts);
        SaveAiAndLog();
        if (StatsOverlay.Visibility == Visibility.Visible) RefreshPlayTimeAndAuecDisplay();
    }

    /// <summary>
    /// Le jeu a été relancé (Game.log remis à zéro, voir GameLogWatcher) :
    /// repart de zéro sans créditer l'écart entre les deux sessions comme du
    /// temps de jeu ou de vaisseau.
    /// </summary>
    private void SyncLiveSession()
    {
        if (_gameLogWatcher?.GetState().SessionNumber is not { } session || session == _liveSessionNumber) return;
        _liveSessionNumber = session;
        _playTimeAnchor = null;
        _shipTimeTracker.Reset();
        _groupedThisSession.Clear();
    }

    /// <summary>Crédite <paramref name="amount"/> au total aUEC envoyé, persiste, et rafraîchit l'affichage si le panneau est actuellement ouvert.</summary>
    private void CreditAuecSent(double amount)
    {
        _state.Ai.AuecSent += amount;
        SaveAiAndLog();
        if (StatsOverlay.Visibility == Visibility.Visible) RefreshPlayTimeAndAuecDisplay();
    }

    /// <summary>Incrémente le compteur de groupement de <paramref name="player"/>, persiste, et rafraîchit la liste si le panneau est actuellement ouvert.</summary>
    private void CreditGroupPlayer(string player)
    {
        SyncLiveSession();
        if (string.Equals(player, _state.Ai.GameLogPlayerHandle, StringComparison.OrdinalIgnoreCase)) return;
        if (!_groupedThisSession.Add(player)) return;
        _state.Ai.GroupPlayerCounts[player] = _state.Ai.GroupPlayerCounts.GetValueOrDefault(player) + 1;
        SaveAiAndLog();
        if (StatsOverlay.Visibility == Visibility.Visible) RefreshGroupPlayerStats();
    }

    /// <summary>
    /// Vide toute la liste d'un coup, après confirmation — pas de retour en
    /// arrière possible une fois enregistré. Réinitialise AUSSI
    /// StatsScannedBackupFiles : après un "Tout supprimer", l'utilisateur
    /// s'attend à ce que "Charger les archives" puisse tout retrouver,
    /// pas à ce que chaque archive reste marquée comme déjà vue et ne
    /// ramène donc plus rien (c'était le bug avant ce correctif).
    /// </summary>
    private void DeleteAllStats_Click(object sender, RoutedEventArgs e)
    {
        // StatsScannedBackupFiles compte aussi : sans ça, une fois les 4 stats déjà
        // vidées (ex. un "Tout supprimer" fait avant ce correctif, qui ne vidait pas
        // encore cette liste), le bouton redevenait inerte (hasAnything = false) et
        // ne pouvait plus jamais réinitialiser StatsScannedBackupFiles — "Charger les
        // archives" restait cassé pour de bon, sans aucun moyen de s'en sortir.
        var hasAnything = _state.Ai.ShipTimeSeconds.Count > 0 || _state.Ai.DestinationVisitCounts.Count > 0
            || _state.Ai.GroupPlayerCounts.Count > 0 || _state.Ai.PlayTimeSeconds > 0 || _state.Ai.AuecSent > 0
            || _state.Ai.StatsScannedBackupFiles.Count > 0;
        if (!hasAnything) return;
        if (MessageBox.Show(this, UiLocalization.T(_state.Ai.UiLanguage, "msgbox.deleteAllStatsConfirm"), "NovaVox", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;

        _state.Ai.ShipTimeSeconds.Clear();
        _state.Ai.DestinationVisitCounts.Clear();
        _state.Ai.GroupPlayerCounts.Clear();
        _state.Ai.PlayTimeSeconds = 0;
        _state.Ai.AuecSent = 0;
        _state.Ai.StatsScannedBackupFiles.Clear();
        _state.Ai.StatsLiveIntervals.Clear();
        RefreshShipTimeStats();
        RefreshDestinationStats();
        RefreshGroupPlayerStats();
        RefreshPlayTimeAndAuecDisplay();
        SaveAiAndLog();
    }

    /// <summary>
    /// Relit les archives Game.log (logbackups) pour compléter les
    /// statistiques (vaisseaux, temps de jeu, aUEC, destinations) avec des
    /// sessions jamais suivies en direct par NovaVox (avant sa première
    /// utilisation, ou simplement fermé à l'époque) — même mécanique que
    /// ScanSchemaBackups_Click (hors du thread UI, barre de progression).
    /// AiConfig.StatsScannedBackupFiles évite de recompter une archive déjà
    /// prise en compte lors d'un scan précédent.
    /// </summary>
    private async void ScanStatsBackups_Click(object sender, RoutedEventArgs e)
    {
        if (!ScanStatsBackupsButton.IsEnabled) return; // scan déjà en cours

        var customBackupsPath = _state.Ai.GameLogBackupsCustomPath;
        var customPath = _state.Ai.GameLogCustomPath;
        var liveLogPath = string.IsNullOrWhiteSpace(customPath) ? GameLogPaths.FindGameLogPath() : customPath;
        var backupsFolder = GameLogBackups.ResolveBackupsFolder(customBackupsPath, liveLogPath);
        if (backupsFolder is null)
        {
            var message = string.IsNullOrWhiteSpace(customBackupsPath)
                ? UiLocalization.T(_state.Ai.UiLanguage, "msgbox.noBackupsFolder")
                : string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.customBackupsFolderNotFound"), customBackupsPath);
            MessageBox.Show(this, message, "NovaVox");
            return;
        }

        ScanStatsBackupsButton.IsEnabled = false;
        StatsScanProgressBar.Value = 0;
        StatsScanProgressText.Text = "Scan en cours...";
        StatsScanProgressPanel.Visibility = Visibility.Visible;

        var progress = new Progress<(int Done, int Total)>(p =>
        {
            StatsScanProgressBar.Value = p.Total > 0 ? p.Done * 100.0 / p.Total : 100;
            StatsScanProgressText.Text = $"Scan en cours... {p.Done} / {p.Total} archive(s)";
        });

        try
        {
            var alreadyScanned = _state.Ai.StatsScannedBackupFiles;
            var destinationAliases = _state.Ai.GameLogDestinationAliases;
            var liveIntervals = _state.Ai.StatsLiveIntervals.ToList();
            var playerName = _state.Ai.GameLogPlayerHandle;
            var scanResult = await Task.Run(() => GameLogBackups.ScanForStats(backupsFolder, destinationAliases, alreadyScanned, progress, liveIntervals, playerName));

            foreach (var name in scanResult.ScannedFileNames)
                _state.Ai.StatsScannedBackupFiles.Add(name);

            var foundAnything = scanResult.ShipSecondsByShip.Count > 0 || scanResult.DestinationVisitCounts.Count > 0
                || scanResult.GroupPlayerCounts.Count > 0 || scanResult.PlayTimeSeconds > 0 || scanResult.AuecSent > 0;
            if (!foundAnything)
            {
                SaveAiAndLog(); // persiste quand même StatsScannedBackupFiles : inutile de rescanner les mêmes archives vides la prochaine fois
                MessageBox.Show(this, UiLocalization.T(_state.Ai.UiLanguage, "msgbox.noNewStatsFound"), "NovaVox");
                return;
            }

            foreach (var (ship, seconds) in scanResult.ShipSecondsByShip)
                _state.Ai.ShipTimeSeconds[ship] = _state.Ai.ShipTimeSeconds.GetValueOrDefault(ship) + seconds;
            foreach (var (destination, count) in scanResult.DestinationVisitCounts)
                _state.Ai.DestinationVisitCounts[destination] = _state.Ai.DestinationVisitCounts.GetValueOrDefault(destination) + count;
            foreach (var (player, count) in scanResult.GroupPlayerCounts)
                _state.Ai.GroupPlayerCounts[player] = _state.Ai.GroupPlayerCounts.GetValueOrDefault(player) + count;
            _state.Ai.PlayTimeSeconds += scanResult.PlayTimeSeconds;
            _state.Ai.AuecSent += scanResult.AuecSent;

            RefreshShipTimeStats();
            RefreshDestinationStats();
            RefreshGroupPlayerStats();
            RefreshPlayTimeAndAuecDisplay();
            SaveAiAndLog();
            MessageBox.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.statsCompletedFromArchives"), scanResult.ScannedFileNames.Count), "NovaVox");
        }
        finally
        {
            StatsScanProgressPanel.Visibility = Visibility.Collapsed;
            ScanStatsBackupsButton.IsEnabled = true;
        }
    }

    // ------------------------------------------------------- Aide-mémoire vaisseaux

    private void InitializeShipCheatSheets()
    {
        ShipCheatSheetPointsList.ItemsSource = _shipCheatSheetPointRows;
        var initial = _state.Ai.ShipCheatSheets.ContainsKey(_state.Ai.ActiveShipCheatSheet)
            ? _state.Ai.ActiveShipCheatSheet
            : _state.Ai.ShipCheatSheets.Keys.FirstOrDefault();
        RefreshShipCheatSheetCombo(initial);
    }

    /// <summary>
    /// Reconstruit la liste des vaisseaux et sélectionne <paramref name="selectName"/>
    /// s'il existe encore. Réaffecter ItemsSource puis SelectedItem peut
    /// déclencher ShipCheatSheetCombo_SelectionChanged une ou deux fois
    /// côté WPF (dont un passage intermédiaire à null lors du changement
    /// d'ItemsSource) — plutôt que de laisser cet évènement piloter le
    /// chargement (comme ProfileCombo_SelectionChanged le fait pour les
    /// profils de commandes), le gestionnaire est détaché pendant la
    /// reconstruction et ApplySelectedShipCheatSheet est appelé une seule
    /// fois explicitement ensuite : un seul chargement/sauvegarde/
    /// rafraîchissement d'overlay, jamais deux.
    /// </summary>
    private void RefreshShipCheatSheetCombo(string? selectName)
    {
        var names = _state.Ai.ShipCheatSheets.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        ShipCheatSheetCombo.SelectionChanged -= ShipCheatSheetCombo_SelectionChanged;
        ShipCheatSheetCombo.ItemsSource = names;
        ShipCheatSheetCombo.SelectedItem = selectName is not null && names.Contains(selectName) ? selectName : names.FirstOrDefault();
        ShipCheatSheetCombo.SelectionChanged += ShipCheatSheetCombo_SelectionChanged;
        ApplySelectedShipCheatSheet();
    }

    private void ShipCheatSheetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => ApplySelectedShipCheatSheet();

    private void ApplySelectedShipCheatSheet()
    {
        _selectedShipCheatSheetName = ShipCheatSheetCombo.SelectedItem as string;
        LoadShipCheatSheetPoints(_selectedShipCheatSheetName);
        _state.Ai.ActiveShipCheatSheet = _selectedShipCheatSheetName ?? "";
        SaveAiAndLog();
        RefreshOverlayShipSheet();
    }

    private void LoadShipCheatSheetPoints(string? shipName)
    {
        _shipCheatSheetPointRows.Clear();
        if (shipName is not null && _state.Ai.ShipCheatSheets.TryGetValue(shipName, out var points))
        {
            _state.Ai.ShipCheatSheetColors.TryGetValue(shipName, out var colors);
            foreach (var (label, description) in points)
            {
                var color = colors is not null && colors.TryGetValue(label, out var c) && c.Length > 0
                    ? c : ShipCheatSheetPointRowVm.DefaultColor;
                _shipCheatSheetPointRows.Add(new ShipCheatSheetPointRowVm { Label = label, Description = description, Color = color, Lang = _state.Ai.UiLanguage });
            }
        }
    }

    private void AddShipCheatSheet_Click(object sender, RoutedEventArgs e)
    {
        var name = NewShipNameBox.Text.Trim();
        if (name.Length == 0) return;
        if (!_state.Ai.ShipCheatSheets.ContainsKey(name))
            _state.Ai.ShipCheatSheets[name] = new Dictionary<string, string>();
        NewShipNameBox.Text = "";
        RefreshShipCheatSheetCombo(name);
    }

    private void DeleteShipCheatSheet_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedShipCheatSheetName is null) return;
        _state.Ai.ShipCheatSheets.Remove(_selectedShipCheatSheetName);
        if (_state.Ai.ActiveShipCheatSheet == _selectedShipCheatSheetName) _state.Ai.ActiveShipCheatSheet = "";
        SaveAiAndLog();
        RefreshShipCheatSheetCombo(null);
    }

    private void ShipSheetOverlayVisibleCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var visible = ShipSheetOverlayVisibleCheckbox.IsChecked ?? true;
        _state.Overlay.VisibleRows["shipSheet"] = visible;
        SaveOverlayAndLog();
        _overlayWindow?.SetRowVisible("shipSheet", visible);
    }

    private void AddShipCheatSheetPoint_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedShipCheatSheetName is null)
        {
            AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.shipsheet.chooseShipFirst"), "warning");
            return;
        }
        _shipCheatSheetPointRows.Add(new ShipCheatSheetPointRowVm { Lang = _state.Ai.UiLanguage });
    }

    private void DeleteShipCheatSheetPoint_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ShipCheatSheetPointRowVm row) return;
        _shipCheatSheetPointRows.Remove(row);
        CommitShipCheatSheetPoints();
    }

    private void ShipCheatSheetRow_LostFocus(object sender, RoutedEventArgs e) => CommitShipCheatSheetPoints();

    /// <summary>
    /// Reconstruit entièrement AiConfig.ShipCheatSheets[vaisseau courant] à
    /// partir de _shipCheatSheetPointRows plutôt que de mettre à jour une
    /// seule entrée : un repère renommé (clé = son libellé) n'a pas d'ancien
    /// identifiant stable à retrouver, donc c'est l'ensemble des lignes
    /// affichées qui fait foi à chaque modification. Les lignes dont le
    /// libellé est encore vide (repère tout juste ajouté, pas encore
    /// nommé) sont ignorées plutôt que sauvegardées sous une clé vide.
    /// </summary>
    private void CommitShipCheatSheetPoints()
    {
        if (_selectedShipCheatSheetName is null) return;
        var points = new Dictionary<string, string>();
        var colors = new Dictionary<string, string>();
        foreach (var row in _shipCheatSheetPointRows)
        {
            var label = row.Label.Trim();
            if (label.Length == 0) continue;
            points[label] = row.Description.Trim();
            colors[label] = row.Color;
        }
        _state.Ai.ShipCheatSheets[_selectedShipCheatSheetName] = points;
        _state.Ai.ShipCheatSheetColors[_selectedShipCheatSheetName] = colors;
        SaveAiAndLog();
        RefreshOverlayShipSheet();
    }

    private void RefreshOverlayShipSheet()
    {
        var points = _selectedShipCheatSheetName is not null && _state.Ai.ShipCheatSheets.TryGetValue(_selectedShipCheatSheetName, out var p)
            ? p : new Dictionary<string, string>();
        _state.Ai.ShipCheatSheetColors.TryGetValue(_selectedShipCheatSheetName ?? "", out var colors);
        var display = points.Select(kv => new ShipSheetPoint(
            kv.Key, kv.Value,
            colors is not null && colors.TryGetValue(kv.Key, out var c) && c.Length > 0 ? c : ShipCheatSheetPointRowVm.DefaultColor
        )).ToList();
        _overlayWindow?.SetShipSheet(_selectedShipCheatSheetName, display);
    }

    // Suffixe de fichier "backgroundN.*" par thème (ThemeManager.AvailableThemes) :
    // dark/military reprennent les fichiers déjà utilisés avant que le fond
    // dépende du thème (background.*/background2.*), cyberpunk/ocean/amber/
    // light sont les nouveaux (background3.* à background6.*).
    private static readonly IReadOnlyDictionary<string, string> BackgroundSuffixByTheme = new Dictionary<string, string>
    {
        ["dark"] = "",
        ["military"] = "2",
        ["cyberpunk"] = "3",
        ["ocean"] = "4",
        ["amber"] = "5",
        ["light"] = "6",
    };

    /// <summary>
    /// Image de fond affichée derrière les listes Commandes/Journal
    /// (raccourcies pour la révéler, voir MainWindow.xaml) — lue directement
    /// depuis un fichier local plutôt qu'embarquée dans l'appli, pour que
    /// l'utilisateur puisse la changer en déposant simplement un fichier
    /// "background.jpg/.png" à "background6.jpg/.png" (un par thème, voir
    /// BackgroundSuffixByTheme) à côté de NovaVox.exe, sans recompiler.
    /// Fichier du thème actif absent : retombe sur "background.*" (thème
    /// Sombre) ; celui-là aussi absent : rien ne s'affiche. Réappelée à
    /// chaque changement de thème/profil (ThemeCombo_SelectionChanged,
    /// ProfileCombo_SelectionChanged) : remet explicitement Source (même
    /// null) pour effacer une image restée affichée.
    /// </summary>
    private void LoadPanelsBackgroundImage()
    {
        var suffix = BackgroundSuffixByTheme.TryGetValue(_state.Ai.UiTheme, out var s) ? s : "";
        var bitmap = TryLoadLocalImage($"background{suffix}.jpg", $"background{suffix}.jpeg", $"background{suffix}.png");
        PanelsBackgroundImage.Source = bitmap ?? TryLoadLocalImage("background.jpg", "background.jpeg", "background.png");
    }

    /// <summary>
    /// Logo affiché dans l'en-tête, à la place du badge vectoriel par
    /// défaut — même principe que LoadPanelsBackgroundImage : un fichier
    /// "logo.png"/".jpg"/".jpeg" déposé à côté de NovaVox.exe, sans
    /// recompiler. Absent : le badge vectoriel reste affiché.
    /// </summary>
    private void LoadAppLogoImage()
    {
        var bitmap = TryLoadLocalImage("logo.png", "logo.jpg", "logo.jpeg");
        if (bitmap is null) return;
        AppLogoImage.Source = bitmap;
        AppLogoImage.Visibility = Visibility.Visible;
        DefaultLogoBadge.Visibility = Visibility.Collapsed;
    }

    private BitmapImage? TryLoadLocalImage(params string[] fileNames)
    {
        var path = fileNames
            .Select(name => Path.Combine(NovaVoxPaths.BaseDirectory, name))
            .FirstOrDefault(File.Exists);
        return path is null ? null : LoadBitmapFromFile(path);
    }

    private BitmapImage? LoadBitmapFromFile(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad; // charge tout de suite : ne garde pas le fichier verrouillé
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            return bitmap;
        }
        catch (Exception ex)
        {
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.image.unreadable"), Path.GetFileName(path), ex.Message), "error");
            return null;
        }
    }

    private void StartGameLogWatcher()
    {
        if (_gameLogWatcher is not null) return;
        var customPath = _state.Ai.GameLogCustomPath;
        _gameLogWatcher = new GameLogWatcher(
            onEvent: evt => Dispatcher.BeginInvoke(() => OnGameLogEvent(evt)),
            logPath: string.IsNullOrWhiteSpace(customPath) ? null : customPath,
            playerName: _state.Ai.GameLogPlayerHandle);
        _gameLogWatcher.Start();
        if (_voiceOrchestrator is not null) _voiceOrchestrator.GameLogWatcher = _gameLogWatcher;
    }

    private void StopGameLogWatcher()
    {
        // Avant de couper : crédite ce qui reste en cours (vaisseau, temps de
        // jeu) plutôt que de le perdre. _playTimeAnchor est remis à null —
        // sans ça, une réactivation plus tard après une longue pause
        // créditerait d'un coup tout l'écart comme s'il s'agissait de temps
        // de jeu (voir FlushLiveStats).
        FlushLiveStats();
        _playTimeAnchor = null;
        _liveSessionNumber = 0;
        _shipTimeTracker.Reset();
        _groupedThisSession.Clear();

        if (_voiceOrchestrator is not null) _voiceOrchestrator.GameLogWatcher = null;
        _gameLogWatcher?.Dispose();
        _gameLogWatcher = null;
    }

    private void RefreshGameLogStatus()
    {
        GameLogStatusText.Text = _state.Ai.GameLogEnabled
            ? UiLocalization.T(_state.Ai.UiLanguage, "gamelog.status.active")
            : UiLocalization.T(_state.Ai.UiLanguage, "gamelog.status.disabled");
        // Le Game.log et le wiki Gemini n'ont de sens que pour Star Citizen :
        // plutôt que des cases décochées mais toujours visibles, masque
        // carrément leurs points d'entrée (bouton d'en-tête + onglet
        // Réglages Game.log, case wiki Gemini) sur le mode "autre jeu".
        var visibility = _state.Ai.GameLogEnabled ? Visibility.Visible : Visibility.Collapsed;
        GameLogHeaderButton.Visibility = visibility;
        GameLogSettingsTab.Visibility = visibility;
        GeminiWikiEnabledCheckbox.Visibility = visibility;
    }

    /// <summary>
    /// Les boutons d'en-tête "🚀 Vaisseaux"/"📐 Schémas"/"📊 Statistiques" ne
    /// concernent que Star Citizen (aide-mémoire vaisseaux, base de schémas
    /// de fabrication, statistiques dérivées du Game.log) — masqués en mode
    /// "Autre jeu". Contrairement à RefreshGameLogStatus ci-dessus, dépend
    /// uniquement du MODE DE JEU, pas de la case "Surveillance du
    /// Game.log" : l'aide-mémoire vaisseaux et l'ajout manuel de schémas
    /// restent utiles même surveillance coupée, en mode Star Citizen.
    /// </summary>
    private void RefreshGameSpecificButtonsVisibility()
    {
        var visibility = _state.GameMode.CurrentMode == GameModeConfig.StarCitizen ? Visibility.Visible : Visibility.Collapsed;
        ShipCheatSheetHeaderButton.Visibility = visibility;
        SchemasHeaderButton.Visibility = visibility;
        StatsHeaderButton.Visibility = visibility;
    }

    private void OnGameLogEvent(GameLogEvent evt)
    {
        if (evt.Type is GameLogEventTypes.WatcherStarted or GameLogEventTypes.WatcherError)
        {
            AppendLog(evt.Message ?? evt.Type, evt.Type == GameLogEventTypes.WatcherError ? "error" : "info");
            return;
        }
        if (evt.Type == GameLogEventTypes.NicknameDetected)
        {
            if (string.IsNullOrEmpty(_state.Ai.GameLogPlayerHandle) && !string.IsNullOrEmpty(evt.Nickname))
            {
                _state.Ai.GameLogPlayerHandle = evt.Nickname;
                SaveAiAndLog();
                Dispatcher.BeginInvoke(() => PlayerHandleBox.Text = evt.Nickname);
                AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.rsiHandleDetected"), evt.Nickname), "info");
            }
            return;
        }

        if (evt.Type == GameLogEventTypes.HudNotification && evt.Text is not null)
        {
            var cleanText = GameLogAnnouncer.CleanHudNotificationText(evt.Text);

            var shipChange = GameLogAnnouncer.TryExtractShipChannelEvent(cleanText);
            if (shipChange is not null)
            {
                SyncLiveSession();
                var ts = DateTimeOffset.FromUnixTimeMilliseconds((long)(evt.Ts * 1000));
                if (_shipTimeTracker.Process(ts, shipChange.Value.ShipName, shipChange.Value.Entered) is { } closed)
                    CreditShipTime(closed.Ship, closed.Seconds);
            }

            var auecSent = GameLogAnnouncer.TryExtractAuecSent(cleanText);
            if (auecSent is { } amount) CreditAuecSent(amount);

            var groupMember = GameLogAnnouncer.TryExtractGroupMember(cleanText);
            if (groupMember is not null) CreditGroupPlayer(groupMember);
        }

        var result = GameLogAnnouncer.Build(evt, _state.Ai, _lastTelemetryQuantumDestinationHint);
        if (result is null) return;

        // Pont télémétrie -> Game.log (suite, voir TryResolvePendingGameLogDestinationFromTelemetry) :
        // mémorise la DERNIÈRE sélection de cible QT encore non reconnue, pour
        // la résoudre dès que la télémétrie révèle son nom — ce qui peut
        // arriver bien après cette ligne du Game.log (le joueur engage
        // souvent le saut quantique longtemps après l'avoir choisi sur la
        // starmap, voir ce correctif), pas seulement dans les quelques
        // secondes couvertes par le hint ci-dessus.
        // EN SUSPENS (GameLogAnnouncer.BuildDestinationAnnouncement renvoie
        // désormais toujours UnresolvedDestinationWarning=false) : l'ID brut
        // n'étant pas stable d'une sélection à l'autre, "résoudre" puis
        // enregistrer un alias par ID croiserait des milliers d'entrées
        // inutiles. _pendingUnresolvedGameLogDestination reste donc toujours
        // null ci-dessous, et TryResolvePendingGameLogDestinationFromTelemetry
        // n'écrit plus jamais rien — facile à réactiver si besoin.
        if (evt.Type is GameLogEventTypes.RouteSet or GameLogEventTypes.JumpStart)
        {
            _pendingUnresolvedGameLogDestination = result.UnresolvedDestinationWarning && result.UnresolvedDestinationRawId is not null
                ? (result.UnresolvedDestinationRawId, evt.Ts)
                : null;
        }

        // Overlay "Zone :" — uniquement mise à jour quand la zone a pu être
        // résolue (jamais écrasée par "zone inconnue"), comme
        // _overlay_set_zone côté Python.
        if (result.ResolvedZone is not null)
        {
            _overlayWindow?.SetZone(result.ResolvedZone);
            // Statistiques "destinations les plus visitées" : réutilise la
            // résolution déjà calculée par GameLogAnnouncer.Build plutôt que
            // de la refaire, pour rester identique au nom affiché à l'écran.
            _state.Ai.DestinationVisitCounts[result.ResolvedZone] = _state.Ai.DestinationVisitCounts.GetValueOrDefault(result.ResolvedZone) + 1;
            SaveAiAndLog();
            if (StatsOverlay.Visibility == Visibility.Visible) RefreshDestinationStats();
        }
        if (result.ResolvedJurisdiction is not null) _overlayWindow?.SetJuridiction(result.ResolvedJurisdiction);
        if (result.ResolvedArmistice is not null) _overlayWindow?.SetArmistice(result.ResolvedArmistice.Value);

        AppendLog($"{result.Emoji} {result.Text}".Trim(), "info");
        if (result.RawHudText is not null)
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.rawHudTextDetected"), result.RawHudText), "info");
        if (result.UnresolvedDestinationWarning)
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.unresolvedDestination"), result.DestinationAliasKey), "warning");

        if (result.IsNewHudOverride && result.HudOverrideKey is not null)
        {
            var row = new HudOverrideRowVm { RawText = result.HudOverrideKey, CustomText = _state.Ai.GameLogHudOverrides[result.HudOverrideKey], IsNew = true, Lang = _state.Ai.UiLanguage };
            HookHudOverrideRow(row);
            _hudOverrideRows.Insert(0, row);
        }
        if (result.HudTemplateKey is not null && result.HudExactText is not null)
        {
            var templateRow = _hudOverrideRows.FirstOrDefault(r => !r.IsExact && r.RawText == result.HudTemplateKey);
            if (templateRow is not null) templateRow.LastExample = result.HudExactText;
        }
        if (result.IsNewDestinationAlias && result.DestinationAliasKey is not null)
        {
            var row = new DestinationAliasRowVm { RawKey = result.DestinationAliasKey, CustomName = _state.Ai.GameLogDestinationAliases[result.DestinationAliasKey], IsNew = true, Lang = _state.Ai.UiLanguage };
            HookDestinationAliasRow(row);
            _destinationAliasRows.Insert(0, row);
        }
        if (result.ReceivedSchemaName is not null)
        {
            _schemaRows.Insert(0, SchemaRowVm.Create(result.ReceivedSchemaName, _state.Ai.UiLanguage, isNew: true));
            RefreshSchemasEmptyState();
            RefreshSchemasSearchVisibility();
        }

        if (result.IsNewHudOverride || result.IsNewDestinationAlias || result.ReceivedSchemaName is not null)
        {
            SaveAiAndLog();
            // Une recherche active dans le panneau Game.log doit continuer à
            // filtrer les entrées qui viennent d'apparaître en direct.
            RefreshGameLogSearchVisibility();
        }

        if (_state.Ai.GameLogAnnounceEvents && result.Text.Length > 0 && !_state.Ai.MutedAnnouncementCategories.Contains(result.Category))
        {
            EnsureTestTts();
            _testTts!.Speak(result.Text);
        }
    }

    private void SaveGameLogPhrase_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not GameLogPhraseRowVm row) return;
        var text = row.Text.Trim();
        if (text.Length == 0)
        {
            _state.Ai.GameLogPhrases.Remove(row.Key);
            row.Text = GameLogPhraseCatalog.Defaults[row.Key];
        }
        else
        {
            _state.Ai.GameLogPhrases[row.Key] = text;
        }
        row.IsDirty = false;
        SaveAiAndLog();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.phraseSaved"), row.Label), "success");
    }

    /// <summary>Place une correction "notification précise" juste sous la ligne de son gabarit commun (ou à la fin si ce gabarit n'est pas dans la liste).</summary>
    private void InsertExactHudOverrideRow(HudOverrideRowVm row)
    {
        var templateKey = GameLogAnnouncer.HudTemplateKeyOf(row.RawText);
        var index = -1;
        for (var i = 0; i < _hudOverrideRows.Count; i++)
        {
            var r = _hudOverrideRows[i];
            if ((!r.IsExact && r.RawText == templateKey) || (r.IsExact && index >= 0 && GameLogAnnouncer.HudTemplateKeyOf(r.RawText) == templateKey))
                index = i;
        }
        if (index < 0) _hudOverrideRows.Add(row);
        else _hudOverrideRows.Insert(index + 1, row);
    }

    private void MakeExactHudOverride_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not HudOverrideRowVm templateRow || templateRow.LastExample is not { } exactText) return;
        var existing = _hudOverrideRows.FirstOrDefault(r => r.IsExact && r.RawText == exactText);
        if (existing is not null)
        {
            existing.IsHidden = false;
            existing.IsNew = true;
            if (_state.Ai.GameLogHudOverridesHidden.Remove(exactText)) SaveAiAndLog();
            RefreshHiddenHudOverridesCount();
            RefreshGameLogSearchVisibility();
            return;
        }
        var row = new HudOverrideRowVm
        {
            RawText = exactText,
            CustomText = GameLogAnnouncer.PreviewHudText(templateRow.CustomText, exactText),
            IsExact = true,
            IsNew = true,
            Lang = _state.Ai.UiLanguage,
        };
        HookHudOverrideRow(row);
        row.IsDirty = true;
        InsertExactHudOverrideRow(row);
        RefreshGameLogSearchVisibility();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.exactCorrectionAdded"), exactText), "info");
    }

    private void ListenHudOverride_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not HudOverrideRowVm row) return;
        var custom = row.CustomText.Trim();
        if (custom.Length == 0) custom = row.RawText;
        var text = row.IsExact ? custom : GameLogAnnouncer.PreviewHudText(custom, row.LastExample);
        EnsureTestTts();
        _testTts!.Speak(text);
    }

    private void SaveHudOverride_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not HudOverrideRowVm row) return;
        var custom = row.CustomText.Trim();
        if (row.IsExact)
        {
            _state.Ai.GameLogHudExactOverrides[row.RawText] = custom.Length == 0 ? row.RawText : custom;
            row.IsNew = false;
            row.IsDirty = false;
            SaveAiAndLog();
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.exactCorrectionSaved"), row.RawText), "success");
            return;
        }
        _state.Ai.GameLogHudOverrides[row.RawText] = custom.Length == 0 ? row.RawText : custom;
        row.IsNew = false;
        row.IsDirty = false;
        SaveAiAndLog();
        AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.correctionSaved"), "success");
    }

    private void DeleteHudOverride_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not HudOverrideRowVm row) return;
        if (row.IsExact) _state.Ai.GameLogHudExactOverrides.Remove(row.RawText);
        else _state.Ai.GameLogHudOverrides.Remove(row.RawText);
        _state.Ai.GameLogHudOverridesHidden.Remove(row.RawText);
        _hudOverrideRows.Remove(row);
        RefreshHiddenHudOverridesCount();
        SaveAiAndLog();
    }

    private void HideHudOverride_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not HudOverrideRowVm row) return;
        if (row.IsHidden) _state.Ai.GameLogHudOverridesHidden.Add(row.RawText);
        else _state.Ai.GameLogHudOverridesHidden.Remove(row.RawText);
        SaveAiAndLog();
        RefreshHiddenHudOverridesCount();
        RefreshGameLogSearchVisibility();
    }

    private void ShowHiddenHudOverridesCheckbox_Click(object sender, RoutedEventArgs e) => RefreshGameLogSearchVisibility();

    private void RefreshHiddenHudOverridesCount() =>
        ShowHiddenHudOverridesCheckbox.Content = string.Format(UiLocalization.T(_state.Ai.UiLanguage, "gamelog.hud.showHidden"), _hudOverrideRows.Count(r => r.IsHidden));

    private void SaveDestinationAlias_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not DestinationAliasRowVm row) return;
        _state.Ai.GameLogDestinationAliases[row.RawKey] = row.CustomName.Trim();
        row.IsNew = false;
        row.IsDirty = false;
        SaveAiAndLog();
        AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.gamelog.aliasSaved"), "success");
    }

    private void DeleteDestinationAlias_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not DestinationAliasRowVm row) return;
        _state.Ai.GameLogDestinationAliases.Remove(row.RawKey);
        _destinationAliasRows.Remove(row);
        SaveAiAndLog();
    }

    private void OpenGameLog_Click(object sender, RoutedEventArgs e)
    {
        RefreshGameLogStatus();
        GameLogOverlay.Visibility = Visibility.Visible;
    }

    private void CloseGameLog_Click(object sender, RoutedEventArgs e) => GameLogOverlay.Visibility = Visibility.Collapsed;

    private void OpenShipCheatSheet_Click(object sender, RoutedEventArgs e) => ShipCheatSheetOverlay.Visibility = Visibility.Visible;

    private void CloseShipCheatSheet_Click(object sender, RoutedEventArgs e) => ShipCheatSheetOverlay.Visibility = Visibility.Collapsed;

    private void GameLogSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        GameLogSearchPlaceholder.Visibility = GameLogSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshGameLogSearchVisibility();
    }

    /// <summary>
    /// Filtre les 3 listes du panneau Game.log (phrases, corrections HUD,
    /// alias de destinations) sur une recherche commune — même mécanique
    /// que RefreshCommandsVisibility (RowVisible par ligne, jamais les
    /// ObservableCollection elles-mêmes). Une ligne correspond si le texte
    /// recherché apparaît dans n'importe lequel de ses champs affichés.
    /// </summary>
    private void RefreshGameLogSearchVisibility()
    {
        var query = NormalizeForSearch(GameLogSearchBox.Text.Trim());
        foreach (var row in _gameLogPhraseRows)
            row.RowVisible = query.Length == 0 || NormalizeForSearch(row.Label).Contains(query, StringComparison.Ordinal) || NormalizeForSearch(row.Text).Contains(query, StringComparison.Ordinal);
        var showHidden = ShowHiddenHudOverridesCheckbox.IsChecked == true;
        foreach (var row in _hudOverrideRows)
            row.RowVisible = (showHidden || !row.IsHidden)
                && (query.Length == 0 || NormalizeForSearch(row.RawText).Contains(query, StringComparison.Ordinal) || NormalizeForSearch(row.CustomText).Contains(query, StringComparison.Ordinal));
        foreach (var row in _destinationAliasRows)
            row.RowVisible = query.Length == 0 || NormalizeForSearch(row.RawKey).Contains(query, StringComparison.Ordinal) || NormalizeForSearch(row.CustomName).Contains(query, StringComparison.Ordinal);
    }

    private void EnsureTestTts()
    {
        if (_testTts is not null) return;
        _testTts = new PiperTtsEngine();
        _testTts.ErrorOccurred += (_, msg) => Dispatcher.BeginInvoke(() => AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.voice.ttsError"), msg), "error"));
        _testTts.Diagnostic += (_, msg) => Dispatcher.BeginInvoke(() => AppendLog(msg, "diagnostic"));
        ApplyLiveVoiceSettings();
    }

    /// <summary>
    /// À appeler après tout changement des réglages voix Piper (voix,
    /// vitesse "length scale", expressivité "noise scale", volume, effet
    /// radio, périphérique de sortie) pour qu'il s'applique immédiatement à
    /// la lecture des commandes ET des réponses Gemini, même si l'écoute
    /// tourne déjà — sans quoi seul un redémarrage de l'écoute (qui
    /// resynchronise _tts) ou du bouton "Tester" (qui le fait manuellement)
    /// en tenait compte.
    /// </summary>
    private void ApplyLiveVoiceSettings()
    {
        _voiceOrchestrator?.ApplyTtsSettings();
        if (_testTts is null) return;
        _testTts.DefaultPiperVoice = _state.Ai.PiperVoice;
        _testTts.LengthScale = _state.Ai.PiperLengthScale;
        _testTts.NoiseScale = _state.Ai.PiperNoiseScale;
        _testTts.RadioEffectEnabled = _state.Ai.RadioEffect;
        _testTts.NumberStyle = FrenchNumberExpander.ParseStyle(_state.Ai.FrenchNumberStyle);
        _testTts.Volume = _state.Audio.TtsVolume;
        _testTts.OutputDeviceName = _state.Audio.OutputDevice;
        _testTts.Lang = _state.Ai.UiLanguage;
    }

    // ------------------------------------------------------------- Overlay

    private void InitializeOverlay()
    {
        _overlayWindow = new OverlayWindow(_state.OverlayConfigStore);
        _overlayWindow.ScaleChangedByBorderDrag += OverlayWindow_ScaleChangedByBorderDrag;
        _overlayWindow.SetLanguage(_state.Ai.UiLanguage);
        _overlayWindow.SetProfile(_state.Profiles.FirstOrDefault(p => p.Id == _state.CommandStore.ActiveProfileId)?.Name);
        // InitializeProfiles() (donc SelectActiveProfileInCombo) s'exécute AVANT
        // InitializeOverlay() : _overlayWindow n'existait pas encore à ce moment-là
        // pour recevoir le contexte de profil (voir SetProfileContext) — rattrapé ici.
        _overlayWindow.SetProfileContext(_state.CommandStore.ActiveProfileId, _state.Profiles.Select(p => (p.Id, p.Name)).ToList());
        _overlayWindow.LoadFromConfig();
        // État initial explicite : au lancement, l'écoute n'a pas encore été
        // démarrée (VoiceOrchestrator ne préviendra qu'au premier Start/Stop),
        // donc sans ceci l'overlay resterait sur son fond "normal" au lieu du
        // rouge "micro coupé" tant que l'utilisateur n'a pas basculé l'écoute.
        _overlayWindow.SetListening(false);
        _overlayWindow.SetMicActive(false);
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.overlay.enabled"), _state.Overlay.Enabled), "info");
        if (_state.Overlay.Enabled)
        {
            _overlayWindow.Show();
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.overlay.windowShown"), _overlayWindow.Left, _overlayWindow.Top), "diagnostic");
        }
    }

    // --------------------------------------------- Lecture des touches pressées

    private void InitializeKeyPressReading()
    {
        _keyPressListener.KeyPressed += (_, press) =>
        {
            var row = _state.Commands.FirstOrDefault(r => !r.IsTitle && r.SpeakOnKeyPress && !string.IsNullOrWhiteSpace(r.Phrase) && CommandKeyMatcher.Matches(r.Keys, press));
            if (row is not null) ReadCommandAloud(row);
        };
        if (!_keyPressListener.Start())
            AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.keyboard.listenUnavailable"), "warning");

        // Boutons de joystick associés à la lecture : vérifiés ~25 fois par seconde.
        _joystickReadTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _joystickReadTimer.Tick += (_, _) => PollJoystickReadButtons();
        _joystickReadTimer.Start();
    }

    /// <summary>Nova lit la phrase de la commande (même commande martelée : pas de relecture en boucle).</summary>
    private void ReadCommandAloud(VoiceCommandRow row)
    {
        if (ReferenceEquals(row, _lastKeyReadRow) && (DateTime.UtcNow - _lastKeyReadAt).TotalSeconds < 1.5) return;
        _lastKeyReadRow = row;
        _lastKeyReadAt = DateTime.UtcNow;
        EnsureTestTts();
        _testTts!.Speak(row.Phrase);
    }

    private DispatcherTimer? _joystickReadTimer;
    private readonly Dictionary<(VoiceCommandRow Row, Guid Device, int Button), bool> _joystickReadPrevious = new();
    private IReadOnlyList<(string Name, string Guid, Guid InstanceGuid)> _joystickReadDevices = Array.Empty<(string, string, Guid)>();
    private DateTime _joystickReadDevicesAt = DateTime.MinValue;

    // Assignations de Star Citizen (actionmaps.xml), relues quand le fichier change.
    private StarCitizenBindings? _gameBindings;
    private string? _gameBindingsPath;
    private DateTime _gameBindingsWriteTime;
    private DateTime _gameBindingsCheckedAt = DateTime.MinValue;

    /// <summary>Relit actionmaps.xml s'il a changé (vérifié toutes les 5 s au plus).</summary>
    private void RefreshGameBindings()
    {
        if ((DateTime.UtcNow - _gameBindingsCheckedAt).TotalSeconds < 5) return;
        _gameBindingsCheckedAt = DateTime.UtcNow;
        try
        {
            var customPath = _state.Ai.GameLogCustomPath;
            var logPath = string.IsNullOrWhiteSpace(customPath) ? GameLogPaths.FindGameLogPath() : customPath;
            var path = StarCitizenBindings.FindActionMapsPath(logPath);
            if (path is null)
            {
                if (_gameBindingsPath is not null) AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.gameBindings.notFound"), "diagnostic");
                _gameBindings = null;
                _gameBindingsPath = null;
                return;
            }
            var writeTime = File.GetLastWriteTimeUtc(path);
            if (path == _gameBindingsPath && writeTime == _gameBindingsWriteTime) return;
            _gameBindings = StarCitizenBindings.Load(path);
            _gameBindingsPath = path;
            _gameBindingsWriteTime = writeTime;
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gameBindings.loaded"), _gameBindings.ActionCount, path), "diagnostic");
        }
        catch (Exception ex)
        {
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.gameBindings.readError"), ex.Message), "diagnostic");
        }
    }

    private IReadOnlyList<GameJoystickButton> GameButtonsFor(VoiceCommandRow row) =>
        _gameBindings?.FindJoystickButtonsForKeys(row.Keys) ?? Array.Empty<GameJoystickButton>();

    /// <summary>
    /// Front montant (relâché -> appuyé) d'un bouton de joystick associé à une commande "Lire" : Nova lit la commande.
    /// Boutons pris en compte : celui choisi à la main (🕹) et ceux assignés dans le jeu à la même action que la touche clavier.
    /// </summary>
    private void PollJoystickReadButtons()
    {
        var rows = _state.Commands.Where(r => !r.IsTitle && r.SpeakOnKeyPress).ToList();
        if (rows.Count == 0) return;

        // Liste des manettes et assignations rafraîchies toutes les 3 s seulement (opérations coûteuses).
        var joysticks = _voiceOrchestrator?.Joysticks;
        if ((DateTime.UtcNow - _joystickReadDevicesAt).TotalSeconds > 3)
        {
            _joystickReadDevicesAt = DateTime.UtcNow;
            try { _joystickReadDevices = joysticks?.GetJoysticks() ?? Array.Empty<(string, string, Guid)>(); }
            catch { _joystickReadDevices = Array.Empty<(string, string, Guid)>(); }
            RefreshGameBindings();
            foreach (var row in rows)
                row.GameJoystickHint = string.Join(", ", GameButtonsFor(row).Select(b => $"js{b.Instance} bouton {b.Button + 1}"));
        }
        if (joysticks is null || _joystickReadDevices.Count == 0) return;
        var connected = _joystickReadDevices.Select(j => (j.Name, j.Guid)).ToList();

        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Phrase)) continue;
            var targets = new List<JoystickHotkey>();
            if (JoystickHotkeyCodec.Decode(row.SpeakJoystickButton) is { Button: not null } manual) targets.Add(manual);
            foreach (var b in GameButtonsFor(row)) targets.Add(new JoystickHotkey(b.ProductName, b.ProductGuid, b.Button));

            var pressed = false;
            foreach (var target in targets)
            {
                var index = JoystickHotkeyCodec.MatchJoystickIndex(target, connected);
                if (index is null) continue;
                var device = _joystickReadDevices[index.Value].InstanceGuid;
                var key = (row, device, target.Button!.Value);
                var held = joysticks.IsButtonHeld(device, key.Item3) ?? false;
                var wasHeld = _joystickReadPrevious.TryGetValue(key, out var prev) && prev;
                _joystickReadPrevious[key] = held;
                if (held && !wasHeld) pressed = true;
            }
            if (pressed) ReadCommandAloud(row);
        }
    }

    private async void SpeakJoystickButton_Click(object sender, RoutedEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is null || _voiceOrchestrator is null) return;
        if (row.SpeakJoystickCapturing)
        {
            _speakJoystickCaptureCts?.Cancel();
            return;
        }
        _speakJoystickCaptureCts?.Cancel();
        _speakJoystickCaptureCts = new CancellationTokenSource();
        row.SpeakJoystickCapturing = true;
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.joystick.pressButtonForSpeak"), row.Phrase), "info");
        try
        {
            CaptureResult result;
            try { result = await _voiceOrchestrator.CaptureJoystickButtonAsync(_speakJoystickCaptureCts.Token); }
            catch (OperationCanceledException) { result = new CaptureResult(false, Reason: CaptureFailureReason.Cancelled); }

            if (result.Ok && result.JoystickHotkey is not null)
            {
                row.SpeakJoystickButton = result.JoystickHotkey;
                AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.joystick.speakButtonAssigned"), row.Phrase, row.SpeakJoystickLabel.Replace("🕹 ", "")), "success");
            }
            else
            {
                AppendLog(UiLocalization.T(_state.Ai.UiLanguage, result.Reason switch
                {
                    CaptureFailureReason.NoDevice => "log.joystick.noDevice.short",
                    CaptureFailureReason.Timeout => "log.joystick.noButtonDetected.short",
                    _ => "log.joystick.cancelled.short",
                }), result.Reason == CaptureFailureReason.Cancelled ? "info" : "warning");
            }
        }
        finally
        {
            row.SpeakJoystickCapturing = false;
        }
    }

    private CancellationTokenSource? _speakJoystickCaptureCts;

    private void SpeakJoystickButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        var row = RowFromSender(sender);
        if (row is null) return;
        row.SpeakJoystickButton = "";
        e.Handled = true;
    }

    // ------------------------------------------------------- Bulle animée

    private void InitializeOrb()
    {
        _orbWindow = new OrbWindow();
        _orbWindow.ApplyConfig(_state.Orb);
        _orbWindow.SetLanguage(_state.Ai.UiLanguage);
        _orbWindow.SetListeningActive(false); // écoute pas encore lancée au démarrage
        // La bulle baladeuse évite toujours le premier overlay quand il est affiché.
        _orbWindow.ExtraForbiddenAreas = () => _overlayWindow is { IsVisible: true } overlay
            ? new[] { new Rect(overlay.Left, overlay.Top, overlay.ActualWidth, overlay.ActualHeight) }
            : Array.Empty<Rect>();
        // Gags de la bulle : voix de Nova et petits sons, avec les réglages de la voix.
        _orbWindow.GagSpeech += (_, text) =>
        {
            EnsureTestTts();
            _testTts!.Speak(text);
        };
        _orbWindow.GagSoundFile += (_, path) => NovaVox.App.Speech.SoundEffectPlayer.PlayFile(path, _state.Audio.TtsVolume, _state.Audio.OutputDevice);
        EnsureGagSoundsFolder();
        _orbWindow.GagSound += (_, pcm) => NovaVox.App.Speech.SoundEffectPlayer.Play(pcm, NovaVox.Core.Speech.OrbGags.SampleRate, _state.Audio.TtsVolume, _state.Audio.OutputDevice);
        _orbWindow.PositionChanged += (_, pos) =>
        {
            _state.Orb.X = (int)Math.Round(pos.X);
            _state.Orb.Y = (int)Math.Round(pos.Y);
            _state.SaveOrb();
        };
        if (_state.Orb.Enabled) _orbWindow.Show();
        ApplyOrbPilotVisibility();
    }

    private void LoadOrbSettings()
    {
        var orb = _state.Orb;
        OrbEnabledCheckbox.IsChecked = orb.Enabled;
        OrbSizeSlider.Value = orb.Size;
        OrbSizeValueText.Text = $"{orb.Size:0}px";
        OrbRestSizeSlider.Value = orb.RestSize;
        OrbRoamCheckbox.IsChecked = orb.Roam;
        OrbSpatialSoundCheckbox.IsChecked = orb.SpatialSound;
        OrbGagsCheckbox.IsChecked = orb.Gags;
        OrbGagMinutesSlider.Value = orb.GagMinutes;
        OrbGagMinutesValueText.Text = string.Format(UiLocalization.T(_state.Ai.UiLanguage, "settings.orb.gagFrequency.value"), orb.GagMinutes);
        OrbDepthCheckbox.IsChecked = orb.DepthEffect;
        OrbFarDistanceSlider.Value = orb.FarDistance;
        OrbFarDistanceValueText.Text = $"{orb.FarDistance:0.0} m";
        OrbRoamSpeedMinSlider.Value = orb.RoamSpeedMin;
        OrbRoamSpeedMaxSlider.Value = orb.RoamSpeedMax;
        OrbRoamSpeedMinValueText.Text = $"{orb.RoamSpeedMin} %";
        OrbRoamSpeedMaxValueText.Text = $"{orb.RoamSpeedMax} %";
        OrbHideAtRestCheckbox.IsChecked = orb.HideAtRest;
        OrbHideWithoutPilotSeatCheckbox.IsChecked = orb.HideWithoutPilotSeat;
        UpdateOrbZonesText();
        OrbRestSizeValueText.Text = $"{orb.RestSize} %";
        OrbOpacitySlider.Value = orb.Opacity;
        OrbOpacityValueText.Text = $"{orb.Opacity} %";
        OrbIdleColorBox.Text = orb.IdleColor;
        OrbIdleColorSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(orb.IdleColor)!);
        OrbSpeakingColorBox.Text = orb.SpeakingColor;
        OrbSpeakingColorSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(orb.SpeakingColor)!);
        OrbThinkingColorBox.Text = orb.ThinkingColor;
        OrbThinkingColorSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(orb.ThinkingColor)!);
        OrbListeningColorBox.Text = orb.ListeningColor;
        OrbListeningColorSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(orb.ListeningColor)!);
        OrbInactiveColorBox.Text = orb.InactiveColor;
        OrbInactiveColorSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(orb.InactiveColor)!);
        OrbCaptionCheckbox.IsChecked = orb.ShowCaption;
        OrbMouthCheckbox.IsChecked = orb.ShowMouth;
        OrbEarsCheckbox.IsChecked = orb.ShowEars;
        OrbStyleHeadRadio.IsChecked = orb.HeadMode;
        OrbStyleCatRadio.IsChecked = !orb.HeadMode && orb.CatMode;
        OrbStyleBubbleRadio.IsChecked = !orb.HeadMode && !orb.CatMode;
        OrbHeadPointsCheckbox.IsChecked = orb.HeadPoints;
        OrbHeadFaceOnlyCheckbox.IsChecked = orb.HeadFaceOnly;
        OrbHeadBanuRadio.IsChecked = orb.HeadBanu;
        OrbHeadFemaleRadio.IsChecked = !orb.HeadBanu && orb.HeadFemale;
        OrbHeadMaleRadio.IsChecked = !orb.HeadBanu && !orb.HeadFemale;
        OrbCoreCheckbox.IsChecked = orb.ShowCore;
        OrbWaveCheckbox.IsChecked = orb.ShowVoiceWave;
        OrbRingsCheckbox.IsChecked = orb.ShowListenRings;
        OrbRingsInsideCheckbox.IsChecked = orb.ListenRingsInside;
        OrbThinkingCheckbox.IsChecked = orb.ShowThinkingFx;
        OrbReactionsCheckbox.IsChecked = orb.ShowReactions;
        UpdateOverlayOptionsVisibility();
    }

    /// <summary>
    /// Onglet Overlay rangé : les réglages d'une fonction ne s'affichent que
    /// si elle est activée (overlay, bulle, profondeur, balade, ondes, gags),
    /// et seuls ceux de la forme d'avatar choisie sont visibles.
    /// </summary>
    private void UpdateOverlayOptionsVisibility()
    {
        static Visibility Show(bool? visible) => visible == true ? Visibility.Visible : Visibility.Collapsed;
        var head = OrbStyleHeadRadio.IsChecked == true;
        var cat = OrbStyleCatRadio.IsChecked == true;
        OverlayOptionsPanel.Visibility = Show(OverlayEnabledCheckbox.IsChecked);
        OrbOptionsPanel.Visibility = Show(OrbEnabledCheckbox.IsChecked);
        OrbHeadOptionsPanel.Visibility = Show(head);
        OrbBubbleEffectsPanel.Visibility = Show(!head);
        OrbMouthCheckbox.Visibility = Show(!head && !cat); // ROxieWOOki a sa propre bouche
        OrbColorsPanel.Visibility = Show(!cat);              // ROxieWOOki garde ses tons roses
        OrbFarDistanceRow.Visibility = Show(OrbDepthCheckbox.IsChecked);
        OrbRoamOptionsPanel.Visibility = Show(OrbRoamCheckbox.IsChecked);
        OrbRingsInsideCheckbox.Visibility = Show(OrbRingsCheckbox.IsChecked);
        OrbGagOptionsPanel.Visibility = Show(OrbGagsCheckbox.IsChecked);
    }

    /// <summary>Les cases qui commandent l'affichage d'autres réglages les montrent ou les cachent aussitôt.</summary>
    private void HookOverlayOptionsVisibility()
    {
        foreach (var toggle in new System.Windows.Controls.Primitives.ToggleButton[]
                 {
                     OverlayEnabledCheckbox, OrbEnabledCheckbox, OrbDepthCheckbox, OrbRoamCheckbox, OrbRingsCheckbox, OrbGagsCheckbox,
                     OrbStyleBubbleRadio, OrbStyleHeadRadio, OrbStyleCatRadio,
                 })
        {
            toggle.Checked += (_, _) => UpdateOverlayOptionsVisibility();
            toggle.Unchecked += (_, _) => UpdateOverlayOptionsVisibility();
        }
    }

    private void SaveAndApplyOrb()
    {
        _state.SaveOrb();
        _orbWindow?.ApplyConfig(_state.Orb);
    }

    private void OrbEnabledCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.Enabled = OrbEnabledCheckbox.IsChecked ?? false;
        SaveAndApplyOrb();
        if (_orbWindow is null) return;
        if (_state.Orb.Enabled) _orbWindow.Show();
        else
        {
            if (_orbMoveMode) ToggleOrbMoveButton_Click(this, new RoutedEventArgs());
            _orbWindow.Hide();
        }
        ApplyOrbPilotVisibility();
    }

    private void ToggleOrbMoveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_orbWindow is null) return;
        _orbMoveMode = !_orbMoveMode;
        if (_orbMoveMode && !_orbWindow.IsVisible) _orbWindow.Show();
        else if (!_orbMoveMode && !_state.Orb.Enabled) _orbWindow.Hide();
        _orbWindow.SetMoveMode(_orbMoveMode);
        ToggleOrbMoveButton.Content = UiLocalization.T(_state.Ai.UiLanguage, _orbMoveMode ? "settings.orb.lockOrb" : "settings.orb.moveOrb");
        ApplyOrbPilotVisibility();
    }

    private void OrbSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OrbSizeValueText is null) return;
        OrbSizeValueText.Text = $"{OrbSizeSlider.Value:0}px";
        if (_loadingSettings) return;
        _state.Orb.Size = Math.Round(OrbSizeSlider.Value);
        SaveAndApplyOrb();
    }

    private void OrbDepthCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.DepthEffect = OrbDepthCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbFarDistanceSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OrbFarDistanceValueText is null) return;
        var value = Math.Round(OrbFarDistanceSlider.Value, 1);
        OrbFarDistanceValueText.Text = $"{value:0.0} m";
        if (_loadingSettings) return;
        _state.Orb.FarDistance = value;
        SaveAndApplyOrb();
    }

    private void OrbGagTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (_orbWindow is null || !_orbWindow.IsVisible)
        {
            AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.orb.showOrbFirst.single"), "info");
            return;
        }
        _orbWindow.PlayGagNow();
    }

    private int _orbTitleClicks;
    private DateTime _orbTitleLastClick;

    /// <summary>Secret : 5 clics rapides sur le titre « Bulle animée » affichent (ou recachent) la section des gags.</summary>
    private void OrbTitle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var now = DateTime.UtcNow;
        _orbTitleClicks = (now - _orbTitleLastClick).TotalSeconds < 1.0 ? _orbTitleClicks + 1 : 1;
        _orbTitleLastClick = now;
        if (_orbTitleClicks < 5) return;
        _orbTitleClicks = 0;
        OrbHumourPanel.Visibility = OrbHumourPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (OrbHumourPanel.Visibility == Visibility.Visible) RefreshGagSoundsPanel();
    }

    private static string GagSoundsFolder => Path.Combine(NovaVoxPaths.BaseDirectory, OrbGags.CustomSoundsFolderName);

    /// <summary>Crée le dossier sons_gags (avec son mode d'emploi) s'il n'existe pas encore.</summary>
    private static void EnsureGagSoundsFolder()
    {
        try
        {
            Directory.CreateDirectory(GagSoundsFolder);
            var readme = Path.Combine(GagSoundsFolder, "LISEZMOI.txt");
            if (!File.Exists(readme)) File.WriteAllText(readme, OrbGags.CustomSoundsReadme);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Dossier impossible à créer (droits) : les sons fabriqués restent utilisés.
        }
    }

    private static readonly (OrbGag Gag, string LabelKey)[] GagTestRows =
    {
        (OrbGag.Fart, "gag.label.fart"),
        (OrbGag.Hiccup, "gag.label.hiccup"),
        (OrbGag.Sneeze, "gag.label.sneeze"),
        (OrbGag.Yawn, "gag.label.yawn"),
        (OrbGag.Snore, "gag.label.snore"),
        (OrbGag.StarCitizenLine, "gag.label.scLine"),
    };

    /// <summary>Une ligne par blague : nombre de sons perso, bouton pour jouer le gag, bouton pour écouter tous ses sons.</summary>
    private void RefreshGagSoundsPanel()
    {
        var lang = _state.Ai.UiLanguage;
        OrbGagSoundsPanel.Children.Clear();
        foreach (var (gag, labelKey) in GagTestRows)
        {
            var label = UiLocalization.T(lang, labelKey);
            var files = OrbGags.CustomSounds(NovaVoxPaths.BaseDirectory, gag);
            var source = files.Count > 0 ? string.Format(UiLocalization.T(lang, files.Count > 1 ? "gag.source.customSounds.plural" : "gag.source.customSounds.single"), files.Count)
                : gag is OrbGag.Fart or OrbGag.Snore ? UiLocalization.T(lang, "gag.source.synthesized")
                : gag == OrbGag.StarCitizenLine ? UiLocalization.T(lang, "gag.source.novaVoice")
                : UiLocalization.T(lang, "gag.source.novaVoiceNoCustom");
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
            row.Children.Add(new TextBlock { Text = label, Width = 100, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = source, Width = 190, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("MutedBrush") });
            var play = new Button { Content = UiLocalization.T(lang, "gag.playButton"), Margin = new Thickness(4, 0, 0, 0), ToolTip = UiLocalization.T(lang, "gag.playButton.tooltip") };
            play.Click += (_, _) =>
            {
                if (_orbWindow is null || !_orbWindow.IsVisible) { AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.orb.showOrbFirst.plural"), "info"); return; }
                _orbWindow.PlayGag(gag);
            };
            row.Children.Add(play);
            if (gag != OrbGag.StarCitizenLine)
            {
                var listen = new Button { Content = UiLocalization.T(lang, "gag.listenButton"), Margin = new Thickness(6, 0, 0, 0), ToolTip = UiLocalization.T(lang, "gag.listenButton.tooltip") };
                listen.Click += async (_, _) => await ListenGagSoundsAsync(gag, listen);
                row.Children.Add(listen);
            }
            OrbGagSoundsPanel.Children.Add(row);
        }
    }

    /// <summary>Écoute tous les sons d'une blague à la suite (ou le son de secours s'il n'y en a pas).</summary>
    private async Task ListenGagSoundsAsync(OrbGag gag, Button button)
    {
        button.IsEnabled = false;
        try
        {
            var volume = _state.Audio.TtsVolume;
            var device = _state.Audio.OutputDevice;
            var files = OrbGags.CustomSounds(NovaVoxPaths.BaseDirectory, gag);
            if (files.Count == 0)
            {
                var random = new Random();
                if (gag == OrbGag.Fart) await NovaVox.App.Speech.SoundEffectPlayer.Play(OrbGags.Fart(random), OrbGags.SampleRate, volume, device);
                else if (gag == OrbGag.Snore) await NovaVox.App.Speech.SoundEffectPlayer.Play(OrbGags.Snore(random), OrbGags.SampleRate, volume, device);
                else AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.orb.noCustomSound"), OrbGags.CustomSoundPrefix(gag), GagSoundsFolder), "info");
                return;
            }
            foreach (var file in files)
            {
                AppendLog($"🔊 {Path.GetFileName(file)}", "info");
                await NovaVox.App.Speech.SoundEffectPlayer.PlayFile(file, volume, device);
                await Task.Delay(400);
            }
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void OrbGagFolderButton_Click(object sender, RoutedEventArgs e)
    {
        EnsureGagSoundsFolder();
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{GagSoundsFolder}\"") { UseShellExecute = true }); }
        catch (Exception ex) { AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.orb.cannotOpenSoundsFolder"), ex.Message), "warning"); }
    }

    private void OrbGagRefreshButton_Click(object sender, RoutedEventArgs e) => RefreshGagSoundsPanel();

    private void OrbGagTestAllButton_Click(object sender, RoutedEventArgs e)
    {
        if (_orbWindow is null || !_orbWindow.IsVisible)
        {
            AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.orb.showOrbFirst.plural"), "info");
            return;
        }
        _orbWindow.PlayAllGags();
    }

    private void OrbGagsCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.Gags = OrbGagsCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbGagMinutesSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OrbGagMinutesValueText is null) return;
        var value = (int)Math.Round(OrbGagMinutesSlider.Value);
        OrbGagMinutesValueText.Text = string.Format(UiLocalization.T(_state.Ai.UiLanguage, "settings.orb.gagFrequency.value"), value);
        if (_loadingSettings) return;
        _state.Orb.GagMinutes = value;
        SaveAndApplyOrb();
    }

    private void OrbSpatialSoundCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.SpatialSound = OrbSpatialSoundCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbRoamCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.Roam = OrbRoamCheckbox.IsChecked ?? false;
        SaveAndApplyOrb();
    }

    private void OrbRoamSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OrbRoamSpeedMinSlider is null || OrbRoamSpeedMaxSlider is null || OrbRoamSpeedMinValueText is null || OrbRoamSpeedMaxValueText is null) return;
        // Le minimum ne dépasse jamais le maximum : le curseur bougé pousse l'autre.
        if (OrbRoamSpeedMinSlider.Value > OrbRoamSpeedMaxSlider.Value)
        {
            if (ReferenceEquals(sender, OrbRoamSpeedMinSlider)) OrbRoamSpeedMaxSlider.Value = OrbRoamSpeedMinSlider.Value;
            else OrbRoamSpeedMinSlider.Value = OrbRoamSpeedMaxSlider.Value;
        }
        var low = (int)Math.Round(OrbRoamSpeedMinSlider.Value / 5) * 5;
        var high = (int)Math.Round(OrbRoamSpeedMaxSlider.Value / 5) * 5;
        OrbRoamSpeedMinValueText.Text = $"{low} %";
        OrbRoamSpeedMaxValueText.Text = $"{high} %";
        if (_loadingSettings) return;
        _state.Orb.RoamSpeedMin = low;
        _state.Orb.RoamSpeedMax = Math.Max(low, high);
        SaveAndApplyOrb();
    }

    private void OrbHideAtRestCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.HideAtRest = OrbHideAtRestCheckbox.IsChecked ?? false;
        SaveAndApplyOrb();
    }

    private void OrbHideWithoutPilotSeatCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.HideWithoutPilotSeat = OrbHideWithoutPilotSeatCheckbox.IsChecked ?? false;
        SaveAndApplyOrb();
        ApplyOrbPilotVisibility();
    }

    private void UpdateOrbZonesText()
    {
        var lang = _state.Ai.UiLanguage;
        var count = _state.Orb.ForbiddenZones.Count;
        OrbZonesCountText.Text = count switch
        {
            0 => UiLocalization.T(lang, "settings.orb.zonesCount.none"),
            1 => UiLocalization.T(lang, "settings.orb.zonesCount.one"),
            _ => string.Format(UiLocalization.T(lang, "settings.orb.zonesCount.many"), count),
        };
    }

    /// <summary>Éditeur plein écran des zones interdites, sur l'écran où se trouve la bulle.</summary>
    private void OrbZonesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_orbWindow is null) return;
        var editor = new OrbZonesEditorWindow(_orbWindow.CurrentScreen(), _state.Orb.ForbiddenZones, _orbWindow.HomeOrbRect(),
            _orbWindow.ExtraForbiddenAreas?.Invoke() ?? Array.Empty<Rect>(), _state.Ai.UiLanguage);
        editor.ShowDialog();
        if (editor.Result is null) return;
        _state.Orb.ForbiddenZones = editor.Result;
        UpdateOrbZonesText();
        SaveAndApplyOrb();
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.orb.zonesSaved"), editor.Result.Count), "info");
    }

    private void OrbRestSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OrbRestSizeValueText is null) return;
        var value = (int)Math.Round(OrbRestSizeSlider.Value);
        OrbRestSizeValueText.Text = $"{value} %";
        if (_loadingSettings) return;
        _state.Orb.RestSize = value;
        SaveAndApplyOrb();
    }

    private void OrbOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OrbOpacityValueText is null) return;
        var value = (int)Math.Round(OrbOpacitySlider.Value);
        OrbOpacityValueText.Text = $"{value} %";
        if (_loadingSettings) return;
        _state.Orb.Opacity = value;
        SaveAndApplyOrb();
    }

    private void OrbCoreCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ShowCore = OrbCoreCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbWaveCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ShowVoiceWave = OrbWaveCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbRingsInsideCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ListenRingsInside = OrbRingsInsideCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbRingsCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ShowListenRings = OrbRingsCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbThinkingCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ShowThinkingFx = OrbThinkingCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbReactionsCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ShowReactions = OrbReactionsCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbHeadGenderRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.HeadFemale = OrbHeadFemaleRadio.IsChecked == true;
        _state.Orb.HeadBanu = OrbHeadBanuRadio.IsChecked == true;
        SaveAndApplyOrb();
    }

    private void OrbHeadFaceOnlyCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.HeadFaceOnly = OrbHeadFaceOnlyCheckbox.IsChecked ?? false;
        SaveAndApplyOrb();
    }

    private void OrbHeadPointsCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.HeadPoints = OrbHeadPointsCheckbox.IsChecked ?? false;
        SaveAndApplyOrb();
    }

    private void OrbStyleRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        // Une seule forme à la fois : la tête l'emporte sur ROxieWOOki, qui l'emporte sur la bulle.
        _state.Orb.HeadMode = OrbStyleHeadRadio.IsChecked == true;
        _state.Orb.CatMode = OrbStyleCatRadio.IsChecked == true;
        SaveAndApplyOrb();
    }

    private void OrbEarsCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ShowEars = OrbEarsCheckbox.IsChecked ?? false;
        SaveAndApplyOrb();
    }

    private void OrbMouthCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ShowMouth = OrbMouthCheckbox.IsChecked ?? false;
        SaveAndApplyOrb();
    }

    private void OrbCaptionCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _state.Orb.ShowCaption = OrbCaptionCheckbox.IsChecked ?? true;
        SaveAndApplyOrb();
    }

    private void OrbIdleColorSwatch_Click(object sender, RoutedEventArgs e) =>
        OpenColorPicker("orbIdle", OrbIdleColorSwatch, _state.Orb.IdleColor);

    private void OrbSpeakingColorSwatch_Click(object sender, RoutedEventArgs e) =>
        OpenColorPicker("orbSpeaking", OrbSpeakingColorSwatch, _state.Orb.SpeakingColor);

    private void OrbThinkingColorSwatch_Click(object sender, RoutedEventArgs e) =>
        OpenColorPicker("orbThinking", OrbThinkingColorSwatch, _state.Orb.ThinkingColor);

    private void OrbListeningColorSwatch_Click(object sender, RoutedEventArgs e) =>
        OpenColorPicker("orbListening", OrbListeningColorSwatch, _state.Orb.ListeningColor);

    private void OrbInactiveColorSwatch_Click(object sender, RoutedEventArgs e) =>
        OpenColorPicker("orbInactive", OrbInactiveColorSwatch, _state.Orb.InactiveColor);

    private void OrbColorBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        SetOrbColor("orbIdle", OverlayConfigStore.ValidateHexColor(OrbIdleColorBox.Text.Trim(), _state.Orb.IdleColor));
        SetOrbColor("orbSpeaking", OverlayConfigStore.ValidateHexColor(OrbSpeakingColorBox.Text.Trim(), _state.Orb.SpeakingColor));
        SetOrbColor("orbThinking", OverlayConfigStore.ValidateHexColor(OrbThinkingColorBox.Text.Trim(), _state.Orb.ThinkingColor));
        SetOrbColor("orbListening", OverlayConfigStore.ValidateHexColor(OrbListeningColorBox.Text.Trim(), _state.Orb.ListeningColor));
        SetOrbColor("orbInactive", OverlayConfigStore.ValidateHexColor(OrbInactiveColorBox.Text.Trim(), _state.Orb.InactiveColor));
    }

    private void SetOrbColor(string target, string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        switch (target)
        {
            case "orbIdle":
                _state.Orb.IdleColor = hex;
                OrbIdleColorBox.Text = hex;
                OrbIdleColorSwatch.Background = brush;
                break;
            case "orbSpeaking":
                _state.Orb.SpeakingColor = hex;
                OrbSpeakingColorBox.Text = hex;
                OrbSpeakingColorSwatch.Background = brush;
                break;
            case "orbThinking":
                _state.Orb.ThinkingColor = hex;
                OrbThinkingColorBox.Text = hex;
                OrbThinkingColorSwatch.Background = brush;
                break;
            case "orbListening":
                _state.Orb.ListeningColor = hex;
                OrbListeningColorBox.Text = hex;
                OrbListeningColorSwatch.Background = brush;
                break;
            case "orbInactive":
                _state.Orb.InactiveColor = hex;
                OrbInactiveColorBox.Text = hex;
                OrbInactiveColorSwatch.Background = brush;
                break;
        }
        SaveAndApplyOrb();
    }

    private void OverlayEnabledCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        var enabled = OverlayEnabledCheckbox.IsChecked ?? false;
        _state.Overlay.Enabled = enabled;
        SaveOverlayAndLog();
        if (_overlayWindow is null)
        {
            AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.overlay.windowMissing"), "error");
            return;
        }
        if (enabled)
        {
            _overlayWindow.Show();
            AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.overlay.shown"), _overlayWindow.Left, _overlayWindow.Top, _overlayWindow.IsVisible), "diagnostic");
        }
        else
        {
            _overlayWindow.Hide();
            AppendLog(UiLocalization.T(_state.Ai.UiLanguage, "log.overlay.hidden"), "info");
        }
    }

    private void ToggleOverlayEditButton_Click(object sender, RoutedEventArgs e)
    {
        if (_overlayWindow is null) return;
        _overlayEditMode = !_overlayEditMode;
        _overlayWindow.SetEditMode(_overlayEditMode);
        ToggleOverlayEditButton.Content = UiLocalization.T(_state.Ai.UiLanguage, _overlayEditMode ? "settings.overlay.lockOverlay" : "settings.overlay.moveOverlay");
    }

    private bool _overlayEditMode;

    private void OverlayAppearance_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings || _overlayWindow is null) return;
        _state.Overlay.BgColor = OverlayBgColorBox.Text.Trim();
        _state.Overlay.BgOpacity = (int)OverlayBgOpacitySlider.Value;
        _state.Overlay.TextColor = OverlayTextColorBox.Text.Trim();
        _state.Overlay.TextOpacity = (int)OverlayTextOpacitySlider.Value;
        SaveOverlayAndLog();
        _overlayWindow.ApplyAppearance(_state.Overlay.BgColor, _state.Overlay.BgOpacity, _state.Overlay.TextColor, _state.Overlay.TextOpacity);
    }

    private void OverlayAppearance_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        OverlayAppearance_Changed(sender, new RoutedEventArgs());

    /// <summary>
    /// L'utilisateur vient d'étirer la bordure de l'overlay (ou d'un
    /// satellite) pour le redimensionner — OverlayWindow a déjà persisté la
    /// nouvelle échelle elle-même (même mécanisme direct que l'ordre des
    /// lignes/la position, voir OverlayWindow._store). Ne reste ici qu'à
    /// garder _state.Overlay.Scale et le curseur "Taille" des réglages à
    /// jour, pour qu'une sauvegarde complète ultérieure déclenchée par un
    /// AUTRE réglage (OverlayAppearance_Changed, etc.) n'écrase pas cette
    /// échelle avec l'ancienne valeur restée en mémoire.
    /// </summary>
    private void OverlayWindow_ScaleChangedByBorderDrag(object? sender, double scale)
    {
        _state.Overlay.Scale = scale;
        if (OverlayScaleSlider is null) return;
        _loadingSettings = true;
        OverlayScaleSlider.Value = scale;
        _loadingSettings = false;
    }

    private void OverlayScale_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // OverlayScaleValueText peut encore être null ici : poser
        // Minimum/Maximum sur le Slider dans le XAML coerce Value (donc
        // déclenche CET évènement) PENDANT InitializeComponent lui-même,
        // avant que ce TextBlock (déclaré juste après dans MainWindow.xaml)
        // n'ait été assigné par le générateur de code XAML — vérifié en
        // plantage réel (NullReferenceException dans InitializeComponent,
        // qui empêchait NovaVox de démarrer). LoadSettingsIntoControls
        // (appelée après coup, depuis OnLoaded) redéclenchera cet
        // évènement une fois la fenêtre entièrement construite, avec cette
        // fois un texte à jour.
        if (OverlayScaleValueText is null) return;
        OverlayScaleValueText.Text = $"{(int)Math.Round(OverlayScaleSlider.Value * 100)}%";
        if (_loadingSettings || _overlayWindow is null) return;
        _state.Overlay.Scale = OverlayScaleSlider.Value;
        SaveOverlayAndLog();
        _overlayWindow.ApplyScale(_state.Overlay.Scale);
    }

    /// <summary>Largeur MINIMALE (pas fixe) de la colonne principale par défaut — voir OverlayConfig.BaseWidth/OverlayWindow.ApplyBaseWidth. Même garde-fou que OverlayScale_Changed (Minimum/Maximum coercés dans InitializeComponent, avant que OverlayBaseWidthValueText n'existe encore).</summary>
    private void OverlayBaseWidth_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OverlayBaseWidthValueText is null) return;
        OverlayBaseWidthValueText.Text = $"{(int)Math.Round(OverlayBaseWidthSlider.Value)}px";
        if (_loadingSettings || _overlayWindow is null) return;
        _state.Overlay.BaseWidth = OverlayBaseWidthSlider.Value;
        SaveOverlayAndLog();
        _overlayWindow.ApplyBaseWidth(_state.Overlay.BaseWidth);
    }

    // --------------------------------------------- Sélecteur de couleur (overlay)

    // "bg", "text" ou "shiprow" : quelle pastille a ouvert ColorPickerPopup,
    // donc où renvoyer la couleur choisie. Évite de dupliquer tout le
    // picker par cible (un seul Popup partagé, voir MainWindow.xaml).
    private string? _colorPickerTarget;

    // Uniquement pour _colorPickerTarget == "shiprow" : LA ligne de repère
    // (parmi _shipCheatSheetPointRows) concernée par la sélection en cours
    // — "bg"/"text" n'ont besoin que de la chaîne cible (un seul réglage
    // global chacun), mais chaque repère est indépendant des autres, donc
    // il faut retenir PRÉCISÉMENT lequel a ouvert le picker.
    private ShipCheatSheetPointRowVm? _colorPickerTargetRow;

    private void OverlayBgColorSwatch_Click(object sender, RoutedEventArgs e) =>
        OpenColorPicker("bg", OverlayBgColorSwatch, _state.Overlay.BgColor);

    private void OverlayTextColorSwatch_Click(object sender, RoutedEventArgs e) =>
        OpenColorPicker("text", OverlayTextColorSwatch, _state.Overlay.TextColor);

    private void ShipCheatSheetPointColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ShipCheatSheetPointRowVm row } element) return;
        _colorPickerTargetRow = row;
        OpenColorPicker("shiprow", element, row.Color);
    }

    private void OpenColorPicker(string target, UIElement placementTarget, string currentHex)
    {
        _colorPickerTarget = target;
        ColorPickerPopup.PlacementTarget = placementTarget;
        SetColorPickerSliders(currentHex);
        ColorPickerPopup.IsOpen = true;
    }

    private void SetColorPickerSliders(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex)!;
        ColorPicker.SetColorFromHex(hex);
        ColorPickerHexBox.Text = hex;
        ColorPickerPreview.Background = new SolidColorBrush(color);
    }

    /// <summary>Glisser dans le nuancier (carré saturation/luminosité ou bande de teinte, voir Controls.HsvColorPicker) — même rôle que l'ancien ColorPickerSlider_Changed.</summary>
    private void ColorPicker_ColorChanged(object sender, string hex)
    {
        if (_colorPickerTarget is null) return;
        ApplyColorPickerHex(hex, updatePicker: false);
    }

    private void ColorPickerHexBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_colorPickerTarget is null) return;
        var fallback = _colorPickerTarget switch
        {
            "bg" => _state.Overlay.BgColor,
            "text" => _state.Overlay.TextColor,
            "orbIdle" => _state.Orb.IdleColor,
            "orbSpeaking" => _state.Orb.SpeakingColor,
            "orbThinking" => _state.Orb.ThinkingColor,
            "orbListening" => _state.Orb.ListeningColor,
            "orbInactive" => _state.Orb.InactiveColor,
            "shiprow" => _colorPickerTargetRow?.Color ?? ShipCheatSheetPointRowVm.DefaultColor,
            _ => ShipCheatSheetPointRowVm.DefaultColor,
        };
        var hex = OverlayConfigStore.ValidateHexColor(ColorPickerHexBox.Text.Trim(), fallback);
        ApplyColorPickerHex(hex, updatePicker: true);
    }

    private void ColorPickerPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string hex } || _colorPickerTarget is null) return;
        ApplyColorPickerHex(hex, updatePicker: true);
    }

    /// <summary>
    /// Pousse une couleur choisie dans le picker (nuancier, preset ou hex
    /// saisi) vers la pastille/case texte/état de la cible en cours (Fond
    /// de l'overlay, Texte de l'overlay, ou UN repère précis de l'aide-
    /// mémoire vaisseaux), puis persiste/applique en direct — via
    /// OverlayAppearance_Changed pour "bg"/"text" (comme avant), via
    /// CommitShipCheatSheetPoints pour "shiprow" (sauvegarde
    /// AiConfig.ShipCheatSheetColors + rafraîchit l'overlay immédiatement,
    /// sans attendre un LostFocus sur un autre champ). <paramref name="updatePicker"/>
    /// à false quand l'appel VIENT du nuancier lui-même (ColorPicker_ColorChanged) —
    /// le repousser dedans recréerait une boucle de rétroaction inutile,
    /// HsvColorPicker gère déjà en interne le cas "mise à jour programmatique".
    /// </summary>
    private void ApplyColorPickerHex(string hex, bool updatePicker)
    {
        if (_colorPickerTarget is null) return;
        var color = (Color)ColorConverter.ConvertFromString(hex)!;
        ColorPickerPreview.Background = new SolidColorBrush(color);
        if (ColorPickerHexBox.Text != hex) ColorPickerHexBox.Text = hex;
        if (updatePicker) ColorPicker.SetColorFromHex(hex);

        switch (_colorPickerTarget)
        {
            case "bg":
                OverlayBgColorBox.Text = hex;
                OverlayBgColorSwatch.Background = new SolidColorBrush(color);
                OverlayAppearance_Changed(this, new RoutedEventArgs());
                break;
            case "text":
                OverlayTextColorBox.Text = hex;
                OverlayTextColorSwatch.Background = new SolidColorBrush(color);
                OverlayAppearance_Changed(this, new RoutedEventArgs());
                break;
            case "orbIdle":
            case "orbSpeaking":
            case "orbThinking":
            case "orbListening":
            case "orbInactive":
                SetOrbColor(_colorPickerTarget, hex);
                break;
            case "shiprow":
                if (_colorPickerTargetRow is not null)
                {
                    _colorPickerTargetRow.Color = hex; // pousse la pastille/le libellé en gras (bindings) vers la nouvelle couleur
                    CommitShipCheatSheetPoints(); // persiste + met à jour l'overlay en jeu tout de suite
                }
                break;
        }
    }

    // ---------------------------------------------- Export/import config

    private void ExportConfig_Click(object sender, RoutedEventArgs e) => ExportConfig(allProfiles: false);

    private void ExportConfigAllProfiles_Click(object sender, RoutedEventArgs e) => ExportConfig(allProfiles: true);

    private void ExportConfig(bool allProfiles)
    {
        var suffix = allProfiles ? "_profils" : "";
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"novavox_config{suffix}_{DateTime.Now:yyyyMMdd_HHmmss}.zip",
            Filter = UiLocalization.T(_state.Ai.UiLanguage, "filedialog.zipFilter"),
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            ConfigArchive.Export(NovaVoxPaths.BaseDirectory, dialog.FileName, allProfiles);
            MessageBox.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.configExported"), dialog.FileName), "NovaVox");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.exportFailed"), ex.Message), "NovaVox");
        }
    }

    private void ImportConfig_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = UiLocalization.T(_state.Ai.UiLanguage, "filedialog.zipFilter") };
        if (dialog.ShowDialog(this) != true) return;

        var result = ConfigArchive.Import(NovaVoxPaths.BaseDirectory, dialog.FileName, _state.CommandStore);
        if (!result.Ok)
        {
            MessageBox.Show(this, string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.importFailed"), result.Error), "NovaVox");
            return;
        }

        // Reflète immédiatement les profils/commandes importés dans
        // l'interface (ObservableCollection déjà liées à ProfileCombo/
        // CommandsList) — sans quoi le nouveau profil n'apparaissait
        // qu'après avoir fermé puis rouvert NovaVox.
        _state.ReloadProfiles();
        _state.ReloadCommands();
        SelectActiveProfileInCombo();
        UpdateCommandCount();

        // Réglages de la bulle importés : appliqués tout de suite (sinon le prochain
        // changement de réglage réécrivait les anciennes valeurs par-dessus l'import).
        if (result.Imported.Contains("orb_config.json"))
        {
            _state.ReloadOrb();
            if (_orbWindow is not null)
            {
                _orbWindow.ApplyConfig(_state.Orb);
                if (_state.Orb.Enabled && !_orbWindow.IsVisible) _orbWindow.Show();
                else if (!_state.Orb.Enabled && _orbWindow.IsVisible && !_orbMoveMode) _orbWindow.Hide();
                ApplyOrbPilotVisibility();
            }
            var wasLoading = _loadingSettings;
            _loadingSettings = true;
            try { LoadOrbSettings(); }
            finally { _loadingSettings = wasLoading; }
        }

        var message = result.ImportedProfileCount > 0
            ? string.Format(UiLocalization.T(_state.Ai.UiLanguage, "msgbox.configImported.withProfiles"), result.ImportedProfileCount)
            : UiLocalization.T(_state.Ai.UiLanguage, "msgbox.configImported.plain");
        var settingsImported = result.Imported.Any(f => f is "ai_config.json" or "audio_config.json" or "overlay_config.json");
        if (settingsImported)
            message += " " + UiLocalization.T(_state.Ai.UiLanguage, "msgbox.configImported.reopenSettingsHint");
        MessageBox.Show(this, message, "NovaVox");
    }

    // --------------------------------------------------------- Mise à jour

    // URL de téléchargement de la version détectée par ShowUpdateToast — lue
    // par UpdateToastDownload_Click au clic (le bandeau lui-même ne porte
    // aucune donnée, juste des TextBlock).
    private string? _pendingUpdateUrl;

    /// <summary>
    /// Vérification silencieuse au démarrage (voir OnLoaded) : contrairement
    /// à CheckForUpdate_Click, ni MessageBox ni texte de statut ici en cas
    /// d'absence de mise à jour ou d'échec réseau (CheckForUpdateAsync avale
    /// déjà ses propres erreurs) — seul le bandeau UpdateToast apparaît, et
    /// seulement s'il y a effectivement une nouvelle version.
    /// </summary>
    private async Task CheckForUpdateAtStartupAsync()
    {
        var patchNotesPath = Path.Combine(NovaVoxPaths.BaseDirectory, "patch_maj.txt");
        var result = await NovaVox.App.Update.UpdateChecker.CheckForUpdateAsync(patchNotesPath);
        if (result.Available) ShowUpdateToast(result);
    }

    private async void CheckForUpdate_Click(object sender, RoutedEventArgs e)
    {
        UpdateStatusText.Text = UiLocalization.T(_state.Ai.UiLanguage, "update.checking");
        var patchNotesPath = Path.Combine(NovaVoxPaths.BaseDirectory, "patch_maj.txt");
        var result = await NovaVox.App.Update.UpdateChecker.CheckForUpdateAsync(patchNotesPath);

        if (!result.Available)
        {
            UpdateStatusText.Text = UiLocalization.T(_state.Ai.UiLanguage, "update.alreadyUpToDate");
            return;
        }

        UpdateStatusText.Text = string.Format(UiLocalization.T(_state.Ai.UiLanguage, "update.newVersionAvailable"), result.Version);
        ShowUpdateToast(result);
    }

    private void ShowUpdateToast(UpdateCheckResult result)
    {
        _pendingUpdateUrl = result.Url;
        UpdateToastSubText.Text = $"(.NET/WPF) : v{result.Version}";
        UpdateToast.Visibility = Visibility.Visible;
    }

    private void UpdateToastDownload_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdateUrl is not null)
            NovaVox.App.Update.UpdateChecker.OpenUpdateUrl(_pendingUpdateUrl);
        UpdateToast.Visibility = Visibility.Collapsed;
    }

    private void UpdateToastClose_Click(object sender, RoutedEventArgs e) => UpdateToast.Visibility = Visibility.Collapsed;

    // ------------------------------------------------ Modèle Vosk (téléchargement)

    private void InitializeVoskCatalog()
    {
        _voskModelRows.Clear();
        foreach (var model in VoskModelCatalog.ModelsForLanguage(_state.Ai.UiLanguage))
            _voskModelRows.Add(new VoskModelRowVm { Model = model, Lang = _state.Ai.UiLanguage });
        VoskModelsList.ItemsSource = _voskModelRows;
        RefreshVoskInstalledStates();
    }

    /// <summary>Un seul modèle Vosk installé à la fois (voir VoskModelInstaller) : marque celui qui correspond, décoche tous les autres.</summary>
    private void RefreshVoskInstalledStates()
    {
        var installedId = _voskInstaller.GetInstalledModelId();
        foreach (var row in _voskModelRows) row.IsInstalled = installedId is not null && row.Model.Id == installedId;
    }

    private static VoskModelRowVm? VoskRowFromSender(object sender) => (sender as FrameworkElement)?.DataContext as VoskModelRowVm;

    private async void InstallVoskModel_Click(object sender, RoutedEventArgs e)
    {
        var row = VoskRowFromSender(sender);
        if (row is null || row.IsDownloading) return;

        row.IsDownloading = true;
        var lang = _state.Ai.UiLanguage;
        row.StatusText = UiLocalization.T(lang, "settings.sons.model.preparing");
        void OnProgress(object? _, (int Percent, string Message) p) => row.StatusText = string.Format(UiLocalization.T(lang, "settings.sons.model.progress"), p.Percent, p.Message);
        string? failureMessage = null;
        void OnDone(object? _, (bool Success, string Message) d) { if (!d.Success) failureMessage = d.Message; }
        _voskInstaller.Progress += OnProgress;
        _voskInstaller.Done += OnDone;
        try
        {
            var installedPath = await _voskInstaller.InstallAsync(row.Model, lang: lang);
            if (installedPath is not null)
            {
                _state.Audio.ModelPath = installedPath;
                SaveAudioAndLog();
                ModelPathText.Text = installedPath;
                row.StatusText = UiLocalization.T(lang, "settings.sons.model.installed");
                AppendLog(string.Format(UiLocalization.T(lang, "log.vosk.installed"), row.Label), "success");
                RefreshVoskInstalledStates(); // un seul modèle actif à la fois : celui-ci remplace l'ancien
                MaybeCompleteFirstLaunchSetup();
            }
            else
            {
                row.StatusText = UiLocalization.T(lang, "settings.sons.model.failed");
                AppendLog(string.Format(UiLocalization.T(lang, "log.vosk.installError"), row.Label, failureMessage), "error");
            }
        }
        finally
        {
            _voskInstaller.Progress -= OnProgress;
            _voskInstaller.Done -= OnDone;
            row.IsDownloading = false;
        }
    }

    private void UninstallVoskModel_Click(object sender, RoutedEventArgs e)
    {
        var row = VoskRowFromSender(sender);
        if (row is null || !row.IsInstalled) return;

        _voskInstaller.Uninstall();
        row.IsInstalled = false;
        row.StatusText = "";
        if (_state.Audio.ModelPath == VoskModelInstaller.TargetDir)
        {
            _state.Audio.ModelPath = null;
            SaveAudioAndLog();
        }
        ModelPathText.Text = string.IsNullOrEmpty(_state.Audio.ModelPath)
            ? UiLocalization.T(_state.Ai.UiLanguage, "settings.sons.noModelSelected")
            : _state.Audio.ModelPath;
        AppendLog(string.Format(UiLocalization.T(_state.Ai.UiLanguage, "log.vosk.uninstalled"), row.Label), "info");
    }

    // ------------------------------------------------- Moteur & voix Piper

    private void InitializePiperCatalog()
    {
        _piperVoiceRows.Clear();
        foreach (var voice in PiperVoiceCatalog.VoicesForLanguage(_state.Ai.UiLanguage))
        {
            _piperVoiceRows.Add(new PiperVoiceRowVm
            {
                Voice = voice,
                Lang = _state.Ai.UiLanguage,
                IsInstalled = _piperInstaller.IsVoiceInstalled(voice.Id),
                IsSelected = voice.Id == _state.Ai.PiperVoice,
            });
        }
        PiperVoicesList.ItemsSource = _piperVoiceRows;
        RefreshPiperEngineStatus();
    }

    private void RefreshPiperEngineStatus()
    {
        var lang = _state.Ai.UiLanguage;
        var installed = _piperInstaller.IsEngineInstalled;
        InstallPiperEngineButton.Content = UiLocalization.T(lang, installed ? "settings.voice.piper.reinstallEngine" : "settings.voice.piper.installEngine");
        PiperEngineStatusText.Text = UiLocalization.T(lang, installed ? "settings.voice.piper.engineInstalled" : "settings.voice.piper.engineNotInstalled");
    }

    private static PiperVoiceRowVm? PiperRowFromSender(object sender) => (sender as FrameworkElement)?.DataContext as PiperVoiceRowVm;

    private async void InstallPiperEngine_Click(object sender, RoutedEventArgs e)
    {
        InstallPiperEngineButton.IsEnabled = false;
        var lang = _state.Ai.UiLanguage;
        void OnProgress(object? _, string message) => PiperEngineStatusText.Text = message;
        void OnDone(object? _, bool success)
        {
            AppendLog(UiLocalization.T(lang, success ? "log.piper.engineInstalled" : "log.piper.engineInstallFailed"), success ? "success" : "error");
            if (success) MaybeCompleteFirstLaunchSetup();
        }
        _piperInstaller.EngineProgress += OnProgress;
        _piperInstaller.EngineInstallDone += OnDone;
        try
        {
            await _piperInstaller.InstallEngineAsync(lang: lang);
        }
        finally
        {
            _piperInstaller.EngineProgress -= OnProgress;
            _piperInstaller.EngineInstallDone -= OnDone;
            InstallPiperEngineButton.IsEnabled = true;
            RefreshPiperEngineStatus();
        }
    }

    private void SelectPiperVoice_Click(object sender, RoutedEventArgs e)
    {
        var row = PiperRowFromSender(sender);
        if (row is null || !row.IsInstalled) return;

        foreach (var other in _piperVoiceRows) other.IsSelected = other.Id == row.Id;
        _state.Ai.PiperVoice = row.Id;
        SaveAiAndLog();
        ApplyLiveVoiceSettings();
    }

    private async void DownloadPiperVoice_Click(object sender, RoutedEventArgs e)
    {
        var row = PiperRowFromSender(sender);
        if (row is null || row.IsDownloading || row.IsInstalled) return;

        var lang = _state.Ai.UiLanguage;
        row.IsDownloading = true;
        row.StatusText = UiLocalization.T(lang, "settings.sons.model.preparing");
        void OnProgress(object? _, (string VoiceId, string Message) p)
        {
            if (p.VoiceId == row.Id) row.StatusText = p.Message;
        }
        _piperInstaller.VoiceProgress += OnProgress;
        try
        {
            await _piperInstaller.DownloadVoiceAsync(row.Id, lang: lang);
            row.IsInstalled = _piperInstaller.IsVoiceInstalled(row.Id);
            row.StatusText = UiLocalization.T(lang, row.IsInstalled ? "settings.voice.piper.downloaded" : "settings.voice.piper.downloadFailed");
            AppendLog(string.Format(UiLocalization.T(lang, row.IsInstalled ? "log.piper.voiceDownloaded" : "log.piper.voiceDownloadFailed"), row.Label),
                row.IsInstalled ? "success" : "error");
            if (row.IsInstalled && _piperVoiceRows.All(r => !r.IsSelected))
            {
                row.IsSelected = true;
                _state.Ai.PiperVoice = row.Id;
                SaveAiAndLog();
                ApplyLiveVoiceSettings();
            }
        }
        finally
        {
            _piperInstaller.VoiceProgress -= OnProgress;
            row.IsDownloading = false;
        }
    }

    private void DeletePiperVoice_Click(object sender, RoutedEventArgs e)
    {
        var row = PiperRowFromSender(sender);
        if (row is null) return;

        _piperInstaller.DeleteVoice(row.Id);
        row.IsInstalled = false;
        row.IsSelected = false;
        row.StatusText = "";
        if (_state.Ai.PiperVoice == row.Id)
        {
            _state.Ai.PiperVoice = null;
            SaveAiAndLog();
        }
    }

    private void TestPiperVoice_Click(object sender, RoutedEventArgs e)
    {
        var row = PiperRowFromSender(sender);
        if (row is null || !row.IsInstalled) return;

        EnsureTestTts();
        _testTts!.LengthScale = PiperLengthScaleSlider.Value;
        _testTts.NoiseScale = PiperNoiseScaleSlider.Value;
        _testTts.RadioEffectEnabled = RadioEffectCheckbox.IsChecked ?? false;
        if (FrenchNumberStyleCombo.SelectedItem is ComboBoxItem { Tag: string numberStyleTag })
            _testTts.NumberStyle = FrenchNumberExpander.ParseStyle(numberStyleTag);
        _testTts.Volume = _state.Audio.TtsVolume;
        _testTts.OutputDeviceName = _state.Audio.OutputDevice;
        _testTts.Speak(UiLocalization.T(_state.Ai.UiLanguage, "settings.voice.piper.testPhrase"), row.Id);
    }
}
