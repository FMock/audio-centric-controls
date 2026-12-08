using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using AudioCentric.Controls.Midi;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// A bars-and-beats ruler for the MIDI controls: bar numbers and beat ticks on the shared time axis, the playhead (an amber
/// flag), <see cref="Markers"/> (labelled ticks such as a clip's start) and the loop range. Clicking or dragging in the
/// upper half sends the tick (snapped unless Alt is held) to <see cref="LocateCommand"/>; dragging in the lower half sets
/// <see cref="LoopStart"/> and <see cref="LoopEnd"/> (a click there clears them). The wheel with Ctrl zooms time.
/// </summary>
public class BarBeatRuler : MidiTimelineElement
{
    private enum Drag { None, Locate, Loop }
    private Drag _drag;
    private long _loopAnchor;

    static BarBeatRuler()
    {
        FocusableProperty.OverrideMetadata(typeof(BarBeatRuler), new FrameworkPropertyMetadata(false));
        ClipToBoundsProperty.OverrideMetadata(typeof(BarBeatRuler), new FrameworkPropertyMetadata(true));
        CursorProperty.OverrideMetadata(typeof(BarBeatRuler), new FrameworkPropertyMetadata(Cursors.Hand));
    }

    /// <summary>Labelled ticks drawn on the ruler.</summary>
    public IReadOnlyList<RulerMarker>? Markers { get => (IReadOnlyList<RulerMarker>?)GetValue(MarkersProperty); set => SetValue(MarkersProperty, value); }
    public static readonly DependencyProperty MarkersProperty = DependencyProperty.Register(
        nameof(Markers), typeof(IReadOnlyList<RulerMarker>), typeof(BarBeatRuler), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The loop range's first tick (NaN = no loop range).</summary>
    public double LoopStart { get => (double)GetValue(LoopStartProperty); set => SetValue(LoopStartProperty, value); }
    public static readonly DependencyProperty LoopStartProperty = DependencyProperty.Register(
        nameof(LoopStart), typeof(double), typeof(BarBeatRuler), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The tick after the loop range.</summary>
    public double LoopEnd { get => (double)GetValue(LoopEndProperty); set => SetValue(LoopEndProperty, value); }
    public static readonly DependencyProperty LoopEndProperty = DependencyProperty.Register(
        nameof(LoopEnd), typeof(double), typeof(BarBeatRuler), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether the lower half sets a loop range (off: the whole ruler locates).</summary>
    public bool IsLoopEditable { get => (bool)GetValue(IsLoopEditableProperty); set => SetValue(IsLoopEditableProperty, value); }
    public static readonly DependencyProperty IsLoopEditableProperty = DependencyProperty.Register(
        nameof(IsLoopEditable), typeof(bool), typeof(BarBeatRuler), new FrameworkPropertyMetadata(true));

    /// <summary>Receives the tick (a <see cref="long"/>) clicked or dragged to in the upper half.</summary>
    public ICommand? LocateCommand { get => (ICommand?)GetValue(LocateCommandProperty); set => SetValue(LocateCommandProperty, value); }
    public static readonly DependencyProperty LocateCommandProperty = DependencyProperty.Register(nameof(LocateCommand), typeof(ICommand), typeof(BarBeatRuler));

    protected override AutomationPeer OnCreateAutomationPeer() => new MidiControlAutomationPeer(this, "Bar and beat ruler");

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 26 : Math.Min(26, availableSize.Height));

    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        if (size.Width < 2 || size.Height < 4) return;
        dc.DrawRectangle(PanelBrush(), null, new Rect(size));
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var (s, e) = EffectiveRange;
        double ppt = size.Width / (e - s);

        if (!double.IsNaN(LoopStart) && !double.IsNaN(LoopEnd) && LoopEnd > LoopStart)
        {
            double x0 = Math.Clamp(XOf(LoopStart, size.Width), 0, size.Width), x1 = Math.Clamp(XOf(LoopEnd, size.Width), 0, size.Width);
            dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Amber, 0.30)), null, new Rect(x0, size.Height / 2, Math.Max(0, x1 - x0), size.Height / 2));
        }

        var bar = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, 0.75)), 1);
        var beat = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, 0.35)), 1);
        var label = PlotArt.LabelBrush(210);
        double labelEvery = 0, lastLabel = double.NegativeInfinity;
        foreach (var line in Grid.Lines(s, e, ppt, 0, 5))
        {
            double x = Math.Round(XOf(line.Tick, size.Width)) + 0.5;
            if (line.Level == GridLineLevel.Bar)
            {
                dc.DrawLine(bar, new Point(x, size.Height * 0.35), new Point(x, size.Height));
                var ft = VintageArt.Text(line.Bar.ToString(System.Globalization.CultureInfo.InvariantCulture), 10, label, FontWeights.SemiBold, dpi);
                if (labelEvery == 0) labelEvery = ft.Width + 8;
                if (x - lastLabel >= labelEvery)
                {
                    dc.DrawText(ft, new Point(x + 3, 1));
                    lastLabel = x;
                }
            }
            else
            {
                dc.DrawLine(beat, new Point(x, size.Height * 0.7), new Point(x, size.Height));
            }
        }

        if (Markers is { Count: > 0 } markers)
        {
            var markerPen = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x7C, 0xC8, 0xF0)), 1);
            var markerText = VintageArt.Frozen(Color.FromRgb(0x7C, 0xC8, 0xF0));
            foreach (var m in markers)
            {
                double x = Math.Round(XOf(m.Tick, size.Width)) + 0.5;
                if (x < -40 || x > size.Width) continue;
                dc.DrawLine(markerPen, new Point(x, size.Height * 0.5), new Point(x, size.Height));
                var ft = VintageArt.Text(m.Label, 8.5, markerText, FontWeights.Normal, dpi);
                dc.DrawText(ft, new Point(x + 2, size.Height - ft.Height));
            }
        }

        double p = Playhead;
        if (!double.IsNaN(p))
        {
            double x = XOf(p, size.Width);
            if (x >= -6 && x <= size.Width + 6)
            {
                var flag = new StreamGeometry();
                using (var g = flag.Open())
                {
                    g.BeginFigure(new Point(x - 5, size.Height - 8), true, true);
                    g.LineTo(new Point(x + 5, size.Height - 8), true, false);
                    g.LineTo(new Point(x, size.Height), true, false);
                }
                flag.Freeze();
                dc.DrawGeometry(VintageArt.Frozen(PlotArt.Amber), null, flag);
            }
        }
        dc.DrawLine(VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(160, 0, 0, 0)), 1), new Point(0, size.Height - 0.5), new Point(size.Width, size.Height - 0.5));
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Left) return;
        var p = e.GetPosition(this);
        bool fine = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        long tick = Math.Max(0, Snapped(TickAt(p.X, RenderSize.Width), fine));
        CaptureMouse();
        if (IsLoopEditable && p.Y >= RenderSize.Height / 2)
        {
            _drag = Drag.Loop;
            _loopAnchor = tick;
            SetCurrentValue(LoopStartProperty, double.NaN);
            SetCurrentValue(LoopEndProperty, double.NaN);
        }
        else
        {
            _drag = Drag.Locate;
            PianoRoll.Send(LocateCommand, tick);
        }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag == Drag.None) return;
        bool fine = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        long tick = Math.Max(0, Snapped(TickAt(e.GetPosition(this).X, RenderSize.Width), fine));
        if (_drag == Drag.Locate)
        {
            PianoRoll.Send(LocateCommand, tick);
        }
        else if (tick != _loopAnchor)
        {
            SetCurrentValue(LoopStartProperty, (double)Math.Min(tick, _loopAnchor));
            SetCurrentValue(LoopEndProperty, (double)Math.Max(tick, _loopAnchor));
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        _drag = Drag.None;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = Drag.None;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        ZoomTime(Math.Pow(0.8, e.Delta / 120.0), TickAt(e.GetPosition(this).X, RenderSize.Width));
        e.Handled = true;
    }
}
