using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NovaVox.Core.Combat;
using NovaVox.Core.Localization;

namespace NovaVox.App.Combat;

/// <summary>
/// Tableau « 🎯 Pénétration » : on choisit une arme de vaisseau, et pour
/// chaque vaisseau du jeu le tableau dit si ses tirs passent le bouclier et
/// le blindage (vert) ou ricochent / sont absorbés (rouge). Données hors
/// ligne : voir <see cref="CombatDatabase"/>, calcul : <see cref="WeaponPenetration"/>.
/// Fenêtre séparée (redimensionnable, peut aller sur un deuxième écran).
/// </summary>
public sealed class WeaponPenetrationWindow : Window
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    private static readonly Brush PassBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x50, 0x35, 0xE0, 0xA1)));
    private static readonly Brush BlockBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0x4D, 0x5E)));
    private static readonly Brush NeutralBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)));

    /// <summary>Largeurs des colonnes du tableau des vaisseaux (la première prend le reste).</summary>
    private static readonly double[] ColumnWidths = { 0, 44, 92, 82, 92, 170, 140, 105 };

    private enum SortColumn { Name, Size, Deflection, Armor, Shield, ShieldUp, ShieldDown, Destroy }

    private readonly ComboBox _myShipCombo = new() { Margin = new Thickness(0, 4, 0, 10) };
    private readonly ComboBox _kindCombo = new() { Width = 140, Margin = new Thickness(0, 0, 8, 0) };
    private readonly ComboBox _sizeCombo = new() { Width = 120 };
    private readonly TextBox _weaponSearch = new() { Margin = new Thickness(0, 8, 0, 6) };
    private readonly ListBox _weaponList = new();
    private readonly StackPanel _weaponInfo = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBox _countBox = new() { Width = 48, Text = "1", TextAlignment = TextAlignment.Center };
    private readonly Dictionary<string, int> _weaponCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly PenetrationViewState _view = PenetrationViewState.Load();
    private readonly TabControl _tabs = new() { Margin = new Thickness(6, 6, 6, 0), Background = Brushes.Transparent };
    private bool _restoring = true;

    private readonly TextBox _shipSearch = new() { Width = 220 };
    private readonly ComboBox _showCombo = new() { Width = 260, Margin = new Thickness(10, 0, 0, 0) };
    private readonly TextBlock _summary = new() { FontSize = 13, Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly Grid _header = new() { Margin = new Thickness(0, 0, 14, 4) };
    private readonly StackPanel _rows = new();

    private readonly MyShipsStore _myShipsStore = new(NovaVox.Core.NovaVoxPaths.BaseDirectory);
    private CombatWeapon? _weapon;
    private SortColumn _sort = SortColumn.Armor;
    private bool _sortDescending = true;
    private bool _updatingWeapons;
    private readonly string _lang;

    public WeaponPenetrationWindow(string? lang = null)
    {
        _lang = lang ?? UiLocalization.DefaultLanguage;
        _weaponSearch.ToolTip = UiLocalization.T(_lang, "combat.penetration.weaponSearchTooltip");
        _countBox.ToolTip = UiLocalization.T(_lang, "combat.penetration.weaponCountTooltip");
        _shipSearch.ToolTip = UiLocalization.T(_lang, "combat.penetration.shipSearchTooltip");
        Title = UiLocalization.T(_lang, "combat.penetration.windowTitle");
        Width = 1400;
        Height = 820;
        MinWidth = 900;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Application.Current?.TryFindResource("BaseWindowStyle") is Style style) Style = style;
        if (Application.Current?.MainWindow?.Icon is { } icon) Icon = icon;

        var root = new Grid { Margin = new Thickness(14) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = BuildWeaponPanel();
        Grid.SetColumn(left, 0);
        root.Children.Add(left);

        var right = BuildShipPanel();
        Grid.SetColumn(right, 2);
        root.Children.Add(right);

        // Deux onglets : « Attaque » (mon arme contre tous les vaisseaux) et
        // « Défense » (mon vaisseau contre tous les attaquants).
        _tabs.Items.Add(new TabItem { Header = UiLocalization.T(_lang, "combat.penetration.attackTabHeader"), Content = root });
        _tabs.Items.Add(new TabItem { Header = UiLocalization.T(_lang, "combat.penetration.defenseTabHeader"), Content = new DefensePanel(_myShipsStore, _view, _lang) });
        _tabs.SelectedIndex = Math.Clamp(_view.Tab, 0, 1);
        _tabs.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource == _tabs) _view.Tab = _tabs.SelectedIndex;
        };
        Content = _tabs;

        _countBox.Text = Math.Clamp(_view.WeaponCount, 1, 99).ToString(CultureInfo.InvariantCulture);
        _countBox.TextChanged += (_, _) =>
        {
            if (_restoring) return;
            _view.WeaponCount = WeaponCount;
            RefreshShips();
        };
        FillFilters();
        _restoring = false;
        RefreshWeaponList();
        Closed += (_, _) => _view.Save();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    // ───────────────────────────── Colonne de gauche : l'arme ─────────────────────────────

    private UIElement BuildWeaponPanel()
    {
        var panel = Card();
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = UiLocalization.T(_lang, "combat.penetration.weaponPanelTitle"), FontSize = 18, FontWeight = FontWeights.Bold });
        var myShipHeader = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = true };
        var editShips = new Button { Content = UiLocalization.T(_lang, "combat.common.openMyShipsButton"), Padding = new Thickness(8, 2, 8, 2), FontSize = 12, ToolTip = UiLocalization.T(_lang, "combat.penetration.openMyShipsTooltip") };
        editShips.Click += (_, _) => OpenMyShips();
        DockPanel.SetDock(editShips, Dock.Right);
        myShipHeader.Children.Add(editShips);
        myShipHeader.Children.Add(Muted(UiLocalization.T(_lang, "combat.penetration.myShipHint"), 12, new Thickness(0, 0, 8, 0)));
        top.Children.Add(myShipHeader);
        top.Children.Add(_myShipCombo);
        var filters = new StackPanel { Orientation = Orientation.Horizontal };
        filters.Children.Add(_kindCombo);
        filters.Children.Add(_sizeCombo);
        top.Children.Add(filters);
        top.Children.Add(_weaponSearch);
        Grid.SetRow(top, 0);
        grid.Children.Add(top);

        _weaponList.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        _weaponList.SelectionChanged += (_, _) =>
        {
            if (_updatingWeapons) return;
            HighlightSelectedWeapon();
            if (_weaponList.SelectedItem is ListBoxItem { Tag: CombatWeapon w }) SelectWeapon(w);
        };
        var listBorder = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = _weaponList };
        listBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        Grid.SetRow(listBorder, 1);
        grid.Children.Add(listBorder);

        Grid.SetRow(_weaponInfo, 2);
        grid.Children.Add(_weaponInfo);

        _myShipCombo.SelectionChanged += (_, _) => RefreshWeaponList();
        _kindCombo.SelectionChanged += (_, _) => RefreshWeaponList();
        _sizeCombo.SelectionChanged += (_, _) => RefreshWeaponList();
        _weaponSearch.TextChanged += (_, _) => RefreshWeaponList();

        panel.Child = grid;
        return panel;
    }

    private void FillFilters()
    {
        FillMyShipCombo(null, _view.AttackShipKey);
        if (_view.Weapon is { } saved) _weapon = CombatDatabase.FindWeapon(saved);

        foreach (var (key, kind) in new[] { ("combat.kind.all", ""), ("combat.kind.guns", "gun"), ("combat.kind.missiles", "missile"), ("combat.kind.torpedoes", "torpedo") })
            _kindCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T(_lang, key), Tag = kind });
        _kindCombo.SelectedIndex = Math.Clamp(_view.WeaponKind, 0, _kindCombo.Items.Count - 1);

        _sizeCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T(_lang, "combat.size.all"), Tag = 0 });
        foreach (var size in CombatDatabase.Weapons.Select(w => w.Size ?? 0).Where(s => s > 0).Distinct().OrderBy(s => s))
            _sizeCombo.Items.Add(new ComboBoxItem { Content = string.Format(UiLocalization.T(_lang, "combat.size.format"), size), Tag = size });
        _sizeCombo.SelectedIndex = Math.Clamp(_view.WeaponSize, 0, _sizeCombo.Items.Count - 1);

        foreach (var key in new[] { "combat.show.all", "combat.show.penetrated", "combat.show.resisted" })
            _showCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T(_lang, key) });
        _showCombo.SelectedIndex = 0;
    }

    /// <summary>« Mon vaisseau » : mes vaisseaux équipés (⭐) puis tous les modèles avec leurs armes d'origine.</summary>
    private void FillMyShipCombo(string? selectLoadout, string? selectKey = null)
    {
        _updatingWeapons = true;
        _myShipCombo.Items.Clear();
        _myShipCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T(_lang, "combat.penetration.allWeapons"), Tag = null });
        ComboBoxItem? toSelect = null;
        foreach (var loadout in _myShipsStore.Load())
        {
            var item = new ComboBoxItem { Content = string.Format(UiLocalization.T(_lang, "combat.common.myShipLoadoutFormat"), loadout.Name, loadout.Ship), Tag = loadout };
            _myShipCombo.Items.Add(item);
            if (loadout.Name == selectLoadout) toSelect = item;
        }
        foreach (var ship in CombatDatabase.Ships.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
            _myShipCombo.Items.Add(new ComboBoxItem { Content = string.Format(UiLocalization.T(_lang, "combat.penetration.shipStockWeaponsFormat"), ship.Name), Tag = ship });
        if (toSelect is null && selectKey is not null)
            toSelect = _myShipCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => PenetrationViewState.KeyOf(i.Tag) == selectKey);
        _myShipCombo.SelectedItem = toSelect ?? _myShipCombo.Items[0];
        _updatingWeapons = false;
    }

    private void OpenMyShips()
    {
        var current = (_myShipCombo.SelectedItem as ComboBoxItem)?.Tag as MyShipLoadout;
        var window = new MyShipsWindow(_myShipsStore, current?.Name, _lang) { Owner = this };
        window.ShowDialog();
        FillMyShipCombo(window.Selected?.Name ?? current?.Name);
        RefreshWeaponList();
    }

    /// <summary>Armes du vaisseau choisi dans « Mon vaisseau », avec leur nombre (null = pas de vaisseau choisi).</summary>
    private IReadOnlyList<(CombatWeapon Weapon, int Count)>? MyShipWeapons()
    {
        switch ((_myShipCombo.SelectedItem as ComboBoxItem)?.Tag)
        {
            case MyShipLoadout loadout:
                return CombatDatabase.FindShip(loadout.Ship) is { } model
                    ? loadout.EquippedWeapons(model)
                    : Array.Empty<(CombatWeapon, int)>();
            case CombatShip ship:
                return new MyShipLoadout { Ship = ship.Name }.EquippedWeapons(ship) is { Count: > 0 } stock
                    ? stock
                    : CombatDatabase.StockWeaponsOf(ship).Select(w => (w, 0)).ToList();
            default:
                return null;
        }
    }

    private void RefreshWeaponList()
    {
        if (_restoring || _updatingWeapons || _kindCombo.SelectedItem is null || _sizeCombo.SelectedItem is null || _myShipCombo.SelectedItem is null) return;
        _view.AttackShipKey = PenetrationViewState.KeyOf((_myShipCombo.SelectedItem as ComboBoxItem)?.Tag);
        _view.WeaponKind = _kindCombo.SelectedIndex;
        _view.WeaponSize = _sizeCombo.SelectedIndex;
        IEnumerable<CombatWeapon> weapons = CombatDatabase.Weapons;

        var mine = MyShipWeapons();
        var counts = _weaponCounts;
        counts.Clear();
        if (mine is not null)
        {
            foreach (var (weapon, count) in mine) counts[weapon.Name] = count;
            weapons = mine.Select(m => m.Weapon);
        }
        else if (_kindCombo.SelectedItem is ComboBoxItem { Tag: string kind } && kind.Length > 0)
            weapons = weapons.Where(w => w.Kind == kind);

        if (_sizeCombo.SelectedItem is ComboBoxItem { Tag: int size } && size > 0)
            weapons = weapons.Where(w => w.Size == size);

        var query = _weaponSearch.Text.Trim();
        if (query.Length > 0)
            weapons = weapons.Where(w => Contains(w.Name, query) || Contains(w.ItemType, query) || Contains(w.Manufacturer, query));

        _updatingWeapons = true;
        _weaponList.Items.Clear();
        ListBoxItem? toSelect = null;
        foreach (var w in weapons.OrderBy(w => w.Size ?? 0).ThenBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var content = new StackPanel { Margin = new Thickness(8, 4, 8, 4) };
            var countText = counts.TryGetValue(w.Name, out var n) && n > 0 ? string.Format(UiLocalization.T(_lang, "combat.common.countPrefix"), n) : "";
            content.Children.Add(new TextBlock { Text = $"{countText}S{w.Size} · {w.Name}", FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            content.Children.Add(Muted($"{w.ItemType} · {DamageTypesText(w)}", 11, default));
            var item = new ListBoxItem { Content = content, Tag = w, Cursor = Cursors.Hand };
            _weaponList.Items.Add(item);
            if (_weapon is not null && w.Name == _weapon.Name) toSelect = item;
        }
        toSelect ??= _weaponList.Items.Count > 0 ? (ListBoxItem)_weaponList.Items[0] : null;
        _weaponList.SelectedItem = toSelect;
        _updatingWeapons = false;

        HighlightSelectedWeapon();
        toSelect?.BringIntoView();
        SelectWeapon(toSelect?.Tag as CombatWeapon);
    }

    /// <summary>Le style de l'appli n'affiche pas la sélection d'une liste : on colore l'arme choisie.</summary>
    private void HighlightSelectedWeapon()
    {
        foreach (ListBoxItem item in _weaponList.Items)
        {
            if (item.IsSelected) item.SetResourceReference(BackgroundProperty, "AccentDimBrush");
            else item.Background = Brushes.Transparent;
        }
    }

    private void SelectWeapon(CombatWeapon? weapon)
    {
        _weapon = weapon;
        if (weapon is not null)
        {
            _view.Weapon = weapon.Name;
            // « Mon vaisseau » : on reprend le nombre d'armes montées.
            if (_weaponCounts.TryGetValue(weapon.Name, out var n) && n > 0)
            {
                _restoring = true;
                _countBox.Text = n.ToString(CultureInfo.InvariantCulture);
                _view.WeaponCount = n;
                _restoring = false;
            }
        }
        FillWeaponInfo();
        RefreshShips();
    }

    private void FillWeaponInfo()
    {
        _weaponInfo.Children.Clear();
        var w = _weapon;
        if (w is null)
        {
            var message = (_myShipCombo.SelectedItem as ComboBoxItem)?.Tag switch
            {
                MyShipLoadout l when MyShipWeapons() is { Count: 0 } => string.Format(UiLocalization.T(_lang, "combat.penetration.noWeaponMounted"), l.Name),
                CombatShip ship when MyShipWeapons() is { Count: 0 } => string.Format(UiLocalization.T(_lang, "combat.penetration.noStockWeapon"), ship.Name),
                _ => UiLocalization.T(_lang, "combat.penetration.noWeaponMatchesFilters"),
            };
            _weaponInfo.Children.Add(Muted(message, 12, default));
            return;
        }

        var title = new TextBlock { Text = w.Name, FontSize = 16, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        _weaponInfo.Children.Add(title);
        _weaponInfo.Children.Add(Muted(string.Join(" · ", new[] { string.Format(UiLocalization.T(_lang, "combat.size.format"), w.Size), w.ItemType, w.Manufacturer }.Where(s => !string.IsNullOrWhiteSpace(s))), 12, new Thickness(0, 2, 0, 6)));

        var damage = string.Join(" + ", Kinds(w).Select(k => $"{Num(w.Alpha(k))} {WeaponPenetration.NameFor(k, _lang).ToLowerInvariant()}"));
        InfoLine(UiLocalization.T(_lang, "combat.penetration.damagePerProjectile"), w.Pellets > 1 ? string.Format(UiLocalization.T(_lang, "combat.penetration.pelletsFormat"), damage, w.Pellets) : damage);
        if (w.IsGun)
        {
            InfoLine(UiLocalization.T(_lang, "combat.penetration.damagePerShot"), Num(w.AlphaTotal));
            InfoLine(UiLocalization.T(_lang, "combat.penetration.rpm"), string.Format(UiLocalization.T(_lang, "combat.penetration.rpmFormat"), Num(w.Rpm, 0)));
            InfoLine(UiLocalization.T(_lang, "combat.penetration.dps"), Num(w.Dps, 0));
        }
        InfoLine(UiLocalization.T(_lang, "combat.penetration.projectileSpeed"), string.Format(UiLocalization.T(_lang, "combat.penetration.speedFormat"), Num(w.Speed, 0)));
        if (w.Range > 0) InfoLine(UiLocalization.T(_lang, "combat.penetration.range"), string.Format(UiLocalization.T(_lang, "combat.penetration.rangeFormat"), Num(w.Range, 0)));

        var countRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        countRow.Children.Add(Muted(w.IsGun ? UiLocalization.T(_lang, "combat.penetration.gunsCountLabel") : UiLocalization.T(_lang, "combat.penetration.missilesCountLabel"), 12, new Thickness(0, 3, 8, 0)));
        if (_countBox.Parent is Panel old) old.Children.Remove(_countBox);
        countRow.Children.Add(_countBox);
        _weaponInfo.Children.Add(countRow);
    }

    private int WeaponCount => int.TryParse(_countBox.Text.Trim(), out var n) ? Math.Clamp(n, 1, 99) : 1;

    private void InfoLine(string label, string value)
    {
        var line = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = Muted(label, 12, default);
        var v = new TextBlock { Text = value, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(v, 1);
        line.Children.Add(l);
        line.Children.Add(v);
        _weaponInfo.Children.Add(line);
    }

    // ───────────────────────────── Colonne de droite : les vaisseaux ─────────────────────────────

    private UIElement BuildShipPanel()
    {
        var panel = Card();
        var grid = new Grid();
        for (var i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new DockPanel();
        top.Children.Add(new TextBlock { Text = UiLocalization.T(_lang, "combat.penetration.shipsPanelTitle"), FontSize = 18, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        tools.Children.Add(Muted("🔍", 13, new Thickness(0, 0, 6, 0)));
        tools.Children.Add(_shipSearch);
        tools.Children.Add(_showCombo);
        DockPanel.SetDock(tools, Dock.Right);
        top.Children.Insert(0, tools);
        Grid.SetRow(top, 0);
        grid.Children.Add(top);

        Grid.SetRow(_summary, 1);
        grid.Children.Add(_summary);

        BuildHeader();
        Grid.SetRow(_header, 2);
        grid.Children.Add(_header);

        var rowsScroll = new ScrollViewer
        {
            Content = _rows,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Grid.SetRow(rowsScroll, 4);
        grid.Children.Add(rowsScroll);

        var help = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        help.Children.Add(Legend.Bar(
            (PassBrush, UiLocalization.T(_lang, "combat.penetration.legendDamage")),
            (BlockBrush, UiLocalization.T(_lang, "combat.penetration.legendRicochet")),
            (NeutralBrush, UiLocalization.T(_lang, "combat.penetration.legendDistortion"))));
        help.Children.Add(Muted(
            string.Format(UiLocalization.T(_lang, "combat.penetration.helpText"), CombatDatabase.DataVersionLabelFor(_lang)),
            11, new Thickness(0, 4, 0, 0)));
        Grid.SetRow(help, 5);
        grid.Children.Add(help);

        _shipSearch.TextChanged += (_, _) => RefreshShips();
        _showCombo.SelectionChanged += (_, _) => RefreshShips();

        panel.Child = grid;
        return panel;
    }

    private void BuildHeader()
    {
        _header.Children.Clear();
        _header.ColumnDefinitions.Clear();
        AddColumns(_header);
        var titles = new (string Text, SortColumn Column, string Tip)[]
        {
            (UiLocalization.T(_lang, "combat.penetration.colName"), SortColumn.Name, UiLocalization.T(_lang, "combat.penetration.colNameTooltip")),
            (UiLocalization.T(_lang, "combat.penetration.colSize"), SortColumn.Size, UiLocalization.T(_lang, "combat.penetration.colSizeTooltip")),
            (UiLocalization.T(_lang, "combat.penetration.colDeflection"), SortColumn.Deflection, UiLocalization.T(_lang, "combat.penetration.colDeflectionTooltip")),
            (UiLocalization.T(_lang, "combat.penetration.colArmor"), SortColumn.Armor, UiLocalization.T(_lang, "combat.penetration.colArmorTooltip")),
            (UiLocalization.T(_lang, "combat.penetration.colShield"), SortColumn.Shield, UiLocalization.T(_lang, "combat.penetration.colShieldTooltip")),
            (UiLocalization.T(_lang, "combat.penetration.colShieldUp"), SortColumn.ShieldUp, UiLocalization.T(_lang, "combat.penetration.colShieldUpTooltip")),
            (UiLocalization.T(_lang, "combat.penetration.colShieldDown"), SortColumn.ShieldDown, UiLocalization.T(_lang, "combat.penetration.colShieldDownTooltip")),
            (UiLocalization.T(_lang, "combat.penetration.colDestroy"), SortColumn.Destroy, UiLocalization.T(_lang, "combat.penetration.colDestroyTooltip")),
        };
        for (var i = 0; i < titles.Length; i++)
        {
            var (text, column, tip) = titles[i];
            var arrow = _sort == column ? (_sortDescending ? " ▼" : " ▲") : "";
            var label = new TextBlock
            {
                Text = text + arrow,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Cursor = Cursors.Hand,
                ToolTip = tip,
                Margin = new Thickness(8, 0, 4, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, _sort == column ? "AccentBrush" : "MutedBrush");
            label.MouseLeftButtonUp += (_, _) =>
            {
                if (_sort == column) _sortDescending = !_sortDescending;
                else
                {
                    _sort = column;
                    _sortDescending = column is not SortColumn.Name;
                }
                BuildHeader();
                RefreshShips();
            };
            Grid.SetColumn(label, i);
            _header.Children.Add(label);
        }
    }

    private static void AddColumns(Grid grid)
    {
        foreach (var width in ColumnWidths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width <= 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
    }

    private void RefreshShips()
    {
        _rows.Children.Clear();
        var weapon = _weapon;
        if (weapon is null)
        {
            _summary.Text = UiLocalization.T(_lang, "combat.penetration.chooseWeaponFirst");
            return;
        }

        var results = CombatDatabase.Ships.Select(s => WeaponPenetration.Evaluate(weapon, s)).ToList();
        var pierced = results.Count(r => r.ArmorPenetrated);
        var piercedWithShield = results.Count(r => r.ShieldAndArmorPenetrated);
        _summary.Text = string.Format(UiLocalization.T(_lang, "combat.penetration.summaryFormat"), weapon.Name, pierced, results.Count, piercedWithShield);

        var query = _shipSearch.Text.Trim();
        IEnumerable<PenetrationResult> shown = results;
        if (query.Length > 0) shown = shown.Where(r => Contains(r.Ship.Name, query) || Contains(r.Ship.FullName, query));
        shown = _showCombo.SelectedIndex switch
        {
            1 => shown.Where(r => r.ArmorPenetrated),
            2 => shown.Where(r => !r.ArmorPenetrated),
            _ => shown,
        };
        shown = Sort(shown);

        var index = 0;
        foreach (var r in shown)
            _rows.Children.Add(BuildRow(r, index++));
        if (index == 0) _rows.Children.Add(Muted(UiLocalization.T(_lang, "combat.penetration.noShipMatches"), 12, new Thickness(8)));
    }

    private IEnumerable<PenetrationResult> Sort(IEnumerable<PenetrationResult> results)
    {
        Func<PenetrationResult, double> key = _sort switch
        {
            SortColumn.Size => r => r.Ship.Size ?? 0,
            SortColumn.Deflection => r => r.Checks.Count == 0 ? 0 : r.Checks.Max(c => c.Deflection),
            SortColumn.Shield => r => r.Ship.ShieldHp,
            SortColumn.ShieldUp => r => (r.ShieldAndArmorPenetrated ? 2 : r.LeaksThroughShield ? 1 : 0) + Math.Min(r.ArmorMargin, 1000) / 10000,
            SortColumn.ShieldDown => r => Math.Min(r.ArmorMargin, 1000),
            SortColumn.Destroy => r => DestroyKey(r),
            _ => r => r.Ship.ArmorHp,
        };
        if (_sort == SortColumn.Name)
            return _sortDescending
                ? results.OrderByDescending(r => r.Ship.Name, StringComparer.CurrentCultureIgnoreCase)
                : results.OrderBy(r => r.Ship.Name, StringComparer.CurrentCultureIgnoreCase);
        return _sortDescending
            ? results.OrderByDescending(key).ThenBy(r => r.Ship.Name, StringComparer.CurrentCultureIgnoreCase)
            : results.OrderBy(key).ThenBy(r => r.Ship.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    private UIElement BuildRow(PenetrationResult r, int index)
    {
        var row = new Grid { MinHeight = 26 };
        AddColumns(row);

        var border = new Border { Child = row, Padding = new Thickness(0, 2, 0, 2), ToolTip = r.Ship.FullName + (r.Ship.Manufacturer is { } m ? " — " + m : "") };
        if (index % 2 == 1) border.SetResourceReference(Border.BackgroundProperty, "PanelAltBrush50");

        AddCell(row, 0, r.Ship.Name, null, bold: true);
        AddCell(row, 1, r.Ship.Size is { } size and > 0 ? $"S{size}" : "—", null);
        AddCell(row, 2, DeflectionText(r), null);
        AddCell(row, 3, Num(r.Ship.ArmorHp, 0), null);
        AddCell(row, 4, Num(r.Ship.ShieldHp, 0), null);

        var (upText, upBrush) = ShieldUpVerdict(r);
        AddCell(row, 5, upText, upBrush);
        var (downText, downBrush) = ShieldDownVerdict(r);
        AddCell(row, 6, downText, downBrush);
        var (destroyText, destroyBrush) = DestroyText(r);
        AddCell(row, 7, destroyText, destroyBrush);
        return border;
    }

    private static void AddCell(Grid row, int column, string text, Brush? background, bool bold = false)
    {
        var cell = new Border
        {
            Background = background ?? Brushes.Transparent,
            CornerRadius = new CornerRadius(3),
            Margin = new Thickness(2, 0, 2, 0),
            Padding = new Thickness(6, 2, 6, 2),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = text.Length > 14 ? text : null,
            },
        };
        Grid.SetColumn(cell, column);
        row.Children.Add(cell);
    }

    /// <summary>Ce que fait le nombre d'armes choisi à ce vaisseau (boucliers d'origine).</summary>
    private AttackOnMe Attack(PenetrationResult r) =>
        DefenseCalculator.Evaluate(DefenseCalculator.Profile(r.Ship), "", null, new[] { (r.Weapon, WeaponCount) });

    private double DestroyKey(PenetrationResult r)
    {
        var a = Attack(r);
        if (r.Weapon.IsGun) return double.IsInfinity(a.SecondsToDestroy) ? 1e9 : a.SecondsToDestroy;
        return a.MissileShareOfHull > 0 ? 1e6 / (1 + a.MissileShareOfHull) : 1e9;
    }

    private (string, Brush?) DestroyText(PenetrationResult r)
    {
        var a = Attack(r);
        if (!r.Weapon.IsGun)
        {
            if (a.MissileHullDamage <= 0) return ("—", null);
            return a.MissileShareOfHull >= 1 ? (UiLocalization.T(_lang, "combat.penetration.destroyedLabel"), PassBrush) : (string.Format(UiLocalization.T(_lang, "combat.penetration.hullPercentFormat"), Num(a.MissileShareOfHull * 100, a.MissileShareOfHull < 0.1 ? 1 : 0)), null);
        }
        var seconds = a.SecondsToDestroy;
        return double.IsInfinity(seconds) ? (UiLocalization.T(_lang, "combat.penetration.never"), null) : (Duration(seconds), PassBrush);
    }

    private string Duration(double seconds)
    {
        if (seconds > 3600 * 10) return UiLocalization.T(_lang, "combat.penetration.never");
        if (seconds < 60) return string.Format(UiLocalization.T(_lang, "combat.penetration.secondsFormat"), Num(seconds, seconds < 10 ? 1 : 0));
        if (seconds < 3600) return string.Format(UiLocalization.T(_lang, "combat.penetration.minutesFormat"), (int)(seconds / 60), $"{(int)(seconds % 60):00}");
        return string.Format(UiLocalization.T(_lang, "combat.penetration.hoursFormat"), (int)(seconds / 3600), $"{(int)(seconds % 3600 / 60):00}");
    }

    private string DeflectionText(PenetrationResult r)
    {
        if (r.Checks.Count == 0) return "—";
        if (r.Checks.Count == 1) return Num(r.Checks[0].Deflection, 0);
        return string.Join(" / ", r.Checks.Select(c => $"{ShortKind(c.Kind)} {Num(c.Deflection, 0)}"));
    }

    private (string, Brush) ShieldUpVerdict(PenetrationResult r)
    {
        if (r.IsDistortionOnly) return (UiLocalization.T(_lang, "combat.penetration.shieldUpAbsorbed"), BlockBrush);
        if (!r.LeaksThroughShield) return (UiLocalization.T(_lang, "combat.penetration.shieldUpAbsorbed"), BlockBrush);
        var best = r.Checks.Where(c => c.AlphaThroughShield > 0).MaxBy(c => c.Deflection <= 0 ? double.MaxValue : c.AlphaThroughShield / c.Deflection)!;
        var leak = Num(best.AlphaThroughShield, 0);
        return r.ShieldAndArmorPenetrated
            ? (string.Format(UiLocalization.T(_lang, "combat.penetration.shieldUpPass"), leak, Num(best.Deflection, 0)), PassBrush)
            : (string.Format(UiLocalization.T(_lang, "combat.penetration.shieldUpRicochet"), leak, Num(best.Deflection, 0)), BlockBrush);
    }

    private (string, Brush) ShieldDownVerdict(PenetrationResult r)
    {
        if (r.Checks.Count == 0) return ("—", NeutralBrush);
        if (r.IsDistortionOnly) return (UiLocalization.T(_lang, "combat.penetration.shieldDownDistortion"), NeutralBrush);
        var margin = r.ArmorMargin;
        if (r.ArmorPenetrated)
            return (double.IsPositiveInfinity(margin) ? UiLocalization.T(_lang, "combat.penetration.shieldDownPassNoThreshold") : string.Format(UiLocalization.T(_lang, "combat.penetration.shieldDownPassMargin"), Num(margin)), PassBrush);
        return (string.Format(UiLocalization.T(_lang, "combat.penetration.shieldDownRicochet"), Num(margin)), BlockBrush);
    }

    // ───────────────────────────── Petits utilitaires ─────────────────────────────

    private static IEnumerable<DamageKind> Kinds(CombatWeapon w) =>
        new[] { DamageKind.Physical, DamageKind.Energy, DamageKind.Distortion }.Where(k => w.Alpha(k) > 0);

    private string DamageTypesText(CombatWeapon w)
    {
        var kinds = Kinds(w).Select(k => WeaponPenetration.NameFor(k, _lang)).ToList();
        return kinds.Count == 0 ? "?" : string.Join(" + ", kinds);
    }

    private string ShortKind(DamageKind kind) => kind switch
    {
        DamageKind.Physical => UiLocalization.T(_lang, "combat.penetration.shortKind.physical"),
        DamageKind.Energy => UiLocalization.T(_lang, "combat.penetration.shortKind.energy"),
        DamageKind.Distortion => UiLocalization.T(_lang, "combat.penetration.shortKind.distortion"),
        _ => "?",
    };

    private static string Num(double value, int decimals = 1)
    {
        if (double.IsInfinity(value)) return "∞";
        var rounded = Math.Round(value, decimals);
        return rounded == Math.Floor(rounded) ? rounded.ToString("N0", Fr) : rounded.ToString("N" + decimals, Fr);
    }

    private static bool Contains(string? text, string query) =>
        text is not null && text.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    private static Border Card()
    {
        var card = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 12, 14, 12) };
        card.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return card;
    }

    private static TextBlock Muted(string text, double size, Thickness margin)
    {
        var block = new TextBlock { Text = text, FontSize = size, Margin = margin, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return block;
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
