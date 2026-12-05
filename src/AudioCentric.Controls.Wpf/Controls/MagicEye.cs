using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using AudioCentric.Controls.Dynamics;
using AudioCentric.Controls.Scales;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>The construction of a <see cref="MagicEye"/>.</summary>
public enum MagicEyeStyle
{
    /// <summary>
    /// The end-view eye of radios from the late 1930s to the 1950s: a round fluorescent target round a dark cap, with a
    /// dark shadow wedge at the top that closes as the level rises.
    /// </summary>
    Round,

    /// <summary>
    /// The ribbon eye of tape recorders and radios of the 1950s and 1960s: two glowing bars that grow from the ends of a
    /// narrow window toward the middle as the level rises.
    /// </summary>
    Ribbon,
}

/// <summary>
/// An electron-ray tuning indicator ("magic eye"), used as a level display: the dark shadow is fully open at
/// <see cref="Minimum"/> and shut at <see cref="Maximum"/>; above that the glowing edges overlap and brighten (the mapping
/// is Core's <see cref="MagicEyeScale"/>). It reacts at once to a rise and lets go at <see cref="ReleaseDbPerSecond"/>, like
/// the eye's grid filter (Core's <see cref="DecayFollower"/>), so bind <see cref="Value"/> to a peak reading. Silence (−∞)
/// leaves the shadow open; NaN shows the tube unlit. Display only. Per frame only the shadow layer is redrawn, and only
/// when it moves.
/// </summary>
public class MagicEye : FrameworkElement, IRenderTickable
{
    private const double RoundSize = 200, RibbonWidth = 240, RibbonHeight = 90;
    private const double MaxHalfAngle = 48;                 // the round eye's widest shadow, either side of the top
    private const double TargetInner = 25, TargetOuter = 73;
    private static readonly Point C = new(100, 100);
    private static readonly Rect Window = new(22, 30, 196, 30);

    private readonly VisualCollection _children;
    private readonly ContainerVisual _root = new();
    private readonly DrawingVisual _housing = new();
    private readonly DrawingVisual _target = new();
    private readonly DrawingVisual _shadow = new();
    private readonly DrawingVisual _glass = new();
    private readonly MatrixTransform _rootTransform = new();
    private readonly DecayFollower _follower = new();
    private MagicEyeScale _scale = new();
    private double _drawnOpening = double.PositiveInfinity;
    private bool _registered;

    public MagicEye()
    {
        _children = new VisualCollection(this) { _root };
        _root.Transform = _rootTransform;
        _root.Children.Add(_housing);
        _root.Children.Add(_target);
        _root.Children.Add(_shadow);
        _root.Children.Add(_glass);
        _follower.ReleaseDbPerSecond = ReleaseDbPerSecond;
        Loaded += (_, _) => { if (!_registered) { _registered = true; RenderScheduler.Register(this); } };
        Unloaded += (_, _) => { if (_registered) { _registered = false; RenderScheduler.Unregister(this); } };
        RebuildAll();
        ApplyLevel(Value);
    }

    #region Dependency properties

    /// <summary>The level in dB (−∞ = silence, NaN = no reading: the tube is shown unlit).</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(MagicEye), new FrameworkPropertyMetadata(double.NegativeInfinity, OnValueChanged));

