using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using AudioCentric.Controls.Dynamics;
using AudioCentric.Controls.Scales;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// A large needle tuner, made to be read from across a room. An ivory face carries a cents scale (±<see cref="RangeCents"/>,
/// the centre expanded so the last few cents move the needle visibly) with a broad green band where the note is in tune,
/// yellow bands where it is near and red ones beyond. A long black needle swings over it; ♭ and ♯ are printed in the top
/// corners. A jewel lamp at the top of the face lights red (far), yellow (near) and green (in tune), and a dark window
/// under the face shows the note in large letters, with its octave, the frequency and the cents.
/// <para>
/// The host measures the pitch and sets <see cref="Cents"/>, <see cref="Note"/>, <see cref="Octave"/> and
/// <see cref="Frequency"/>; NaN cents (no pitch) rests the needle at the centre (0), darkens the lamp and shows a dash for the note. The mapping and
/// the lamp's thresholds are Core's <see cref="TunerScale"/>. The needle has a damped movement
/// (<see cref="NeedleDynamics"/>; Core's <see cref="NeedleBallistics"/>), so bind a lightly smoothed reading. Display only.
/// The control keeps its proportions (1000 × 720) and scales to the space it is given.
/// </para>
/// </summary>
public class TunerMeter : FrameworkElement, IRenderTickable
{
    private const double DesignW = 1000, DesignH = 720;
    private const double MaxAngle = 48;                    // the scale's ends, degrees either side of the top
    private const double RestDeflection = 0;                // where the needle rests without a pitch: the centre
    private const double ArcR = 400, TickR = 402, LabelR = 452, NeedleR = 434;
    private static readonly Point Pivot = new(500, 626);
    private static readonly Point LampCentre = new(500, 86);
    private const double LampR = 36;
    private static readonly Rect Face = new(36, 36, 928, 452);
    private static readonly Rect Panel = new(36, 502, 928, 182);

    /// <summary>The lamp's colours: far (red), near (yellow), in tune (green).</summary>
    public static readonly Color FarColor = Color.FromRgb(0xFF, 0x3A, 0x26);
    public static readonly Color NearColor = Color.FromRgb(0xFF, 0xD2, 0x3A);
    public static readonly Color InTuneColor = Color.FromRgb(0x4C, 0xFF, 0x6A);

    private static readonly Color Ink = Color.FromRgb(0x1A, 0x1A, 0x1A);
    private static readonly Color Readout = Color.FromRgb(0xF4, 0xEE, 0xDC);

    private readonly VisualCollection _children;
    private readonly ContainerVisual _root = new();
    private readonly DrawingVisual _face = new();
    private readonly DrawingVisual _needle = new();
    private readonly DrawingVisual _panel = new();
    private readonly DrawingVisual _readout = new();
    private readonly DrawingVisual _lamp = new();
    private readonly DrawingVisual _glass = new();
    private readonly MatrixTransform _rootTransform = new();
    private readonly NeedleBallistics _ballistics = new() { NaturalFrequencyHz = 3.5, DampingRatio = 0.85 };
    private TunerScale _scale = new();
    private double _drawnDeflection = double.NaN;
    private TuningState _drawnState = (TuningState)(-1);
    private bool _registered;

    public TunerMeter()
    {
        _children = new VisualCollection(this) { _root };
        _root.Transform = _rootTransform;
        foreach (var v in new[] { _face, _needle, _panel, _readout, _lamp, _glass }) _root.Children.Add(v);
        _ballistics.Mode = NeedleDynamics;
        _ballistics.Reset(RestDeflection);
        Loaded += (_, _) => { if (!_registered) { _registered = true; RenderScheduler.Register(this); } RebuildAll(); };
        Unloaded += (_, _) => { if (_registered) { _registered = false; RenderScheduler.Unregister(this); } };
        RebuildAll();
    }

    #region Dependency properties

