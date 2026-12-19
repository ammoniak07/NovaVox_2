using System;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Media;

namespace NovaVox.App.Controls;

/// <summary>
/// Barre en grille de segments (façon "H2 FUEL"/"THRUSTER BOOST" de la
/// capture de référence "SC Telemetry Viewer") : un nombre fixe de
/// cellules (Columns x Rows), remplies de gauche à droite puis ligne par
/// ligne proportionnellement à la valeur. Réutilisée pour le carburant
/// (grille) et le boost (une seule ligne) — voir OverlayWindow.xaml
/// (RowFuel/RowBoost). Couleurs modifiables à chaud via
/// <see cref="SetFilledColor"/> (ex. réserves de boost qui passent en
/// rouge en état critique), contrairement à la jauge circulaire qui garde
/// une couleur fixe.
/// </summary>
public partial class SegmentBarControl : UserControl
{
    public int Columns { get; set; } = 20;
    public int Rows { get; set; } = 1;

    private Brush _filledBrush = Brushes.DeepSkyBlue;
    private readonly Brush _emptyBrush;
    private readonly Brush _unknownBrush;
    private double? _lastRatio;

    public SegmentBarControl()
    {
        InitializeComponent();
        _emptyBrush = ParseBrush("#1A2230");
        _unknownBrush = ParseBrush("#11161F");
    }

    /// <summary>Couleur des segments remplis (reste la même tant qu'elle n'est pas rappelée) — voir critique du boost dans MainWindow.UpdateOverlayFromTelemetryBoost.</summary>
    public void SetFilledColor(string hex)
    {
        _filledBrush = ParseBrush(hex);
        Redraw();
    }

    /// <summary>Proportion remplie (0-1), ou null si aucune donnée (toutes les cellules passent en gris foncé "inconnu").</summary>
    public void SetValue(double? ratio)
    {
        _lastRatio = ratio is double r ? Math.Clamp(r, 0, 1) : null;
        Redraw();
    }

    private void Redraw()
    {
        var total = Columns * Rows;
        var filled = _lastRatio is double r ? (int)Math.Round(r * total) : 0;
        var cells = new List<Brush>(total);
        for (var i = 0; i < total; i++)
            cells.Add(i < filled ? _filledBrush : _lastRatio is null ? _unknownBrush : _emptyBrush);
        CellsControl.ItemsSource = cells;
    }

    private static Brush ParseBrush(string hex)
    {
        var brush = (Brush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}