    /// <summary>The level at which the shadow starts to close, dB. Default −30.</summary>
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(MagicEye), new FrameworkPropertyMetadata(-30.0, OnScaleChanged), v => double.IsFinite((double)v));

    /// <summary>The level at which the shadow is shut, dB. Default 0. Above it the edges overlap (up to 6 dB more).</summary>
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(MagicEye), new FrameworkPropertyMetadata(0.0, OnScaleChanged), v => double.IsFinite((double)v));

    /// <summary>How fast the shadow reopens after a peak, dB per second (0 = at once). Default 15.</summary>
    public double ReleaseDbPerSecond { get => (double)GetValue(ReleaseDbPerSecondProperty); set => SetValue(ReleaseDbPerSecondProperty, value); }
    public static readonly DependencyProperty ReleaseDbPerSecondProperty = DependencyProperty.Register(
        nameof(ReleaseDbPerSecond), typeof(double), typeof(MagicEye), new FrameworkPropertyMetadata(15.0, OnReleaseChanged), v => (double)v >= 0);

    /// <summary>Round (end view) or ribbon (bar) construction.</summary>
    public MagicEyeStyle EyeStyle { get => (MagicEyeStyle)GetValue(EyeStyleProperty); set => SetValue(EyeStyleProperty, value); }
    public static readonly DependencyProperty EyeStyleProperty = DependencyProperty.Register(
        nameof(EyeStyle), typeof(MagicEyeStyle), typeof(MagicEye),
        new FrameworkPropertyMetadata(MagicEyeStyle.Round, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange, OnLookChanged));

    /// <summary>The phosphor's glow. Default the blue-green of willemite screens.</summary>
    public Color PhosphorColor { get => (Color)GetValue(PhosphorColorProperty); set => SetValue(PhosphorColorProperty, value); }
    public static readonly DependencyProperty PhosphorColorProperty = DependencyProperty.Register(
        nameof(PhosphorColor), typeof(Color), typeof(MagicEye), new FrameworkPropertyMetadata(Color.FromRgb(0x4C, 0xFF, 0x8E), OnLookChanged));

    #endregion

    /// <summary>The level the eye shows now, after the release (dB).</summary>
    public double DisplayedLevel => _follower.Value;

    /// <summary>The shadow's present opening: 1 open … 0 shut … negative overlapped; NaN when unlit.</summary>
    public double Opening => double.IsNaN(Value) ? double.NaN : _scale.Opening(_follower.Value);

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var eye = (MagicEye)d;
        double v = (double)e.NewValue;
        if (!eye._registered || double.IsNaN(v) || v >= eye._follower.Value || double.IsNaN(eye._follower.Value)) eye.ApplyLevel(v);
        UIElementAutomationPeer.FromElement(eye)?.InvalidatePeer();
    }

    private static void OnScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var eye = (MagicEye)d;
        if (eye.Maximum > eye.Minimum) eye._scale = new MagicEyeScale(eye.Minimum, eye.Maximum);
        eye.RedrawShadow(force: true);
    }

    private static void OnReleaseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((MagicEye)d)._follower.ReleaseDbPerSecond = (double)e.NewValue;

    private static void OnLookChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((MagicEye)d).RebuildAll();

    void IRenderTickable.Tick(double elapsedSeconds)
    {
        if (double.IsNaN(Value))
        {
            RedrawShadow(force: false);
            return;
        }
        _follower.Update(Value, elapsedSeconds);
        RedrawShadow(force: false);
    }

    private void ApplyLevel(double level)
    {
        if (double.IsNaN(level)) _follower.Reset();
        else _follower.Reset(level);
        RedrawShadow(force: false);
    }

    // ---------------------------------------------------------------- layout

    protected override int VisualChildrenCount => _children.Count;
    protected override Visual GetVisualChild(int index) => _children[index];

    private Size DesignSize => EyeStyle == MagicEyeStyle.Round ? new Size(RoundSize, RoundSize) : new Size(RibbonWidth, RibbonHeight);

    protected override Size MeasureOverride(Size availableSize)
    {
        var design = DesignSize;
        double aspect = design.Width / design.Height;
        double w = availableSize.Width, h = availableSize.Height;
        if (double.IsInfinity(w) && double.IsInfinity(h)) { h = EyeStyle == MagicEyeStyle.Round ? 48 : 32; w = h * aspect; }
        else if (double.IsInfinity(w)) w = h * aspect;
        else if (double.IsInfinity(h)) h = w / aspect;
        double k = Math.Min(w / design.Width, h / design.Height);
        return new Size(design.Width * k, design.Height * k);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var design = DesignSize;
        double k = Math.Min(finalSize.Width / design.Width, finalSize.Height / design.Height);
        _rootTransform.Matrix = new Matrix(k, 0, 0, k, (finalSize.Width - design.Width * k) / 2, (finalSize.Height - design.Height * k) / 2);
        return finalSize;
    }

    // ---------------------------------------------------------------- drawing

    private void RebuildAll()
    {
        if (EyeStyle == MagicEyeStyle.Round)
        {
            DrawRoundHousing();
            DrawRoundTarget();
            DrawRoundGlass();
        }
        else
        {
            DrawRibbonHousing();
            DrawRibbonTarget();
            DrawRibbonGlass();
        }
        RedrawShadow(force: true);
    }

    private void RedrawShadow(bool force)
    {
        double o = Opening;
        if (!force && (o == _drawnOpening || (double.IsNaN(o) && double.IsNaN(_drawnOpening)) || Math.Abs(o - _drawnOpening) < 0.002)) return;
        _drawnOpening = o;
        _target.Opacity = double.IsNaN(o) ? 0.0 : 1.0;
        using var dc = _shadow.RenderOpen();
        if (double.IsNaN(o)) return;
        if (EyeStyle == MagicEyeStyle.Round) DrawRoundShadow(dc, o);
        else DrawRibbonShadow(dc, o);
    }

    private static Point P(double r, double deg)
    {
        double a = deg * Math.PI / 180;
        return new Point(C.X + r * Math.Sin(a), C.Y - r * Math.Cos(a));
    }

    private static Geometry Sector(double r0, double r1, double fromDeg, double toDeg)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            bool large = toDeg - fromDeg > 180;
            ctx.BeginFigure(P(r0, fromDeg), true, true);
            ctx.LineTo(P(r1, fromDeg), true, false);
            ctx.ArcTo(P(r1, toDeg), new Size(r1, r1), 0, large, SweepDirection.Clockwise, true, false);
            ctx.LineTo(P(r0, toDeg), true, false);
            ctx.ArcTo(P(r0, fromDeg), new Size(r0, r0), 0, large, SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    private void DrawRoundHousing()
    {
        using var dc = _housing.RenderOpen();
        var shadow = new RadialGradientBrush(Color.FromArgb(150, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
        shadow.Freeze();
        dc.DrawEllipse(shadow, null, new Point(C.X + 3, C.Y + 5), 99, 99);
        var chrome = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromRgb(0xF0, 0xF2, 0xF4), 0), new(Color.FromRgb(0x9A, 0x9E, 0xA4), 0.35),
            new(Color.FromRgb(0x5A, 0x5E, 0x64), 0.7), new(Color.FromRgb(0x2E, 0x30, 0x34), 1),
        }, new Point(0.15, 0.05), new Point(0.85, 0.95));
        chrome.Freeze();
        dc.DrawEllipse(chrome, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x18, 0x1A, 0x1C)), 1.5), C, 95, 95);
        dc.DrawEllipse(VintageArt.GrainBrush(2.0, 0.2), null, C, 95, 95);
        var lip = new LinearGradientBrush(Color.FromRgb(0x22, 0x24, 0x26), Color.FromRgb(0xC8, 0xCC, 0xD0), new Point(0.2, 0.1), new Point(0.8, 0.9));
        lip.Freeze();
        dc.DrawEllipse(lip, null, C, 84, 84);
        dc.DrawEllipse(VintageArt.Frozen(Color.FromRgb(0x05, 0x08, 0x06)), null, C, 81, 81);
        // The unlit target: grey-green phosphor seen through the glass.
        dc.DrawGeometry(VintageArt.Frozen(Color.FromRgb(0x14, 0x1E, 0x18)), null, Sector(TargetInner, TargetOuter, -179.9, 179.9));
        DrawCap(dc);
    }

    private void DrawRoundTarget()
    {
        using var dc = _target.RenderOpen();
        var c = PhosphorColor;
        // Brightest near the cathode cap, fading outward, as the electrons spread.
        var glow = new RadialGradientBrush(new GradientStopCollection
        {
            new(VintageArt.Blend(c, Colors.White, 0.35), TargetInner / TargetOuter),
            new(c, 0.62), new(VintageArt.Blend(c, Colors.Black, 0.35), 0.92), new(VintageArt.Blend(c, Colors.Black, 0.6), 1),
        }) { Center = C, GradientOrigin = C, RadiusX = TargetOuter, RadiusY = TargetOuter, MappingMode = BrushMappingMode.Absolute };
        glow.Freeze();
        dc.DrawGeometry(glow, null, Sector(TargetInner, TargetOuter, -179.9, 179.9));
        // Fine radial streaks: the target's deflection plates fan the beam.
        var streak = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(VintageArt.Blend(c, Colors.Black, 0.5), 0.35)), 0.8);
        for (int i = 0; i < 90; i++)
        {
            double a = i * 4.0 + (i % 3) * 0.7;
            dc.DrawLine(streak, P(TargetInner + 6 + (i % 4) * 3, a), P(TargetOuter - 2, a));
        }
        // A halo onto the dark surround.
        var halo = new RadialGradientBrush(new GradientStopCollection
        {
            new(VintageArt.WithAlpha(c, 0), 0.82), new(VintageArt.WithAlpha(c, 0.28), 0.9), new(VintageArt.WithAlpha(c, 0), 1),
        });
        halo.Freeze();
        dc.DrawEllipse(halo, null, C, 81, 81);
        DrawCap(dc);
    }

    private static void DrawCap(DrawingContext dc)
    {
        // The cathode's shield: a dark cap with a dull sheen.
        var cap = new RadialGradientBrush(Color.FromRgb(0x3A, 0x3C, 0x3A), Color.FromRgb(0x06, 0x07, 0x06)) { GradientOrigin = new Point(0.35, 0.3) };
        cap.Freeze();
        dc.DrawEllipse(cap, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x02, 0x02, 0x02)), 1.2), C, TargetInner, TargetInner);
    }

    private void DrawRoundShadow(DrawingContext dc, double o)
    {
        var c = PhosphorColor;
        if (o > 0)
        {
            double h = o * MaxHalfAngle;
            dc.DrawGeometry(VintageArt.Frozen(Color.FromRgb(0x10, 0x18, 0x13)), null, Sector(TargetInner - 0.5, TargetOuter + 0.5, -h, h));
            // The shadow's edges glow brighter, where the deflected beam piles up.
            var edge = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(VintageArt.Blend(c, Colors.White, 0.5), 0.9)), 2.2, PenLineCap.Round);
            var soft = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(c, 0.35)), 6, PenLineCap.Round);
            foreach (double a in new[] { -h, h })
            {
                dc.DrawLine(soft, P(TargetInner + 3, a), P(TargetOuter - 3, a));
                dc.DrawLine(edge, P(TargetInner + 2, a), P(TargetOuter - 2, a));
            }
        }
        else if (o < 0)
        {
            double h = -o * MaxHalfAngle;
            var bright = VintageArt.Frozen(VintageArt.WithAlpha(VintageArt.Blend(c, Colors.White, 0.55), 0.85));
            dc.DrawGeometry(bright, null, Sector(TargetInner, TargetOuter, -h, h));
        }
        else
        {
            var edge = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.Blend(c, Colors.White, 0.6)), 2.6, PenLineCap.Round);
            dc.DrawLine(edge, P(TargetInner + 2, 0), P(TargetOuter - 2, 0));
        }
        DrawCap(dc);
    }

    private void DrawRoundGlass()
    {
        using var dc = _glass.RenderOpen();
        DrawRoundGlassLayer(dc);
    }

    private void DrawRoundGlassLayer(DrawingContext dc)
    {
        var spec = new RadialGradientBrush(Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
        spec.Freeze();
        dc.DrawEllipse(spec, null, new Point(C.X - 30, C.Y - 36), 22, 12);
        var rim = new RadialGradientBrush(new GradientStopCollection { new(Color.FromArgb(0, 0, 0, 0), 0.8), new(Color.FromArgb(150, 0, 0, 0), 1) });
        rim.Freeze();
        dc.DrawEllipse(rim, null, C, 81, 81);
    }

    private void DrawRibbonHousing()
    {
        using var dc = _housing.RenderOpen();
        var body = new Rect(4, 6, RibbonWidth - 8, RibbonHeight - 12);
        var shadow = VintageArt.Frozen(Color.FromArgb(110, 0, 0, 0));
        dc.DrawRoundedRectangle(shadow, null, new Rect(body.X + 3, body.Y + 4, body.Width, body.Height), 18, 18);
        var chrome = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromRgb(0xF0, 0xF2, 0xF4), 0), new(Color.FromRgb(0x9A, 0x9E, 0xA4), 0.4),
            new(Color.FromRgb(0x50, 0x54, 0x5A), 0.75), new(Color.FromRgb(0x2E, 0x30, 0x34), 1),
        }, new Point(0.5, 0), new Point(0.5, 1));
        chrome.Freeze();
        dc.DrawRoundedRectangle(chrome, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x18, 0x1A, 0x1C)), 1.5), body, 18, 18);
        dc.DrawRoundedRectangle(VintageArt.GrainBrush(2.0, 0.2), null, body, 18, 18);
        var well = new Rect(Window.X - 8, Window.Y - 8, Window.Width + 16, Window.Height + 16);
        dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromRgb(0x05, 0x08, 0x06)), VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x8A, 0x8E, 0x94)), 1.2), well, 10, 10);
        dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromRgb(0x14, 0x1E, 0x18)), null, Window, 4, 4);
    }

    private void DrawRibbonTarget()
    {
        using var dc = _target.RenderOpen();
        var c = PhosphorColor;
        var glow = new LinearGradientBrush(new GradientStopCollection
        {
            new(VintageArt.Blend(c, Colors.Black, 0.45), 0), new(VintageArt.Blend(c, Colors.White, 0.3), 0.5), new(VintageArt.Blend(c, Colors.Black, 0.45), 1),
        }, new Point(0.5, 0), new Point(0.5, 1));
        glow.Freeze();
        dc.DrawRoundedRectangle(glow, null, Window, 4, 4);
        var streak = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(VintageArt.Blend(c, Colors.Black, 0.5), 0.3)), 0.8);
        for (double x = Window.X + 3; x < Window.Right - 2; x += 3.1)
        {
            dc.DrawLine(streak, new Point(x, Window.Y + 2), new Point(x, Window.Bottom - 2));
        }
        var halo = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(c, 0.25)), 5);
        dc.DrawRoundedRectangle(null, halo, new Rect(Window.X - 3, Window.Y - 3, Window.Width + 6, Window.Height + 6), 7, 7);
    }

    private void DrawRibbonShadow(DrawingContext dc, double o)
    {
        var c = PhosphorColor;
        double mid = Window.X + Window.Width / 2, full = Window.Width - 24;   // short bars stay lit at the ends when open
        if (o > 0)
        {
            double w = o * full;
            var gap = new Rect(mid - w / 2, Window.Y - 0.5, w, Window.Height + 1);
            dc.DrawRectangle(VintageArt.Frozen(Color.FromRgb(0x10, 0x18, 0x13)), null, gap);
            var edge = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(VintageArt.Blend(c, Colors.White, 0.5), 0.9)), 2.2);
            var soft = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(c, 0.35)), 6);
            foreach (double x in new[] { gap.Left, gap.Right })
            {
                dc.DrawLine(soft, new Point(x, Window.Y + 2), new Point(x, Window.Bottom - 2));
                dc.DrawLine(edge, new Point(x, Window.Y + 1), new Point(x, Window.Bottom - 1));
            }
        }
        else if (o < 0)
        {
            double w = -o * full;
            dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(VintageArt.Blend(c, Colors.White, 0.55), 0.85)), null,
                             new Rect(mid - w / 2, Window.Y, w, Window.Height));
        }
        else
        {
            var edge = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.Blend(c, Colors.White, 0.6)), 2.6);
            dc.DrawLine(edge, new Point(mid, Window.Y + 1), new Point(mid, Window.Bottom - 1));
        }
    }

    private void DrawRibbonGlassLayer(DrawingContext dc)
    {
        var spec = new LinearGradientBrush(Color.FromArgb(90, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), new Point(0.5, 0), new Point(0.5, 1));
        spec.Freeze();
        dc.DrawRoundedRectangle(spec, null, new Rect(Window.X + 4, Window.Y + 1, Window.Width - 8, Window.Height * 0.4), 3, 3);
    }

    private void DrawRibbonGlass()
    {
        using var dc = _glass.RenderOpen();
        DrawRibbonGlassLayer(dc);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new MagicEyeAutomationPeer(this);
}

public sealed class MagicEyeAutomationPeer : FrameworkElementAutomationPeer
{
    public MagicEyeAutomationPeer(MagicEye owner) : base(owner) { }
    protected override string GetClassNameCore() => nameof(MagicEye);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
    protected override string GetNameCore()
    {
        string name = base.GetNameCore();
        if (!string.IsNullOrEmpty(name)) return name;
        double v = ((MagicEye)Owner).Value;
        return double.IsNaN(v) ? "Tuning indicator, no reading"
             : double.IsNegativeInfinity(v) ? "Tuning indicator, silence"
             : string.Format(CultureInfo.InvariantCulture, "Tuning indicator, {0:0.0} dB", v);
    }
}
