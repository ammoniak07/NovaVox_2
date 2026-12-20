using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Google.Protobuf;
using NovaVox.Core.Localization;
using NovaVox.Core.Telemetry;

namespace NovaVox.App.Debug;

/// <summary>
/// Fenêtre « Mode debug » améliorée : une ligne par variable de télémétrie
/// (chemin + valeur), aplatie automatiquement depuis le schéma protobuf via
/// <see cref="ProtoFlattener"/> — contrairement à l'ancien dump JSON brut
/// (toujours disponible, Réglages > Télémétrie > Mode debug), ici on peut
/// chercher une variable par son nom, mettre en pause pour figer
/// l'affichage, et copier une sélection ou la liste entière.
///
/// Construite avec un ListBox (thémé nativement par le style implicite de
/// l'appli, voir Resources/Theme.xaml) plutôt qu'un ListView/GridView (non
/// thémé, chrome Windows par défaut) — même choix que
/// NovaVox.App.Combat.WeaponPenetrationWindow pour ses tableaux. Les
/// lignes déjà affichées sont mises à jour EN PLACE (Text du TextBlock,
/// jamais reconstruction de la liste) pour ne jamais perdre le
/// filtre/la sélection/le défilement en cours ; la liste n'est
/// reconstruite que quand le texte de recherche change ou qu'une toute
/// nouvelle variable apparaît (ex. le joueur entre dans un vaisseau).
/// Fenêtre à la demande : une seule instance, voir MainWindow._telemetryVariablesWindow.
/// </summary>
public sealed class TelemetryVariablesWindow : Window
{
    private readonly string _lang;
    private readonly Dictionary<string, VariableRow> _rowsByPath = new();
    private readonly List<VariableRow> _orderedRows = new();
    private readonly ListBox _listBox = new() { SelectionMode = SelectionMode.Extended, BorderThickness = new Thickness(0) };
    private readonly TextBox _searchBox = new() { Width = 260, Margin = new Thickness(0, 0, 10, 0) };
    private readonly Button _pauseButton = new() { Width = 90, Margin = new Thickness(0, 0, 10, 0) };
    private readonly Button _copyAllButton = new() { Width = 100 };
    private readonly TextBlock _counterText = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Opacity = 0.75 };
    private readonly TextBlock _waitingText = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6, FontSize = 14 };
    private bool _paused;

    public TelemetryVariablesWindow(string? lang = null)
    {
        _lang = lang ?? UiLocalization.DefaultLanguage;
        Title = UiLocalization.T(_lang, "telemetry.variables.windowTitle");
        Width = 760;
        Height = 640;
        MinWidth = 480;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Application.Current?.TryFindResource("BaseWindowStyle") is Style style) Style = style;
        if (Application.Current?.MainWindow?.Icon is { } icon) Icon = icon;

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var toolbar = BuildToolbar();
        Grid.SetRow(toolbar, 0);
        root.Children.Add(toolbar);

        var content = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = BuildHeader();
        Grid.SetRow(header, 0);
        content.Children.Add(header);

        Grid.SetRow(_listBox, 1);
        content.Children.Add(_listBox);

        Grid.SetRowSpan(_waitingText, 2);
        content.Children.Add(_waitingText);

        Grid.SetRow(content, 1);
        root.Children.Add(content);

        Content = root;

        _searchBox.Text = UiLocalization.T(_lang, "telemetry.variables.searchHint");
        _searchBox.Foreground = Brushes.Gray;
        _searchBox.GotFocus += (_, _) =>
        {
            if (_searchBox.Tag is not null) return;
            _searchBox.Text = "";
            _searchBox.ClearValue(ForegroundProperty);
            _searchBox.Tag = "editing";
        };
        _searchBox.LostFocus += (_, _) =>
        {
            if (_searchBox.Text.Length > 0) return;
            _searchBox.Tag = null;
            _searchBox.Text = UiLocalization.T(_lang, "telemetry.variables.searchHint");
            _searchBox.Foreground = Brushes.Gray;
        };
        _searchBox.TextChanged += (_, _) => RefreshDisplayList();

        _waitingText.Text = UiLocalization.T(_lang, "telemetry.variables.waitingForData");
        UpdateCounter();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    private Grid BuildToolbar()
    {
        var toolbar = new Grid();
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Grid.SetColumn(_searchBox, 0);
        toolbar.Children.Add(_searchBox);

        _pauseButton.Content = UiLocalization.T(_lang, "telemetry.variables.pause");
        _pauseButton.Click += (_, _) =>
        {
            _paused = !_paused;
            _pauseButton.Content = UiLocalization.T(_lang, _paused ? "telemetry.variables.resume" : "telemetry.variables.pause");
            UpdateCounter();
        };
        Grid.SetColumn(_pauseButton, 1);
        toolbar.Children.Add(_pauseButton);

        _copyAllButton.Content = UiLocalization.T(_lang, "telemetry.variables.copyAll");
        _copyAllButton.Click += (_, _) => CopyRowsToClipboard(_listBox.Items.Cast<ListBoxItem>().Select(i => (VariableRow)i.Tag!));
        Grid.SetColumn(_copyAllButton, 2);
        toolbar.Children.Add(_copyAllButton);

        Grid.SetColumn(_counterText, 3);
        toolbar.Children.Add(_counterText);

        return toolbar;
    }

    private Border BuildHeader()
    {
        var grid = new Grid { Margin = new Thickness(6, 4, 6, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var pathHeader = new TextBlock { Text = UiLocalization.T(_lang, "telemetry.variables.columnVariable"), FontWeight = FontWeights.SemiBold };
        var valueHeader = new TextBlock { Text = UiLocalization.T(_lang, "telemetry.variables.columnValue"), FontWeight = FontWeights.SemiBold };
        Grid.SetColumn(pathHeader, 0);
        Grid.SetColumn(valueHeader, 1);
        grid.Children.Add(pathHeader);
        grid.Children.Add(valueHeader);

        var border = new Border { Child = grid, BorderThickness = new Thickness(0, 0, 0, 1) };
        border.SetResourceReference(Border.BackgroundProperty, "PanelAltBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return border;
    }

    private void BuildRowVisual(VariableRow row)
    {
        var pathText = new TextBlock { Text = row.Path, FontFamily = new FontFamily("Consolas"), TextTrimming = TextTrimming.CharacterEllipsis };
        var valueText = new TextBlock { Text = row.Value, FontFamily = new FontFamily("Consolas"), TextTrimming = TextTrimming.CharacterEllipsis };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(pathText, 0);
        Grid.SetColumn(valueText, 1);
        grid.Children.Add(pathText);
        grid.Children.Add(valueText);

        var flashOverlay = new Border { Opacity = 0, IsHitTestVisible = false };
        flashOverlay.SetResourceReference(Border.BackgroundProperty, "AccentDimBrush");

        var overlay = new Grid { Margin = new Thickness(6, 3, 6, 3) };
        overlay.Children.Add(grid);
        overlay.Children.Add(flashOverlay);

        var item = new ListBoxItem { Content = overlay, Tag = row };
        row.AttachVisual(item, valueText, flashOverlay);
    }

    private void CopyRowsToClipboard(IEnumerable<VariableRow> rows)
    {
        var text = string.Join(Environment.NewLine, rows.Select(r => $"{r.Path}\t{r.Value}"));
        if (text.Length > 0) Clipboard.SetText(text);
    }

    private string SearchText => _searchBox.Tag is null ? "" : _searchBox.Text.Trim();

    private void RefreshDisplayList()
    {
        var search = SearchText;
        var selected = _listBox.SelectedItems.Cast<ListBoxItem>().ToHashSet();
        _listBox.Items.Clear();
        foreach (var row in _orderedRows)
        {
            if (search.Length > 0 && !row.Path.Contains(search, StringComparison.OrdinalIgnoreCase) && !row.Value.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
            _listBox.Items.Add(row.Item);
            if (selected.Contains(row.Item)) _listBox.SelectedItems.Add(row.Item);
        }
        UpdateCounter();
    }

    /// <summary>
    /// Appelé depuis MainWindow.OnTelemetryFrame à chaque frame reçue
    /// (~20/s) tant que cette fenêtre est ouverte. Ignoré en pause. Les
    /// lignes déjà connues sont mises à jour EN PLACE (texte du
    /// TextBlock) plutôt que reconstruites ; la liste affichée n'est
    /// reconstruite que si une variable totalement nouvelle apparaît.
    /// </summary>
    public void UpdateFrame(IMessage frame)
    {
        if (_paused) return;
        var addedNew = false;
        foreach (var (path, value) in ProtoFlattener.Flatten(frame))
        {
            if (_rowsByPath.TryGetValue(path, out var row))
            {
                row.Value = value;
            }
            else
            {
                row = new VariableRow(path, value);
                BuildRowVisual(row);
                _rowsByPath[path] = row;
                _orderedRows.Add(row);
                addedNew = true;
            }
        }
        if (addedNew)
        {
            _waitingText.Visibility = Visibility.Collapsed;
            RefreshDisplayList();
        }
        else
        {
            UpdateCounter();
        }
    }

    private void UpdateCounter()
    {
        var text = string.Format(UiLocalization.T(_lang, "telemetry.variables.counter"), _listBox.Items.Count, _orderedRows.Count);
        if (_paused) text += UiLocalization.T(_lang, "telemetry.variables.pausedSuffix");
        _counterText.Text = text;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.C || Keyboard.Modifiers != ModifierKeys.Control) return;
        CopyRowsToClipboard(_listBox.SelectedItems.Cast<ListBoxItem>().Select(i => (VariableRow)i.Tag!));
    }

    private sealed class VariableRow
    {
        private static readonly DoubleAnimation FlashAnimation = CreateFlashAnimation();

        private static DoubleAnimation CreateFlashAnimation()
        {
            var animation = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(700));
            animation.Freeze();
            return animation;
        }

        public VariableRow(string path, string value)
        {
            Path = path;
            _value = value;
        }

        public string Path { get; }

        public ListBoxItem Item { get; private set; } = null!;
        private TextBlock _valueText = null!;
        private Border _flashOverlay = null!;

        public void AttachVisual(ListBoxItem item, TextBlock valueText, Border flashOverlay)
        {
            Item = item;
            _valueText = valueText;
            _flashOverlay = flashOverlay;
        }

        private string _value;
        public string Value
        {
            get => _value;
            set
            {
                if (_value == value) return;
                _value = value;
                _valueText.Text = value;
                _flashOverlay.BeginAnimation(OpacityProperty, FlashAnimation);
            }
        }
    }
}
