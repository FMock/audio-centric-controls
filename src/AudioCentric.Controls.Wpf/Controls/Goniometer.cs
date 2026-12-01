using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using AudioCentric.Controls.Measurements;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// Goniometer (stereo vectorscope) on a round green cathode-ray tube, as in broadcast and mastering rooms of the 1970s.
/// The left/right plane is turned by 45°: mono draws a vertical line, antiphase a horizontal one, a wide mix a round
/// cloud (see <see cref="GoniometerMath"/>). The host supplies blocks of synchronized samples as
/// <see cref="StereoSnapshot"/>s. The newest is drawn brightest, and earlier ones fade like the tube's afterglow.
/// </summary>
public class Goniometer : FrameworkElement, IRenderTickable
{
    private readonly VisualCollection _children;
    private readonly DrawingVisual _static = new();
    private readonly DrawingVisual _data = new();
    private readonly DrawingVisual _glass = new();
    private readonly List<StereoSnapshot> _trail = new();
    private Size _size;
    private Point _center;
    private double _radius;
    private double _scale = 1, _target = 1;
    private double _sinceData;
    private bool _registered;

    public Goniometer()
    {
        _children = new VisualCollection(this) { _static, _data, _glass };
        Loaded += (_, _) => { if (!_registered) { _registered = true; RenderScheduler.Register(this); } };
        Unloaded += (_, _) => { if (_registered) { _registered = false; RenderScheduler.Unregister(this); } };
    }

    #region Dependency properties

