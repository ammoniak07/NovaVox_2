using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NovaVox.App.Controls;

/// <summary>
/// Jauge circulaire (arc à 270°, ouvert en bas) — voir la capture de
/// référence "SC Telemetry Viewer" fournie par l'utilisateur (G-mètre,
/// vitaux). Réutilisée pour le G-force et les vitaux de l'overlay
/// (OverlayWindow.xaml : RowGForce/RowActorVitals). Propriétés CLR
/// classiques (pas de DependencyProperty) : fixées une fois en XAML au
/// chargement de la fenêtre parente, jamais rebindées dynamiquement —
/// seule la valeur affichée change ensuite, via <see cref="SetValue"/>,
/// au même rythme que les autres lignes de l'overlay (SetXxx impératif,
/// voir OverlayWindow.xaml.cs).
/// </summary>
public partial class ArcGaugeControl : UserControl
{
    private const double Cx = 32, Cy = 32, Radius = 24;
    private const double StartDeg = 135, SweepDeg = 270;

    /// <summary>Clignotement (voir SetCritical) : partagée/figée (Freeze) entre toutes les jauges, WPF clone l'animation en interne à chaque BeginAnimation, donc le partage est sans danger.</summary>
    private static readonly DoubleAnimation BlinkAnimation = CreateBlinkAnimation();

    private static DoubleAnimation CreateBlinkAnimation()
    {
        var animation = new DoubleAnimation(1.0, 0.25, TimeSpan.FromSeconds(0.5)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        animation.Freeze();
        return animation;
    }

    private bool _critical;

    public double MinValue { get; set; }
    public double MaxValue { get; set; } = 100;
    public string Unit { get; set; } = "";
    public bool ShowPeak { get; set; }

    public string Caption
    {
        get => CaptionText.Text;
        set => CaptionText.Text = value;
    }

    public string AccentColorHex
    {
        set
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(value)!;
            brush.Freeze();
            FillPath.Stroke = brush;
            ValueText.Foreground = brush;
        }
    }

    public ArcGaugeControl()
    {
        InitializeComponent();
        TrackPath.Data = BuildArc(SweepDeg);
    }

    /// <summary>Valeur courante (null = pas de donnée, affiche "—" et vide la jauge) et pic optionnel (pastille dorée sur l'anneau, ignoré si <see cref="ShowPeak"/> est faux).</summary>
    public void SetValue(double? value, double? peak = null)
    {
        if (value is double v)
        {
            var frac = MaxValue > MinValue ? System.Math.Clamp((v - MinValue) / (MaxValue - MinValue), 0, 1) : 0;
            FillPath.Data = frac > 0.004 ? BuildArc(SweepDeg * frac) : null;
            ValueText.Text = $"{v:0.0}{Unit}";
        }
        else
        {
            FillPath.Data = null;
            ValueText.Text = "—";
        }

        if (ShowPeak && peak is double p && MaxValue > MinValue)
        {
            var peakFrac = System.Math.Clamp((p - MinValue) / (MaxValue - MinValue), 0, 1);
            var (px, py) = PointAt(StartDeg + SweepDeg * peakFrac);
            Canvas.SetLeft(PeakTick, px - PeakTick.Width / 2);
            Canvas.SetTop(PeakTick, py - PeakTick.Height / 2);
            PeakTick.Visibility = Visibility.Visible;
        }
        else
        {
            PeakTick.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>Fait clignoter (opacité, voir BlinkAnimation) toute la jauge quand <paramref name="critical"/> est vrai — voir OverlayWindow.SetActorVitals (seuil "rouge" d'un vital). Idempotent : ne relance pas l'animation à chaque frame si l'état ne change pas.</summary>
    public void SetCritical(bool critical)
    {
        if (critical == _critical) return;
        _critical = critical;
        if (critical)
        {
            BeginAnimation(OpacityProperty, BlinkAnimation);
        }
        else
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1.0;
        }
    }

    private static (double X, double Y) PointAt(double degrees)
    {
        var rad = degrees * System.Math.PI / 180.0;
        return (Cx + Radius * System.Math.Cos(rad), Cy + Radius * System.Math.Sin(rad));
    }

    private static Geometry BuildArc(double sweepDeg)
    {
        var (sx, sy) = PointAt(StartDeg);
        var (ex, ey) = PointAt(StartDeg + sweepDeg);
        var figure = new PathFigure { StartPoint = new Point(sx, sy), IsClosed = false };
        figure.Segments.Add(new ArcSegment(new Point(ex, ey), new Size(Radius, Radius), 0,
            sweepDeg > 180, SweepDirection.Clockwise, true));
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }
}
