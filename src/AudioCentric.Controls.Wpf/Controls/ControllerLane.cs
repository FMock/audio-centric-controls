using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using AudioCentric.Controls.Midi;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// A controller lane under a piano roll: one controller's events (a control change, or pitch bend with
/// <see cref="Minimum"/> −8192 and <see cref="Maximum"/> 8191) drawn as the steps MIDI plays them, each point marked, with
/// an optional centre line (<see cref="Center"/>: 64 for pan, 0 for bend). Drawing: drag freehand; Shift+drag draws a
/// straight ramp; Ctrl+drag erases the range dragged over. The stroke is shown while drawing and sent once, when the
/// button is released, as a <see cref="ControllerEditRequest"/> to <see cref="EditCommand"/>. Freehand points are one per
/// <see cref="Resolution"/> ticks; a ramp has a point every <see cref="Resolution"/> ticks where the value changes.
/// </summary>
public class ControllerLane : MidiTimelineElement
{
    private enum Stroke { None, Freehand, Line, Erase }
    private Stroke _stroke;
    private Point _down, _last;
    private readonly List<ControllerPoint> _drawn = new();

    static ControllerLane()
    {
        FocusableProperty.OverrideMetadata(typeof(ControllerLane), new FrameworkPropertyMetadata(true));
        FocusVisualStyleProperty.OverrideMetadata(typeof(ControllerLane), new FrameworkPropertyMetadata(null));
        ClipToBoundsProperty.OverrideMetadata(typeof(ControllerLane), new FrameworkPropertyMetadata(true));
        CursorProperty.OverrideMetadata(typeof(ControllerLane), new FrameworkPropertyMetadata(Cursors.Pen));
    }

