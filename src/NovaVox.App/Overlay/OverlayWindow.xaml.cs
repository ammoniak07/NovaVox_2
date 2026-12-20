using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NovaVox.App.Controls;
using NovaVox.Core;
using NovaVox.Core.Config;
using NovaVox.Core.Localization;

namespace NovaVox.App.Overlay;

/// <summary>Un repère de l'aide-mémoire vaisseaux prêt à afficher dans l'overlay — voir SetShipSheet, ShipCheatSheetPointRowVm côté Réglages.</summary>
public readonly record struct ShipSheetPoint(string Label, string Description, string Color);

/// <summary>Une pastille colorée du tableau de bord télémétrie (annonciateurs, alimentation, IFCS...) — voir OverlayChip.Nominal/Off/etc. et les SetXxx correspondants.</summary>
public readonly record struct OverlayChip(string Label, string ColorHex)
{
    public const string ColorNominal = "#3BD16F";
    public const string ColorOn = "#3BD16F";
    public const string ColorOff = "#6B7686";
    public const string ColorMinor = "#E8C547";
    public const string ColorMajor = "#E8544A";
    public const string ColorUnknown = "#4A5568";
}

/// <summary>
/// Overlay affiché par-dessus Star Citizen (état du micro, dernière
/// phrase reconnue, zone) — port de la fenêtre pywebview overlay.html +
/// _create_overlay_window (app.py), en WPF NATIF : AllowsTransparency
/// suffit ici pour un fond réellement transparent (fenêtre ordinaire,
/// pas d'injection dans le jeu — voir le commentaire au-dessus de
/// load_overlay_config côté Python pour le rappel de cette limite
/// volontaire). Le clic-traversant (mode "verrouillé") est obtenu en
/// ajoutant WS_EX_TRANSPARENT à la fenêtre déjà créée, exactement comme
/// _set_window_clickthrough.
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly OverlayConfigStore _store;
    private readonly DispatcherTimer _clockTimer;
    private bool _editMode;
    // Vrai entre new Show() et new Hide() (case "Activer l'overlay" des
    // Réglages) — distinct de IsVisible/this.IsVisible : une fenêtre
    // individuelle (principale ou satellite) peut être temporairement
    // masquée par RefreshWindowVisibility (plus aucune ligne visible dedans,
    // ex. poste/profil actif) alors que l'overlay reste globalement activé.
    // Sert de garde à RefreshWindowVisibility/ReassertTopmost/
    // CreateSatelliteWindow pour ne pas confondre les deux.
    private bool _overlayEnabled;
    private IntPtr _hwnd;
    // Crochet "fenêtre active changée" (Alt+Tab) : remet l'overlay au-dessus
    // du jeu. Le délégué est gardé en champ pour ne pas être libéré par le
    // ramasse-miettes tant que Windows peut l'appeler.
    private IntPtr _foregroundHook;
    private TopmostKeeper.WinEventDelegate? _foregroundCallback;
    private Dictionary<string, bool> _visibleRows = new();
    // Évite que le rechargement programmatique des cases à cocher (IsChecked
    // remis à jour depuis _visibleRows dans RefreshRowVisualsForEditMode) ne
    // déclenche à son tour RowVisibilityCheckbox_Changed, qui réécrirait le
    // fichier de config avec les mêmes valeurs à chaque bascule de mode.
    private bool _suppressCheckboxEvents;

    /// <summary>Levé une fois un redimensionnement par bordure terminé (relâchement de la souris, voir EndBorderResize) — la persistance elle-même passe par _store (comme la position/l'ordre des lignes), cet évènement ne sert qu'à garder _state.Overlay.Scale et le curseur des réglages (OverlayScaleSlider) synchronisés côté MainWindow.</summary>
    public event EventHandler<double>? ScaleChangedByBorderDrag;

    /// <summary>Redimensionnement de l'overlay en glissant sa bordure (coin/bord droit ou bas, voir OnMouseLeftButtonDown/OnWindowMouseMove) — alternative "directe" au curseur "Taille" des réglages, qui modifie le même _lastScale/OverlayScaleTransform. Seuls le bord DROIT, le bord BAS et le coin bas-droit sont des zones de redimensionnement : le coin haut-gauche sert déjà à déplacer la fenêtre (DragMove), et étirer depuis le haut/la gauche demanderait de recalculer Left/Top pour garder le coin opposé fixe — complexité non justifiée pour un panneau qui n'a pas de forme à préserver dans cette direction.</summary>
    private enum ResizeEdgeKind { None, Right, Bottom, Corner }
    private const double ResizeEdgeZone = 8.0;
    private bool _resizingBorder;
    private ResizeEdgeKind _resizeEdgeKind;
    private Point _resizeStartScreenPos;
    private double _resizeStartScale;
    private double _resizeStartWidth;
    private double _resizeStartHeight;

    // Glisser-déposer des lignes en mode édition (RowDragHandle_*) : ordre
    // GLOBAL courant (toutes colonnes confondues, sert à retrouver l'ordre
    // relatif DANS une colonne — voir OverlayConfig.RowOrder), colonne et
    // FENÊTRE (0 = principale, sinon un satellite détaché — voir
    // OverlayConfig.RowWindow) de chaque ligne, + élément en cours de
    // déplacement (null hors glisser).
    private List<string> _rowOrder = OverlayConfig.RowKeys.ToList();
    private Dictionary<string, int> _rowColumn = OverlayConfig.RowKeys.ToDictionary(k => k, _ => 0);
    private Dictionary<string, int> _rowWindow = OverlayConfig.RowKeys.ToDictionary(k => k, _ => 0);
    private string? _draggingKey;
    private FrameworkElement? _draggingHandle;
    private OverlayDragGhostWindow? _dragGhost;
    /// <summary>
    /// Position écran (voir RowDragHandle_MouseMove) au dernier calcul de
    /// placement réellement effectué — null tant qu'aucun n'a encore eu
    /// lieu pour le glisser en cours (voir PlacementReevaluateThresholdPx).
    /// </summary>
    private Point? _lastPlacementEvalScreenPos;
    /// <summary>
    /// Distance minimale (pixels physiques écran) depuis le dernier calcul
    /// de placement avant d'en refaire un — un déplacement de colonne
    /// change la géométrie de TOUTES les colonnes suivantes (largeur,
    /// position), ce qui peut faire basculer le calcul vers une colonne
    /// différente sous un curseur resté quasiment immobile (un vrai pouls
    /// humain n'est jamais parfaitement stable) : la ligne repartait alors
    /// aussitôt dans l'autre sens, et ainsi de suite — clignotement
    /// constaté en conditions réelles, surtout en s'approchant d'une
    /// colonne qui s'agrandit. Un seuil de mouvement RÉEL avant de
    /// recalculer casse cette boucle sans toucher à la géométrie elle-même
    /// (contrairement à une tentative précédente qui figeait les largeurs
    /// de colonne — déplaçait le problème : la zone de dépôt ne
    /// correspondait alors plus à son centre visuel réel).
    /// </summary>
    private const double PlacementReevaluateThresholdPx = 6.0;
    private readonly Dictionary<string, Grid> _rowGridByKey;
    private readonly Dictionary<Grid, string> _rowKeyByGrid;
    private Panel[] ColumnPanels => new Panel[]
    {
        Column0, Column1, Column2, Column3, Column4, Column5, Column6, Column7, Column8, Column9, Column10, Column11,
        Column12, Column13, Column14, Column15, Column16, Column17, Column18, Column19,
        Column20, Column21, Column22, Column23, Column24, Column25, Column26, Column27,
    };

    /// <summary>Une fenêtre connue (principale ou satellite) pour la logique de glisser-déposer, indépendamment de son type concret.</summary>
    private sealed record OverlayWindowEntry(Window Window, Panel ColumnsPanel, Panel[] Columns);

    // Toutes les fenêtres connues (0 = cette instance elle-même, sinon un
    // satellite créé par DetachRowToNewWindow) — _windows sert au
    // glisser-déposer générique (géométrie), _satellites uniquement aux
    // appels spécifiques (apparence, clic-traversant) qui n'existent que sur
    // OverlaySatelliteWindow. Dernière apparence/échelle appliquée mémorisée
    // pour qu'un satellite créé EN COURS DE SESSION (glisser une ligne hors
    // de l'overlay) reçoive immédiatement le même rendu que la fenêtre
    // principale, sans dépendre de l'ordre d'appel avec ApplyAppearance/
    // ApplyScale (voir CreateSatelliteWindow).
    private readonly Dictionary<int, OverlayWindowEntry> _windows = new();
    private readonly Dictionary<int, OverlaySatelliteWindow> _satellites = new();
    private string _lastBgColorHex = OverlayConfig.DefaultBgColor;
    private int _lastBgOpacity = OverlayConfig.DefaultBgOpacity;
    private double _lastScale = OverlayConfig.DefaultScale;
    /// <summary>Largeur minimale de la colonne principale par défaut — voir RefreshColumnEditingStrips/ApplyBaseWidth (Réglages > 🖥 Overlay, curseur "Largeur").</summary>
    private double _baseWidth = OverlayConfig.DefaultBaseWidth;
    // Dernière couleur/opacité de texte GLOBALE appliquée (Réglages > 🖥
    // Overlay) — sert de repli pour toute ligne SANS couleur personnalisée
    // (voir _rowTextColors/ApplyRowTextColor), donc mémorisée ici plutôt que
    // de reconstruire un seul pinceau global comme avant ApplyAppearance.
    private string _lastTextColorHex = OverlayConfig.DefaultTextColor;
    private int _lastTextOpacity = OverlayConfig.DefaultTextOpacity;
    /// <summary>Couleur de texte personnalisée par ligne (clé -> hex) — une ligne absente utilise _lastTextColorHex (couleur globale). Réglable via une pastille par ligne en mode édition (RowColorSwatch_Click) — voir OverlayConfig.RowTextColors.</summary>
    private Dictionary<string, string> _rowTextColors = new();
    private readonly Dictionary<string, RowColorTarget> _rowColorTargetByKey;

    /// <summary>Profils de commandes (identifiants) dans lesquels chaque ligne doit apparaître — voir OverlayConfig.RowProfiles/ApplyProfileContextVisibility.</summary>
    private Dictionary<string, List<string>> _rowProfiles = new();
    /// <summary>Profil de commandes actuellement actif (null tant qu'aucune télémétrie/sélection n'a encore renseigné de profil) — voir SetProfileContext.</summary>
    private string? _activeProfileId;
    /// <summary>Profils proposés dans le popup d'assignation (voir RebuildRowProfileChecklist) — toujours ceux du mode de jeu courant (déjà filtrés côté MainWindow, voir AppState.Profiles).</summary>
    private List<(string Id, string Name)> _availableProfiles = new();
    /// <summary>Position/échelle de la fenêtre principale et de chaque satellite, PAR PROFIL — voir OverlayConfig.ProfileLayouts/SnapshotCurrentLayoutForProfile/ApplyProfileLayout.</summary>
    private Dictionary<string, OverlayProfileLayout> _profileLayouts = new();

    public OverlayWindow(OverlayConfigStore store)
    {
        InitializeComponent();
        _store = store;

        _rowGridByKey = RowEntries().ToDictionary(r => r.Key, r => r.Row);
        _rowKeyByGrid = _rowGridByKey.ToDictionary(kv => kv.Value, kv => kv.Key);
        _rowColorTargetByKey = RowColorTargets().ToDictionary(t => t.Key);
        _windows[0] = new OverlayWindowEntry(this, ColumnsPanel, ColumnPanels);
        foreach (var (_, _, handle, _, _) in RowEntries())
        {
            handle.MouseMove += RowDragHandle_MouseMove;
            handle.MouseLeftButtonUp += RowDragHandle_MouseLeftButtonUp;
            handle.LostMouseCapture += RowDragHandle_LostMouseCapture;
        }

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            SetEditMode(false); // clic-traversant par défaut (mode "verrouillé")
            _foregroundCallback = (_, _, _, _, _, _, _) => OnForegroundWindowChanged();
            _foregroundHook = TopmostKeeper.HookForegroundChanges(_foregroundCallback);
        };
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnWindowMouseMove;
        MouseLeftButtonUp += OnWindowMouseLeftButtonUp;
        LostMouseCapture += OnWindowLostMouseCapture;
        Closing += OnClosing;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) =>
        {
            UpdateClock();
            // Filet de sécurité si le jeu repasse devant sans changement de
            // fenêtre active (bascule plein écran, chargement...).
            ReassertTopmost();
        };
        _clockTimer.Start();
        UpdateClock();
    }

    /// <summary>
    /// Affiche/masque l'overlay ET tous ses satellites actuels ensemble — un
    /// satellite ne doit jamais rester visible (ou caché) indépendamment de
    /// la case "Activer l'overlay" qui pilote cette fenêtre principale.
    /// `new` (et non `override`) : Window.Show/Hide ne sont pas virtuelles ;
    /// fonctionne car MainWindow détient _overlayWindow typé OverlayWindow
    /// (pas Window), donc la résolution statique choisit bien ces surcharges.
    /// </summary>
    public new void Show()
    {
        _overlayEnabled = true;
        base.Show();
        foreach (var satellite in _satellites.Values) satellite.Show();
        // Une fenêtre vide (plus aucune ligne visible pour le poste/profil
        // actif) ne doit pas réapparaître bêtement affichée juste parce que
        // l'overlay entier vient d'être (ré)activé — voir
        // RefreshWindowVisibility.
        RefreshWindowVisibility();
    }

    public new void Hide()
    {
        _overlayEnabled = false;
        base.Hide();
        foreach (var satellite in _satellites.Values) satellite.Hide();
    }

    /// <summary>
    /// Remet l'overlay et ses satellites au-dessus du jeu, sans prendre le
    /// focus. Ignoré pendant le mode édition (glisser-déposer en cours) et
    /// quand l'overlay est globalement masqué (_overlayEnabled, PAS
    /// IsVisible : la fenêtre principale peut être masquée individuellement
    /// par RefreshWindowVisibility alors que des satellites restent visibles
    /// et ont, eux, besoin d'être remis au premier plan).
    /// </summary>
    private void ReassertTopmost()
    {
        if (!_overlayEnabled || _editMode) return;
        TopmostKeeper.Reassert(_hwnd);
        foreach (var satellite in _satellites.Values) satellite.ReassertTopmost();
    }

    /// <summary>
    /// Alt+Tab vers le jeu : on remet l'overlay devant tout de suite, puis
    /// une seconde fois un peu après, le temps que le jeu ait fini de
    /// repasser au premier plan.
    /// </summary>
    private void OnForegroundWindowChanged()
    {
        ReassertTopmost();
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        later.Tick += (_, _) =>
        {
            later.Stop();
            ReassertTopmost();
        };
        later.Start();
    }

    public void LoadFromConfig()
    {
        var config = _store.Load();
        if (config.X is not null && config.Y is not null && IsValidScreenPosition(config.X.Value, config.Y.Value))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = config.X.Value;
            Top = config.Y.Value;
        }
        _rowTextColors = new Dictionary<string, string>(config.RowTextColors);
        _rowProfiles = config.RowProfiles.ToDictionary(kv => kv.Key, kv => new List<string>(kv.Value));
        _profileLayouts = config.ProfileLayouts.ToDictionary(kv => kv.Key, kv => new OverlayProfileLayout
        {
            X = kv.Value.X,
            Y = kv.Value.Y,
            Scale = kv.Value.Scale,
            SatelliteWindows = new Dictionary<int, (int X, int Y, double Scale)>(kv.Value.SatelliteWindows),
        });
        ApplyAppearance(config.BgColor, config.BgOpacity, config.TextColor, config.TextOpacity);
        ApplyScale(config.Scale);
        ApplyBaseWidth(config.BaseWidth);
        ApplyLayout(config.RowOrder, config.RowColumns, config.RowWindow, config.SatelliteWindows);
        _visibleRows = new Dictionary<string, bool>(config.VisibleRows);
        ApplyRowVisibility(_visibleRows);
        RefreshRowVisualsForEditMode();
    }

    /// <summary>
    /// Répartit les lignes dans leurs fenêtres (<paramref name="rowWindow"/>,
    /// 0 = principale) puis colonnes (<paramref name="columns"/>, clé ->
    /// index 0..MaxColumns-1) en respectant leur ordre relatif au sein de
    /// chaque colonne (<paramref name="order"/>, GLOBAL toutes fenêtres/
    /// colonnes confondues — l'ordre RELATIF des lignes d'une même colonne
    /// entre elles donne leur ordre d'affichage de haut en bas) en déplaçant
    /// les Grid déjà existants — pas de gabarit de données à reconstruire,
    /// juste l'ordre/le parent des enfants qui changent, donc tout le reste
    /// (bindings, visibilité, couleurs) reste intact. Toute clé/colonne/
    /// fenêtre manquante ou invalide est corrigée silencieusement par
    /// OverlayConfig.NormalizeRowOrder/NormalizeRowColumns/NormalizeRowWindow
    /// plutôt que de faire disparaître une ligne. Crée ou ferme les
    /// satellites nécessaires AVANT de replacer les lignes, pour qu'une
    /// fenêtre référencée existe toujours au moment d'y ajouter une ligne.
    /// </summary>
    public void ApplyLayout(
        IReadOnlyList<string> order, IReadOnlyDictionary<string, int> columns,
        IReadOnlyDictionary<string, int> rowWindow, IReadOnlyDictionary<int, (int X, int Y, double Scale)> satelliteWindowPositions)
    {
        var normalizedOrder = OverlayConfig.NormalizeRowOrder(order);
        var normalizedColumns = OverlayConfig.NormalizeRowColumns(columns);
        var normalizedWindow = OverlayConfig.NormalizeRowWindow(rowWindow);

        var neededWindowIds = normalizedWindow.Values.Where(id => id != 0).Distinct().ToList();
        foreach (var existingId in _windows.Keys.Where(id => id != 0).ToList())
        {
            if (!neededWindowIds.Contains(existingId))
                CloseSatellite(existingId);
        }
        foreach (var id in neededWindowIds)
        {
            if (_windows.ContainsKey(id)) continue;
            var (x, y, scale) = satelliteWindowPositions.TryGetValue(id, out var pos) && IsValidScreenPosition(pos.X, pos.Y)
                ? pos
                : ((int)Left + 40, (int)Top + 40, _lastScale);
            CreateSatelliteWindow(id, x, y, scale);
        }

        _rowOrder = normalizedOrder;
        _rowColumn = normalizedColumns;
        _rowWindow = normalizedWindow;
        foreach (var key in _rowOrder)
        {
            var element = _rowGridByKey[key];
            (element.Parent as Panel)?.Children.Remove(element);
            var windowColumns = _windows[_rowWindow[key]].Columns;
            var columnIndex = Math.Clamp(_rowColumn[key], 0, windowColumns.Length - 1);
            windowColumns[columnIndex].Children.Add(element);
        }
        RefreshColumnEditingStrips();
    }

    /// <summary>
    /// Donne à toute colonne VIDE une largeur minimale + un léger lavis cyan
    /// PENDANT un glisser de ligne activement en cours (_draggingKey non
    /// null), pour qu'elle reste une cible de dépôt cliquable (glisser une
    /// ligne tout à droite pour créer une nouvelle colonne) — sinon un
    /// StackPanel sans enfant occupe une largeur nulle et ne peut jamais
    /// recevoir de première ligne. Volontairement PAS "tant que l'overlay
    /// est en mode édition" (comme avant) : la bande ne doit apparaître
    /// QUE pendant qu'on glisse réellement une ligne, pas dès le
    /// déverrouillage — sinon les 8 colonnes vides restantes s'affichaient
    /// toutes en même temps sans qu'on ait touché à quoi que ce soit.
    /// Hors glisser (ou dès qu'une ligne y est déposée), la colonne
    /// retrouve sa largeur naturelle (0 si toujours vide, invisible) :
    /// AUCUNE colonne n'a de largeur fixe (voir OverlayWindow.xaml), donc
    /// l'overlay rétrécit réellement quand une colonne se vide, et ne
    /// s'élargit que si une ligne y est glissée.
    /// La marge gauche (espacement entre colonnes) est gérée ici plutôt
    /// qu'en XAML pour la même raison : une colonne vide hors glisser ne
    /// doit laisser filtrer AUCUN espace, sinon l'overlay ne rétrécirait
    /// que partiellement (une bande vide resterait visible entre les
    /// colonnes restantes). S'applique à TOUTES les fenêtres connues (voir
    /// _windows), pas seulement celle-ci : chaque satellite rétrécit/
    /// s'agrandit exactement de la même façon.
    /// UNE SEULE colonne vide affiche sa bande à la fois (la première
    /// rencontrée de gauche à droite), jamais toutes en même temps —
    /// glisser une ligne dedans la remplit, ce qui fait apparaître la
    /// colonne vide SUIVANTE au prochain appel : la largeur ne grandit
    /// donc qu'une colonne à la fois (ColumnIndexAtX ignore de toute façon
    /// les colonnes à largeur nulle, donc ce choix ne bloque aucune cible
    /// atteignable).
    /// La toute première colonne de la fenêtre PRINCIPALE (id 0, colonne 0)
    /// reçoit en plus une largeur minimale de _baseWidth (Réglages > 🖥
    /// Overlay, curseur "Largeur" -> ApplyBaseWidth) TANT QU'ELLE N'EST PAS
    /// VIDE — une largeur MINIMALE, pas fixe : une ligne au texte plus long
    /// continue de faire grandir la colonne au-delà (MinWidth, jamais un
    /// MaxWidth qui tronquerait le contenu). Une fois vidée (toutes ses
    /// lignes glissées ailleurs), elle redevient une colonne comme les
    /// autres (largeur nulle hors glisser).
    /// </summary>
    private void RefreshColumnEditingStrips()
    {
        foreach (var (id, entry) in _windows)
        {
            var columns = entry.Columns;
            var firstEmptyIndex = Array.FindIndex(columns, c => c.Children.Count == 0);
            for (var i = 0; i < columns.Length; i++)
            {
                var column = columns[i];
                var empty = column.Children.Count == 0;
                var showsDropStrip = _draggingKey is not null && empty && i == firstEmptyIndex;
                var isDefaultMainColumn = id == 0 && i == 0 && !empty;
                column.MinWidth = showsDropStrip ? 28 : (isDefaultMainColumn ? _baseWidth : 0);
                column.Background = showsDropStrip ? new SolidColorBrush(Color.FromArgb(0x14, 0x2D, 0xD4, 0xFF)) : null;
                column.Margin = i == 0 || (empty && !showsDropStrip) ? new Thickness(0) : new Thickness(10, 0, 0, 0);
            }
        }
    }

    /// <summary>
    /// Rejette une position enregistrée aberrante (ex: -26214, constaté en
    /// conditions réelles — laisse Windows replacer la fenêtre par défaut)
    /// plutôt que de rendre l'overlay invisible car placé hors de tout écran.
    /// La marge tolère qu'une fenêtre déjà positionnée déborde légèrement
    /// (bord d'écran, changement de résolution).
    /// </summary>
    private static bool IsValidScreenPosition(double x, double y)
    {
        const double margin = 500;
        return double.IsFinite(x) && double.IsFinite(y)
            && x >= SystemParameters.VirtualScreenLeft - margin
            && x <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth + margin
            && y >= SystemParameters.VirtualScreenTop - margin
            && y <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight + margin;
    }

    public void ApplyAppearance(string bgColorHex, int bgOpacityPercent, string textColorHex, int textOpacityPercent)
    {
        _lastBgColorHex = bgColorHex;
        _lastBgOpacity = bgOpacityPercent;
        _lastTextColorHex = textColorHex;
        _lastTextOpacity = textOpacityPercent;

        var bgColor = (Color)ColorConverter.ConvertFromString(bgColorHex)!;
        bgColor.A = (byte)Math.Clamp(bgOpacityPercent * 255 / 100, 0, 255);
        PanelBorder.Background = new SolidColorBrush(bgColor);

        RefreshAllRowTextColors();

        // Une fenêtre satellite ne suit pas la couleur de TEXTE ici : les
        // TextBlock de chaque ligne restent des champs de CETTE instance
        // (this) quelle que soit la fenêtre qui les héberge visuellement
        // (voir _rowGridByKey) — RefreshAllRowTextColors ci-dessus les
        // couvre donc déjà tous. Seul le fond du panneau (PanelBorder)
        // existe séparément dans chaque satellite.
        foreach (var satellite in _satellites.Values)
            satellite.ApplyBackground(bgColorHex, bgOpacityPercent);
    }

    /// <summary>Réapplique la couleur de texte (personnalisée ou globale) de TOUTES les lignes — voir ApplyRowTextColor.</summary>
    private void RefreshAllRowTextColors()
    {
        foreach (var target in RowColorTargets())
            ApplyRowTextColor(target);
    }

    /// <summary>
    /// Couleur de texte RÉSOLUE d'une ligne : sa couleur personnalisée si
    /// elle en a une (_rowTextColors, réglée via la pastille en mode
    /// édition — voir RowColorSwatch_Click), sinon la couleur globale
    /// (_lastTextColorHex/_lastTextOpacity, Réglages > 🖥 Overlay). Met
    /// aussi à jour le FOND de sa pastille (à pleine opacité — repère visuel
    /// toujours lisible même si le texte lui-même est semi-transparent),
    /// pour qu'elle reflète en permanence la couleur RÉELLEMENT affichée,
    /// personnalisée ou non.
    /// </summary>
    private void ApplyRowTextColor(RowColorTarget target)
    {
        var customHex = _rowTextColors.TryGetValue(target.Key, out var hex) ? hex : null;
        var resolvedHex = customHex ?? _lastTextColorHex;
        var color = (Color)ColorConverter.ConvertFromString(resolvedHex)!;
        target.Swatch.Background = new SolidColorBrush(color);
        color.A = (byte)Math.Clamp(_lastTextOpacity * 255 / 100, 0, 255);
        var brush = new SolidColorBrush(color);
        foreach (var tb in target.TextBlocks)
            tb.Foreground = brush;
    }

    /// <summary>
    /// Fixe (ou retire, si <paramref name="hex"/> est null) la couleur de
    /// texte personnalisée de la ligne <paramref name="key"/> — appelée
    /// depuis le picker (ApplyRowColorPickerHex/RowColorPickerReset_Click).
    /// Persiste tout de suite (comme RowVisibilityCheckbox_Changed), pas
    /// seulement à la fermeture de l'overlay.
    /// </summary>
    public void SetRowTextColor(string key, string? hex)
    {
        if (hex is not null) _rowTextColors[key] = hex; else _rowTextColors.Remove(key);
        if (_rowColorTargetByKey.TryGetValue(key, out var target)) ApplyRowTextColor(target);

        try
        {
            _store.Save(enabled: true, rowTextColors: _rowTextColors);
        }
        catch (Exception ex)
        {
            AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Overlay] Sauvegarde de la couleur de la ligne '{key}' échouée ({ex.Message}).", "diagnostic");
        }
    }

    // ------------------------------------- Sélecteur de couleur (par ligne)

    // Quelle ligne (clé) a ouvert RowColorPickerPopup — un seul popup
    // partagé par les 9 pastilles, comme MainWindow.ColorPickerPopup
    // (_colorPickerTarget) mais pour une seule sorte de cible ici (toujours
    // une ligne, jamais bg/shiprow), donc juste une clé de ligne suffit.
    private string? _rowColorPickerTargetKey;

    private void RowColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (!_editMode) return;
        if (sender is not FrameworkElement { Tag: string key } swatch) return;
        _rowColorPickerTargetKey = key;
        RowColorPickerPopup.PlacementTarget = swatch;
        var currentHex = _rowTextColors.TryGetValue(key, out var custom) ? custom : _lastTextColorHex;
        SetRowColorPickerSliders(currentHex);
        RebuildRowProfileChecklist(key);
        RowColorPickerPopup.IsOpen = true;
    }

    /// <summary>
    /// Reconstruit la liste de cases à cocher "Profils" du popup pour la
    /// ligne <paramref name="key"/> — une case par profil DISPONIBLE (voir
    /// _availableProfiles, déjà filtré au mode de jeu courant côté
    /// MainWindow), cochée si ce profil fait partie de l'assignation
    /// actuelle de la ligne (voir OverlayConfig.RowProfiles). Reconstruite
    /// à chaque ouverture plutôt que liée par binding : la liste de
    /// profils (ajout/suppression/renommage) comme l'assignation changent
    /// rarement, pas besoin d'une infrastructure de binding pour ça — voir
    /// le reste de cette fenêtre (SetVehicleComponents, etc. mis à part,
    /// qui eux reflètent une télémétrie changeant en continu).
    /// </summary>
    private void RebuildRowProfileChecklist(string key)
    {
        RowProfileChecklist.Children.Clear();
        var assigned = _rowProfiles.TryGetValue(key, out var ids) ? ids : new List<string>();
        foreach (var (id, name) in _availableProfiles)
        {
            var checkbox = new CheckBox
            {
                Content = name,
                Tag = id,
                IsChecked = assigned.Contains(id),
                Foreground = new SolidColorBrush(Color.FromRgb(0xDB, 0xE4, 0xEE)),
                Margin = new Thickness(0, 2, 0, 2),
            };
            checkbox.Checked += RowProfileCheckbox_Changed;
            checkbox.Unchecked += RowProfileCheckbox_Changed;
            RowProfileChecklist.Children.Add(checkbox);
        }
    }

    /// <summary>Coche/décoche l'assignation de la ligne ouverte (_rowColorPickerTargetKey) à UN profil — persiste tout de suite, comme SetRowTextColor.</summary>
    private void RowProfileCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_rowColorPickerTargetKey is not { } key) return;
        if (sender is not CheckBox { Tag: string profileId } checkbox) return;

        var assigned = _rowProfiles.TryGetValue(key, out var ids) ? new List<string>(ids) : new List<string>();
        if (checkbox.IsChecked == true)
        {
            if (!assigned.Contains(profileId)) assigned.Add(profileId);
        }
        else
        {
            assigned.Remove(profileId);
        }
        if (assigned.Count > 0) _rowProfiles[key] = assigned; else _rowProfiles.Remove(key);

        ApplyRowVisibility(_visibleRows);
        try
        {
            _store.Save(enabled: true, rowProfiles: _rowProfiles);
        }
        catch (Exception ex)
        {
            AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Overlay] Sauvegarde des profils de la ligne '{key}' échouée ({ex.Message}).", "diagnostic");
        }
    }

    private void SetRowColorPickerSliders(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex)!;
        RowColorPicker.SetColorFromHex(hex);
        RowColorPickerHexBox.Text = hex;
        RowColorPickerPreview.Background = new SolidColorBrush(color);
    }

    /// <summary>Glisser dans le nuancier (carré saturation/luminosité ou bande de teinte, voir Controls.HsvColorPicker) — même rôle que l'ancien RowColorPickerSlider_Changed.</summary>
    private void RowColorPicker_ColorChanged(object sender, string hex)
    {
        if (_rowColorPickerTargetKey is null) return;
        ApplyRowColorPickerHex(hex, updatePicker: false);
    }

    private void RowColorPickerHexBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_rowColorPickerTargetKey is null) return;
        var fallback = _rowTextColors.TryGetValue(_rowColorPickerTargetKey, out var custom) ? custom : _lastTextColorHex;
        var hex = OverlayConfigStore.ValidateHexColor(RowColorPickerHexBox.Text.Trim(), fallback);
        ApplyRowColorPickerHex(hex, updatePicker: true);
    }

    /// <summary>Pousse une couleur choisie (nuancier ou hex saisi) vers l'aperçu du picker puis SetRowTextColor — même principe que MainWindow.ApplyColorPickerHex. <paramref name="updatePicker"/> à false quand l'appel vient du nuancier lui-même (RowColorPicker_ColorChanged), pour ne pas créer de boucle de rétroaction.</summary>
    private void ApplyRowColorPickerHex(string hex, bool updatePicker)
    {
        if (_rowColorPickerTargetKey is null) return;
        var color = (Color)ColorConverter.ConvertFromString(hex)!;
        RowColorPickerPreview.Background = new SolidColorBrush(color);
        if (RowColorPickerHexBox.Text != hex) RowColorPickerHexBox.Text = hex;
        if (updatePicker) RowColorPicker.SetColorFromHex(hex);

        SetRowTextColor(_rowColorPickerTargetKey, hex);
    }

    /// <summary>Retire la couleur personnalisée de la ligne en cours (elle retombe sur la couleur globale, Réglages > 🖥 Overlay) et referme le popup.</summary>
    private void RowColorPickerReset_Click(object sender, RoutedEventArgs e)
    {
        if (_rowColorPickerTargetKey is null) return;
        SetRowTextColor(_rowColorPickerTargetKey, null);
        RowColorPickerPopup.IsOpen = false;
    }

    /// <summary>
    /// Met CETTE fenêtre (texte, icônes, espacements) à l'échelle
    /// <paramref name="scale"/> — voir le ScaleTransform sur le Grid
    /// racine (OverlayWindow.xaml) : un LayoutTransform recalcule aussi la
    /// taille finale de la fenêtre (SizeToContent="WidthAndHeight"), donc
    /// pas de contenu coupé ni de fenêtre restée à sa taille d'origine.
    /// Valeur hors de [OverlayConfig.MinScale, MaxScale] rejetée en
    /// silence (repli sur l'échelle déjà appliquée) plutôt que de risquer
    /// une fenêtre illisible (trop petite) ou hors-écran (trop grande). Ne
    /// touche QUE la fenêtre principale (jamais les satellites, qui ont
    /// chacun leur propre échelle réglable en étirant leur propre bordure
    /// — voir OverlaySatelliteWindow.ApplyScale/EndBorderResize).
    /// </summary>
    public void ApplyScale(double scale)
    {
        if (scale < OverlayConfig.MinScale || scale > OverlayConfig.MaxScale) return;
        _lastScale = scale;
        OverlayScaleTransform.ScaleX = scale;
        OverlayScaleTransform.ScaleY = scale;
    }

    /// <summary>
    /// Largeur MINIMALE (voir RefreshColumnEditingStrips) de la colonne
    /// principale par défaut — Réglages > 🖥 Overlay, curseur "Largeur".
    /// Valeur hors de [OverlayConfig.MinBaseWidth, MaxBaseWidth] rejetée en
    /// silence (repli sur la largeur déjà appliquée), comme ApplyScale.
    /// Une ligne au texte plus long que cette largeur continue de faire
    /// grandir la colonne au-delà (c'est une largeur MINIMALE, jamais une
    /// largeur fixe qui tronquerait le contenu) — voir la validation faite
    /// côté Réglages (OverlayBaseWidth_Changed) qui ne laisse de toute façon
    /// jamais passer une valeur hors bornes jusqu'ici.
    /// </summary>
    public void ApplyBaseWidth(double baseWidth)
    {
        if (baseWidth < OverlayConfig.MinBaseWidth || baseWidth > OverlayConfig.MaxBaseWidth) return;
        _baseWidth = baseWidth;
        RefreshColumnEditingStrips();
    }

    /// <summary>Une ligne : sa clé, ses TextBlock (couleur de texte globale ou personnalisée) et sa pastille (RowColorSwatch_Click) — voir RowColorTargets/ApplyRowTextColor.</summary>
    private readonly record struct RowColorTarget(string Key, TextBlock[] TextBlocks, Button Swatch);

    /// <summary>
    /// Les lignes de repères de l'aide-mémoire vaisseaux (ShipSheetPointsList)
    /// sont générées par DataTemplate à chaque SetShipSheet, pas des
    /// TextBlock nommés fixes, donc pas ici — seul ShipSheetTitle (le nom du
    /// vaisseau) suit la couleur de la ligne "shipSheet". Leur description
    /// garde la couleur neutre #DBE4EE codée en dur dans le gabarit (comme
    /// avant), mais le libellé du repère suit SA PROPRE couleur
    /// (ShipSheetPoint.Color, réglable indépendamment par repère dans
    /// Réglages > 🚀 Vaisseaux) plutôt que celle de la ligne — comportement
    /// voulu, pas un oubli.
    /// </summary>
    private IEnumerable<RowColorTarget> RowColorTargets()
    {
        yield return new("time", new[] { TimeValue }, TimeColorSwatch);
        yield return new("profile", new[] { ProfileLabel, ProfileValue }, ProfileColorSwatch);
        yield return new("fps", new[] { FpsLabel, FpsValue }, FpsColorSwatch);
        yield return new("quantum", new[] { QuantumLabel, QuantumValue }, QuantumColorSwatch);
        yield return new("listening", new[] { ListeningLabel, ListeningValue }, ListeningColorSwatch);
        yield return new("mic", new[] { MicLabel, MicValue }, MicColorSwatch);
        yield return new("phrase", new[] { PhraseValue }, PhraseColorSwatch);
        yield return new("zone", new[] { ZoneLabel, ZoneValue }, ZoneColorSwatch);
        yield return new("armistice", new[] { ArmisticeLabel, ArmisticeValue }, ArmisticeColorSwatch);
        yield return new("juridiction", new[] { JuridictionLabel, JuridictionValue }, JuridictionColorSwatch);
        yield return new("lastCmd", new[] { LastCmdValue }, LastCmdColorSwatch);
        yield return new("shipSheet", new[] { ShipSheetTitle }, ShipSheetColorSwatch);
        // Tableau de bord télémétrie : comme shipSheet, les pastilles des lignes
        // "chips" (vehicleComponents/annunciators/power/ifcsToggles) gardent leur
        // propre couleur sémantique (état réel) — seul le libellé de groupe suit
        // la couleur personnalisable de la ligne.
        yield return new("vehicleInfo", new[] { VehicleInfoLabel, VehicleInfoValue }, VehicleInfoColorSwatch);
        yield return new("vehicleComponents", new[] { VehicleComponentsLabel }, VehicleComponentsColorSwatch);
        yield return new("annunciators", new[] { AnnunciatorsLabel }, AnnunciatorsColorSwatch);
        yield return new("power", new[] { PowerLabel }, PowerColorSwatch);
        yield return new("shields", new[] { ShieldsLabel, ShieldsValue }, ShieldsColorSwatch);
        yield return new("masterMode", new[] { MasterModeLabel, MasterModeValue }, MasterModeColorSwatch);
        // gForce/boost/fuel/actorVitals : rendu désormais graphique (jauges/barres,
        // voir ArcGaugeControl/SegmentBarControl) — la pastille de couleur
        // personnalisable de la ligne ne touche donc plus que le libellé de
        // groupe, comme pour les lignes "chips" (vehicleComponents/annunciators/...).
        yield return new("gForce", new[] { GForceLabel }, GForceColorSwatch);
        yield return new("boost", new[] { BoostLabel }, BoostColorSwatch);
        yield return new("fuel", new[] { FuelLabel }, FuelColorSwatch);
        yield return new("flightInstruments", new[] { FlightInstrumentsLabel, FlightInstrumentsValue }, FlightInstrumentsColorSwatch);
        yield return new("forceFeedback", new[] { ForceFeedbackLabel, ForceFeedbackValue }, ForceFeedbackColorSwatch);
        yield return new("ifcsToggles", new[] { IfcsTogglesLabel }, IfcsTogglesColorSwatch);
        yield return new("actorStatus", new[] { ActorStatusLabel, ActorStatusValue }, ActorStatusColorSwatch);
        yield return new("actorVitals", new[] { ActorVitalsLabel }, ActorVitalsColorSwatch);
        // environment : chaque pastille (température/radiation/respirable) garde sa
        // propre couleur sémantique (sûr/vigilance/danger), comme les lignes "chips"
        // ci-dessus — seul le libellé de groupe suit la couleur personnalisable.
        yield return new("environment", new[] { EnvironmentLabel }, EnvironmentColorSwatch);
        yield return new("weapons", new[] { WeaponsLabel, WeaponsValue }, WeaponsColorSwatch);
    }

    public void ApplyRowVisibility(Dictionary<string, bool> visibleRows)
    {
        RowTime.Visibility = RowVisibility(visibleRows, "time");
        RowProfile.Visibility = RowVisibility(visibleRows, "profile");
        RowFps.Visibility = RowVisibility(visibleRows, "fps");
        RowQuantum.Visibility = RowVisibility(visibleRows, "quantum");
        RowListening.Visibility = RowVisibility(visibleRows, "listening");
        RowMic.Visibility = RowVisibility(visibleRows, "mic");
        RowPhrase.Visibility = RowVisibility(visibleRows, "phrase");
        RowZone.Visibility = RowVisibility(visibleRows, "zone");
        RowArmistice.Visibility = RowVisibility(visibleRows, "armistice");
        RowJuridiction.Visibility = RowVisibility(visibleRows, "juridiction");
        RowLastCmd.Visibility = RowVisibility(visibleRows, "lastCmd");
        RowShipSheet.Visibility = RowVisibility(visibleRows, "shipSheet");
        RowVehicleInfo.Visibility = RowVisibility(visibleRows, "vehicleInfo");
        RowVehicleComponents.Visibility = RowVisibility(visibleRows, "vehicleComponents");
        RowAnnunciators.Visibility = RowVisibility(visibleRows, "annunciators");
        RowPower.Visibility = RowVisibility(visibleRows, "power");
        RowShields.Visibility = RowVisibility(visibleRows, "shields");
        RowMasterMode.Visibility = RowVisibility(visibleRows, "masterMode");
        RowGForce.Visibility = RowVisibility(visibleRows, "gForce");
        RowBoost.Visibility = RowVisibility(visibleRows, "boost");
        RowFuel.Visibility = RowVisibility(visibleRows, "fuel");
        RowFlightInstruments.Visibility = RowVisibility(visibleRows, "flightInstruments");
        RowForceFeedback.Visibility = RowVisibility(visibleRows, "forceFeedback");
        RowIfcsToggles.Visibility = RowVisibility(visibleRows, "ifcsToggles");
        RowActorStatus.Visibility = RowVisibility(visibleRows, "actorStatus");
        RowActorVitals.Visibility = RowVisibility(visibleRows, "actorVitals");
        RowEnvironment.Visibility = RowVisibility(visibleRows, "environment");
        RowWeapons.Visibility = RowVisibility(visibleRows, "weapons");
        if (_editMode)
        {
            // Mode édition (déverrouillé) : TOUTES les lignes restent
            // affichées, quels que soient le poste ou le profil actifs —
            // RefreshRowVisualsForEditMode gère déjà l'opacité/les cases à
            // cocher pour chaque ligne selon la visibilité manuelle ; ne pas
            // masquer ici par poste/profil, sinon un changement de profil ou
            // un changement de poste PENDANT l'édition (ex. via
            // RowProfileCheckbox_Changed/SetSeatContext/SetProfileContext)
            // ferait disparaître des lignes qu'on est justement en train de
            // configurer ou de glisser.
            foreach (var (row, _, _, _, _) in RowEntries())
                row.Visibility = Visibility.Visible;
            RefreshWindowVisibility();
            return;
        }
        ApplySeatContextVisibility();
        ApplyProfileContextVisibility();
        RefreshWindowVisibility();
    }

    /// <summary>
    /// Masque (sans la refermer, voir new Hide() ci-dessus pour la vraie
    /// fermeture) toute fenêtre — principale ou détachée — dont AUCUNE ligne
    /// assignée n'est actuellement visible (toutes masquées par le poste ou
    /// le profil actif) : sans ça, une fenêtre vide ne disparaît pas
    /// complètement, elle laisse un cadre/bordure vide (PanelBorder) flotter
    /// par-dessus le jeu. Montre/cache directement via le Window de
    /// l'OverlayWindowEntry (type statique Window, jamais OverlayWindow) :
    /// pour l'entrée 0 (cette fenêtre), ça appelle le Show()/Hide() DE BASE,
    /// pas les surcharges `new` ci-dessus qui cascaderaient à tort vers tous
    /// les satellites. Ne touche rien tant que l'overlay est globalement
    /// désactivé (_overlayEnabled) — new Show() rappelle cette méthode juste
    /// après avoir tout réaffiché, donc rien n'est perdu.
    /// </summary>
    private void RefreshWindowVisibility()
    {
        if (!_overlayEnabled) return;
        foreach (var entry in _windows.Values)
        {
            var anyRowVisible = entry.Columns.Any(c => c.Children.OfType<Grid>().Any(g => g.Visibility == Visibility.Visible));
            if (anyRowVisible && !entry.Window.IsVisible) entry.Window.Show();
            else if (!anyRowVisible && entry.Window.IsVisible) entry.Window.Hide();
        }
    }

    private static Visibility RowVisibility(Dictionary<string, bool> rows, string key) =>
        !rows.TryGetValue(key, out var visible) || visible ? Visibility.Visible : Visibility.Collapsed;

    private MainWindow.ActorSeatCategory? _seatCategory;

    /// <summary>
    /// Pertinence des 16 lignes du tableau de bord télémétrie par poste —
    /// voir le tableau de la demande utilisateur (pilote/tourelle/capitaine/
    /// missiles/autre poste/à pied). Une ligne absente de l'ensemble pour le
    /// poste courant est masquée (si elle est par ailleurs cochée "Afficher"),
    /// mais seulement une fois le poste connu (voir ApplySeatContextVisibility).
    /// </summary>
    private static readonly Dictionary<string, MainWindow.ActorSeatCategory[]> SeatRelevance = new()
    {
        ["vehicleInfo"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Gunner, MainWindow.ActorSeatCategory.Captain, MainWindow.ActorSeatCategory.MissileOnly, MainWindow.ActorSeatCategory.OtherSeat },
        ["vehicleComponents"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Captain, MainWindow.ActorSeatCategory.OtherSeat },
        ["annunciators"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Gunner, MainWindow.ActorSeatCategory.Captain, MainWindow.ActorSeatCategory.MissileOnly, MainWindow.ActorSeatCategory.OtherSeat },
        ["power"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Captain, MainWindow.ActorSeatCategory.OtherSeat },
        ["shields"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Gunner, MainWindow.ActorSeatCategory.Captain, MainWindow.ActorSeatCategory.MissileOnly, MainWindow.ActorSeatCategory.OtherSeat },
        ["masterMode"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Gunner, MainWindow.ActorSeatCategory.Captain, MainWindow.ActorSeatCategory.OtherSeat },
        ["gForce"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Gunner },
        ["boost"] = new[] { MainWindow.ActorSeatCategory.Pilot },
        ["fuel"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Captain, MainWindow.ActorSeatCategory.OtherSeat },
        ["flightInstruments"] = new[] { MainWindow.ActorSeatCategory.Pilot },
        ["forceFeedback"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Gunner },
        ["ifcsToggles"] = new[] { MainWindow.ActorSeatCategory.Pilot },
        ["actorStatus"] = Enum.GetValues<MainWindow.ActorSeatCategory>(),
        ["actorVitals"] = Enum.GetValues<MainWindow.ActorSeatCategory>(),
        ["environment"] = Enum.GetValues<MainWindow.ActorSeatCategory>(),
        ["weapons"] = new[] { MainWindow.ActorSeatCategory.Pilot, MainWindow.ActorSeatCategory.Gunner, MainWindow.ActorSeatCategory.Captain, MainWindow.ActorSeatCategory.MissileOnly, MainWindow.ActorSeatCategory.OtherSeat },
    };

    /// <summary>
    /// Change le poste courant du joueur (voir MainWindow.ClassifyActorSeat,
    /// appelé depuis UpdateOverlayContextualVisibility à chaque frame de
    /// télémétrie) et réapplique immédiatement la visibilité contextuelle.
    /// </summary>
    public void SetSeatContext(MainWindow.ActorSeatCategory? category)
    {
        if (_seatCategory == category) return;
        _seatCategory = category;
        // Repart de la visibilité manuelle pour TOUTES les lignes (pas
        // seulement les 16 du tableau de bord) avant de re-masquer selon le
        // nouveau poste — sinon une ligne masquée par l'ancien poste resterait
        // masquée à tort même si elle redevient pertinente pour le nouveau.
        ApplyRowVisibility(_visibleRows);
    }

    /// <summary>
    /// Masque, PAR-DESSUS la case "Afficher" manuelle déjà appliquée (voir
    /// ApplyRowVisibility), les lignes du tableau de bord télémétrie non
    /// pertinentes pour le poste courant. Une case manuelle décochée reste
    /// toujours prioritaire (jamais réaffichée ici). Tant que le poste n'est
    /// pas encore connu (aucune télémétrie reçue), rien n'est masqué par ce
    /// mécanisme — seule la case manuelle décide.
    /// </summary>
    private void ApplySeatContextVisibility()
    {
        if (_seatCategory is not { } category) return;
        foreach (var (key, categories) in SeatRelevance)
        {
            if (Array.IndexOf(categories, category) >= 0) continue;
            if (_rowGridByKey.TryGetValue(key, out var row) && row.Visibility == Visibility.Visible)
            {
                row.Visibility = Visibility.Collapsed;
            }
        }
    }

    /// <summary>
    /// Masque, PAR-DESSUS la case "Afficher" manuelle ET la pertinence par
    /// poste déjà appliquées (voir ApplyRowVisibility/ApplySeatContextVisibility),
    /// toute ligne assignée à un ou plusieurs profils de commandes (voir
    /// OverlayConfig.RowProfiles/RebuildRowProfileChecklist) dont le profil
    /// ACTIF ne fait pas partie — une ligne sans aucune assignation reste
    /// toujours affichée, quel que soit le profil (comportement par défaut).
    /// Tant qu'aucun profil actif n'est encore connu (_activeProfileId
    /// null, ex. tout début du chargement), rien n'est masqué par ce
    /// mécanisme, même pour une ligne assignée — mieux vaut une ligne
    /// visible à tort un court instant qu'une ligne masquée à tort faute
    /// d'information.
    /// </summary>
    private void ApplyProfileContextVisibility()
    {
        if (_activeProfileId is not { } activeId) return;
        foreach (var (key, assignedIds) in _rowProfiles)
        {
            if (assignedIds.Count == 0 || assignedIds.Contains(activeId)) continue;
            if (_rowGridByKey.TryGetValue(key, out var row) && row.Visibility == Visibility.Visible)
            {
                row.Visibility = Visibility.Collapsed;
            }
        }
    }

    /// <summary>
    /// Profil actif courant + liste des profils proposables (voir
    /// MainWindow.SelectActiveProfileInCombo, appelé après tout changement
    /// de profil — manuel, automatique par poste, création/suppression/
    /// renommage, changement de mode de jeu) : réapplique aussitôt la
    /// visibilité (voir ApplyProfileContextVisibility) et, si le popup
    /// d'assignation d'une ligne est actuellement ouvert, rafraîchit sa
    /// liste de cases à cocher (la liste de profils a pu changer).
    ///
    /// Un changement RÉEL de profil actif (comparaison avec l'ancienne
    /// valeur — ignore un appel qui ne fait que rafraîchir
    /// _availableProfiles, ex. renommage/suppression d'un profil qui n'est
    /// pas l'actif) déclenche aussi la position/taille PAR PROFIL : la
    /// disposition courante (fenêtre principale + satellites) est
    /// d'abord mémorisée sous l'ANCIEN profil (voir
    /// SnapshotCurrentLayoutForProfile), puis celle enregistrée sous le
    /// NOUVEAU profil est réappliquée si elle existe (voir
    /// ApplyProfileLayout) — sinon la disposition actuelle reste telle
    /// quelle, elle ne divergera pour ce profil qu'à son tour, au
    /// prochain changement de profil ou à la fermeture de l'overlay.
    /// </summary>
    public void SetProfileContext(string? activeProfileId, IReadOnlyList<(string Id, string Name)> availableProfiles)
    {
        if (_activeProfileId != activeProfileId)
        {
            if (_activeProfileId is { } previousId)
            {
                SnapshotCurrentLayoutForProfile(previousId);
                try
                {
                    _store.Save(enabled: true, profileLayouts: _profileLayouts);
                }
                catch (Exception ex)
                {
                    AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Overlay] Sauvegarde de la disposition du profil '{previousId}' échouée ({ex.Message}).", "diagnostic");
                }
            }

            _activeProfileId = activeProfileId;

            if (activeProfileId is { } newId && _profileLayouts.TryGetValue(newId, out var savedLayout))
                ApplyProfileLayout(savedLayout);
        }

        _availableProfiles = availableProfiles.ToList();
        ApplyRowVisibility(_visibleRows);
        if (_rowColorPickerTargetKey is { } key && RowColorPickerPopup.IsOpen)
            RebuildRowProfileChecklist(key);
    }

    /// <summary>
    /// Enregistre (en mémoire seulement, voir les appelants pour la
    /// persistance sur disque) la position/échelle ACTUELLES de la fenêtre
    /// principale et de chaque satellite sous l'entrée <paramref
    /// name="profileId"/> de _profileLayouts — appelé juste avant de
    /// quitter ce profil (SetProfileContext) et à la fermeture de l'overlay
    /// pendant qu'il est actif (OnClosing), pour que la disposition de
    /// CHAQUE profil visité survive même sans fermeture propre entre deux.
    /// Une position hors écran (IsValidScreenPosition) est omise plutôt que
    /// mémorisée, comme pour la disposition partagée (voir OnClosing).
    /// </summary>
    private void SnapshotCurrentLayoutForProfile(string profileId)
    {
        var satelliteWindows = _satellites
            .Where(kv => IsValidScreenPosition(kv.Value.Left, kv.Value.Top))
            .ToDictionary(kv => kv.Key, kv => ((int)kv.Value.Left, (int)kv.Value.Top, kv.Value.CurrentScale));
        _profileLayouts[profileId] = new OverlayProfileLayout
        {
            X = IsValidScreenPosition(Left, Top) ? (int)Left : null,
            Y = IsValidScreenPosition(Left, Top) ? (int)Top : null,
            Scale = _lastScale,
            SatelliteWindows = satelliteWindows,
        };
    }

    /// <summary>
    /// Réapplique une disposition PAR PROFIL précédemment enregistrée (voir
    /// SnapshotCurrentLayoutForProfile) : position + échelle de la fenêtre
    /// principale, puis de chaque satellite CONNU référencé dedans (un
    /// identifiant de satellite qui n'existe plus — fermé entre-temps car
    /// vidé de sa dernière ligne — est ignoré en silence, comme ailleurs
    /// dans cette classe). Repousse aussi ScaleChangedByBorderDrag pour que
    /// le curseur "Taille" des Réglages reste synchronisé avec la nouvelle
    /// échelle de la fenêtre principale, exactement comme pour un
    /// redimensionnement à la souris.
    /// </summary>
    private void ApplyProfileLayout(OverlayProfileLayout layout)
    {
        if (layout.X is { } x && layout.Y is { } y && IsValidScreenPosition(x, y))
        {
            Left = x;
            Top = y;
        }
        ApplyScale(layout.Scale);
        ScaleChangedByBorderDrag?.Invoke(this, _lastScale);

        foreach (var (id, pos) in layout.SatelliteWindows)
        {
            if (!_satellites.TryGetValue(id, out var satellite)) continue;
            if (IsValidScreenPosition(pos.X, pos.Y))
            {
                satellite.Left = pos.X;
                satellite.Top = pos.Y;
            }
            satellite.ApplyScale(pos.Scale);
        }
    }

    /// <summary>
    /// Bascule l'affichage d'UNE ligne (ex. "shipSheet") sans passer par le
    /// mode édition de l'overlay (voir RowVisibilityCheckbox_Changed) —
    /// utilisée par la case à cocher dédiée de Réglages > 🚀 Vaisseaux, pour
    /// afficher/masquer l'aide-mémoire vaisseaux dans l'overlay sans avoir
    /// à déverrouiller/reverrouiller. Met à jour _visibleRows (source de
    /// vérité en mémoire de cette fenêtre) et la case à cocher équivalente
    /// du mode édition, si elle est actuellement visible, pour que les deux
    /// entrées point restent cohérentes entre elles. La persistance disque
    /// est laissée à l'appelant (voir MainWindow.ShipSheetOverlayVisibleCheckbox_Changed,
    /// qui passe par AppState.SaveOverlay — même fichier overlay_config.json).
    /// </summary>
    public void SetRowVisible(string key, bool visible)
    {
        _visibleRows[key] = visible;
        ApplyRowVisibility(_visibleRows);
        RefreshRowVisualsForEditMode();
    }

    /// <summary>État actuel (en mémoire) d'une ligne — pour initialiser la case à cocher dédiée de Réglages > 🚀 Vaisseaux à l'ouverture.</summary>
    public bool IsRowVisible(string key) => !_visibleRows.TryGetValue(key, out var visible) || visible;

    private IEnumerable<(Grid Row, CheckBox Checkbox, FrameworkElement DragHandle, Button ColorSwatch, string Key)> RowEntries()
    {
        yield return (RowTime, TimeRowCheckbox, TimeDragHandle, TimeColorSwatch, "time");
        yield return (RowProfile, ProfileRowCheckbox, ProfileDragHandle, ProfileColorSwatch, "profile");
        yield return (RowFps, FpsRowCheckbox, FpsDragHandle, FpsColorSwatch, "fps");
        yield return (RowQuantum, QuantumRowCheckbox, QuantumDragHandle, QuantumColorSwatch, "quantum");
        yield return (RowListening, ListeningRowCheckbox, ListeningDragHandle, ListeningColorSwatch, "listening");
        yield return (RowMic, MicRowCheckbox, MicDragHandle, MicColorSwatch, "mic");
        yield return (RowPhrase, PhraseRowCheckbox, PhraseDragHandle, PhraseColorSwatch, "phrase");
        yield return (RowZone, ZoneRowCheckbox, ZoneDragHandle, ZoneColorSwatch, "zone");
        yield return (RowArmistice, ArmisticeRowCheckbox, ArmisticeDragHandle, ArmisticeColorSwatch, "armistice");
        yield return (RowJuridiction, JuridictionRowCheckbox, JuridictionDragHandle, JuridictionColorSwatch, "juridiction");
        yield return (RowLastCmd, LastCmdRowCheckbox, LastCmdDragHandle, LastCmdColorSwatch, "lastCmd");
        yield return (RowShipSheet, ShipSheetRowCheckbox, ShipSheetDragHandle, ShipSheetColorSwatch, "shipSheet");
        yield return (RowVehicleInfo, VehicleInfoRowCheckbox, VehicleInfoDragHandle, VehicleInfoColorSwatch, "vehicleInfo");
        yield return (RowVehicleComponents, VehicleComponentsRowCheckbox, VehicleComponentsDragHandle, VehicleComponentsColorSwatch, "vehicleComponents");
        yield return (RowAnnunciators, AnnunciatorsRowCheckbox, AnnunciatorsDragHandle, AnnunciatorsColorSwatch, "annunciators");
        yield return (RowPower, PowerRowCheckbox, PowerDragHandle, PowerColorSwatch, "power");
        yield return (RowShields, ShieldsRowCheckbox, ShieldsDragHandle, ShieldsColorSwatch, "shields");
        yield return (RowMasterMode, MasterModeRowCheckbox, MasterModeDragHandle, MasterModeColorSwatch, "masterMode");
        yield return (RowGForce, GForceRowCheckbox, GForceDragHandle, GForceColorSwatch, "gForce");
        yield return (RowBoost, BoostRowCheckbox, BoostDragHandle, BoostColorSwatch, "boost");
        yield return (RowFuel, FuelRowCheckbox, FuelDragHandle, FuelColorSwatch, "fuel");
        yield return (RowFlightInstruments, FlightInstrumentsRowCheckbox, FlightInstrumentsDragHandle, FlightInstrumentsColorSwatch, "flightInstruments");
        yield return (RowForceFeedback, ForceFeedbackRowCheckbox, ForceFeedbackDragHandle, ForceFeedbackColorSwatch, "forceFeedback");
        yield return (RowIfcsToggles, IfcsTogglesRowCheckbox, IfcsTogglesDragHandle, IfcsTogglesColorSwatch, "ifcsToggles");
        yield return (RowActorStatus, ActorStatusRowCheckbox, ActorStatusDragHandle, ActorStatusColorSwatch, "actorStatus");
        yield return (RowActorVitals, ActorVitalsRowCheckbox, ActorVitalsDragHandle, ActorVitalsColorSwatch, "actorVitals");
        yield return (RowEnvironment, EnvironmentRowCheckbox, EnvironmentDragHandle, EnvironmentColorSwatch, "environment");
        yield return (RowWeapons, WeaponsRowCheckbox, WeaponsDragHandle, WeaponsColorSwatch, "weapons");
    }

    /// <summary>
    /// En mode édition, toutes les lignes redeviennent visibles (atténuées si
    /// masquées dans la config, pour rester cliquables et réactivables) et
    /// leurs cases à cocher apparaissent ; hors édition, seule la config
    /// (ApplyRowVisibility) décide de ce qui s'affiche et les cases
    /// disparaissent. IsChecked est réassigné sans passer par l'utilisateur :
    /// _suppressCheckboxEvents évite une écriture de config en boucle.
    /// </summary>
    private void RefreshRowVisualsForEditMode()
    {
        _suppressCheckboxEvents = true;
        try
        {
            foreach (var (row, checkbox, dragHandle, colorSwatch, key) in RowEntries())
            {
                var visible = !_visibleRows.TryGetValue(key, out var v) || v;
                if (_editMode)
                {
                    row.Visibility = Visibility.Visible;
                    row.Opacity = visible ? 1.0 : 0.35;
                    checkbox.Visibility = Visibility.Visible;
                    checkbox.IsChecked = visible;
                    dragHandle.Visibility = Visibility.Visible;
                    colorSwatch.Visibility = Visibility.Visible;
                }
                else
                {
                    row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                    row.Opacity = 1.0;
                    checkbox.Visibility = Visibility.Collapsed;
                    dragHandle.Visibility = Visibility.Collapsed;
                    colorSwatch.Visibility = Visibility.Collapsed;
                }
            }
        }
        finally
        {
            _suppressCheckboxEvents = false;
        }
        // En sortant du mode édition, la boucle ci-dessus ne remet que la
        // visibilité manuelle (_visibleRows) ; elle ignore le poste et le
        // profil actifs (toutes les lignes étaient visibles pendant l'édition
        // pour rester glissables). Sans ce rappel, une ligne masquée par le
        // poste/profil restait affichée à tort jusqu'au prochain VRAI
        // changement de poste ou de profil (voir SetSeatContext/
        // SetProfileContext, qui ignorent un appel si la valeur n'a pas
        // changé) — ex. verrouiller l'overlay à pied après l'avoir déplacé.
        if (!_editMode)
        {
            ApplySeatContextVisibility();
            ApplyProfileContextVisibility();
        }
        RefreshWindowVisibility();
        RefreshColumnEditingStrips();
    }

    private void RowVisibilityCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressCheckboxEvents) return;
        if (sender is not CheckBox { Tag: string key } checkbox) return;

        var visible = checkbox.IsChecked == true;
        _visibleRows[key] = visible;
        foreach (var (row, _, _, _, rowKey) in RowEntries())
        {
            if (rowKey == key)
            {
                row.Opacity = visible ? 1.0 : 0.35;
                break;
            }
        }

        // Log volontairement inconditionnel (pas seulement en cas d'échec) :
        // repère de diagnostic pour confirmer que le clic atteint bien la
        // case (si cette ligne n'apparaît jamais malgré des clics, le
        // problème est en amont — le clic ne parvient pas jusqu'à la
        // CheckBox, ex. capturé par un DragMove()).
        AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Overlay] Case '{key}' -> {(visible ? "cochée" : "décochée")}.", "diagnostic");

        try
        {
            _store.Save(enabled: true, visibleRows: _visibleRows);
        }
        catch (Exception ex)
        {
            AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Overlay] Sauvegarde des lignes affichées échouée ({ex.Message}).", "diagnostic");
        }
    }

    private bool _micActive = true;
    private bool _listeningActive = true;
    private bool _armisticeActive;
    private string? _lastShipSheetName;
    private string _lang = UiLocalization.DefaultLanguage;

    /// <summary>Langue de l'interface, pour les libellés de lignes et les valeurs figées (En cours/Arrêtée, Actif/Coupé, Oui/Non, aucun vaisseau sélectionné) — appelé par MainWindow à chaque changement de langue (ApplyUiTranslations).</summary>
    public void SetLanguage(string? lang)
    {
        _lang = lang ?? UiLocalization.DefaultLanguage;
        ProfileLabel.Text = UiLocalization.T(_lang, "ingameoverlay.profileLabel");
        FpsLabel.Text = UiLocalization.T(_lang, "ingameoverlay.fpsLabel");
        QuantumLabel.Text = UiLocalization.T(_lang, "ingameoverlay.quantumLabel");
        ListeningLabel.Text = UiLocalization.T(_lang, "ingameoverlay.listeningLabel");
        MicLabel.Text = UiLocalization.T(_lang, "ingameoverlay.micLabel");
        ZoneLabel.Text = UiLocalization.T(_lang, "ingameoverlay.zoneLabel");
        ArmisticeLabel.Text = UiLocalization.T(_lang, "ingameoverlay.armisticeLabel");
        JuridictionLabel.Text = UiLocalization.T(_lang, "ingameoverlay.juridictionLabel");
        ListeningValue.Text = UiLocalization.T(_lang, _listeningActive ? "ingameoverlay.listening.active" : "ingameoverlay.listening.stopped");
        MicValue.Text = UiLocalization.T(_lang, _micActive ? "ingameoverlay.mic.active" : "ingameoverlay.mic.off");
        ArmisticeValue.Text = UiLocalization.T(_lang, _armisticeActive ? "ingameoverlay.yes" : "ingameoverlay.no");
        if (string.IsNullOrEmpty(_lastShipSheetName)) ShipSheetTitle.Text = UiLocalization.T(_lang, "ingameoverlay.noShipSelected");
        RowColorPickerResetButton.Content = UiLocalization.T(_lang, "ingameoverlay.resetColorButton");
        RowProfileSectionLabel.Text = UiLocalization.T(_lang, "ingameoverlay.rowProfilesLabel");
        RowProfileHint.Text = UiLocalization.T(_lang, "ingameoverlay.rowProfilesHint");
        VehicleInfoLabel.Text = UiLocalization.T(_lang, "ingameoverlay.vehicleInfoLabel");
        VehicleComponentsLabel.Text = UiLocalization.T(_lang, "ingameoverlay.vehicleComponentsLabel");
        AnnunciatorsLabel.Text = UiLocalization.T(_lang, "ingameoverlay.annunciatorsLabel");
        PowerLabel.Text = UiLocalization.T(_lang, "ingameoverlay.powerLabel");
        ShieldsLabel.Text = UiLocalization.T(_lang, "ingameoverlay.shieldsLabel");
        MasterModeLabel.Text = UiLocalization.T(_lang, "ingameoverlay.masterModeLabel");
        GForceLabel.Text = UiLocalization.T(_lang, "ingameoverlay.gForceLabel");
        BoostLabel.Text = UiLocalization.T(_lang, "ingameoverlay.boostLabel");
        FuelLabel.Text = UiLocalization.T(_lang, "ingameoverlay.fuelLabel");
        FlightInstrumentsLabel.Text = UiLocalization.T(_lang, "ingameoverlay.flightInstrumentsLabel");
        ForceFeedbackLabel.Text = UiLocalization.T(_lang, "ingameoverlay.forceFeedbackLabel");
        IfcsTogglesLabel.Text = UiLocalization.T(_lang, "ingameoverlay.ifcsTogglesLabel");
        ActorStatusLabel.Text = UiLocalization.T(_lang, "ingameoverlay.actorStatusLabel");
        ActorVitalsLabel.Text = UiLocalization.T(_lang, "ingameoverlay.actorVitalsLabel");
        EnvironmentLabel.Text = UiLocalization.T(_lang, "ingameoverlay.environmentLabel");
        WeaponsLabel.Text = UiLocalization.T(_lang, "ingameoverlay.weaponsLabel");
    }

    /// <summary>Nom du profil de commandes actif — mis à jour à chaque changement (manuel ou automatique selon la position du joueur, voir MainWindow.SelectActiveProfileInCombo).</summary>
    public void SetProfile(string? name) => ProfileValue.Text = string.IsNullOrEmpty(name) ? "—" : name;

    public void SetListening(bool active)
    {
        _listeningActive = active;
        ListeningValue.Text = UiLocalization.T(_lang, active ? "ingameoverlay.listening.active" : "ingameoverlay.listening.stopped");
        RefreshBorderColor();
    }

    public void SetMicActive(bool active)
    {
        _micActive = active;
        MicValue.Text = UiLocalization.T(_lang, active ? "ingameoverlay.mic.active" : "ingameoverlay.mic.off");
        RefreshBorderColor();
    }

    /// <summary>
    /// Images/seconde du client (voir GameDebugInfo.fps) — null tant que
    /// "server.game.telemetry.debug.displayinfo" n'est pas activé en jeu
    /// (même source que le diagnostic réseau vocal), auquel cas la ligne
    /// garde sa dernière valeur affichée plutôt qu'un zéro trompeur.
    /// </summary>
    public void SetFps(float? fps)
    {
        if (fps is { } value) FpsValue.Text = ((int)MathF.Round(value)).ToString();
    }

    /// <summary>
    /// Chronomètre (compte à rebours) du saut quantique en cours, au format
    /// m:ss — null tant qu'aucun saut n'est en cours (voir MainWindow.
    /// UpdateOverlayFromTelemetryQuantum), auquel cas la ligne retombe sur
    /// son tiret neutre.
    /// </summary>
    public void SetQuantum(float? etaSeconds)
    {
        if (etaSeconds is not { } value)
        {
            QuantumValue.Text = "—";
            return;
        }
        var total = Math.Max(0, (int)MathF.Round(value));
        QuantumValue.Text = $"{total / 60}:{total % 60:D2}";
    }

    public void SetPhrase(string? text) => PhraseValue.Text = string.IsNullOrEmpty(text) ? "…" : text;
    public void SetZone(string? text) => ZoneValue.Text = string.IsNullOrEmpty(text) ? "—" : text;
    public void SetJuridiction(string? text) => JuridictionValue.Text = string.IsNullOrEmpty(text) ? "—" : text;

    /// <summary>
    /// Zone d'armistice (combat interdit) — voir ArmisticeEnteredRegex/
    /// ArmisticeLeftRegex (GameLogAnnouncer.cs). L'icône bascule en plus du
    /// texte, pour rester repérable d'un coup d'œil comme le symbole du HUD
    /// natif du jeu (voir la réponse donnée sur l'origine de ce symbole :
    /// Unicode générique, pas une icône extraite du jeu).
    /// </summary>
    public void SetArmistice(bool active)
    {
        _armisticeActive = active;
        ArmisticeIcon.Text = active ? "🚫" : "⚔";
        ArmisticeValue.Text = UiLocalization.T(_lang, active ? "ingameoverlay.yes" : "ingameoverlay.no");
    }
    public void SetLastCommand(string? text) => LastCmdValue.Text = string.IsNullOrEmpty(text) ? "—" : text;

    /// <summary>
    /// Aide-mémoire vaisseau (Réglages > 🚀 Vaisseaux, AiConfig.ShipCheatSheets/
    /// ActiveShipCheatSheet) : affiche/masque restent décidés comme les
    /// autres lignes par ApplyRowVisibility/RefreshRowVisualsForEditMode
    /// (config "shipSheet") — ce point ne fait que remplir le contenu, sans
    /// jamais toucher à la visibilité de RowShipSheet.
    /// </summary>
    public void SetShipSheet(string? shipName, IReadOnlyList<ShipSheetPoint> points)
    {
        _lastShipSheetName = shipName;
        ShipSheetTitle.Text = string.IsNullOrEmpty(shipName) ? UiLocalization.T(_lang, "ingameoverlay.noShipSelected") : shipName;
        ShipSheetPointsList.ItemsSource = points;
    }

    // Tableau de bord télémétrie complet (voir MainWindow.UpdateOverlayFromTelemetryXxx,
    // qui lit les sous-frames protobuf et compose le texte/les pastilles/les valeurs
    // numériques — cette fenêtre reste volontairement sans dépendance au schéma
    // protobuf, comme pour SetZone/SetJuridiction/SetPhrase : un texte déjà prêt
    // ("—" si absent), une liste de pastilles déjà construite, ou de simples
    // double/bool pour les jauges et barres graphiques (gForce/boost/fuel/
    // actorVitals). Ignorées silencieusement (dernière valeur gardée) si la
    // sous-frame correspondante est absente — l'appelant ne les appelle alors pas.
    public void SetVehicleInfo(string? text) => VehicleInfoValue.Text = string.IsNullOrEmpty(text) ? "—" : text;
    public void SetVehicleComponents(IReadOnlyList<OverlayChip> chips) => VehicleComponentsChips.ItemsSource = chips;
    public void SetAnnunciators(IReadOnlyList<OverlayChip> chips) => AnnunciatorsChips.ItemsSource = chips;
    public void SetPower(IReadOnlyList<OverlayChip> chips) => PowerChips.ItemsSource = chips;
    public void SetShields(string? text) => ShieldsValue.Text = string.IsNullOrEmpty(text) ? "—" : text;
    public void SetMasterMode(string? text) => MasterModeValue.Text = string.IsNullOrEmpty(text) ? "—" : text;

    private const double GForceMin = -3, GForceMax = 9;
    private readonly Queue<double> _gForceHistory = new();
    private const int GForceHistoryCapacity = 40;

    /// <summary>Jauge circulaire (-3G/+9G) + historique en ligne (voir RedrawGForceHistory) — échelle fixe pour rester lisible d'un coup d'œil, comme le G-mètre de la capture de référence.</summary>
    public void SetGForce(double? current, double? peak)
    {
        GForceGauge.SetValue(current, peak);
        if (current is double c)
        {
            _gForceHistory.Enqueue(Math.Clamp(c, GForceMin, GForceMax));
            while (_gForceHistory.Count > GForceHistoryCapacity) _gForceHistory.Dequeue();
        }
        RedrawGForceHistory();
    }

    private void RedrawGForceHistory()
    {
        var width = GForceHistoryCanvas.ActualWidth > 0 ? GForceHistoryCanvas.ActualWidth : 190;
        var height = GForceHistoryCanvas.ActualHeight > 0 ? GForceHistoryCanvas.ActualHeight : 28;
        var samples = _gForceHistory.ToArray();
        if (samples.Length < 2)
        {
            GForceHistoryLine.Points = null;
            return;
        }
        var points = new PointCollection(samples.Length);
        for (var i = 0; i < samples.Length; i++)
        {
            var x = i / (double)(samples.Length - 1) * width;
            var frac = Math.Clamp((samples[i] - GForceMin) / (GForceMax - GForceMin), 0, 1);
            points.Add(new Point(x, height - frac * height));
        }
        GForceHistoryLine.Points = points;
    }

    /// <summary>Barres segmentées sortie/réserves (voir SegmentBarControl) — les libellés (déjà alignés en colonnes, voir TelemetryLine) restent composés côté MainWindow comme pour les autres lignes texte.</summary>
    public void SetBoost(string outputLabel, double outputRatio, string reservesLabel, double reservesRatio, bool critical)
    {
        BoostOutputCaption.Text = outputLabel;
        BoostOutputBar.SetValue(outputRatio);
        BoostReservesCaption.Text = reservesLabel;
        BoostReservesBar.SetFilledColor(critical ? "#E0585B" : "#2DD4FF");
        BoostReservesBar.SetValue(reservesRatio);
        BoostCriticalText.Text = critical ? "⚠ CRIT" : "";
    }

    /// <summary>Grilles de segments H2/quantique (voir SegmentBarControl) — la ligne quantique se masque entièrement si le vaisseau n'a pas de réservoir quantique (quantumLabel/quantumRatio absents).</summary>
    public void SetFuel(string hydrogenLabel, double hydrogenRatio, string? quantumLabel, double? quantumRatio)
    {
        FuelH2Caption.Text = hydrogenLabel;
        FuelH2Bar.SetValue(hydrogenRatio);
        if (quantumLabel is not null && quantumRatio is double qr)
        {
            FuelQRow.Visibility = Visibility.Visible;
            FuelQCaption.Text = quantumLabel;
            FuelQBar.SetValue(qr);
        }
        else
        {
            FuelQRow.Visibility = Visibility.Collapsed;
        }
    }

    public void SetFlightInstruments(string? text) => FlightInstrumentsValue.Text = string.IsNullOrEmpty(text) ? "—" : text;
    public void SetForceFeedback(string? text) => ForceFeedbackValue.Text = string.IsNullOrEmpty(text) ? "—" : text;
    public void SetIfcsToggles(IReadOnlyList<OverlayChip> chips) => IfcsTogglesChips.ItemsSource = chips;
    public void SetActorStatus(string? text) => ActorStatusValue.Text = string.IsNullOrEmpty(text) ? "—" : text;

    /// <summary>Jauges circulaires santé/oxygène/faim/soif (0-100%, voir ArcGaugeControl) + rythme cardiaque en texte — chaque jauge affiche "—" si sa valeur est absente (gauge max = 0 côté protobuf).</summary>
    /// <summary>
    /// Couleur "normale" (valeur ≥ 60) d'une jauge de vital, propre à chaque
    /// vital (vert santé, turquoise oxygène, violet faim, bleu soif — voir
    /// SetActorVitals) ; en dessous, orange (35 à 60) puis rouge clignotant
    /// (moins de 35) quel que soit le vital — seuils donnés par
    /// l'utilisateur, pas une valeur officielle du jeu.
    /// </summary>
    private static string VitalColor(double? value, string normalColorHex) => value switch
    {
        < 35 => OverlayChip.ColorMajor,
        < 60 => OverlayChip.ColorMinor,
        _ => normalColorHex,
    };

    private static void ApplyVitalGauge(ArcGaugeControl gauge, double? value, string normalColorHex)
    {
        gauge.AccentColorHex = VitalColor(value, normalColorHex);
        gauge.SetCritical(value is < 35);
        gauge.SetValue(value);
    }

    public void SetActorVitals(double? health, double? oxygen, double? hunger, double? thirst, double heartRate)
    {
        ApplyVitalGauge(VitalsHealthGauge, health, "#3ED2A0");
        ApplyVitalGauge(VitalsOxygenGauge, oxygen, "#2DD4FF");
        ApplyVitalGauge(VitalsHungerGauge, hunger, "#A855F7");
        ApplyVitalGauge(VitalsThirstGauge, thirst, "#5BA7E0");
        VitalsHeartRateText.Text = $"♥ {heartRate:0} bpm";
    }

    public void SetEnvironment(IReadOnlyList<OverlayChip> chips) => EnvironmentChips.ItemsSource = chips;
    public void SetWeapons(string? text) => WeaponsValue.Text = string.IsNullOrEmpty(text) ? "—" : text;
    public void SetWeaponsList(IReadOnlyList<OverlayChip> chips) => WeaponsChips.ItemsSource = chips;
    public void SetWeaponsSettings(IReadOnlyList<OverlayChip> chips) => WeaponsSettingsChips.ItemsSource = chips;

    public void UpdateClock() => TimeValue.Text = DateTime.Now.ToString("HH:mm:ss");

    /// <summary>Flash vert (2s) à chaque commande déclenchée — voir #panel.cmd-flash (overlay.html).</summary>
    public void FlashCommand()
    {
        var animation = new DoubleAnimation(0.85, 0.0, TimeSpan.FromSeconds(2))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        FlashOverlay.BeginAnimation(OpacityProperty, animation);
    }

    /// <summary>
    /// Mode "déplacer" (édition, bordure cyan, glisser à la souris) vs
    /// mode "verrouillé" (clic-traversant, passif) — bouton "Déplacer
    /// l'overlay" des réglages, voir overlay_set_edit_mode côté Python.
    /// </summary>
    public void SetEditMode(bool editable)
    {
        _editMode = editable;
        RefreshBorderColor();
        if (_hwnd != IntPtr.Zero) WindowClickThrough.SetClickThrough(_hwnd, clickThrough: !editable);
        RefreshRowVisualsForEditMode();
        foreach (var satellite in _satellites.Values)
        {
            satellite.SetClickThrough(!editable);
            satellite.SetEditModeBorder(editable);
        }
    }

    /// <summary>
    /// Cadre rouge (pas tout le panneau, pour rester lisible) tant que le
    /// micro est coupé OU que l'écoute n'est pas active — remplace l'ancien
    /// fond plein rouge (SetMicActive) qui rendait le texte illisible sur
    /// certaines couleurs de texte. Priorité sur la couleur cyan d'édition :
    /// l'alerte doit rester visible même overlay déverrouillé.
    /// </summary>
    private void RefreshBorderColor()
    {
        if (!_micActive || !_listeningActive)
        {
            PanelBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0x33, 0x33));
            PanelBorder.BorderThickness = new Thickness(2);
        }
        else
        {
            PanelBorder.BorderBrush = _editMode
                ? new SolidColorBrush(Color.FromRgb(0x2D, 0xD4, 0xFF))
                : new SolidColorBrush(Color.FromArgb(0x59, 0x2D, 0xD4, 0xFF));
            PanelBorder.BorderThickness = new Thickness(1);
        }
    }

    /// <summary>
    /// Partagé avec chaque OverlaySatelliteWindow (abonné au même
    /// gestionnaire — voir CreateSatelliteWindow) : DragMove() est appelé
    /// sur <paramref name="sender"/> (la fenêtre qui a REÇU le clic), pas
    /// implicitement sur "this", sinon un clic sur un satellite déplacerait
    /// à tort la fenêtre principale.
    /// </summary>
    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editMode) return;
        if (sender is not Window window) return;
        // Ne jamais démarrer un DragMove() à partir d'un clic sur une case à
        // cocher : contrairement à une première tentative, ce filtrage ne
        // doit PAS passer par e.Handled côté CheckBox (Preview...Down) — la
        // case partage l'EventArgs entre son passage tunnel et bulle, donc
        // marquer Handled=true dès la phase Preview empêche aussi la
        // CheckBox de traiter son propre clic (plus de Checked/Unchecked du
        // tout). Un filtrage par contenu (élément d'origine) ici, uniquement
        // côté fenêtre, évite ce problème.
        if (IsWithinCheckbox(e.OriginalSource as DependencyObject)) return;

        // Un clic près du bord droit/bas/coin bas-droit redimensionne (voir
        // ResizeEdgeKind) plutôt que de déplacer toute la fenêtre.
        var edge = ResizeEdgeAt(window, e.GetPosition(window));
        if (edge != ResizeEdgeKind.None)
        {
            _resizingBorder = true;
            _resizeEdgeKind = edge;
            _resizeStartScreenPos = window.PointToScreen(e.GetPosition(window));
            _resizeStartScale = CurrentScaleOf(window);
            _resizeStartWidth = window.ActualWidth;
            _resizeStartHeight = window.ActualHeight;
            window.CaptureMouse();
            e.Handled = true;
            return;
        }

        try
        {
            window.DragMove();
        }
        catch (InvalidOperationException)
        {
            // Le bouton a déjà été relâché avant l'appel : sans conséquence.
        }
    }

    private static bool IsWithinCheckbox(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is CheckBox) return true;
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    /// <summary>Zone de redimensionnement (ResizeEdgeZone px) sous le curseur, en coordonnées fenêtre — ActualWidth/Height reflète déjà la taille mise à l'échelle (SizeToContent), donc aucun calcul inverse d'échelle n'est nécessaire ici.</summary>
    private static ResizeEdgeKind ResizeEdgeAt(FrameworkElement window, Point pos)
    {
        var nearRight = pos.X >= window.ActualWidth - ResizeEdgeZone;
        var nearBottom = pos.Y >= window.ActualHeight - ResizeEdgeZone;
        if (nearRight && nearBottom) return ResizeEdgeKind.Corner;
        if (nearRight) return ResizeEdgeKind.Right;
        if (nearBottom) return ResizeEdgeKind.Bottom;
        return ResizeEdgeKind.None;
    }

    /// <summary>
    /// Pendant un redimensionnement par bordure, traduit le déplacement de la
    /// souris (en coordonnées ÉCRAN depuis le début du glisser — jamais
    /// relatives à la fenêtre, qui change justement de taille pendant le
    /// geste) en nouvelle échelle, relative à la largeur/hauteur/échelle
    /// FIGÉES au moment du clic (_resizeStart...) pour rester stable tout du
    /// long d'un même geste. Hors redimensionnement, ne fait que mettre à
    /// jour le curseur (flèches de redimensionnement) en mode édition.
    /// </summary>
    private void OnWindowMouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not Window window) return;

        if (_resizingBorder)
        {
            var current = window.PointToScreen(e.GetPosition(window));
            var dx = current.X - _resizeStartScreenPos.X;
            var dy = current.Y - _resizeStartScreenPos.Y;
            var growth = _resizeEdgeKind switch
            {
                ResizeEdgeKind.Right => dx / _resizeStartWidth,
                ResizeEdgeKind.Bottom => dy / _resizeStartHeight,
                ResizeEdgeKind.Corner => (dx / _resizeStartWidth + dy / _resizeStartHeight) / 2,
                _ => 0,
            };
            ApplyScaleTo(window, Math.Clamp(_resizeStartScale * (1 + growth), OverlayConfig.MinScale, OverlayConfig.MaxScale));
            return;
        }

        if (!_editMode)
        {
            window.Cursor = Cursors.Arrow;
            return;
        }
        window.Cursor = ResizeEdgeAt(window, e.GetPosition(window)) switch
        {
            ResizeEdgeKind.Right => Cursors.SizeWE,
            ResizeEdgeKind.Bottom => Cursors.SizeNS,
            ResizeEdgeKind.Corner => Cursors.SizeNWSE,
            _ => Cursors.Arrow,
        };
    }

    private void OnWindowMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is Window window && _resizingBorder) EndBorderResize(window);
    }

    /// <summary>Capture perdue en cours de geste (ex. Alt+Tab) — même traitement qu'un relâchement normal, pour ne jamais rester bloqué en "redimensionnement en cours" (voir RowDragHandle_LostMouseCapture, même principe pour le glisser des lignes).</summary>
    private void OnWindowLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (sender is Window window && _resizingBorder) EndBorderResize(window);
    }

    private void EndBorderResize(Window window)
    {
        _resizingBorder = false;
        _resizeEdgeKind = ResizeEdgeKind.None;
        window.ReleaseMouseCapture();
        window.Cursor = Cursors.Arrow;
        if (ReferenceEquals(window, this))
        {
            // Persisté immédiatement, comme le curseur "Taille" des réglages
            // (voir OverlayScale_Changed côté MainWindow) — et dans la
            // disposition du profil actif si connu (voir
            // SnapshotCurrentLayoutForProfile), pour qu'un redimensionnement
            // survive même à un arrêt brutal (crash/coupure) avant la
            // fermeture propre de l'overlay (OnClosing).
            if (_activeProfileId is { } activeId) SnapshotCurrentLayoutForProfile(activeId);
            _store.Save(enabled: true, scale: _lastScale, profileLayouts: _profileLayouts);
            ScaleChangedByBorderDrag?.Invoke(this, _lastScale);
        }
        // Sinon (satellite) : rien à persister ici — comme sa position,
        // l'échelle d'un satellite n'est écrite sur disque qu'à la
        // fermeture de l'overlay (voir OnClosing), pas à chaque geste.
    }

    /// <summary>Échelle ACTUELLE de <paramref name="window"/> (principale ou satellite) — chaque fenêtre a désormais la sienne, voir OverlayConfig.SatelliteWindows.</summary>
    private double CurrentScaleOf(Window window) =>
        ReferenceEquals(window, this) ? _lastScale : (window as OverlaySatelliteWindow)?.CurrentScale ?? _lastScale;

    /// <summary>Applique l'échelle à LA SEULE fenêtre concernée (jamais aux autres) — voir ApplyScale/OverlaySatelliteWindow.ApplyScale.</summary>
    private void ApplyScaleTo(Window window, double scale)
    {
        if (ReferenceEquals(window, this)) ApplyScale(scale);
        else (window as OverlaySatelliteWindow)?.ApplyScale(scale);
    }

    /// <summary>
    /// Démarre le glisser d'une ligne — capture la souris sur LA POIGNÉE
    /// (pas la fenêtre), et marque l'évènement traité pour empêcher
    /// OnMouseLeftButtonDown de démarrer un DragMove() de toute la fenêtre
    /// à la place (le traitement en phase Preview, avant que l'évènement ne
    /// remonte jusqu'à la fenêtre, suffit — pas besoin d'un filtrage par
    /// contenu comme IsWithinCheckbox ci-dessus). La capture garantit que
    /// MouseMove/MouseLeftButtonUp continuent d'arriver à cette poignée même
    /// une fois le curseur sorti de ses 16px de large.
    /// </summary>
    private void RowDragHandle_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editMode) return;
        if (sender is not FrameworkElement { Tag: string key } handle) return;
        _draggingKey = key;
        _draggingHandle = handle;
        _lastPlacementEvalScreenPos = null;
        handle.CaptureMouse();
        e.Handled = true;
        ShowDragGhost(key, handle.PointToScreen(e.GetPosition(handle)));
        // La bande de dépôt (colonne vide) ne s'affiche QUE pendant un
        // glisser actif (_draggingKey non null, voir RefreshColumnEditingStrips)
        // — sans cet appel ici, elle n'apparaîtrait qu'au premier MouseMove
        // qui atteint une fenêtre connue, pas dès la prise en main.
        RefreshColumnEditingStrips();
    }

    /// <summary>
    /// Crée le fantôme (aperçu semi-transparent qui suit le curseur, voir
    /// OverlayDragGhostWindow) — un instantané FIXE (RenderTargetBitmap) de
    /// la ligne complète (icône, texte, case à cocher) telle que RÉELLEMENT
    /// affichée à l'instant où le glisser commence, PAS un second exemplaire
    /// vivant du Grid : celui-ci continue par ailleurs à changer réellement
    /// de colonne/fenêtre pendant le glisser (voir MoveRowToColumnIndex).
    /// Capture la fenêtre ENTIÈRE (Window.GetWindow(element) — la ligne peut
    /// être hébergée par la fenêtre principale ou un satellite) puis
    /// RECADRE sur la ligne via TransformToAncestor, plutôt que de rendre
    /// directement l'élément seul : un rendu direct de l'élément ignore
    /// l'échelle appliquée par un ANCÊTRE (OverlayScaleTransform, curseur
    /// "Taille" de l'overlay), ce qui aurait produit un fantôme tronqué/vide
    /// dès que l'échelle n'est pas 100 % — recadrer le rendu de la fenêtre
    /// entière est fidèle pixel pour pixel, quelle que soit l'échelle.
    /// Capturé à 96 DPI FIXE (jamais le DPI du moniteur courant) : WPF
    /// rend un Visual de façon indépendante de la résolution, donc rester à
    /// 96 partout laisse WPF ré-adapter tout seul l'affichage final au
    /// moniteur qui héberge RÉELLEMENT le fantôme, sans dimensions non
    /// entières à gérer (mise à l'échelle à 125 %, ex. 150×110 ->
    /// 187,5×137,5, arrondies différemment en largeur/hauteur).
    /// Dispatcher.Invoke à DispatcherPriority.Render (sans rien faire
    /// d'autre) juste avant de capturer : force l'achèvement d'un passage
    /// de COMPOSITION en attente (pas juste la mise en page, déjà à jour) —
    /// cause RÉELLE, confirmée en conditions réelles côté MainWindow.
    /// ShowCommandDragGhost (même principe), d'un fantôme vide malgré une
    /// taille correcte, pour un visuel dont le rendu vient tout juste de
    /// changer. Moins probable ici (les 9 lignes de l'overlay sont
    /// statiques, jamais régénérées comme les conteneurs virtualisés d'une
    /// ListBox), mais gratuit et sans risque à garder par cohérence/
    /// robustesse.
    /// </summary>
    private void ShowDragGhost(string key, Point screenPos)
    {
        var element = _rowGridByKey[key];
        if (Window.GetWindow(element) is not { } window) return;

        element.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);

        var windowWidth = Math.Max(1.0, window.ActualWidth);
        var windowHeight = Math.Max(1.0, window.ActualHeight);
        var fullBitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(windowWidth), (int)Math.Ceiling(windowHeight), 96, 96, PixelFormats.Pbgra32);
        fullBitmap.Render(window);

        var topLeft = element.TransformToAncestor(window).Transform(new Point(0, 0));
        var x = Math.Clamp((int)Math.Round(topLeft.X), 0, fullBitmap.PixelWidth - 1);
        var y = Math.Clamp((int)Math.Round(topLeft.Y), 0, fullBitmap.PixelHeight - 1);
        var w = Math.Clamp((int)Math.Ceiling(element.ActualWidth), 1, fullBitmap.PixelWidth - x);
        var h = Math.Clamp((int)Math.Ceiling(element.ActualHeight), 1, fullBitmap.PixelHeight - y);
        var cropped = new CroppedBitmap(fullBitmap, new Int32Rect(x, y, w, h));

        _dragGhost = new OverlayDragGhostWindow();
        _dragGhost.SetImage(cropped);
        MoveDragGhostTo(screenPos);
        _dragGhost.Show();
    }

    /// <summary>
    /// Décalé de 18 pixels physiques par rapport au curseur pour ne pas le
    /// recouvrir (convention habituelle d'un aperçu de glisser) — en
    /// pixels PHYSIQUES (screenPos, comme PointToScreen le fournit déjà),
    /// PAS convertis en DIP : voir OverlayDragGhostWindow.MoveToPhysical
    /// pour la raison (une conversion via le DPI d'une fenêtre de référence
    /// arbitraire décale le fantôme dès que le glisser se déroule sur un
    /// AUTRE moniteur à mise à l'échelle différente).
    /// </summary>
    private void MoveDragGhostTo(Point screenPos)
    {
        _dragGhost?.MoveToPhysical((int)screenPos.X + 18, (int)screenPos.Y + 18);
    }

    private void CloseDragGhost()
    {
        _dragGhost?.Close();
        _dragGhost = null;
    }

    /// <summary>
    /// Capture perdue alors que le bouton est ENCORE enfoncé (ex. Alt-Tab en
    /// cours de glisser, focus volé par une autre fenêtre) : nettoie l'état
    /// de glisser et ferme le fantôme, sinon il resterait affiché à l'écran
    /// indéfiniment puisque MouseLeftButtonUp ne se déclenchera jamais dans
    /// ce cas. Ne fait volontairement RIEN quand le bouton est déjà relâché
    /// (Mouse.LeftButton != Pressed) : c'est le cas NORMAL, où
    /// RowDragHandle_MouseLeftButtonUp lui-même provoque cette perte de
    /// capture via ReleaseMouseCapture() et gère déjà tout le nettoyage.
    /// </summary>
    private void RowDragHandle_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_draggingKey is null || Mouse.LeftButton != MouseButtonState.Pressed) return;
        _draggingKey = null;
        _draggingHandle = null;
        CloseDragGhost();
    }

    /// <summary>
    /// Prévisualise en direct le déplacement TANT QUE le curseur reste dans
    /// les limites (écran) d'une fenêtre CONNUE (principale ou satellite) —
    /// voir WindowIdAtScreenPoint. En dehors de toute fenêtre connue, ne
    /// fait RIEN (la ligne reste à sa dernière position valide) : c'est au
    /// relâchement (RowDragHandle_MouseLeftButtonUp) que ce cas déclenche la
    /// création d'une nouvelle fenêtre détachée, pas pendant le glisser —
    /// plus simple et robuste sans prévisualisation live inter-fenêtres.
    /// </summary>
    private void RowDragHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingKey is null || e.LeftButton != MouseButtonState.Pressed) return;
        var screenPos = _draggingHandle!.PointToScreen(e.GetPosition(_draggingHandle));
        MoveDragGhostTo(screenPos);

        // Debounce : ne recalcule le placement que si le curseur a RÉELLEMENT
        // bougé d'au moins PlacementReevaluateThresholdPx depuis le dernier
        // calcul (voir le commentaire du champ) — casse la boucle de
        // rétroaction entre le recalcul de géométrie des colonnes et un
        // curseur resté quasiment immobile, sans figer la géométrie elle-même.
        if (_lastPlacementEvalScreenPos is { } last && (screenPos - last).Length < PlacementReevaluateThresholdPx)
            return;
        _lastPlacementEvalScreenPos = screenPos;

        EvaluateRowPlacement(_draggingKey, screenPos);
    }

    /// <summary>
    /// Calcule la colonne/position cible sous <paramref name="screenPos"/> et y
    /// déplace la ligne <paramref name="key"/> (voir MoveRowToColumnIndex) — ne
    /// fait rien si le curseur n'est au-dessus d'aucune fenêtre connue (voir
    /// WindowIdAtScreenPoint). Appelée à la fois par RowDragHandle_MouseMove
    /// (avec son seuil de nouveau calcul, voir PlacementReevaluateThresholdPx)
    /// ET, SANS ce seuil, une dernière fois par RowDragHandle_MouseLeftButtonUp
    /// juste avant de sauvegarder : sinon la toute dernière correction de
    /// position avant de relâcher le bouton pouvait rester sous le seuil et
    /// n'être jamais appliquée — la ligne se sauvegardait alors à la position
    /// du calcul précédent, PAS à celle du relâchement réel (symptôme
    /// constaté : relâcher sur la moitié gauche d'une colonne annulait/
    /// ramenait la ligne en arrière, la moitié droite fonctionnait car plus
    /// souvent atteinte après un calcul déjà à jour).
    /// </summary>
    private void EvaluateRowPlacement(string key, Point screenPos)
    {
        var targetWindowId = WindowIdAtScreenPoint(screenPos);
        if (targetWindowId is null) return;

        var entry = _windows[targetWindowId.Value];
        var positionInColumns = entry.ColumnsPanel.PointFromScreen(screenPos);
        var targetColumn = entry.Columns[ColumnIndexAtX(entry.ColumnsPanel, entry.Columns, positionInColumns.X)];
        var targetIndex = RowIndexAtY(targetColumn, targetColumn.PointFromScreen(screenPos).Y);
        MoveRowToColumnIndex(key, targetWindowId.Value, targetColumn, targetIndex);
    }

    private void RowDragHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingKey is null) return;
        var key = _draggingKey!;
        var screenPos = _draggingHandle!.PointToScreen(e.GetPosition(_draggingHandle));
        EvaluateRowPlacement(key, screenPos);
        _draggingHandle?.ReleaseMouseCapture();
        _draggingHandle = null;
        _draggingKey = null;
        e.Handled = true;
        CloseDragGhost();

        // Relâché en dehors de toute fenêtre connue : "sortir" la ligne de
        // l'overlay, comme demandé — crée une nouvelle fenêtre détachée à
        // cet endroit plutôt que de laisser la ligne où le dernier
        // MouseMove valide l'avait laissée.
        if (WindowIdAtScreenPoint(screenPos) is null)
            DetachRowToNewWindow(key, screenPos);

        RefreshColumnEditingStrips(); // la colonne quittée peut être redevenue vide, celle rejointe ne l'est plus

        try
        {
            _store.Save(enabled: true, rowOrder: _rowOrder, rowColumns: _rowColumn, rowWindow: _rowWindow);
        }
        catch (Exception ex)
        {
            AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Overlay] Sauvegarde de la disposition des lignes échouée ({ex.Message}).", "diagnostic");
        }
    }

    /// <summary>
    /// Fenêtre (principale ou satellite) dont les limites ÉCRAN contiennent
    /// <paramref name="screenPos"/>, ou null si aucune ne le fait (le
    /// curseur est alors "hors de l'overlay"). Les bornes sont obtenues via
    /// PointToScreen sur CHAQUE fenêtre (comme pour screenPos lui-même)
    /// plutôt qu'en combinant Left/Top (unités indépendantes de la
    /// résolution) avec des coordonnées écran (pixels physiques) : les deux
    /// passent par la même transformation DPI, donc restent comparables même
    /// sur un moniteur à mise à l'échelle non standard.
    /// </summary>
    private int? WindowIdAtScreenPoint(Point screenPos)
    {
        foreach (var (id, entry) in _windows)
        {
            var topLeft = entry.Window.PointToScreen(new Point(0, 0));
            var bottomRight = entry.Window.PointToScreen(new Point(entry.Window.ActualWidth, entry.Window.ActualHeight));
            if (screenPos.X >= topLeft.X && screenPos.X <= bottomRight.X && screenPos.Y >= topLeft.Y && screenPos.Y <= bottomRight.Y)
                return id;
        }
        return null;
    }

    /// <summary>
    /// Trouve la colonne (0..MaxColumns-1) dont le CENTRE horizontal a été
    /// dépassé par <paramref name="x"/> (position dans <paramref name="columnsPanel"/>)
    /// — la dernière colonne active dont le centre est franchi l'emporte,
    /// sans "zone morte" entre deux colonnes ni retour à la colonne 0 une
    /// fois la première dépassée. N'examine que les colonnes actuellement
    /// visibles (largeur non nulle) : une colonne encore masquée (hors
    /// édition ou déjà vide sans bande de dépôt) ne peut pas être une cible.
    /// Statique et paramétrée par <paramref name="columns"/>/<paramref name="columnsPanel"/>
    /// (pas seulement celles de cette fenêtre) pour s'appliquer identiquement
    /// à n'importe quel satellite.
    /// </summary>
    private static int ColumnIndexAtX(Panel columnsPanel, Panel[] columns, double x)
    {
        var best = 0;
        for (var c = 0; c < columns.Length; c++)
        {
            var column = columns[c];
            if (column.ActualWidth <= 0) continue;
            var left = column.TranslatePoint(new Point(0, 0), columnsPanel).X;
            if (x >= left + column.ActualWidth / 2) best = c;
        }
        return best;
    }

    /// <summary>
    /// Trouve la position "insérer avant la ligne i" DANS <paramref name="column"/>
    /// sous la position verticale <paramref name="y"/> (repère de
    /// <paramref name="column"/> lui-même) — bascule au MILIEU de chaque
    /// ligne survolée plutôt qu'à son bord, plus naturel au glisser.
    /// TranslatePoint (position RÉELLEMENT rendue) plutôt qu'une somme
    /// manuelle de ActualHeight/Margin : robuste même pour une ligne à
    /// hauteur variable (ex. RowShipSheet, dont le contenu change de
    /// taille). Retourne column.Children.Count (au-delà de la dernière
    /// ligne) si y dépasse tout le contenu, pour permettre de déposer une
    /// ligne tout en bas — jamais coincée à l'avant-dernière position (voir
    /// MoveRowToColumnIndex pour la compensation de décalage).
    /// </summary>
    private static int RowIndexAtY(Panel column, double y)
    {
        for (var i = 0; i < column.Children.Count; i++)
        {
            if (column.Children[i] is not FrameworkElement fe) continue;
            var top = fe.TranslatePoint(new Point(0, 0), column).Y;
            if (y < top + fe.ActualHeight / 2) return i;
        }
        return column.Children.Count;
    }

    /// <summary>
    /// Déplace la ligne <paramref name="key"/> dans <paramref name="targetColumn"/>
    /// (de la fenêtre <paramref name="targetWindowId"/>) pour qu'elle se
    /// retrouve juste avant l'index <paramref name="targetIndex"/> (voir
    /// RowIndexAtY) DANS L'ORDRE ACTUEL de cette colonne (avant retrait) —
    /// au sein d'UNE MÊME colonne, un retrait à un index inférieur à
    /// targetIndex décale tout ce qui suit d'un cran, d'où la compensation
    /// (targetIndex--) uniquement dans ce cas (déplacement vers le bas dans
    /// la même colonne), sinon l'élément atterrit systématiquement une case
    /// trop loin. Un changement DE colonne (ou de fenêtre) n'a pas besoin de
    /// cette compensation (le retrait a lieu dans un autre panneau que celui
    /// où l'insertion se produit). Ferme le satellite QUITTÉ s'il en résulte
    /// vide (voir CloseSatelliteIfEmpty) — jamais la fenêtre principale.
    /// </summary>
    private void MoveRowToColumnIndex(string key, int targetWindowId, Panel targetColumn, int targetIndex)
    {
        var element = _rowGridByKey[key];
        if (element.Parent is not Panel currentColumn) return;
        var currentIndex = currentColumn.Children.IndexOf(element);
        if (currentIndex < 0) return;

        var sameColumn = ReferenceEquals(currentColumn, targetColumn);
        targetIndex = Math.Clamp(targetIndex, 0, targetColumn.Children.Count);
        if (sameColumn && currentIndex < targetIndex) targetIndex--;
        if (sameColumn && targetIndex == currentIndex) return;

        var previousWindowId = _rowWindow.TryGetValue(key, out var previous) ? previous : 0;

        currentColumn.Children.Remove(element);
        targetColumn.Children.Insert(Math.Clamp(targetIndex, 0, targetColumn.Children.Count), element);

        RecomputeLayoutState();

        // Bascule les bandes de dépôt en direct pendant le glisser, pas
        // seulement au relâchement : sinon une colonne qui vient de se vider
        // (dernière ligne déplacée ailleurs) resterait visible à tort, et
        // une toute nouvelle colonne rejointe ne montrerait sa bande qu'une
        // fois le glisser terminé — moins clair pour viser une 5e position.
        RefreshColumnEditingStrips();

        // Force IMMÉDIATEMENT une passe de mise en page (Measure/Arrange) —
        // sans ça, ColumnIndexAtX/RowIndexAtY (RowDragHandle_MouseMove,
        // potentiellement redéclenché avant que WPF n'ait eu l'occasion de
        // recalculer la géométrie après CE déplacement) continuent de lire
        // ActualWidth/TranslatePoint d'AVANT ce changement de colonnes —
        // géométrie périmée qui fait osciller la cible calculée d'un
        // MouseMove à l'autre (clignotement constaté en conditions réelles,
        // particulièrement net en glissant vers la droite : la colonne
        // quittée rétrécit pendant que la colonne rejointe grandit, deux
        // largeurs qui changent en même temps). UpdateLayout() force une
        // passe SYNCHRONE plutôt que d'attendre le prochain cycle de rendu
        // WPF (souvent plus lent que la fréquence des évènements souris).
        Window.GetWindow(targetColumn)?.UpdateLayout();
        if (!sameColumn) Window.GetWindow(currentColumn)?.UpdateLayout();

        if (previousWindowId != 0 && previousWindowId != targetWindowId)
            CloseSatelliteIfEmpty(previousWindowId);
    }

    /// <summary>
    /// Reconstruit _rowOrder/_rowColumn/_rowWindow à partir de la position
    /// RÉELLE de chaque Grid dans toutes les fenêtres connues (_windows) —
    /// plus simple et moins sujet aux erreurs qu'un ajustement incrémental
    /// après chaque déplacement, puisque le nombre de fenêtres/colonnes à
    /// considérer change dynamiquement (contrairement à l'ancienne version
    /// mono-fenêtre qui ne parcourait que ColumnPanels).
    /// </summary>
    private void RecomputeLayoutState()
    {
        var order = new List<string>();
        var columnOf = new Dictionary<string, int>();
        var windowOf = new Dictionary<string, int>();
        foreach (var (id, entry) in _windows)
        {
            for (var c = 0; c < entry.Columns.Length; c++)
            {
                foreach (var grid in entry.Columns[c].Children.OfType<Grid>())
                {
                    var key = _rowKeyByGrid[grid];
                    order.Add(key);
                    columnOf[key] = c;
                    windowOf[key] = id;
                }
            }
        }
        _rowOrder = order;
        _rowColumn = columnOf;
        _rowWindow = windowOf;
    }

    /// <summary>
    /// Relâchée hors des limites de toute fenêtre connue : retire la ligne
    /// de sa colonne actuelle et crée une toute nouvelle fenêtre satellite,
    /// juste sous le curseur, ne contenant que cette ligne — exactement le
    /// comportement demandé ("si je déplace une ligne hors de l'overlay,
    /// cela crée un nouvel overlay supplémentaire"). Le nouvel identifiant
    /// est max(id existants)+1 : jamais borné, et réutilise un identifiant
    /// libéré par un satellite refermé entre-temps (CloseSatelliteIfEmpty).
    /// </summary>
    private void DetachRowToNewWindow(string key, Point screenPos)
    {
        var element = _rowGridByKey[key];
        if (element.Parent is not Panel currentColumn) return;
        var previousWindowId = _rowWindow.TryGetValue(key, out var previous) ? previous : 0;
        currentColumn.Children.Remove(element);

        var newId = _windows.Keys.DefaultIfEmpty(0).Max() + 1;
        // Position DIP de départ (Left/Top de CETTE fenêtre) purement
        // temporaire, aussitôt corrigée ci-dessous par MoveToPhysical (voir
        // son commentaire : Left/Top exigerait de deviner le DPI du
        // moniteur sous le curseur, MoveToPhysical n'en a pas besoin).
        var satellite = CreateSatelliteWindow(newId, Left, Top, _lastScale);
        satellite.MoveToPhysical((int)screenPos.X, (int)screenPos.Y);
        _windows[newId].Columns[0].Children.Add(element);

        RecomputeLayoutState();
        RefreshColumnEditingStrips();

        if (previousWindowId != 0)
            CloseSatelliteIfEmpty(previousWindowId);
    }

    /// <summary>
    /// Crée et enregistre (_windows/_satellites) une nouvelle fenêtre
    /// détachée à la position et l'échelle données (unités indépendantes de
    /// la résolution) — reprend immédiatement l'apparence/mode édition
    /// COURANTS (voir _lastBgColorHex/_lastBgOpacity/_editMode) pour rester
    /// visuellement cohérente avec la fenêtre principale sur ces points,
    /// mais PAS l'échelle : <paramref name="scale"/> vient soit de la config
    /// enregistrée (une valeur déjà personnalisée par fenêtre, voir
    /// ApplyLayout), soit de l'échelle courante de la fenêtre principale au
    /// moment où une ligne en est détachée (DetachRowToNewWindow, simple
    /// point de départ — la fenêtre garde ensuite sa propre échelle,
    /// indépendante, voir OverlaySatelliteWindow.ApplyScale). N'affiche
    /// (Show) la nouvelle fenêtre que si l'overlay est globalement activé
    /// (_overlayEnabled, PAS IsVisible — la fenêtre PRINCIPALE peut être
    /// masquée individuellement par RefreshWindowVisibility, par exemple si
    /// elle n'a plus aucune ligne visible pour le poste/profil actif, sans
    /// que l'overlay dans son ensemble soit désactivé) : sinon elle
    /// resterait visible alors que la case "Activer l'overlay" est
    /// décochée, jusqu'au prochain OverlayWindow.Show() qui la reprendra
    /// alors normalement (voir le `new void Show()` ci-dessus).
    /// </summary>
    private OverlaySatelliteWindow CreateSatelliteWindow(int id, double left, double top, double scale)
    {
        var satellite = new OverlaySatelliteWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = left,
            Top = top,
        };
        satellite.MouseLeftButtonDown += OnMouseLeftButtonDown;
        satellite.MouseMove += OnWindowMouseMove;
        satellite.MouseLeftButtonUp += OnWindowMouseLeftButtonUp;
        satellite.LostMouseCapture += OnWindowLostMouseCapture;
        satellite.ApplyBackground(_lastBgColorHex, _lastBgOpacity);
        satellite.ApplyScale(scale);
        satellite.SetEditModeBorder(_editMode);
        satellite.SetClickThrough(!_editMode);

        _windows[id] = new OverlayWindowEntry(satellite, satellite.ColumnsPanel, satellite.ColumnPanels);
        _satellites[id] = satellite;

        if (_overlayEnabled) satellite.Show();
        return satellite;
    }

    /// <summary>Ferme le satellite <paramref name="windowId"/> s'il ne contient plus aucune ligne — jamais la fenêtre principale (id 0, toujours conservée même vide).</summary>
    private void CloseSatelliteIfEmpty(int windowId)
    {
        if (windowId == 0) return;
        if (!_windows.TryGetValue(windowId, out var entry)) return;
        if (entry.Columns.Any(c => c.Children.Count > 0)) return;
        CloseSatellite(windowId);
    }

    private void CloseSatellite(int windowId)
    {
        if (!_satellites.TryGetValue(windowId, out var satellite)) return;
        satellite.MouseLeftButtonDown -= OnMouseLeftButtonDown;
        satellite.MouseMove -= OnWindowMouseMove;
        satellite.MouseLeftButtonUp -= OnWindowMouseLeftButtonUp;
        satellite.LostMouseCapture -= OnWindowLostMouseCapture;
        satellite.Close();
        _satellites.Remove(windowId);
        _windows.Remove(windowId);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _clockTimer.Stop();
        TopmostKeeper.Unhook(_foregroundHook);
        _foregroundHook = IntPtr.Zero;
        try
        {
            var satelliteWindows = _satellites
                .Where(kv => IsValidScreenPosition(kv.Value.Left, kv.Value.Top))
                .ToDictionary(kv => kv.Key, kv => ((int)kv.Value.Left, (int)kv.Value.Top, kv.Value.CurrentScale));
            // Mémorise aussi la disposition PAR PROFIL (voir
            // SnapshotCurrentLayoutForProfile) pour le profil actif : aucun
            // changement de profil n'a lieu à la fermeture, donc sans ceci
            // sa disposition ne serait jamais mise à jour après le dernier
            // vrai changement de profil de la session.
            if (_activeProfileId is { } activeId) SnapshotCurrentLayoutForProfile(activeId);
            if (IsValidScreenPosition(Left, Top))
                _store.Save(enabled: true, x: (int)Left, y: (int)Top, rowWindow: _rowWindow, satelliteWindows: satelliteWindows, profileLayouts: _profileLayouts);
            else
                _store.Save(enabled: true, rowWindow: _rowWindow, satelliteWindows: satelliteWindows, profileLayouts: _profileLayouts); // position aberrante : ne pas la persister, la fenêtre se replacera par défaut au prochain lancement
        }
        catch (Exception ex)
        {
            AppLog.Append(NovaVoxPaths.BaseDirectory, $"[Overlay] Sauvegarde de la position/apparence à la fermeture échouée ({ex.Message}).", "diagnostic");
        }

        // Une fenêtre satellite ne doit jamais rester ouverte après la
        // fermeture de la fenêtre principale (sinon l'application ne
        // pourrait plus s'arrêter proprement : ShowInTaskbar="False" les
        // rendrait invisibles mais toujours "ouvertes" pour WPF).
        foreach (var satellite in _satellites.Values.ToList())
            satellite.Close();
    }
}
