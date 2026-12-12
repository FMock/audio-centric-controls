using System.Windows;
using System.Windows.Media;
using AudioCentric.Controls.Midi;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// The shared time axis of the MIDI controls (<see cref="PianoRoll"/>, <see cref="VelocityLane"/>,
/// <see cref="ControllerLane"/>, <see cref="BarBeatRuler"/>): a visible range of ticks, the musical grid and the snap step.
/// Bind the same values to every control of an editor so they line up.
/// </summary>
public abstract class MidiTimelineElement : FrameworkElement
{
    /// <summary>The first visible tick.</summary>
    public double VisibleStartTick { get => (double)GetValue(VisibleStartTickProperty); set => SetValue(VisibleStartTickProperty, value); }
    public static readonly DependencyProperty VisibleStartTickProperty = DependencyProperty.Register(
        nameof(VisibleStartTick), typeof(double), typeof(MidiTimelineElement),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender, OnVisualChanged));

    /// <summary>The tick at the right edge (after <see cref="VisibleStartTick"/>; otherwise four bars are shown).</summary>
    public double VisibleEndTick { get => (double)GetValue(VisibleEndTickProperty); set => SetValue(VisibleEndTickProperty, value); }
    public static readonly DependencyProperty VisibleEndTickProperty = DependencyProperty.Register(
        nameof(VisibleEndTick), typeof(double), typeof(MidiTimelineElement),
        new FrameworkPropertyMetadata(4 * 4 * 960.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender, OnVisualChanged));

    /// <summary>Ticks per quarter note and the time signature.</summary>
    public MusicalGrid Grid { get => (MusicalGrid)GetValue(GridProperty); set => SetValue(GridProperty, value); }
    public static readonly DependencyProperty GridProperty = DependencyProperty.Register(
        nameof(Grid), typeof(MusicalGrid), typeof(MidiTimelineElement),
        new FrameworkPropertyMetadata(MusicalGrid.Default, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualChanged), v => v is MusicalGrid);

    /// <summary>The snap step in ticks (0 = off). Gestures land on it unless the fine modifier (Alt) is held; the grid shows it.</summary>
    public long SnapTicks { get => (long)GetValue(SnapTicksProperty); set => SetValue(SnapTicksProperty, value); }
    public static readonly DependencyProperty SnapTicksProperty = DependencyProperty.Register(
        nameof(SnapTicks), typeof(long), typeof(MidiTimelineElement),
        new FrameworkPropertyMetadata(240L, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualChanged));

    /// <summary>The playhead in ticks; NaN hides it.</summary>
    public double Playhead { get => (double)GetValue(PlayheadProperty); set => SetValue(PlayheadProperty, value); }
    public static readonly DependencyProperty PlayheadProperty = DependencyProperty.Register(
        nameof(Playhead), typeof(double), typeof(MidiTimelineElement),
        new FrameworkPropertyMetadata(double.NaN, (d, _) => ((MidiTimelineElement)d).OnPlayheadChanged()));

    /// <summary>The visible range in use: the bound one, or four bars from the start when it is empty.</summary>
    public (double Start, double End) EffectiveRange
    {
        get
        {
            double s = Math.Max(0, VisibleStartTick), e = VisibleEndTick;
            return e > s ? (s, e) : (s, s + 4 * Grid.TicksPerBar);
        }
    }

    protected double XOf(double tick, double width)
    {
        var (s, e) = EffectiveRange;
        return (tick - s) / (e - s) * width;
    }

    protected double TickAt(double x, double width)
    {
        var (s, e) = EffectiveRange;
        return s + x / Math.Max(1, width) * (e - s);
    }

    /// <summary>Snaps a tick to <see cref="SnapTicks"/> unless <paramref name="fine"/>.</summary>
    protected long Snapped(double tick, bool fine) => MusicalGrid.Snap(tick, fine ? 0 : SnapTicks);

    /// <summary>Called when the visible range, grid or snap changes (the default redraws).</summary>
    protected virtual void OnVisualChange() => InvalidateVisual();

    /// <summary>Called when the playhead moves (the default redraws).</summary>
    protected virtual void OnPlayheadChanged() => InvalidateVisual();

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((MidiTimelineElement)d).OnVisualChange();

    /// <summary>Zooms the time axis by <paramref name="factor"/> (&lt; 1 zooms in) around <paramref name="anchorTick"/>.</summary>
    public void ZoomTime(double factor, double anchorTick)
    {
        var (s, e) = EffectiveRange;
        double span = Math.Clamp((e - s) * factor, Math.Max(16, Grid.TicksPerQuarter / 4.0), Grid.TicksPerBar * 4096.0);
        double t = (anchorTick - s) / (e - s);
        double start = Math.Max(0, anchorTick - t * span);
        SetCurrentValue(VisibleStartTickProperty, start);
        SetCurrentValue(VisibleEndTickProperty, start + span);
    }

    /// <summary>Scrolls the time axis by <paramref name="ticks"/> (never before tick 0).</summary>
    public void ScrollTime(double ticks)
    {
        var (s, e) = EffectiveRange;
        double start = Math.Max(0, s + ticks);
        SetCurrentValue(VisibleStartTickProperty, start);
        SetCurrentValue(VisibleEndTickProperty, start + (e - s));
    }

    // ---- shared artwork

    internal static readonly Color PanelTop = Color.FromRgb(0x0B, 0x12, 0x0C), PanelBottom = Color.FromRgb(0x06, 0x09, 0x06);

    internal static Brush PanelBrush()
    {
        var b = new LinearGradientBrush(PanelTop, PanelBottom, 90);
        b.Freeze();
        return b;
    }

    internal static Color ColorOf(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    // Grid line strengths on the dark green screen: bars strongest, then beats, then the snap step's subdivisions, which
    // must still read clearly enough to place a note by eye (at 0.07 they all but vanished on most monitors).
    internal const double GridBarAlpha = 0.62, GridBeatAlpha = 0.42, GridSubdivisionAlpha = 0.28;

    /// <summary>Draws the vertical grid lines over <paramref name="area"/>.</summary>
    protected void DrawTimeGrid(DrawingContext dc, Rect area, bool showSubdivisions = true)
    {
        var (s, e) = EffectiveRange;
        double ppt = area.Width / (e - s);
        var bar = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, GridBarAlpha)), 1);
        var beat = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, GridBeatAlpha)), 1);
        var sub = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, GridSubdivisionAlpha)), 1);
        foreach (var line in Grid.Lines(s, e, ppt, showSubdivisions ? SnapTicks : 0))
        {
            double x = Math.Round(area.Left + (line.Tick - s) * ppt) + 0.5;
            var pen = line.Level switch { GridLineLevel.Bar => bar, GridLineLevel.Beat => beat, _ => sub };
            dc.DrawLine(pen, new Point(x, area.Top), new Point(x, area.Bottom));
        }
    }

    /// <summary>Draws the playhead (amber) over <paramref name="area"/>.</summary>
    protected void DrawPlayhead(DrawingContext dc, Rect area)
    {
        double p = Playhead;
        if (double.IsNaN(p)) return;
        double x = area.Left + XOf(p, area.Width);
        if (x < area.Left - 1 || x > area.Right + 1) return;
        dc.DrawLine(VintageArt.FrozenPen(VintageArt.Frozen(PlotArt.Amber), 1.2), new Point(x, area.Top), new Point(x, area.Bottom));
    }
}
