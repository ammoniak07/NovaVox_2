using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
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
/// l'affichage, et copier une sélection ou la liste entière. Les lignes sont
/// mises à jour EN PLACE (par chemin) plutôt que reconstruites à chaque
/// frame, pour ne jamais perdre le tri/filtre/sélection/scroll en cours.
/// Fenêtre à la demande : une seule instance, voir MainWindow._telemetryVariablesWindow.
/// </summary>
public sealed class TelemetryVariablesWindow : Window
{
    private readonly string _lang;
    private readonly Dictionary<string, VariableRow> _rowsByPath = new();
    private readonly ObservableCollection<VariableRow> _rows = new();
    private readonly ICollectionView _view;
    private readonly ListView _listView = new() { SelectionMode = SelectionMode.Extended };
    private readonly TextBox _searchBox = new() { Width = 260, Margin = new Thickness(0, 0, 10, 0) };
    private readonly ToggleButton _pauseButton = new() { Width = 90 };
    private readonly Button _copyAllButton = new() { Width = 100, Margin = new Thickness(10, 0, 0, 0) };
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

        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = FilterRow;

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var toolbar = BuildToolbar();
        Grid.SetRow(toolbar, 0);
        root.Children.Add(toolbar);

        var content = new Grid();
        content.Children.Add(_waitingText);
        BuildListView();
        content.Children.Add(_listView);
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
        _searchBox.TextChanged += (_, _) => { _view.Refresh(); UpdateCounter(); };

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
        _pauseButton.Checked += (_, _) => { _paused = true; _pauseButton.Content = UiLocalization.T(_lang, "telemetry.variables.resume"); UpdateCounter(); };
        _pauseButton.Unchecked += (_, _) => { _paused = false; _pauseButton.Content = UiLocalization.T(_lang, "telemetry.variables.pause"); UpdateCounter(); };
        Grid.SetColumn(_pauseButton, 1);
        toolbar.Children.Add(_pauseButton);

        _copyAllButton.Content = UiLocalization.T(_lang, "telemetry.variables.copyAll");
        _copyAllButton.Click += (_, _) => CopyRowsToClipboard(_view.Cast<VariableRow>());
        Grid.SetColumn(_copyAllButton, 2);
        toolbar.Children.Add(_copyAllButton);

        Grid.SetColumn(_counterText, 3);
        toolbar.Children.Add(_counterText);

        return toolbar;
    }

    private void BuildListView()
    {
        _listView.ItemsSource = _view;
        _listView.ItemContainerStyle = new Style(typeof(ListViewItem))
        {
            Setters = { new Setter(ListViewItem.BackgroundProperty, new Binding(nameof(VariableRow.RowBackground))) },
        };

        var gridView = new GridView();
        gridView.Columns.Add(new GridViewColumn
        {
            Header = UiLocalization.T(_lang, "telemetry.variables.columnVariable"),
            Width = 360,
            DisplayMemberBinding = new Binding(nameof(VariableRow.Path)),
        });
        gridView.Columns.Add(new GridViewColumn
        {
            Header = UiLocalization.T(_lang, "telemetry.variables.columnValue"),
            Width = 320,
            DisplayMemberBinding = new Binding(nameof(VariableRow.Value)),
        });
        _listView.View = gridView;

        _listView.InputBindings.Add(new KeyBinding(ApplicationCommands.Copy, Key.C, ModifierKeys.Control));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) => CopyRowsToClipboard(_listView.SelectedItems.Cast<VariableRow>())));
    }

    private bool FilterRow(object item)
    {
        if (item is not VariableRow row) return false;
        var search = _searchBox.Tag is null ? "" : _searchBox.Text.Trim();
        return search.Length == 0
            || row.Path.Contains(search, StringComparison.OrdinalIgnoreCase)
            || row.Value.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private static void CopyRowsToClipboard(IEnumerable<VariableRow> rows)
    {
        var text = string.Join(Environment.NewLine, rows.Select(r => $"{r.Path}\t{r.Value}"));
        if (text.Length > 0) Clipboard.SetText(text);
    }

    /// <summary>
    /// Appelé depuis MainWindow.OnTelemetryFrame à chaque frame reçue
    /// (~20/s) tant que cette fenêtre est ouverte. Ignoré en pause. Les
    /// lignes déjà connues sont mises à jour EN PLACE (pas de
    /// Clear()/rebuild) pour préserver scroll/filtre/sélection.
    /// </summary>
    public void UpdateFrame(IMessage frame)
    {
        if (_paused) return;
        _waitingText.Visibility = Visibility.Collapsed;
        foreach (var (path, value) in ProtoFlattener.Flatten(frame))
        {
            if (_rowsByPath.TryGetValue(path, out var row))
            {
                row.Value = value;
            }
            else
            {
                row = new VariableRow(path, value);
                _rowsByPath[path] = row;
                _rows.Add(row);
            }
        }
        UpdateCounter();
    }

    private void UpdateCounter()
    {
        var shown = _view.Cast<object>().Count();
        var text = string.Format(UiLocalization.T(_lang, "telemetry.variables.counter"), shown, _rows.Count);
        if (_paused) text += UiLocalization.T(_lang, "telemetry.variables.pausedSuffix");
        _counterText.Text = text;
    }

    private sealed class VariableRow : INotifyPropertyChanged
    {
        private static readonly ColorAnimation FlashAnimation = CreateFlashAnimation();

        private static ColorAnimation CreateFlashAnimation()
        {
            var animation = new ColorAnimation((Color)ColorConverter.ConvertFromString("#402D7CFF"), Colors.Transparent, TimeSpan.FromMilliseconds(700));
            animation.Freeze();
            return animation;
        }

        public VariableRow(string path, string value)
        {
            Path = path;
            _value = value;
            RowBackground = new SolidColorBrush(Colors.Transparent);
        }

        public string Path { get; }
        public SolidColorBrush RowBackground { get; }

        private string _value;
        public string Value
        {
            get => _value;
            set
            {
                if (_value == value) return;
                _value = value;
                OnPropertyChanged(nameof(Value));
                RowBackground.BeginAnimation(SolidColorBrush.ColorProperty, FlashAnimation);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
