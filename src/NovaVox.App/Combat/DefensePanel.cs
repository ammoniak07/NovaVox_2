using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NovaVox.Core.Combat;
using NovaVox.Core.Localization;

namespace NovaVox.App.Combat;

/// <summary>
/// Onglet « 🛡️ Défense » : on choisit son vaisseau et ses générateurs de
/// bouclier, et le tableau liste tous les vaisseaux du jeu (armes d'origine,
/// « pilote seul » ou équipage complet) et mes vaisseaux ⭐ avec ce qu'ils
/// font. Colonnes essentielles par défaut, « Détails » pour tout voir ; un
/// clic sur une ligne explique arme par arme. Calcul : <see cref="DefenseCalculator"/>.
/// </summary>
public sealed class DefensePanel : Grid
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly Brush DangerBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0x4D, 0x5E)));
    private static readonly Brush WarnBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xB0, 0x20)));
    private static readonly Brush NeutralBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x90, 0xA0, 0xB8)));
    private static readonly Brush SafeBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x50, 0x35, 0xE0, 0xA1)));

    private enum SortColumn { Name, Size, ShieldDps, ShieldTime, HullDps, ArmorTime, DestroyTime, Leak, Missiles, Verdict }

    /// <summary>Colonnes du tableau ; Detail = visible seulement avec « Détails ».</summary>
    private sealed record Column(string Title, SortColumn Sort, string Tip, double Width, bool Detail);

    private Column[] BuildAllColumns() => new Column[]
    {
        new(UiLocalization.T(_lang, "combat.defense.colAttacker"), SortColumn.Name, UiLocalization.T(_lang, "combat.defense.colAttackerTooltip"), 0, false),
        new(UiLocalization.T(_lang, "combat.penetration.colSize"), SortColumn.Size, UiLocalization.T(_lang, "combat.defense.colSizeTooltip"), 46, false),
        new(UiLocalization.T(_lang, "combat.defense.colShieldDps"), SortColumn.ShieldDps, UiLocalization.T(_lang, "combat.defense.colShieldDpsTooltip"), 90, true),
        new(UiLocalization.T(_lang, "combat.defense.colShieldTime"), SortColumn.ShieldTime, UiLocalization.T(_lang, "combat.defense.colShieldTimeTooltip"), 100, false),
        new(UiLocalization.T(_lang, "combat.defense.colHullDps"), SortColumn.HullDps, UiLocalization.T(_lang, "combat.defense.colHullDpsTooltip"), 85, true),
        new(UiLocalization.T(_lang, "combat.defense.colArmorTime"), SortColumn.ArmorTime, UiLocalization.T(_lang, "combat.defense.colArmorTimeTooltip"), 95, true),
        new(UiLocalization.T(_lang, "combat.penetration.colDestroy"), SortColumn.DestroyTime, UiLocalization.T(_lang, "combat.defense.colDestroyTimeTooltip"), 95, false),
        new(UiLocalization.T(_lang, "combat.penetration.colShieldUp"), SortColumn.Leak, UiLocalization.T(_lang, "combat.defense.colLeakTooltip"), 105, false),
        new(UiLocalization.T(_lang, "combat.defense.colMissiles"), SortColumn.Missiles, UiLocalization.T(_lang, "combat.defense.colMissilesTooltip"), 90, true),
        new(UiLocalization.T(_lang, "combat.defense.colVerdict"), SortColumn.Verdict, UiLocalization.T(_lang, "combat.defense.colVerdictTooltip"), 230, false),
    };

    private readonly MyShipsStore _store;
    private readonly PenetrationViewState _view;
    private readonly string _lang;
    private readonly Column[] _allColumns;
    private readonly ComboBox _shipCombo = new() { Margin = new Thickness(0, 4, 0, 10) };
    private readonly StackPanel _shieldRows = new();
    private readonly StackPanel _summaryLeft = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBox _search = new() { Width = 180 };
    private readonly ComboBox _showCombo = new() { Width = 250, Margin = new Thickness(10, 0, 0, 0) };
    private readonly ComboBox _sizeCombo = new() { Width = 170 };
    private readonly CheckBox _pilotOnly = new()
    {
        Margin = new Thickness(0, 0, 16, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly CheckBox _details = new() { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _summary = new() { FontSize = 13, Margin = new Thickness(0, 8, 0, 6), TextWrapping = TextWrapping.Wrap };
    private readonly Grid _header = new() { Margin = new Thickness(0, 0, 14, 4) };
    private readonly StackPanel _rows = new();
    private readonly Border _detailBox = new() { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 8, 0, 0), MaxHeight = 190 };
    private readonly StackPanel _detail = new();

    /// <summary>Choix de boucliers en cours (copie de travail : enregistrée seulement pour un vaisseau ⭐).</summary>
    private MyShipLoadout? _working;
    private MyShipLoadout? _saved;
    private CombatShip? _ship;
    private string? _selectedAttacker;
    private SortColumn _sort = SortColumn.Verdict;
    private bool _sortDescending;
    private bool _loading = true;

    public DefensePanel(MyShipsStore store, PenetrationViewState view, string? lang = null)
    {
        _store = store;
        _view = view;
        _lang = lang ?? UiLocalization.DefaultLanguage;
        _allColumns = BuildAllColumns();
        _search.ToolTip = UiLocalization.T(_lang, "combat.defense.searchTooltip");
        _pilotOnly.Content = UiLocalization.T(_lang, "combat.defense.pilotOnly.label");
        _pilotOnly.ToolTip = UiLocalization.T(_lang, "combat.defense.pilotOnly.tooltip");
        _details.Content = UiLocalization.T(_lang, "combat.defense.details.label");
        _details.ToolTip = UiLocalization.T(_lang, "combat.defense.details.tooltip");
        Margin = new Thickness(14);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = BuildLeft();
        SetColumn(left, 0);
        Children.Add(left);
        var right = BuildRight();
        SetColumn(right, 2);
        Children.Add(right);

        foreach (var key in new[] { "combat.defense.show.all", "combat.defense.show.penetrated", "combat.defense.show.resisted" })
            _showCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T(_lang, key) });
        _showCombo.SelectedIndex = 0;
        foreach (var key in new[] { "combat.defense.size.all", "combat.defense.size.small", "combat.defense.size.medium", "combat.defense.size.large", "combat.defense.size.capital" })
            _sizeCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T(_lang, key) });
        _sizeCombo.SelectedIndex = Math.Clamp(_view.AttackerSize, 0, _sizeCombo.Items.Count - 1);
        _pilotOnly.IsChecked = _view.PilotOnly;
        _details.IsChecked = _view.ShowDetails;
        BuildHeader();
        _loading = false;
        FillShipCombo(null, _view.DefenseShipKey);
    }

    private bool ShowDetails => _details.IsChecked == true;

    private IReadOnlyList<Column> VisibleColumns => _allColumns.Where(c => !c.Detail || ShowDetails).ToList();

    // ───────────────────────────── Mon vaisseau ─────────────────────────────

    private UIElement BuildLeft()
    {
        var card = Ui.Card();
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = UiLocalization.T(_lang, "combat.defense.panelTitle"), FontSize = 18, FontWeight = FontWeights.Bold });

        var header = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var edit = new Button { Content = UiLocalization.T(_lang, "combat.common.openMyShipsButton"), Padding = new Thickness(8, 2, 8, 2), FontSize = 12, ToolTip = UiLocalization.T(_lang, "combat.defense.openMyShipsTooltip") };
        edit.Click += (_, _) => OpenMyShips();
        DockPanel.SetDock(edit, Dock.Right);
        header.Children.Add(edit);
        header.Children.Add(Ui.Muted(UiLocalization.T(_lang, "combat.defense.shipToDefendHint"), 12, new Thickness(0, 0, 8, 0)));
        stack.Children.Add(header);
        stack.Children.Add(_shipCombo);

        stack.Children.Add(Ui.Section(UiLocalization.T(_lang, "combat.defense.shieldGeneratorsSection")));
        stack.Children.Add(_shieldRows);
        stack.Children.Add(_summaryLeft);

        _shipCombo.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            SelectShip((_shipCombo.SelectedItem as ComboBoxItem)?.Tag);
        };

        card.Child = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        return card;
    }

    private void FillShipCombo(string? selectLoadout, string? selectKey = null)
    {
        _loading = true;
        _shipCombo.Items.Clear();
        ComboBoxItem? toSelect = null;
        foreach (var loadout in _store.Load())
        {
            var item = new ComboBoxItem { Content = string.Format(UiLocalization.T(_lang, "combat.common.myShipLoadoutFormat"), loadout.Name, loadout.Ship), Tag = loadout };
            _shipCombo.Items.Add(item);
            if (loadout.Name == selectLoadout) toSelect = item;
        }
        foreach (var ship in CombatDatabase.Ships.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
            _shipCombo.Items.Add(new ComboBoxItem { Content = ship.Name + UiLocalization.T(_lang, "combat.common.stockSuffix"), Tag = ship });
        if (toSelect is null && selectKey is not null)
            toSelect = _shipCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => PenetrationViewState.KeyOf(i.Tag) == selectKey);
        toSelect ??= _shipCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is CombatShip { Name: "Cutlass Black" })
                     ?? _shipCombo.Items.OfType<ComboBoxItem>().FirstOrDefault();
        _shipCombo.SelectedItem = toSelect;
        _loading = false;
        SelectShip(toSelect?.Tag);
    }

    private void OpenMyShips()
    {
        var window = new MyShipsWindow(_store, _saved?.Name, _lang) { Owner = Window.GetWindow(this) };
        window.ShowDialog();
        FillShipCombo(window.Selected?.Name ?? _saved?.Name);
    }

    private void SelectShip(object? tag)
    {
        switch (tag)
        {
            case MyShipLoadout loadout:
                _saved = loadout;
                _ship = CombatDatabase.FindShip(loadout.Ship);
                _working = loadout;
                break;
            case CombatShip ship:
                _saved = null;
                _ship = ship;
                _working = new MyShipLoadout { Name = ship.Name, Ship = ship.Name };
                break;
            default:
                _saved = null;
                _ship = null;
                _working = null;
                break;
        }
        _view.DefenseShipKey = PenetrationViewState.KeyOf(tag);
        BuildShieldRows();
        Refresh();
    }

    private void BuildShieldRows()
    {
        _shieldRows.Children.Clear();
        if (_ship is null || _working is null) return;
        var mounts = _ship.MountList.Where(m => m.IsShield).ToList();
        if (mounts.Count == 0)
        {
            _shieldRows.Children.Add(Ui.Muted(UiLocalization.T(_lang, "combat.defense.noKnownShieldMount"), 12, default));
            return;
        }
        foreach (var mount in mounts)
        {
            var combo = new ComboBox { Margin = new Thickness(0, 2, 0, 6), IsEnabled = mount.Editable };
            combo.Items.Add(new ComboBoxItem { Content = UiLocalization.T(_lang, "combat.myships.empty"), Tag = "" });
            foreach (var shield in CombatDatabase.ShieldsFor(mount))
            {
                var stock = string.Equals(shield.Name, mount.Stock, StringComparison.OrdinalIgnoreCase) ? UiLocalization.T(_lang, "combat.common.stockSuffix") : "";
                var grade = string.Join(" ", new[] { shield.Class, shield.Grade }.Where(s => !string.IsNullOrWhiteSpace(s)));
                var shieldHp = string.Format(UiLocalization.T(_lang, "combat.defense.hpFormat"), Num(shield.Hp, 0));
                combo.Items.Add(new ComboBoxItem
                {
                    Content = $"S{shield.Size} · {shield.Name} — {shieldHp}{(grade.Length > 0 ? " · " + grade : "")}{stock}",
                    Tag = shield.Name,
                });
            }
            var current = _working.WeaponOn(mount) ?? "";
            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => string.Equals((string)i.Tag, current, StringComparison.OrdinalIgnoreCase))
                                 ?? combo.Items[0];
            combo.SelectionChanged += (_, _) =>
            {
                if (_working is null || combo.SelectedItem is not ComboBoxItem { Tag: string name }) return;
                if (string.Equals(name, mount.Stock ?? "", StringComparison.OrdinalIgnoreCase)) _working.Weapons.Remove(mount.Id);
                else _working.Weapons[mount.Id] = name;
                if (_saved is not null) SaveLoadout();
                Refresh();
            };
            _shieldRows.Children.Add(Ui.Muted($"{mount.LabelFor(_lang)} (S{mount.MaxSize})", 12, new Thickness(0, 4, 0, 0)));
            _shieldRows.Children.Add(combo);
        }
        if (_saved is null)
            _shieldRows.Children.Add(Ui.Muted(UiLocalization.T(_lang, "combat.defense.createShipToKeepChoices"), 11, new Thickness(0, 2, 0, 0)));
    }

    private void SaveLoadout()
    {
        if (_saved is null) return;
        var all = _store.Load();
        var index = all.FindIndex(l => l.Name == _saved.Name);
        if (index < 0) return;
        all[index] = _saved;
        try
        {
            _store.Save(all);
        }
        catch
        {
            // Enregistrement impossible (disque) : les choix restent appliqués à l'écran.
        }
    }

    private void FillLeftSummary(DefenseProfile profile)
    {
        _summaryLeft.Children.Clear();
        var ship = profile.Ship;
        _summaryLeft.Children.Add(Ui.Section(UiLocalization.T(_lang, "combat.defense.myDefenseSection")));
        Line(UiLocalization.T(_lang, "combat.defense.armorDeflection"), string.Format(UiLocalization.T(_lang, "combat.defense.armorDeflectionFormat"), Num(ship.DeflectionOf(DamageKind.Physical), 1), Num(ship.DeflectionOf(DamageKind.Energy), 1), Num(ship.DeflectionOf(DamageKind.Distortion), 1)));
        Line(UiLocalization.T(_lang, "combat.defense.armor"), string.Format(UiLocalization.T(_lang, "combat.defense.hpFormat"), Num(ship.ArmorHp, 0)));
        Line(UiLocalization.T(_lang, "combat.defense.hull"), ship.HullHp > 0 ? string.Format(UiLocalization.T(_lang, "combat.defense.hullFormat"), Num(ship.HullHp, 0)) : "?");
        var activeText = profile.Mounted.Count > profile.Active.Count ? string.Format(UiLocalization.T(_lang, "combat.defense.activeGeneratorsFormat"), profile.Active.Count, profile.Mounted.Count) : "";
        Line(UiLocalization.T(_lang, "combat.defense.shield"), string.Format(UiLocalization.T(_lang, "combat.defense.hpFormat"), Num(profile.ShieldHp, 0)) + activeText);
        Line(UiLocalization.T(_lang, "combat.defense.regen"), string.Format(UiLocalization.T(_lang, "combat.defense.regenFormat"), Num(profile.ShieldRegen, 0)));
        if (profile.Active.Count > 0)
        {
            Line(UiLocalization.T(_lang, "combat.defense.hitRecovery"), string.Format(UiLocalization.T(_lang, "combat.penetration.secondsFormat"), Num(profile.Active.Max(s => s.DamagedDelay), 1)));
            Line(UiLocalization.T(_lang, "combat.defense.downedRecovery"), string.Format(UiLocalization.T(_lang, "combat.penetration.secondsFormat"), Num(profile.Active.Max(s => s.DownedDelay), 1)));
        }
        _summaryLeft.Children.Add(Ui.Muted(UiLocalization.T(_lang, "combat.defense.shieldExplanation"), 11, new Thickness(0, 8, 0, 0)));
    }

    private void Line(string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(Ui.Muted(label, 12, default));
        var v = new TextBlock { Text = value, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        SetColumn(v, 1);
        grid.Children.Add(v);
        _summaryLeft.Children.Add(grid);
    }

    // ───────────────────────────── Les attaquants ─────────────────────────────

    private UIElement BuildRight()
    {
        var card = Ui.Card();
        var grid = new Grid();
        for (var i = 0; i < 5; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new DockPanel();
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        tools.Children.Add(Ui.Muted("🔍", 13, new Thickness(0, 0, 6, 0)));
        tools.Children.Add(_search);
        tools.Children.Add(_showCombo);
        DockPanel.SetDock(tools, Dock.Right);
        top.Children.Add(tools);
        top.Children.Add(new TextBlock { Text = UiLocalization.T(_lang, "combat.defense.rightPanelTitle"), FontSize = 18, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        grid.Children.Add(top);

        var options = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        options.Children.Add(_pilotOnly);
        options.Children.Add(Ui.Muted(UiLocalization.T(_lang, "combat.defense.attackersLabel"), 12, new Thickness(0, 4, 6, 0)));
        options.Children.Add(_sizeCombo);
        options.Children.Add(_details);
        SetRow(options, 1);
        grid.Children.Add(options);

        SetRow(_summary, 2);
        grid.Children.Add(_summary);

        var legend = Legend.Bar(
            (DangerBrush, UiLocalization.T(_lang, "combat.defense.legendGunsPierce")),
            (WarnBrush, UiLocalization.T(_lang, "combat.defense.legendHitsShieldUp")),
            (NeutralBrush, UiLocalization.T(_lang, "combat.defense.legendMissilesOrDistortion")),
            (SafeBrush, UiLocalization.T(_lang, "combat.defense.legendRicochets")));
        if (legend is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 0, 6);
        SetRow(legend, 3);
        grid.Children.Add(legend);

        SetRow(_header, 4);
        grid.Children.Add(_header);

        var scroll = new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SetRow(scroll, 5);
        grid.Children.Add(scroll);

        _detailBox.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        _detailBox.SetResourceReference(Border.BackgroundProperty, "PanelAltBrush50");
        _detailBox.Child = new ScrollViewer { Content = _detail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SetRow(_detailBox, 6);
        grid.Children.Add(_detailBox);

        var help = Ui.Muted(
            string.Format(UiLocalization.T(_lang, "combat.defense.helpText"), CombatDatabase.DataVersionLabelFor(_lang)),
            11, new Thickness(0, 6, 0, 0));
        SetRow(help, 7);
        grid.Children.Add(help);

        _search.TextChanged += (_, _) => Refresh();
        _showCombo.SelectionChanged += (_, _) => Refresh();
        _sizeCombo.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            _view.AttackerSize = _sizeCombo.SelectedIndex;
            Refresh();
        };
        _pilotOnly.Click += (_, _) =>
        {
            _view.PilotOnly = _pilotOnly.IsChecked == true;
            Refresh();
        };
        _details.Click += (_, _) =>
        {
            _view.ShowDetails = ShowDetails;
            BuildHeader();
            Refresh();
        };

        card.Child = grid;
        return card;
    }

    private void BuildHeader()
    {
        _header.Children.Clear();
        _header.ColumnDefinitions.Clear();
        var columns = VisibleColumns;
        AddColumns(_header, columns);
        for (var i = 0; i < columns.Count; i++)
        {
            var column = columns[i];
            var arrow = _sort == column.Sort ? (_sortDescending ? " ▼" : " ▲") : "";
            var label = new TextBlock
            {
                Text = column.Title + arrow,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Cursor = Cursors.Hand,
                ToolTip = column.Tip,
                Margin = new Thickness(8, 0, 4, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, _sort == column.Sort ? "AccentBrush" : "MutedBrush");
            label.MouseLeftButtonUp += (_, _) =>
            {
                if (_sort == column.Sort) _sortDescending = !_sortDescending;
                else
                {
                    _sort = column.Sort;
                    _sortDescending = column.Sort is SortColumn.ShieldDps or SortColumn.HullDps or SortColumn.Leak or SortColumn.Missiles or SortColumn.Size;
                }
                BuildHeader();
                Refresh();
            };
            SetColumn(label, i);
            _header.Children.Add(label);
        }
    }

    private static void AddColumns(Grid grid, IReadOnlyList<Column> columns)
    {
        foreach (var column in columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = column.Width <= 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(column.Width), MinWidth = column.Width <= 0 ? 120 : 0 });
    }

    private bool SizeMatches(CombatShip? ship)
    {
        var size = ship?.Size ?? 0;
        return _sizeCombo.SelectedIndex switch
        {
            1 => size is >= 1 and <= 2,
            2 => size == 3,
            3 => size is >= 4 and <= 5,
            4 => size >= 6,
            _ => true,
        };
    }

    private void Refresh()
    {
        if (_loading) return;
        _rows.Children.Clear();
        if (_ship is null || _working is null)
        {
            _summary.Text = UiLocalization.T(_lang, "combat.defense.chooseShipFirst");
            _summaryLeft.Children.Clear();
            ShowDetail(null);
            return;
        }

        var pilotOnly = _pilotOnly.IsChecked == true;
        var profile = DefenseCalculator.Profile(_ship, _working);
        FillLeftSummary(profile);

        var attacks = new List<AttackOnMe>();
        foreach (var mine in _store.Load())
        {
            if (CombatDatabase.FindShip(mine.Ship) is not { } model) continue;
            var weapons = mine.EquippedWeapons(model, pilotOnly);
            if (weapons.Count > 0) attacks.Add(DefenseCalculator.Evaluate(profile, "⭐ " + mine.Name, model, weapons));
        }
        attacks.AddRange(DefenseCalculator.AllStockAttackers(profile, pilotOnly));
        attacks = attacks.Where(a => SizeMatches(a.AttackerShip)).ToList();

        var guns = attacks.Count(a => a.GunsPierce);
        var leak = attacks.Count(a => a.LeakHullDps > 0);
        var missilesOnly = attacks.Count(a => !a.GunsPierce && a.MissileHullDamage > 0);
        var safe = attacks.Count - guns - missilesOnly;
        var mode = pilotOnly ? UiLocalization.T(_lang, "combat.defense.mode.pilotOnly") : UiLocalization.T(_lang, "combat.defense.mode.fullCrew");
        _summary.Text = string.Format(UiLocalization.T(_lang, "combat.defense.summaryFormat"), _ship.Name, mode, attacks.Count, guns, leak, missilesOnly, safe);

        var query = _search.Text.Trim();
        IEnumerable<AttackOnMe> shown = attacks;
        if (query.Length > 0)
            shown = shown.Where(a => a.Attacker.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                                     || (a.AttackerShip?.FullName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false));
        shown = _showCombo.SelectedIndex switch
        {
            1 => shown.Where(a => a.CanHurtHull),
            2 => shown.Where(a => !a.CanHurtHull),
            _ => shown,
        };

        var columns = VisibleColumns;
        var index = 0;
        AttackOnMe? selected = null;
        foreach (var attack in Sort(shown))
        {
            _rows.Children.Add(BuildRow(attack, index++, columns));
            if (attack.Attacker == _selectedAttacker) selected = attack;
        }
        if (index == 0) _rows.Children.Add(Ui.Muted(UiLocalization.T(_lang, "combat.defense.noAttackerMatches"), 12, new Thickness(8)));
        ShowDetail(selected);
    }

    private IEnumerable<AttackOnMe> Sort(IEnumerable<AttackOnMe> attacks)
    {
        if (_sort == SortColumn.Name)
            return _sortDescending
                ? attacks.OrderByDescending(a => a.Attacker, StringComparer.CurrentCultureIgnoreCase)
                : attacks.OrderBy(a => a.Attacker, StringComparer.CurrentCultureIgnoreCase);
        Func<AttackOnMe, double> key = _sort switch
        {
            SortColumn.Size => a => a.AttackerShip?.Size ?? 0,
            SortColumn.ShieldDps => a => a.ShieldDps,
            SortColumn.ShieldTime => a => Cap(a.SecondsToDropShield),
            SortColumn.HullDps => a => a.HullDps,
            SortColumn.ArmorTime => a => Cap(a.SecondsToStripArmor),
            SortColumn.DestroyTime => a => Cap(a.SecondsToDestroy),
            SortColumn.Leak => a => a.LeakHullDps,
            SortColumn.Missiles => a => a.MissileHullDamage,
            // Les plus dangereux d'abord : ceux qui te détruisent le plus vite avec
            // leurs canons (bouclier levé ou non), puis missiles, puis les autres.
            _ => a => a.HullDps > 0 || a.LeakHullDps > 0 ? Cap(a.SecondsToDestroy) / 1e9
                : a.MissileShareOfHull >= 1 ? 2 + 1 / (1 + a.MissileHullDamage)
                : a.MissileHullDamage > 0 ? 3 + 1 / (1 + a.MissileHullDamage)
                : 4 + Cap(a.SecondsToDropShield) / 1e9,
        };
        return _sortDescending
            ? attacks.OrderByDescending(key).ThenBy(a => a.Attacker, StringComparer.CurrentCultureIgnoreCase)
            : attacks.OrderBy(key).ThenBy(a => a.Attacker, StringComparer.CurrentCultureIgnoreCase);
    }

    private static double Cap(double seconds) => double.IsInfinity(seconds) ? 1e8 : seconds;

    private UIElement BuildRow(AttackOnMe a, int index, IReadOnlyList<Column> columns)
    {
        var row = new Grid { MinHeight = 26 };
        AddColumns(row, columns);
        var border = new Border { Child = row, Padding = new Thickness(0, 2, 0, 2), Cursor = Cursors.Hand, ToolTip = UiLocalization.T(_lang, "combat.defense.rowClickTooltip") };
        if (a.Attacker == _selectedAttacker) border.SetResourceReference(Border.BackgroundProperty, "AccentDimBrush");
        else if (index % 2 == 1) border.SetResourceReference(Border.BackgroundProperty, "PanelAltBrush50");
        border.MouseLeftButtonUp += (_, _) =>
        {
            _selectedAttacker = a.Attacker;
            Refresh();
        };

        for (var i = 0; i < columns.Count; i++)
        {
            var (text, brush, bold) = Cell(a, columns[i].Sort);
            AddCell(row, i, text, brush, bold);
        }
        return border;
    }

    private (string Text, Brush? Brush, bool Bold) Cell(AttackOnMe a, SortColumn column) => column switch
    {
        SortColumn.Name => (a.Attacker, null, true),
        SortColumn.Size => (a.AttackerShip?.Size is { } size and > 0 ? $"S{size}" : "—", null, false),
        SortColumn.ShieldDps => (Num(a.ShieldDps, 0), null, false),
        SortColumn.ShieldTime => (Duration(a.SecondsToDropShield), null, false),
        SortColumn.HullDps => (a.HullDps > 0 ? Num(a.HullDps, 0) : "0", a.HullDps > 0 ? DangerBrush : null, false),
        SortColumn.ArmorTime => (Duration(a.SecondsToStripArmor), null, false),
        SortColumn.DestroyTime => (Duration(a.SecondsToDestroy), a.HullDps > 0 || a.LeakHullDps > 0 ? DangerBrush : null, false),
        SortColumn.Leak => (a.LeakHullDps > 0 ? string.Format(UiLocalization.T(_lang, "combat.defense.leakFormat"), Num(a.LeakHullDps, 0)) : UiLocalization.T(_lang, "combat.defense.nothing"), a.LeakHullDps > 0 ? WarnBrush : null, false),
        SortColumn.Missiles => (a.MissileHullDamage > 0 ? Num(a.MissileHullDamage, 0) : UiLocalization.T(_lang, "combat.defense.nothing"), null, false),
        _ => VerdictCell(a),
    };

    private (string Text, Brush? Brush, bool Bold) VerdictCell(AttackOnMe a)
    {
        var (text, brush) = Verdict(a);
        return (text, brush, false);
    }

    /// <summary>
    /// Verdict d'un attaquant. Les missiles sont un cas à part : une salve
    /// unique, sans temps « pour vider le blindage » (contrairement aux canons).
    /// </summary>
    private (string Text, Brush Brush) Verdict(AttackOnMe a)
    {
        if (a.LeakHullDps > 0) return (UiLocalization.T(_lang, "combat.defense.verdict.hitsShieldUp"), WarnBrush);
        if (a.HullDps > 0) return (UiLocalization.T(_lang, "combat.defense.verdict.gunsPierce"), DangerBrush);
        if (a.MissileHullDamage > 0)
        {
            var share = a.MissileShareOfHull;
            return share >= 1
                ? (UiLocalization.T(_lang, "combat.defense.verdict.missileSalvoCanDestroy"), DangerBrush)
                : (string.Format(UiLocalization.T(_lang, "combat.defense.verdict.missilesOnlyFormat"), Num(share * 100, share < 0.1 ? 1 : 0)), NeutralBrush);
        }
        if (a.DistortionDps > 0) return (UiLocalization.T(_lang, "combat.defense.verdict.distortion"), NeutralBrush);
        return (UiLocalization.T(_lang, "combat.defense.verdict.ricochets"), SafeBrush);
    }

    // ───────────────────────────── Détail d'un attaquant (clic) ─────────────────────────────

    private void ShowDetail(AttackOnMe? a)
    {
        _detail.Children.Clear();
        if (a is null || _ship is null)
        {
            _detail.Children.Add(Ui.Muted(UiLocalization.T(_lang, "combat.defense.clickAttackerHint"), 12, default));
            return;
        }

        var title = new TextBlock { Text = $"{a.Attacker} — {Verdict(a).Text}", FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        _detail.Children.Add(title);
        _detail.Children.Add(Ui.Muted(
            string.Format(UiLocalization.T(_lang, "combat.defense.detailSummaryFormat"), Duration(a.SecondsToDropShield), Duration(a.SecondsToStripArmor), Duration(a.SecondsToDestroy)) +
            (a.MissileHullDamage > 0 ? string.Format(UiLocalization.T(_lang, "combat.defense.detailMissileSalvoFormat"), Num(a.MissileHullDamage, 0), Num(a.MissileShareOfHull * 100, 1)) : ""),
            12, new Thickness(0, 2, 0, 6)));

        foreach (var threat in a.Weapons.OrderByDescending(t => t.PenetratesThroughShield).ThenByDescending(t => t.PenetratesArmor).ThenBy(t => t.Weapon.Name))
        {
            var (mark, explanation) = Explain(threat, _ship);
            var line = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
            line.Inlines.Add(new System.Windows.Documents.Run($"{mark} {(threat.Count > 0 ? threat.Count + "× " : "")}S{threat.Weapon.Size} {threat.Weapon.Name}") { FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new System.Windows.Documents.Run(" — " + explanation));
            _detail.Children.Add(line);
        }
    }

    /// <summary>Explication en clair d'une arme contre mon vaisseau (chiffres à l'appui).</summary>
    private (string Mark, string Text) Explain(WeaponThreat threat, CombatShip ship)
    {
        var parts = new List<string>();
        foreach (var kind in new[] { DamageKind.Physical, DamageKind.Energy, DamageKind.Distortion })
        {
            var alpha = threat.Weapon.Alpha(kind);
            if (alpha <= 0) continue;
            var name = WeaponPenetration.NameFor(kind, _lang).ToLowerInvariant();
            if (kind == DamageKind.Distortion)
            {
                parts.Add(string.Format(UiLocalization.T(_lang, "combat.defense.explain.distortion"), Num(alpha, 1), name));
                continue;
            }
            var deflection = ship.DeflectionOf(kind);
            var leak = ship.ShieldLeak(kind);
            var through = alpha * leak;
            var down = alpha > deflection
                ? string.Format(UiLocalization.T(_lang, "combat.defense.explain.pierces"), Num(alpha, 1), Num(deflection, 0))
                : string.Format(UiLocalization.T(_lang, "combat.defense.explain.ricochets"), Num(alpha, 1), Num(deflection, 0));
            var up = leak <= 0 ? UiLocalization.T(_lang, "combat.defense.explain.fullyStopped")
                : through > deflection ? string.Format(UiLocalization.T(_lang, "combat.defense.explain.shieldUpHits"), Num(leak * 100, 0), Num(through, 0), Num(deflection, 0))
                : string.Format(UiLocalization.T(_lang, "combat.defense.explain.shieldUpRicochets"), Num(leak * 100, 0), Num(through, 0), Num(deflection, 0));
            parts.Add(string.Format(UiLocalization.T(_lang, "combat.defense.explain.lineFormat"), name, down, up));
        }
        var mark = threat.PenetratesThroughShield ? "⚠" : threat.PenetratesArmor ? "✖" : "✔";
        var kindText = threat.Weapon.IsGun ? "" : (threat.Weapon.Kind == "torpedo" ? UiLocalization.T(_lang, "combat.defense.explain.torpedoPrefix") : UiLocalization.T(_lang, "combat.defense.explain.missilePrefix"));
        return (mark, kindText + string.Join(" · ", parts));
    }

    // ───────────────────────────── Utilitaires ─────────────────────────────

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
            },
        };
        SetColumn(cell, column);
        row.Children.Add(cell);
    }

    private string Duration(double seconds)
    {
        if (double.IsInfinity(seconds) || seconds > 3600 * 10) return UiLocalization.T(_lang, "combat.penetration.never");
        if (seconds < 60) return string.Format(UiLocalization.T(_lang, "combat.penetration.secondsFormat"), Num(seconds, seconds < 10 ? 1 : 0));
        if (seconds < 3600) return string.Format(UiLocalization.T(_lang, "combat.penetration.minutesFormat"), (int)(seconds / 60), $"{(int)(seconds % 60):00}");
        return string.Format(UiLocalization.T(_lang, "combat.penetration.hoursFormat"), (int)(seconds / 3600), $"{(int)(seconds % 3600 / 60):00}");
    }

    private static string Num(double value, int decimals)
    {
        if (double.IsInfinity(value)) return "∞";
        var rounded = Math.Round(value, decimals);
        return rounded == Math.Floor(rounded) ? rounded.ToString("N0", Fr) : rounded.ToString("N" + decimals, Fr);
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