    /// <summary>How far the note is from its pitch, in cents (negative = flat). NaN = no pitch (default).</summary>
    public double Cents { get => (double)GetValue(CentsProperty); set => SetValue(CentsProperty, value); }
    public static readonly DependencyProperty CentsProperty = DependencyProperty.Register(
        nameof(Cents), typeof(double), typeof(TunerMeter), new FrameworkPropertyMetadata(double.NaN, OnReadingChanged));

    /// <summary>The note's name: a letter, with ♯ or # for sharp, ♭ or b for flat ("A", "C♯", "Eb"). Null or empty = none.</summary>
    public string? Note { get => (string?)GetValue(NoteProperty); set => SetValue(NoteProperty, value); }
    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(
        nameof(Note), typeof(string), typeof(TunerMeter), new FrameworkPropertyMetadata(null, OnReadingChanged));

    /// <summary>The note's octave (scientific pitch notation: A4 = 440 Hz). Null hides it.</summary>
    public int? Octave { get => (int?)GetValue(OctaveProperty); set => SetValue(OctaveProperty, value); }
    public static readonly DependencyProperty OctaveProperty = DependencyProperty.Register(
        nameof(Octave), typeof(int?), typeof(TunerMeter), new FrameworkPropertyMetadata(null, OnReadingChanged));

    /// <summary>The measured frequency in Hz, shown under the face. NaN hides it (default).</summary>
    public double Frequency { get => (double)GetValue(FrequencyProperty); set => SetValue(FrequencyProperty, value); }
    public static readonly DependencyProperty FrequencyProperty = DependencyProperty.Register(
        nameof(Frequency), typeof(double), typeof(TunerMeter), new FrameworkPropertyMetadata(double.NaN, OnReadingChanged));

    /// <summary>The cents at either end of the scale. Default 50.</summary>
    public double RangeCents { get => (double)GetValue(RangeCentsProperty); set => SetValue(RangeCentsProperty, value); }
    public static readonly DependencyProperty RangeCentsProperty = DependencyProperty.Register(
        nameof(RangeCents), typeof(double), typeof(TunerMeter), new FrameworkPropertyMetadata(50.0, OnScaleChanged), v => (double)v is > 0 and <= 100);

    /// <summary>Within this many cents the note is in tune: the green band and lamp. Default 3.</summary>
    public double InTuneCents { get => (double)GetValue(InTuneCentsProperty); set => SetValue(InTuneCentsProperty, value); }
    public static readonly DependencyProperty InTuneCentsProperty = DependencyProperty.Register(
        nameof(InTuneCents), typeof(double), typeof(TunerMeter), new FrameworkPropertyMetadata(3.0, OnScaleChanged), v => (double)v is > 0 and <= 50);

    /// <summary>Within this many cents the note is near: the yellow bands and lamp; beyond, red. Default 15.</summary>
    public double NearCents { get => (double)GetValue(NearCentsProperty); set => SetValue(NearCentsProperty, value); }
    public static readonly DependencyProperty NearCentsProperty = DependencyProperty.Register(
        nameof(NearCents), typeof(double), typeof(TunerMeter), new FrameworkPropertyMetadata(15.0, OnScaleChanged), v => (double)v is > 0 and <= 100);

    /// <summary>How the needle follows the reading: Mechanical (default, a damped movement) or None (at once).</summary>
    public NeedleDynamicsMode NeedleDynamics { get => (NeedleDynamicsMode)GetValue(NeedleDynamicsProperty); set => SetValue(NeedleDynamicsProperty, value); }
    public static readonly DependencyProperty NeedleDynamicsProperty = DependencyProperty.Register(
        nameof(NeedleDynamics), typeof(NeedleDynamicsMode), typeof(TunerMeter),
        new FrameworkPropertyMetadata(NeedleDynamicsMode.Mechanical, (d, e) => ((TunerMeter)d)._ballistics.Mode = (NeedleDynamicsMode)e.NewValue));

    #endregion

    /// <summary>The lamp's state for the present <see cref="Cents"/>.</summary>
    public TuningState State => _scale.StateOf(Cents);