    /// <summary>The newest block of samples (about 10–40 ms works well). Null clears the screen.</summary>
    public StereoSnapshot? Samples { get => (StereoSnapshot?)GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples), typeof(StereoSnapshot), typeof(Goniometer), new FrameworkPropertyMetadata(null, (d, _) => ((Goniometer)d).Ingest()));

    /// <summary>
    /// Scales the picture to the signal's peak (default), so quiet material can be read too. The scale grows slowly and
    /// shrinks at once. False draws at <see cref="Zoom"/>.
    /// </summary>
    public bool IsAutoScaled { get => (bool)GetValue(IsAutoScaledProperty); set => SetValue(IsAutoScaledProperty, value); }
    public static readonly DependencyProperty IsAutoScaledProperty = DependencyProperty.Register(
        nameof(IsAutoScaled), typeof(bool), typeof(Goniometer), new FrameworkPropertyMetadata(true, (d, _) => ((Goniometer)d).Rescale()));

    /// <summary>Magnification when not auto-scaled: at 1, a full-scale sample in one channel reaches the edge of the graticule.</summary>
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(double), typeof(Goniometer), new FrameworkPropertyMetadata(1.0, (d, _) => ((Goniometer)d).Rescale()), v => (double)v > 0);

    /// <summary>How many blocks stay visible, the newest included (1 = no afterglow). Default 5.</summary>
    public int Persistence { get => (int)GetValue(PersistenceProperty); set => SetValue(PersistenceProperty, value); }
    public static readonly DependencyProperty PersistenceProperty = DependencyProperty.Register(
        nameof(Persistence), typeof(int), typeof(Goniometer), new FrameworkPropertyMetadata(5, (d, _) => ((Goniometer)d).DrawData()), v => (int)v is >= 1 and <= 32);

    public Color TraceColor { get => (Color)GetValue(TraceColorProperty); set => SetValue(TraceColorProperty, value); }
    public static readonly DependencyProperty TraceColorProperty = DependencyProperty.Register(
        nameof(TraceColor), typeof(Color), typeof(Goniometer), new FrameworkPropertyMetadata(Color.FromRgb(0x7C, 0xFF, 0x5A), (d, _) => ((Goniometer)d).DrawData()));

    #endregion

    /// <summary>The magnification in use.</summary>
    public double CurrentScale => _scale;

    private void Ingest()
    {
        _sinceData = 0;
        if (Samples is not { } s)
        {
            _trail.Clear();
            DrawData();
            return;
        }
        _trail.Add(s);
        if (_trail.Count > 32) _trail.RemoveAt(0);
        Rescale();
    }

    private void Rescale()
    {
        _target = Zoom;
        if (IsAutoScaled && Samples is { } s)
        {
            double peak = 0;
            int n = Math.Min(s.Left.Length, s.Right.Length);
            for (int i = 0; i < n; i++)
            {
                var (x, y) = GoniometerMath.Map(s.Left[i], s.Right[i]);
                peak = Math.Max(peak, x * x + y * y);
            }
            // Below −60 dBFS the scale is left alone, so noise is not blown up to fill the screen.
            _target = peak > 1e-6 ? 0.92 / Math.Sqrt(peak) : _scale;
        }
        _scale = !_registered || !IsAutoScaled ? _target : Math.Min(_scale, _target);
        DrawData();
    }

    void IRenderTickable.Tick(double elapsedSeconds)
    {
        _sinceData += elapsedSeconds;
        if (IsAutoScaled && _scale < _target) _scale = Math.Min(_target, _scale * Math.Pow(2, elapsedSeconds / 0.5));   // doubles in 0.5 s
        // Without new samples the afterglow dies away.
        if (_sinceData > 0.15 && _trail.Count > 0)
        {
            _trail.RemoveAt(0);
            DrawData();
        }
    }

    protected override int VisualChildrenCount => _children.Count;
    protected override Visual GetVisualChild(int index) => _children[index];

    protected override Size MeasureOverride(Size availableSize)
    {
        double side = Math.Min(availableSize.Width, availableSize.Height);
        if (double.IsInfinity(side)) side = 240;
        return new Size(side, side);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize != _size)
        {
            _size = finalSize;
            DrawStatic();
            DrawData();
        }
        return finalSize;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        DrawStatic();
        DrawData();
    }

    private void DrawStatic()
    {
        using var dc = _static.RenderOpen();
        double side = Math.Min(_size.Width, _size.Height);
        if (side < 20) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        _center = new Point(_size.Width / 2, _size.Height / 2);
        double bezel = side / 2 - 1;
        double tube = bezel * 0.90;
        double fs = Math.Clamp(side / 20, 8, 14);
        _radius = tube - fs * 1.5;

        // A turned metal ring around the tube.
        var ring = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromRgb(0x5A, 0x5D, 0x5A), 0), new(Color.FromRgb(0x1E, 0x20, 0x1E), 0.45), new(Color.FromRgb(0x3A, 0x3D, 0x3A), 1),
        }, new Point(0.2, 0), new Point(0.8, 1));
        ring.Freeze();
        dc.DrawEllipse(ring, VintageArt.FrozenPen(VintageArt.Frozen(Colors.Black), 1), _center, bezel, bezel);
        dc.DrawEllipse(VintageArt.GrainBrush(dpi.DpiScaleX, 0.4), null, _center, bezel, bezel);
        dc.DrawEllipse(VintageArt.Frozen(Color.FromRgb(0x02, 0x03, 0x02)), null, _center, tube + 2.5, tube + 2.5);
        for (int i = 0; i < 4; i++)
        {
            double a = Math.PI / 4 + i * Math.PI / 2, rr = (bezel + tube) / 2;
            VintageArt.DrawScrew(dc, new Point(_center.X + rr * Math.Cos(a), _center.Y + rr * Math.Sin(a)), (bezel - tube) * 0.3, 0.6 + i);
        }
        var face = new RadialGradientBrush(new GradientStopCollection
        {
            new(Color.FromRgb(0x10, 0x26, 0x15), 0), new(Color.FromRgb(0x08, 0x15, 0x0B), 0.7), new(Color.FromRgb(0x02, 0x05, 0x03), 1),
        });
        face.Freeze();
        dc.DrawEllipse(face, null, _center, tube, tube);

        // Graticule: the M and S axes, the L and R diagonals, and circles at full and half deflection.
        Point At(double x, double y) => new(_center.X + x * _radius, _center.Y - y * _radius);
        double diag = 1 / Math.Sqrt(2);
        dc.DrawEllipse(null, PlotArt.GridPen(70), _center, _radius, _radius);
        dc.DrawEllipse(null, PlotArt.GridPen(35), _center, _radius / 2, _radius / 2);
        dc.DrawLine(PlotArt.GridPen(70), At(0, -1), At(0, 1));
        dc.DrawLine(PlotArt.GridPen(70), At(-1, 0), At(1, 0));
        dc.DrawLine(PlotArt.GridPen(35), At(-diag, diag), At(diag, -diag));
        dc.DrawLine(PlotArt.GridPen(35), At(diag, diag), At(-diag, -diag));
        double k = 1 + fs * 0.75 / _radius;
        foreach (var (text, x, y) in new[] { ("M", 0.0, k), ("L", -diag * k, diag * k), ("R", diag * k, diag * k), ("+S", k, 0.0), ("−S", -k, 0.0) })
            VintageArt.DrawCenteredText(dc, VintageArt.Text(text, fs, PlotArt.LabelBrush(), FontWeights.SemiBold, dpi.PixelsPerDip), At(x, y));

        using var g = _glass.RenderOpen();
        var glare = new RadialGradientBrush(Color.FromArgb(36, 255, 255, 255), Color.FromArgb(0, 255, 255, 255))
        { Center = new Point(0.33, 0.25), GradientOrigin = new Point(0.33, 0.25), RadiusX = 0.45, RadiusY = 0.3 };
        glare.Freeze();
        g.DrawEllipse(glare, null, _center, tube, tube);
    }

    private void DrawData()
    {
        using var dc = _data.RenderOpen();
        if (_radius < 5 || _trail.Count == 0) return;
        var clip = new EllipseGeometry(_center, _radius * 1.04, _radius * 1.04);
        clip.Freeze();
        dc.PushClip(clip);
        int shown = Math.Min(Persistence, _trail.Count);
        for (int age = shown - 1; age >= 0; age--)
        {
            var s = _trail[_trail.Count - 1 - age];
            int n = Math.Min(s.Left.Length, s.Right.Length);
            if (n < 2) continue;
            var line = new StreamGeometry();
            using (var ctx = line.Open())
            {
                for (int i = 0; i < n; i++)
                {
                    var (x, y) = GoniometerMath.Map(s.Left[i], s.Right[i]);
                    if (!double.IsFinite(x) || !double.IsFinite(y)) x = y = 0;
                    var p = new Point(_center.X + x * _scale * _radius, _center.Y - y * _scale * _radius);
                    if (i == 0) ctx.BeginFigure(p, false, false);
                    else ctx.LineTo(p, true, false);
                }
            }
            line.Freeze();
            double strength = 0.75 * Math.Pow(0.55, age);
            if (age == 0) dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(TraceColor, 0.12)), 3), line);
            dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(TraceColor, strength)), 0.8), line);
        }
        dc.Pop();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GoniometerAutomationPeer(this);
}

public sealed class GoniometerAutomationPeer : FrameworkElementAutomationPeer
{
    public GoniometerAutomationPeer(Goniometer owner) : base(owner) { }
    protected override string GetClassNameCore() => nameof(Goniometer);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
    protected override string GetNameCore()
    {
        string name = base.GetNameCore();
        return string.IsNullOrEmpty(name)
            ? $"Goniometer, magnified {((Goniometer)Owner).CurrentScale.ToString("0.0", CultureInfo.InvariantCulture)} times"
            : name;
    }
}