    /// <summary>The controller's events, in tick order.</summary>
    public IReadOnlyList<ControllerPoint>? Points { get => (IReadOnlyList<ControllerPoint>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<ControllerPoint>), typeof(ControllerLane), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Minimum { get => (int)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(int), typeof(ControllerLane), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(int), typeof(ControllerLane), new FrameworkPropertyMetadata(127, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>A value marked by a centre line (NaN = none).</summary>
    public double Center { get => (double)GetValue(CenterProperty); set => SetValue(CenterProperty, value); }
    public static readonly DependencyProperty CenterProperty = DependencyProperty.Register(
        nameof(Center), typeof(double), typeof(ControllerLane), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The value before the first point (what the controller rests at: 0, 64 for pan, 0 for bend …); NaN draws nothing there.</summary>
    public double RestValue { get => (double)GetValue(RestValueProperty); set => SetValue(RestValueProperty, value); }
    public static readonly DependencyProperty RestValueProperty = DependencyProperty.Register(
        nameof(RestValue), typeof(double), typeof(ControllerLane), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The lane's name, printed in its corner ("MODULATION", "PITCH BEND").</summary>
    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(ControllerLane), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The spacing of drawn points, in ticks (30 by default: a 1/128 note at 960 ticks per quarter).</summary>
    public long Resolution { get => (long)GetValue(ResolutionProperty); set => SetValue(ResolutionProperty, value); }
    public static readonly DependencyProperty ResolutionProperty = DependencyProperty.Register(
        nameof(Resolution), typeof(long), typeof(ControllerLane), new FrameworkPropertyMetadata(30L));

    /// <summary>The colour of the curve.</summary>
    public Color CurveColor { get => (Color)GetValue(CurveColorProperty); set => SetValue(CurveColorProperty, value); }
    public static readonly DependencyProperty CurveColorProperty = DependencyProperty.Register(
        nameof(CurveColor), typeof(Color), typeof(ControllerLane), new FrameworkPropertyMetadata(Color.FromRgb(0x7C, 0xC8, 0xF0), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Receives a <see cref="ControllerEditRequest"/> when a stroke is finished.</summary>
    public ICommand? EditCommand { get => (ICommand?)GetValue(EditCommandProperty); set => SetValue(EditCommandProperty, value); }
    public static readonly DependencyProperty EditCommandProperty = DependencyProperty.Register(nameof(EditCommand), typeof(ICommand), typeof(ControllerLane));

    protected override AutomationPeer OnCreateAutomationPeer() => new MidiControlAutomationPeer(this, Label ?? "Controller lane");

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 80 : availableSize.Height);

    private const double Top = 5, Bottom = 4;

    private double Span => Math.Max(1, Maximum - Minimum);
    private double YOf(double value) => Top + (1 - (value - Minimum) / Span) * Math.Max(1, RenderSize.Height - Top - Bottom);
    private int ValueAt(double y) => (int)Math.Clamp(Math.Round(Minimum + (1 - (y - Top) / Math.Max(1, RenderSize.Height - Top - Bottom)) * Span), Minimum, Maximum);

    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        if (size.Width < 2 || size.Height < 8) return;
        var area = new Rect(size);
        dc.DrawRectangle(PanelBrush(), null, area);
        DrawTimeGrid(dc, area, showSubdivisions: false);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (!double.IsNaN(Center))
        {
            double y = Math.Round(YOf(Center)) + 0.5;
            dc.DrawLine(VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, 0.25)), 1), new Point(0, y), new Point(size.Width, y));
        }

        var color = CurveColor;
        var points = Points ?? Array.Empty<ControllerPoint>();
        if (_stroke == Stroke.Erase || points.Count > 0 || !double.IsNaN(RestValue))
        {
            var fillFigure = new StreamGeometry();
            var lineFigure = new StreamGeometry();
            double baseY = YOf(double.IsNaN(Center) ? Minimum : Center);
            using (var line = lineFigure.Open())
            using (var fill = fillFigure.Open())
            {
                double x0 = 0;
                double value = double.IsNaN(RestValue) ? (points.Count > 0 ? points[0].Value : Minimum) : RestValue;
                bool started = !double.IsNaN(RestValue);
                if (started)
                {
                    line.BeginFigure(new Point(x0, YOf(value)), false, false);
                    fill.BeginFigure(new Point(x0, baseY), true, true);
                    fill.LineTo(new Point(x0, YOf(value)), false, false);
                }
                foreach (var p in points)
                {
                    double x = XOf(p.Tick, size.Width);
                    if (!started)
                    {
                        line.BeginFigure(new Point(x, YOf(p.Value)), false, false);
                        fill.BeginFigure(new Point(x, baseY), true, true);
                        fill.LineTo(new Point(x, YOf(p.Value)), false, false);
                        started = true;
                    }
                    else
                    {
                        line.LineTo(new Point(x, YOf(value)), true, false);
                        line.LineTo(new Point(x, YOf(p.Value)), true, false);
                        fill.LineTo(new Point(x, YOf(value)), false, false);
                        fill.LineTo(new Point(x, YOf(p.Value)), false, false);
                    }
                    value = p.Value;
                }
                if (started)
                {
                    line.LineTo(new Point(size.Width, YOf(value)), true, false);
                    fill.LineTo(new Point(size.Width, YOf(value)), false, false);
                    fill.LineTo(new Point(size.Width, baseY), false, false);
                }
            }
            fillFigure.Freeze();
            lineFigure.Freeze();
            dc.DrawGeometry(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.16)), null, fillFigure);
            dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(color), 1.4), lineFigure);
            var dot = VintageArt.Frozen(color);
            foreach (var p in points)
            {
                double x = XOf(p.Tick, size.Width);
                if (x >= -3 && x <= size.Width + 3) dc.DrawEllipse(dot, null, new Point(x, YOf(p.Value)), 2.2, 2.2);
            }
        }

        // The stroke being drawn.
        var amber = VintageArt.FrozenPen(VintageArt.Frozen(PlotArt.Amber), 1.3);
        switch (_stroke)
        {
            case Stroke.Line:
                dc.DrawLine(amber, _down, _last);
                break;
            case Stroke.Freehand when _drawn.Count > 1:
                for (int i = 1; i < _drawn.Count; i++)
                    dc.DrawLine(amber, new Point(XOf(_drawn[i - 1].Tick, size.Width), YOf(_drawn[i - 1].Value)), new Point(XOf(_drawn[i].Tick, size.Width), YOf(_drawn[i].Value)));
                break;
            case Stroke.Erase:
                dc.DrawRectangle(VintageArt.Frozen(Color.FromArgb(70, 0xFF, 0x5A, 0x3A)), null, new Rect(new Point(Math.Min(_down.X, _last.X), 0), new Point(Math.Max(_down.X, _last.X), size.Height)));
                break;
        }

        if (!string.IsNullOrEmpty(Label))
        {
            var ft = VintageArt.Text(Label, 9, PlotArt.LabelBrush(170), FontWeights.SemiBold, dpi);
            dc.DrawText(ft, new Point(size.Width - ft.Width - 6, 3));
            var range = VintageArt.Text(string.Create(CultureInfo.InvariantCulture, $"{Minimum} … {Maximum}"), 8, PlotArt.LabelBrush(110), FontWeights.Normal, dpi);
            dc.DrawText(range, new Point(size.Width - range.Width - 6, 3 + ft.Height));
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Left) return;
        Focus();
        CaptureMouse();
        BeginStroke(e.GetPosition(this), Keyboard.Modifiers);
        e.Handled = true;
    }

    /// <summary>Starts a stroke at <paramref name="p"/> (the mouse handler's work; tests call it directly).</summary>
    internal void BeginStroke(Point p, ModifierKeys modifiers)
    {
        _stroke = (modifiers & ModifierKeys.Control) != 0 ? Stroke.Erase : (modifiers & ModifierKeys.Shift) != 0 ? Stroke.Line : Stroke.Freehand;
        _down = p;
        _last = p;
        _drawn.Clear();
        if (_stroke == Stroke.Freehand) _drawn.Add(new ControllerPoint((long)Math.Round(TickAt(p.X, RenderSize.Width)), ValueAt(p.Y)));
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_stroke != Stroke.None) ContinueStroke(e.GetPosition(this));
    }

    /// <summary>Continues the stroke to <paramref name="p"/>; freehand fills in the ticks between the last point and this one.</summary>
    internal void ContinueStroke(Point p)
    {
        if (_stroke == Stroke.Freehand)
        {
            var from = _drawn[^1];
            long tick = (long)Math.Round(TickAt(p.X, RenderSize.Width));
            int value = ValueAt(p.Y);
            // The ticks between, in the order the pointer passed them, so that the latest value wins in each cell.
            var between = ControllerStroke.Line(from.Tick, from.Value, tick, value, Math.Max(1, Resolution)).Where(q => q.Tick != from.Tick);
            _drawn.AddRange(tick >= from.Tick ? between : between.Reverse());
            _drawn.Add(new ControllerPoint(tick, value));
        }
        _last = p;
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_stroke == Stroke.None || e.ChangedButton != MouseButton.Left) return;
        EndStroke(e.GetPosition(this));
    }

    /// <summary>Finishes the stroke and sends it.</summary>
    internal void EndStroke(Point p)
    {
        ContinueStroke(p);
        double width = RenderSize.Width;
        long t0 = Math.Max(0, (long)Math.Round(TickAt(Math.Min(_down.X, _last.X), width)));
        long t1 = Math.Max(0, (long)Math.Round(TickAt(Math.Max(_down.X, _last.X), width)));
        ControllerEditRequest? request = _stroke switch
        {
            Stroke.Erase => new ControllerEditRequest(ControllerEditKind.Erase, t0, t1, Array.Empty<ControllerPoint>()),
            Stroke.Line => new ControllerEditRequest(ControllerEditKind.Draw, t0, t1,
                ControllerStroke.Line(Math.Max(0, (long)Math.Round(TickAt(_down.X, width))), ValueAt(_down.Y), Math.Max(0, (long)Math.Round(TickAt(_last.X, width))), ValueAt(_last.Y), Math.Max(1, Resolution))),
            Stroke.Freehand => FreehandRequest(),
            _ => null,
        };
        _stroke = Stroke.None;
        _drawn.Clear();
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (request is not null) PianoRoll.Send(EditCommand, request);
        InvalidateVisual();
    }

    private ControllerEditRequest FreehandRequest()
    {
        var points = ControllerStroke.Normalize(_drawn, Math.Max(1, Resolution), Minimum, Maximum);
        long from = Math.Max(0, _drawn.Min(p => p.Tick)), to = Math.Max(0, _drawn.Max(p => p.Tick));
        return new ControllerEditRequest(ControllerEditKind.Draw, from, to, points);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _stroke = Stroke.None;
        _drawn.Clear();
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _stroke != Stroke.None)
        {
            _stroke = Stroke.None;
            _drawn.Clear();
            if (IsMouseCaptured) ReleaseMouseCapture();
            InvalidateVisual();
            e.Handled = true;
        }
    }
}