    /// <summary>The needle's present deflection: −1 … +1 across the scale; it rests at 0 (the centre) without a pitch.</summary>
    public double NeedleDeflection => _ballistics.Position;

    /// <summary>The needle's target for the present reading.</summary>
    private double TargetDeflection => double.IsNaN(Cents) ? RestDeflection : _scale.Deflection(Cents);

    private static void OnReadingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var m = (TunerMeter)d;
        m._ballistics.Target = m.TargetDeflection;
        if (!m._registered || m.NeedleDynamics == NeedleDynamicsMode.None) m._ballistics.Reset(m.TargetDeflection);
        m.RedrawNeedle(force: false);
        m.RedrawLamp(force: false);
        m.RedrawReadout();
        UIElementAutomationPeer.FromElement(m)?.InvalidatePeer();
    }

    private static void OnScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var m = (TunerMeter)d;
        try { m._scale = new TunerScale(m.RangeCents, m.InTuneCents, m.NearCents); }
        catch (ArgumentException) { return; }   // an inconsistent set while the properties are being changed one by one
        m._ballistics.Target = m.TargetDeflection;
        m.RebuildAll();
    }

    void IRenderTickable.Tick(double elapsedSeconds)
    {
        _ballistics.Target = TargetDeflection;
        _ballistics.Update(elapsedSeconds);
        RedrawNeedle(force: false);
    }

    // ---------------------------------------------------------------- layout

    protected override int VisualChildrenCount => _children.Count;
    protected override Visual GetVisualChild(int index) => _children[index];

    protected override Size MeasureOverride(Size availableSize)
    {
        const double aspect = DesignW / DesignH;
        double w = availableSize.Width, h = availableSize.Height;
        if (double.IsInfinity(w) && double.IsInfinity(h)) { w = 500; h = w / aspect; }
        else if (double.IsInfinity(w)) w = h * aspect;
        else if (double.IsInfinity(h)) h = w / aspect;
        double k = Math.Min(w / DesignW, h / DesignH);
        return new Size(DesignW * k, DesignH * k);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double k = Math.Min(finalSize.Width / DesignW, finalSize.Height / DesignH);
        _rootTransform.Matrix = new Matrix(k, 0, 0, k, (finalSize.Width - DesignW * k) / 2, (finalSize.Height - DesignH * k) / 2);
        return finalSize;
    }

    // ---------------------------------------------------------------- geometry

    private static Point At(double r, double deg)
    {
        double a = deg * Math.PI / 180;
        return new Point(Pivot.X + r * Math.Sin(a), Pivot.Y - r * Math.Cos(a));
    }

    private double AngleOf(double cents) => _scale.Deflection(cents) * MaxAngle;

    private static Geometry Band(double r0, double r1, double fromDeg, double toDeg)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(At(r0, fromDeg), true, true);
            ctx.LineTo(At(r1, fromDeg), true, false);
            ctx.ArcTo(At(r1, toDeg), new Size(r1, r1), 0, false, SweepDirection.Clockwise, true, false);
            ctx.LineTo(At(r0, toDeg), true, false);
            ctx.ArcTo(At(r0, fromDeg), new Size(r0, r0), 0, false, SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    private double PixelsPerDip => VisualTreeHelper.GetDpi(this).PixelsPerDip;

    // ---------------------------------------------------------------- drawing

    private void RebuildAll()
    {
        DrawFace();
        DrawPanel();
        DrawGlass();
        RedrawNeedle(force: true);
        RedrawLamp(force: true);
        RedrawReadout();
    }

    private void DrawFace()
    {
        using var dc = _face.RenderOpen();
        // The case: black crackle finish inside a chrome rim.
        var shadow = VintageArt.Frozen(Color.FromArgb(120, 0, 0, 0));
        dc.DrawRoundedRectangle(shadow, null, new Rect(6, 10, DesignW - 6, DesignH - 10), 40, 40);
        var chrome = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromRgb(0xEE, 0xF0, 0xF2), 0), new(Color.FromRgb(0x9A, 0x9E, 0xA4), 0.35),
            new(Color.FromRgb(0x55, 0x59, 0x5F), 0.7), new(Color.FromRgb(0x2A, 0x2C, 0x30), 1),
        }, new Point(0.2, 0), new Point(0.8, 1));
        chrome.Freeze();
        dc.DrawRoundedRectangle(chrome, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x14, 0x15, 0x17)), 2), new Rect(0, 0, DesignW, DesignH - 4), 38, 38);
        var body = new LinearGradientBrush(Color.FromRgb(0x2A, 0x2C, 0x2E), Color.FromRgb(0x12, 0x13, 0x14), 90);
        body.Freeze();
        dc.DrawRoundedRectangle(body, null, new Rect(14, 14, DesignW - 28, DesignH - 32), 28, 28);
        dc.DrawRoundedRectangle(VintageArt.GrainBrush(2.0, 0.25), null, new Rect(14, 14, DesignW - 28, DesignH - 32), 28, 28);

        // The face: warm ivory, lit from above.
        var ivory = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromRgb(0xFA, 0xF4, 0xE2), 0), new(Color.FromRgb(0xF0, 0xE6, 0xCC), 0.6), new(Color.FromRgb(0xDE, 0xD2, 0xB4), 1),
        }, new Point(0.5, 0), new Point(0.5, 1));
        ivory.Freeze();
        dc.DrawRoundedRectangle(ivory, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x0A, 0x0A, 0x0A)), 3), Face, 18, 18);

        // Colour bands under the scale: red (far), yellow (near), and a broad green block where the note is in tune.
        double inTune = AngleOf(_scale.InTuneCents), near = AngleOf(_scale.NearCents);
        var red = VintageArt.Frozen(VintageArt.Blend(FarColor, Colors.Black, 0.12));
        var yellow = VintageArt.Frozen(Color.FromRgb(0xF2, 0xB8, 0x1C));
        var green = VintageArt.Frozen(Color.FromRgb(0x2E, 0xC4, 0x4A));
        dc.DrawGeometry(red, null, Band(368, 396, -MaxAngle, -near));
        dc.DrawGeometry(red, null, Band(368, 396, near, MaxAngle));
        dc.DrawGeometry(yellow, null, Band(368, 396, -near, -inTune));
        dc.DrawGeometry(yellow, null, Band(368, 396, inTune, near));
        dc.DrawGeometry(green, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x14, 0x6A, 0x24)), 2), Band(340, 398, -inTune, inTune));

        // The scale line and its ticks: every cent near the centre, every five beyond, long ones every ten.
        var ink = VintageArt.Frozen(Ink);
        var arc = new StreamGeometry();
        using (var ctx = arc.Open())
        {
            ctx.BeginFigure(At(ArcR, -MaxAngle), false, false);
            ctx.ArcTo(At(ArcR, MaxAngle), new Size(ArcR, ArcR), 0, false, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, VintageArt.FrozenPen(ink, 4), arc);
        int range = (int)Math.Round(_scale.RangeCents);
        for (int c = -range; c <= range; c++)
        {
            bool major = c % 10 == 0, mid = c % 5 == 0;
            if (!major && !mid && Math.Abs(c) > 10) continue;
            double len = major ? 34 : mid ? 22 : 14, width = major ? 5 : mid ? 3.2 : 2.2;
            double a = AngleOf(c);
            dc.DrawLine(VintageArt.FrozenPen(ink, width, PenLineCap.Flat), At(TickR, a), At(TickR + len, a));
        }
        // Numerals: 0, 10, 20, 30 and the ends (40 would crowd the end).
        double ppd = PixelsPerDip;
        foreach (int c in new[] { 0, 10, 20, 30, range })
        {
            foreach (int sign in c == 0 ? new[] { 1 } : new[] { -1, 1 })
            {
                double a = AngleOf(sign * c);
                var ft = VintageArt.Text(c.ToString(CultureInfo.InvariantCulture), c == 0 ? 44 : 38, ink, FontWeights.Bold, ppd);
                VintageArt.DrawCenteredText(dc, ft, At(LabelR, a), a);
            }
        }
        // Flat and sharp, large, in the top corners (the unit is printed in the window below, clear of the needle).
        DrawFlat(dc, new Point(118, 136), 120, ink);
        DrawSharp(dc, new Point(882, 136), 104, ink);
        var flatWord = VintageArt.Text("FLAT", 24, VintageArt.Frozen(VintageArt.WithAlpha(Ink, 0.7)), FontWeights.SemiBold, ppd);
        VintageArt.DrawCenteredText(dc, flatWord, new Point(118, 226));
        var sharpWord = VintageArt.Text("SHARP", 24, VintageArt.Frozen(VintageArt.WithAlpha(Ink, 0.7)), FontWeights.SemiBold, ppd);
        VintageArt.DrawCenteredText(dc, sharpWord, new Point(882, 226));

        // The lamp's chrome bezel, set into the face.
        dc.DrawEllipse(chrome, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x20, 0x20, 0x20)), 2), LampCentre, LampR + 12, LampR + 12);
    }

    /// <summary>A sharp sign (♯) of height <paramref name="h"/>, centred on <paramref name="c"/>, as strokes (no font needed).</summary>
    internal static void DrawSharp(DrawingContext dc, Point c, double h, Brush brush)
    {
        double w = h * 0.62, stem = h * 0.085, bar = h * 0.16, slope = h * 0.12;
        var pen = VintageArt.FrozenPen(brush, stem);
        dc.DrawLine(pen, new Point(c.X - w * 0.2, c.Y - h * 0.5 + slope * 0.4), new Point(c.X - w * 0.2, c.Y + h * 0.5));
        dc.DrawLine(pen, new Point(c.X + w * 0.2, c.Y - h * 0.5), new Point(c.X + w * 0.2, c.Y + h * 0.5 - slope * 0.4));
        var barPen = VintageArt.FrozenPen(brush, bar);
        foreach (double y in new[] { -h * 0.16, h * 0.2 })
        {
            dc.DrawLine(barPen, new Point(c.X - w / 2, c.Y + y + slope / 2), new Point(c.X + w / 2, c.Y + y - slope / 2));
        }
    }

    /// <summary>A flat sign (♭) of height <paramref name="h"/>, centred on <paramref name="c"/>, as strokes (no font needed).</summary>
    internal static void DrawFlat(DrawingContext dc, Point c, double h, Brush brush)
    {
        double x = c.X - h * 0.16, top = c.Y - h * 0.5, bottom = c.Y + h * 0.5, stem = h * 0.08;
        dc.DrawLine(VintageArt.FrozenPen(brush, stem), new Point(x, top), new Point(x, bottom));
        var bowl = new StreamGeometry();
        using (var ctx = bowl.Open())
        {
            ctx.BeginFigure(new Point(x, c.Y + h * 0.02), true, true);
            ctx.BezierTo(new Point(x + h * 0.22, c.Y - h * 0.16), new Point(x + h * 0.48, c.Y - h * 0.08), new Point(x + h * 0.34, c.Y + h * 0.16), true, false);
            ctx.BezierTo(new Point(x + h * 0.26, c.Y + h * 0.3), new Point(x + h * 0.12, c.Y + h * 0.42), new Point(x, bottom), true, false);
            ctx.LineTo(new Point(x, bottom - h * 0.12), false, false);
            ctx.BezierTo(new Point(x + h * 0.1, c.Y + h * 0.3), new Point(x + h * 0.26, c.Y + h * 0.16), new Point(x + h * 0.24, c.Y + h * 0.06), false, false);
            ctx.BezierTo(new Point(x + h * 0.22, c.Y - h * 0.02), new Point(x + h * 0.1, c.Y - h * 0.02), new Point(x, c.Y + h * 0.12), false, false);
        }
        bowl.Freeze();
        dc.DrawGeometry(brush, null, bowl);
    }

    private void DrawPanel()
    {
        using var dc = _panel.RenderOpen();
        // A dark glass window under the face; its top edge hides the needle's pivot.
        dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromRgb(0x0A, 0x0A, 0x0A)), null, new Rect(Panel.X - 6, Panel.Y - 6, Panel.Width + 12, Panel.Height + 12), 18, 18);
        var glass = new LinearGradientBrush(Color.FromRgb(0x14, 0x18, 0x16), Color.FromRgb(0x04, 0x06, 0x05), 90);
        glass.Freeze();
        dc.DrawRoundedRectangle(glass, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x5A, 0x5E, 0x62)), 2), Panel, 14, 14);
    }

    private void RedrawReadout()
    {
        using var dc = _readout.RenderOpen();
        double ppd = PixelsPerDip;
        var bright = VintageArt.Frozen(Readout);
        var dim = VintageArt.Frozen(VintageArt.WithAlpha(Readout, 0.75));
        double mid = Panel.Y + Panel.Height / 2;
        var (letter, accidental) = SplitNote(Note);
        bool hasPitch = !double.IsNaN(Cents) && letter is not null;
        if (letter is null)
        {
            var dash = VintageArt.Text("—", 120, VintageArt.Frozen(VintageArt.WithAlpha(Readout, 0.25)), FontWeights.Bold, ppd);
            VintageArt.DrawCenteredText(dc, dash, new Point(500, mid));
        }
        else
        {
            // The note: a large letter, then the accidental raised and the octave lowered beside it.
            var big = VintageArt.Text(letter, 168, hasPitch ? bright : dim, FontWeights.Bold, ppd);
            var octave = Octave is { } o ? VintageArt.Text(o.ToString(CultureInfo.InvariantCulture), 70, hasPitch ? bright : dim, FontWeights.SemiBold, ppd) : null;
            double accW = accidental == 0 ? 0 : 66;
            double total = big.Width + Math.Max(accW, octave?.Width ?? 0) + 8;
            double x = 500 - total / 2;
            VintageArt.DrawCenteredText(dc, big, new Point(x + big.Width / 2, mid + 4));
            double sideX = x + big.Width + 8;
            if (accidental > 0) DrawSharp(dc, new Point(sideX + accW / 2, mid - 40), 72, hasPitch ? bright : dim);
            else if (accidental < 0) DrawFlat(dc, new Point(sideX + accW / 2 + 6, mid - 40), 80, hasPitch ? bright : dim);
            if (octave is not null) VintageArt.DrawCenteredText(dc, octave, new Point(sideX + octave.Width / 2, mid + 46));
        }
        // The frequency on the left and the cents on the right.
        if (double.IsFinite(Frequency) && Frequency > 0)
        {
            var hz = VintageArt.Text(Frequency.ToString(Frequency < 1000 ? "0.0" : "0", CultureInfo.InvariantCulture), 52, bright, FontWeights.SemiBold, ppd);
            VintageArt.DrawCenteredText(dc, hz, new Point(180, mid - 14));
            VintageArt.DrawCenteredText(dc, VintageArt.Text("Hz", 28, dim, FontWeights.SemiBold, ppd), new Point(180, mid + 38));
        }
        if (!double.IsNaN(Cents))
        {
            double c = Math.Round(Cents);
            string text = c == 0 ? "0" : (c > 0 ? "+" : "−") + Math.Abs(c).ToString("0", CultureInfo.InvariantCulture);
            var colour = VintageArt.Frozen(LampColour(State));
            VintageArt.DrawCenteredText(dc, VintageArt.Text(text, 52, colour, FontWeights.SemiBold, ppd), new Point(820, mid - 14));
            VintageArt.DrawCenteredText(dc, VintageArt.Text("CENTS", 28, dim, FontWeights.SemiBold, ppd), new Point(820, mid + 38));
        }
    }

    /// <summary>The note's letter (upper case) and accidental (+1 sharp, −1 flat, 0 natural); a null letter for none.</summary>
    internal static (string? Letter, int Accidental) SplitNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return (null, 0);
        string s = note.Trim();
        string letter = char.ToUpperInvariant(s[0]).ToString();
        string rest = s[1..];
        int accidental = rest.StartsWith('♯') || rest.StartsWith('#') ? 1 : rest.StartsWith('♭') || rest.StartsWith('b') ? -1 : 0;
        return (letter, accidental);
    }

    internal static Color LampColour(TuningState state) => state switch
    {
        TuningState.InTune => InTuneColor,
        TuningState.Near => NearColor,
        TuningState.Far => FarColor,
        _ => Color.FromRgb(0x8C, 0x8C, 0x84),
    };

    private void RedrawNeedle(bool force)
    {
        double d = _ballistics.Position;
        if (!force && Math.Abs(d - _drawnDeflection) < 0.0004) return;
        _drawnDeflection = d;
        double a = d * MaxAngle;
        using var dc = _needle.RenderOpen();
        // A long, tapered black needle with a soft shadow on the face.
        dc.PushTransform(new TranslateTransform(5, 7));
        dc.DrawGeometry(VintageArt.Frozen(Color.FromArgb(60, 0, 0, 0)), null, NeedleShape(a));
        dc.Pop();
        dc.DrawGeometry(VintageArt.Frozen(Color.FromRgb(0x10, 0x10, 0x10)), null, NeedleShape(a));
    }

    private static Geometry NeedleShape(double deg)
    {
        double rad = deg * Math.PI / 180;
        var along = new Vector(Math.Sin(rad), -Math.Cos(rad));
        var across = new Vector(-along.Y, along.X);
        var baseC = Pivot + along * 70;
        var tip = Pivot + along * NeedleR;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(baseC + across * 9, true, true);
            ctx.LineTo(tip + across * 2.2, true, false);
            ctx.LineTo(tip - across * 2.2, true, false);
            ctx.LineTo(baseC - across * 9, true, false);
        }
        g.Freeze();
        return g;
    }

    private void RedrawLamp(bool force)
    {
        var state = State;
        if (!force && state == _drawnState) return;
        _drawnState = state;
        using var dc = _lamp.RenderOpen();
        VintageArt.DrawLamp(dc, LampCentre, LampR, LampColour(state), state != TuningState.None, 1.2);
    }

    private void DrawGlass()
    {
        using var dc = _glass.RenderOpen();
        // A soft reflection across the top of the face's glass, and the shadow its rim casts.
        var spec = new LinearGradientBrush(Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), new Point(0.5, 0), new Point(0.5, 1));
        spec.Freeze();
        dc.DrawRoundedRectangle(spec, null, new Rect(Face.X + 10, Face.Y + 6, Face.Width - 20, 70), 14, 14);
        var rim = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(70, 0, 0, 0)), 10);
        dc.DrawRoundedRectangle(null, rim, new Rect(Face.X + 5, Face.Y + 5, Face.Width - 10, Face.Height - 10), 16, 16);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TunerMeterAutomationPeer(this);
}

public sealed class TunerMeterAutomationPeer : FrameworkElementAutomationPeer
{
    public TunerMeterAutomationPeer(TunerMeter owner) : base(owner) { }
    protected override string GetClassNameCore() => nameof(TunerMeter);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
    protected override string GetHelpTextCore()
    {
        var m = (TunerMeter)Owner;
        if (double.IsNaN(m.Cents) || string.IsNullOrWhiteSpace(m.Note)) return "No pitch";
        string state = m.State switch { TuningState.InTune => "in tune", TuningState.Near => "near", _ => "far" };
        double c = Math.Round(m.Cents);
        string cents = c == 0 ? "0 cents" : string.Format(CultureInfo.InvariantCulture, "{0} cents {1}", Math.Abs(c), c > 0 ? "sharp" : "flat");
        return $"{m.Note}{m.Octave}, {cents}, {state}";
    }
    protected override string GetNameCore()
    {
        string name = base.GetNameCore();
        return string.IsNullOrEmpty(name) ? "Tuner, " + GetHelpTextCore() : name;
    }
}
