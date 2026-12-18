using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// Audio waveform display for navigation and editing. It has channel lanes, a time ruler, zoom, scroll, a playhead
/// and a selection. At broad zoom it draws a peak-preserving min/max envelope per device-pixel column. Zoomed in,
/// it draws the individual samples. Each lane is one compact geometry; there is never an element per sample.
/// The host supplies an <see cref="IWaveformSource"/> and keeps decoding and storage.
/// <para>
/// Mouse: click to set the playhead, drag to select, wheel to zoom around the pointer, Shift+wheel or right-drag to
/// scroll, Ctrl+wheel for amplitude zoom. Keys: ←/→ scroll, +/− zoom, Home/End, 0 = zoom to fit, Esc clears the selection.
/// </para>
/// <para>
/// Regions (<see cref="Regions"/>, e.g. the clips of a track) are drawn as outlined blocks; a double-click on one selects
/// it (with <see cref="ClickSelectsRegion"/>, a click does, and the playhead is placed only by clicks off the regions), and
/// a Ctrl+click sends it to <see cref="RegionToggleCommand"/>. A region the host marks <see cref="WaveformRegion.IsSelected"/>
/// is drawn as the selection is. In <see cref="IsMoveMode"/> the pointer is a hand: dragging inside the selection, or on a region, sends
/// <see cref="WaveformMoveRequest"/>s to <see cref="MoveCommand"/> (the host moves its audio); elsewhere it selects as usual.
/// </para>
/// <para>
/// A region's fades (<see cref="WaveformRegion.FadeIn"/>, <see cref="WaveformRegion.FadeOut"/>) are drawn as a labelled,
/// tinted block with the gain curve across it; both halves of a crossfade cross in an X, in their own colour. Setting
/// <see cref="EditedFade"/> adds a handle at each end of a fade. Dragging one sends <see cref="WaveformFadeChange"/>s to
/// <see cref="FadeChangeCommand"/>; Esc, or a click outside the fade, ends the editing.
/// </para>
/// <para>
/// Trimming: in <see cref="IsTrimMode"/> every region has a bracket handle at each edge, and so does the
/// <see cref="EditedRegion"/> in any mode. Dragging one sends <see cref="WaveformTrimRequest"/>s to
/// <see cref="TrimCommand"/> (the host changes where its clip starts or ends); Esc during the drag cancels it.
/// </para>
/// <para>
/// Annotations: <see cref="Spans"/> (tinted ranges with a bar along the lanes' foot), <see cref="Curves"/> (for example a
/// gain reduction) and <see cref="Markers"/> (vertical lines) are drawn over the regions. With <see cref="MarkerCommand"/>
/// set, a marker can be clicked or dragged (<see cref="WaveformMarkerRequest"/>); with <see cref="SpanCommand"/> set, a
/// click on a span's bar sends a <see cref="WaveformSpanRequest"/>.
/// </para>
/// </summary>
public partial class WaveformDisplay : FrameworkElement
{
    private const double RulerHeight = 20;
    private const double LaneGap = 3;

    private readonly VisualCollection _children;
    private readonly DrawingVisual _background = new();
    private readonly DrawingVisual _trace = new();
    private readonly DrawingVisual _overlay = new();

    private float[] _lo = Array.Empty<float>(), _hi = Array.Empty<float>(), _samples = Array.Empty<float>();
    private bool _traceDirty = true;
    private Size _size; // arranged size (RenderSize is not updated until ArrangeOverride returns)
    private IWaveformSource? _subscribed;

    private enum DragMode { None, Select, Pan, Move, Fade, Trim, Marker }
    private DragMode _drag;
    private WaveformMoveTarget _moveTarget;
    private int _moveIndex;
    private double _moveOrigin;       // start of what is being moved, so it never goes before sample 0
    private double _moveDelta;
    private double _moveSelectionStart, _moveSelectionEnd;
    private WaveformFadeId? _dragFade;
    private WaveformFadeHandle _dragHandle;
    private double _dragFadeOrigin, _dragFadeOffset, _dragFadePosition;
    private WaveformEdgeId? _trimEdge, _hoverEdge;
    private double _trimOrigin, _trimOffset, _trimPosition;
    private double _dragAnchorSample;
    private Point _dragStartPoint;
    private double _panStartView;

    static WaveformDisplay()
    {
        FocusableProperty.OverrideMetadata(typeof(WaveformDisplay), new FrameworkPropertyMetadata(true));
        FocusVisualStyleProperty.OverrideMetadata(typeof(WaveformDisplay), new FrameworkPropertyMetadata(null));
        CursorProperty.OverrideMetadata(typeof(WaveformDisplay), new FrameworkPropertyMetadata(Cursors.IBeam));
    }

    public WaveformDisplay()
    {
        _children = new VisualCollection(this) { _background, _trace, _overlay };
    }

    #region Dependency properties

    public IWaveformSource? Source { get => (IWaveformSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(IWaveformSource), typeof(WaveformDisplay), new FrameworkPropertyMetadata(null, OnSourceChanged));

    /// <summary>First visible sample (fractional allowed). With <see cref="VisibleEndSample"/> ≤ start, the whole source is shown.</summary>
    public double VisibleStartSample { get => (double)GetValue(VisibleStartSampleProperty); set => SetValue(VisibleStartSampleProperty, value); }
    public static readonly DependencyProperty VisibleStartSampleProperty = DependencyProperty.Register(
        nameof(VisibleStartSample), typeof(double), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnViewChanged));

    public double VisibleEndSample { get => (double)GetValue(VisibleEndSampleProperty); set => SetValue(VisibleEndSampleProperty, value); }
    public static readonly DependencyProperty VisibleEndSampleProperty = DependencyProperty.Register(
        nameof(VisibleEndSample), typeof(double), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnViewChanged));

    /// <summary>Playhead position in samples; NaN hides it.</summary>
    public double Playhead { get => (double)GetValue(PlayheadProperty); set => SetValue(PlayheadProperty, value); }
    public static readonly DependencyProperty PlayheadProperty = DependencyProperty.Register(
        nameof(Playhead), typeof(double), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    public double SelectionStart { get => (double)GetValue(SelectionStartProperty); set => SetValue(SelectionStartProperty, value); }
    public static readonly DependencyProperty SelectionStartProperty = DependencyProperty.Register(
        nameof(SelectionStart), typeof(double), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    public double SelectionEnd { get => (double)GetValue(SelectionEndProperty); set => SetValue(SelectionEndProperty, value); }
    public static readonly DependencyProperty SelectionEndProperty = DependencyProperty.Register(
        nameof(SelectionEnd), typeof(double), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>Vertical zoom: 1 shows −1…+1 full scale.</summary>
    public double AmplitudeScale { get => (double)GetValue(AmplitudeScaleProperty); set => SetValue(AmplitudeScaleProperty, value); }
    public static readonly DependencyProperty AmplitudeScaleProperty = DependencyProperty.Register(
        nameof(AmplitudeScale), typeof(double), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnViewChanged, (_, v) => Math.Clamp((double)v, 0.25, 64)));

    public Color TraceColor { get => (Color)GetValue(TraceColorProperty); set => SetValue(TraceColorProperty, value); }
    public static readonly DependencyProperty TraceColorProperty = DependencyProperty.Register(
        nameof(TraceColor), typeof(Color), typeof(WaveformDisplay), new FrameworkPropertyMetadata(Color.FromRgb(0x6C, 0xF2, 0x4A), OnViewChanged));

    public bool ShowRuler { get => (bool)GetValue(ShowRulerProperty); set => SetValue(ShowRulerProperty, value); }
    public static readonly DependencyProperty ShowRulerProperty = DependencyProperty.Register(
        nameof(ShowRuler), typeof(bool), typeof(WaveformDisplay), new FrameworkPropertyMetadata(true, OnLayoutChanged));

    /// <summary>Regions drawn as outlined blocks over the trace (e.g. a track's clips), in source samples; later ones on top.</summary>
    public IReadOnlyList<WaveformRegion>? Regions { get => (IReadOnlyList<WaveformRegion>?)GetValue(RegionsProperty); set => SetValue(RegionsProperty, value); }
    public static readonly DependencyProperty RegionsProperty = DependencyProperty.Register(
        nameof(Regions), typeof(IReadOnlyList<WaveformRegion>), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(null, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>
    /// Move mode: the pointer is a hand, and dragging inside the selection or on a region sends move requests to
    /// <see cref="MoveCommand"/> instead of selecting.
    /// </summary>
    public bool IsMoveMode { get => (bool)GetValue(IsMoveModeProperty); set => SetValue(IsMoveModeProperty, value); }
    public static readonly DependencyProperty IsMoveModeProperty = DependencyProperty.Register(
        nameof(IsMoveMode), typeof(bool), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(false, (d, e) => d.SetCurrentValue(CursorProperty, (bool)e.NewValue ? Cursors.Hand : Cursors.IBeam)));

    /// <summary>Receives a <see cref="WaveformMoveRequest"/> for each stage of a move gesture (move mode).</summary>
    public ICommand? MoveCommand { get => (ICommand?)GetValue(MoveCommandProperty); set => SetValue(MoveCommandProperty, value); }
    public static readonly DependencyProperty MoveCommandProperty = DependencyProperty.Register(
        nameof(MoveCommand), typeof(ICommand), typeof(WaveformDisplay), new FrameworkPropertyMetadata(null));

    /// <summary>
    /// Receives the index (an <see cref="int"/>) of a region that was Ctrl+clicked, so the host can add it to a
    /// selection of several regions or take it out (and show that with <see cref="WaveformRegion.IsSelected"/>). The
    /// playhead and the sample selection stay as they are. A Ctrl+double-click sends the region once (its first click),
    /// since a second toggle would undo the first. When this is null, a Ctrl+click is an ordinary click.
    /// </summary>
    public ICommand? RegionToggleCommand { get => (ICommand?)GetValue(RegionToggleCommandProperty); set => SetValue(RegionToggleCommandProperty, value); }
    public static readonly DependencyProperty RegionToggleCommandProperty = DependencyProperty.Register(
        nameof(RegionToggleCommand), typeof(ICommand), typeof(WaveformDisplay), new FrameworkPropertyMetadata(null));

    /// <summary>Sends the topmost region at <paramref name="sample"/> to <see cref="RegionToggleCommand"/>, as a Ctrl+click does; false if nothing was sent.</summary>
    public bool RequestRegionToggle(double sample)
    {
        int index = RegionIndexAt(sample);
        if (index < 0 || RegionToggleCommand is not { } command || !command.CanExecute(index)) return false;
        command.Execute(index);
        return true;
    }

    /// <summary>
    /// A click on a region selects it, and a click never moves the playhead onto a region: as in most digital audio
    /// workstations, a click on a clip selects the clip and a click on empty space (or on the ruler) places the playhead.
    /// The region is selected (<see cref="SelectionStart"/> and <see cref="SelectionEnd"/> set to its ends, as a
    /// double-click does) when the button comes up without a drag; a drag selects from where it started, as anywhere else,
    /// and places the playhead there once it starts. So a double-click on a region never moves the playhead either: both
    /// its clicks select the region. False (the default): every click places the playhead, and a double-click on a region
    /// selects it.
    /// </summary>
    public bool ClickSelectsRegion { get => (bool)GetValue(ClickSelectsRegionProperty); set => SetValue(ClickSelectsRegionProperty, value); }
    public static readonly DependencyProperty ClickSelectsRegionProperty = DependencyProperty.Register(
        nameof(ClickSelectsRegion), typeof(bool), typeof(WaveformDisplay), new FrameworkPropertyMetadata(false));

    /// <summary>The fade being edited, with a handle at each end; null (the default) = none. The user can end the editing.</summary>
    public WaveformFadeId? EditedFade { get => (WaveformFadeId?)GetValue(EditedFadeProperty); set => SetValue(EditedFadeProperty, value); }
    public static readonly DependencyProperty EditedFadeProperty = DependencyProperty.Register(
        nameof(EditedFade), typeof(WaveformFadeId), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>Receives a <see cref="WaveformFadeChange"/> for each stage of dragging an end of <see cref="EditedFade"/>.</summary>
    public ICommand? FadeChangeCommand { get => (ICommand?)GetValue(FadeChangeCommandProperty); set => SetValue(FadeChangeCommandProperty, value); }
    public static readonly DependencyProperty FadeChangeCommandProperty = DependencyProperty.Register(
        nameof(FadeChangeCommand), typeof(ICommand), typeof(WaveformDisplay), new FrameworkPropertyMetadata(null));

    /// <summary>
    /// Trim mode: every region has a bracket handle at each edge, and dragging one sends <see cref="WaveformTrimRequest"/>s
    /// to <see cref="TrimCommand"/>. Away from the edges the mouse does what it otherwise does.
    /// </summary>
    public bool IsTrimMode { get => (bool)GetValue(IsTrimModeProperty); set => SetValue(IsTrimModeProperty, value); }
    public static readonly DependencyProperty IsTrimModeProperty = DependencyProperty.Register(
        nameof(IsTrimMode), typeof(bool), typeof(WaveformDisplay), new FrameworkPropertyMetadata(false, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>
    /// The index in <see cref="Regions"/> of a region whose edges have trim handles whatever the mode; −1 (the default) =
    /// none. Esc, or a click outside the region, sets it back to −1.
    /// </summary>
    public int EditedRegion { get => (int)GetValue(EditedRegionProperty); set => SetValue(EditedRegionProperty, value); }
    public static readonly DependencyProperty EditedRegionProperty = DependencyProperty.Register(
        nameof(EditedRegion), typeof(int), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>Receives a <see cref="WaveformTrimRequest"/> for each stage of dragging a region's edge.</summary>
    public ICommand? TrimCommand { get => (ICommand?)GetValue(TrimCommandProperty); set => SetValue(TrimCommandProperty, value); }
    public static readonly DependencyProperty TrimCommandProperty = DependencyProperty.Register(
        nameof(TrimCommand), typeof(ICommand), typeof(WaveformDisplay), new FrameworkPropertyMetadata(null));

    /// <summary>True when the region at <paramref name="index"/> shows trim handles (trim mode, or the edited region).</summary>
    public bool HasTrimHandles(int index) =>
        index >= 0 && index < (Regions?.Count ?? 0) && (IsTrimMode || index == EditedRegion);

    /// <summary>
    /// The trim handle within reach of <paramref name="x"/> (in DIPs), or null. Where two edges meet, the one whose region
    /// the pointer is over wins; on a region too narrow for two handles, the side of its middle decides.
    /// </summary>
    public WaveformEdgeId? TrimHandleAt(double x)
    {
        var regions = Regions;
        if (regions is null || Source is null || _size.Width <= 0) return null;
        var (s, e) = EffectiveView;
        WaveformEdgeId? best = null;
        double bestScore = double.MaxValue;
        for (int i = regions.Count - 1; i >= 0; i--)
        {
            if (!HasTrimHandles(i)) continue;
            double x0 = XOf(regions[i].Start, s, e, _size.Width), x1 = XOf(regions[i].End, s, e, _size.Width);
            bool narrow = x1 - x0 < 2 * HandleReach;
            double middle = (x0 + x1) / 2;
            void Consider(WaveformRegionEdge edge, double ex, bool inside)
            {
                double d = Math.Abs(x - ex);
                if (d > HandleReach) return;
                double score = d + (inside ? 0 : HandleReach);   // inside the region first, then the nearest; ties: topmost
                if (score < bestScore)
                {
                    bestScore = score;
                    best = new WaveformEdgeId(i, edge);
                }
            }
            if (!narrow || x < middle) Consider(WaveformRegionEdge.Start, x0, x >= x0);
            if (!narrow || x >= middle) Consider(WaveformRegionEdge.End, x1, x < x1);
        }
        return best;
    }

    /// <summary>The fade at <paramref name="sample"/> (of the topmost region that has one there), or null.</summary>
    public WaveformFadeId? FadeAt(double sample)
    {
        for (int i = (Regions?.Count ?? 0) - 1; i >= 0; i--)
            if (Regions![i].FadeSideAt(sample) is { } side) return new WaveformFadeId(i, side);
        return null;
    }

    /// <summary>The fade at a point of the display (for a context menu, for example), or null.</summary>
    public WaveformFadeId? FadeAt(Point point) => Source is null ? null : FadeAt(SampleOf(point.X));

    /// <summary>The handle of <see cref="EditedFade"/> within reach of <paramref name="x"/> (in DIPs), or null.</summary>
    public WaveformFadeHandle? FadeHandleAt(double x)
    {
        if (EditedFadeEnds() is not var (start, end)) return null;
        var (s, e) = EffectiveView;
        double x0 = XOf(start, s, e, _size.Width), x1 = XOf(end, s, e, _size.Width);
        double d0 = Math.Abs(x - x0), d1 = Math.Abs(x - x1);
        if (Math.Min(d0, d1) > HandleReach) return null;
        // When they are close together, the side of the middle the pointer is on decides.
        return x < (x0 + x1) / 2 ? WaveformFadeHandle.Start : WaveformFadeHandle.End;
    }

    private const double HandleReach = 8;

    // The edited fade's ends where its handles are: inside its region. Null when nothing is edited, or the fade is gone.
    private (double Start, double End)? EditedFadeEnds()
    {
        if (EditedFade is not { } id || id.RegionIndex < 0 || id.RegionIndex >= (Regions?.Count ?? 0)) return null;
        var region = Regions![id.RegionIndex];
        return region.Fade(id.Side) is { } fade ? (Math.Max(fade.Start, region.Start), Math.Min(fade.End, region.End)) : null;
    }

    /// <summary>Index in <see cref="Regions"/> of the topmost region at <paramref name="sample"/>, or −1.</summary>
    public int RegionIndexAt(double sample)
    {
        var regions = Regions;
        if (regions is null)
        {
            return -1;
        }
        for (int i = regions.Count - 1; i >= 0; i--)
        {
            if (regions[i].Contains(sample))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// Index in <see cref="Regions"/> of the topmost region at a point of the display (in DIPs), or −1. Regions are drawn
    /// below the ruler, so a point on the ruler is on none.
    /// </summary>
    public int RegionIndexAt(Point point) => Source is null || point.Y < Top ? -1 : RegionIndexAt(SampleOf(point.X));

    /// <summary>True when <paramref name="sample"/> lies inside the selection.</summary>
    public bool IsInSelection(double sample)
    {
        double a = SelectionStart, b = SelectionEnd;
        return !double.IsNaN(a) && !double.IsNaN(b) && b > a && sample >= a && sample < b;
    }

    #endregion

    /// <summary>The visible range actually in use, after defaults and clamping.</summary>
    public (double Start, double End) EffectiveView
    {
        get
        {
            long len = Source?.Length ?? 0;
            double s = VisibleStartSample, e = VisibleEndSample;
            if (len <= 0) return (0, 1);
            if (!(e > s)) { s = 0; e = len; }
            return (s, e);
        }
    }

    public void ZoomToFit()
    {
        SetCurrentValue(VisibleStartSampleProperty, 0.0);
        SetCurrentValue(VisibleEndSampleProperty, (double)(Source?.Length ?? 0));
    }

    /// <summary>Zooms by <paramref name="factor"/> (&lt;1 zooms in) keeping <paramref name="anchorSample"/> fixed on screen.</summary>
    public void Zoom(double factor, double anchorSample)
    {
        long len = Source?.Length ?? 0;
        if (len <= 0) return;
        var (s, e) = EffectiveView;
        double span = Math.Clamp((e - s) * factor, 8, len);
        double t = (anchorSample - s) / (e - s);
        double ns = anchorSample - t * span;
        SetView(ns, span);
    }

    /// <summary>Scrolls by a number of samples.</summary>
    public void Scroll(double samples)
    {
        var (s, e) = EffectiveView;
        SetView(s + samples, e - s);
    }

    private void SetView(double start, double span)
    {
        long len = Source?.Length ?? 0;
        span = Math.Min(span, len);
        start = Math.Clamp(start, 0, Math.Max(0, len - span));
        SetCurrentValue(VisibleStartSampleProperty, start);
        SetCurrentValue(VisibleEndSampleProperty, start + span);
    }

    private static void OnSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var w = (WaveformDisplay)d;
        if (w._subscribed != null) w._subscribed.Changed -= w.OnSourceDataChanged;
        w._subscribed = e.NewValue as IWaveformSource;
        if (w._subscribed != null) w._subscribed.Changed += w.OnSourceDataChanged;
        w.InvalidateArrange();
        w.QueueTrace();
    }

    private void OnSourceDataChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(QueueTrace));

    private static void OnViewChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((WaveformDisplay)d).QueueTrace();

    private static void OnLayoutChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((WaveformDisplay)d).InvalidateArrange();

    /// <summary>Marks the trace dirty. WPF coalesces invalidations, so many changes (e.g. while dragging) cost one redraw per frame.</summary>
    private void QueueTrace()
    {
        _traceDirty = true;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_traceDirty) DrawTrace();
        DrawOverlay();
    }

    // ---------------------------------------------------------------- layout

    protected override int VisualChildrenCount => _children.Count;
    protected override Visual GetVisualChild(int index) => _children[index];

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 200 : availableSize.Height);

    protected override Size ArrangeOverride(Size finalSize)
    {
        _size = finalSize;
        DrawBackground(finalSize);
        DrawTrace();
        DrawOverlay();
        return finalSize;
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) =>
        new Rect(RenderSize).Contains(hitTestParameters.HitPoint) ? new PointHitTestResult(this, hitTestParameters.HitPoint) : null;

    private double Top => ShowRuler ? RulerHeight : 0;
    private int Channels => Math.Max(1, Source?.ChannelCount ?? 1);

    private Rect LaneRect(int ch, Size size)
    {
        double h = (size.Height - Top - LaneGap * (Channels - 1)) / Channels;
        return new Rect(0, Top + ch * (h + LaneGap), size.Width, Math.Max(1, h));
    }

    private double XOf(double sample, double s, double e, double width) => (sample - s) / (e - s) * width;
    private double SampleOf(double x)
    {
        var (s, e) = EffectiveView;
        return s + x / Math.Max(1, _size.Width) * (e - s);
    }

    // ---------------------------------------------------------------- drawing

    private void DrawBackground(Size size)
    {
        using var dc = _background.RenderOpen();
        var panel = new LinearGradientBrush(Color.FromRgb(0x0B, 0x12, 0x0C), Color.FromRgb(0x06, 0x09, 0x06), 90);
        panel.Freeze();
        dc.DrawRoundedRectangle(panel, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x2C, 0x32, 0x2C)), 1), new Rect(size), 4, 4);
        if (ShowRuler)
            dc.DrawRectangle(VintageArt.Frozen(Color.FromRgb(0x12, 0x15, 0x12)), null, new Rect(0, 0, size.Width, RulerHeight));

        var grid = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(40, 0x6C, 0xF2, 0x4A)), 1);
        var zero = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(90, 0x6C, 0xF2, 0x4A)), 1);
        for (int ch = 0; ch < Channels; ch++)
        {
            var r = LaneRect(ch, size);
            double c = Math.Round(r.Y + r.Height / 2) + 0.5;
            dc.DrawLine(zero, new Point(0, c), new Point(size.Width, c));
            foreach (double f in new[] { 0.5, -0.5 })
            {
                double y = Math.Round(c - f * r.Height / 2) + 0.5;
                dc.DrawLine(grid, new Point(0, y), new Point(size.Width, y));
            }
            if (ch > 0) dc.DrawRectangle(VintageArt.Frozen(Color.FromRgb(0x1A, 0x1E, 0x1A)), null, new Rect(0, r.Y - LaneGap, size.Width, LaneGap));
        }
    }

    private void DrawTrace()
    {
        _traceDirty = false;
        var size = _size;
        using var dc = _trace.RenderOpen();
        var src = Source;
        if (src == null || src.Length == 0 || size.Width < 2 || size.Height < 2) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        int columns = Math.Max(1, (int)Math.Round(size.Width * dpi.DpiScaleX));
        double colWidth = size.Width / columns;
        var (s, e) = EffectiveView;
        double visible = e - s;
        var color = TraceColor;
        var fill = VintageArt.Frozen(VintageArt.WithAlpha(color, 0.85));
        var pen = VintageArt.FrozenPen(VintageArt.Frozen(color), 1.0 / dpi.DpiScaleX);
        double amp = AmplitudeScale;

        for (int ch = 0; ch < src.ChannelCount; ch++)
        {
            var lane = LaneRect(ch, size);
            double cy = lane.Y + lane.Height / 2, half = lane.Height / 2 * 0.94;
            double Y(double v) => Math.Clamp(cy - v * amp * half, lane.Top, lane.Bottom);
            dc.PushClip(new RectangleGeometry(lane));

            if (!MinMaxBucketer.ShouldDrawSamples((long)Math.Ceiling(visible), columns))
            {
                if (_lo.Length != columns) { _lo = new float[columns]; _hi = new float[columns]; }
                src.GetMinMax(ch, (long)Math.Floor(s), (long)Math.Ceiling(e), _lo, _hi);
                // Envelope polygon: top edge left→right along the maxima, bottom edge back along the minima.
                // NaN (empty) buckets split the figure so nothing is invented.
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    int i = 0;
                    while (i < columns)
                    {
                        while (i < columns && float.IsNaN(_hi[i])) i++;
                        int j = i;
                        while (j < columns && !float.IsNaN(_hi[j])) j++;
                        if (j > i)
                        {
                            ctx.BeginFigure(new Point((i + 0.5) * colWidth, Y(_hi[i])), true, true);
                            for (int k = i + 1; k < j; k++) ctx.LineTo(new Point((k + 0.5) * colWidth, Y(_hi[k])), true, false);
                            for (int k = j - 1; k >= i; k--) ctx.LineTo(new Point((k + 0.5) * colWidth, Y(_lo[k])), true, false);
                        }
                        i = j;
                    }
                }
                g.Freeze();
                dc.DrawGeometry(fill, pen, g);
            }
            else
            {
                long first = (long)Math.Floor(s), last = (long)Math.Ceiling(e);
                int n = (int)Math.Min(last - first + 1, src.Length - first);
                if (n > 0)
                {
                    if (_samples.Length < n) _samples = new float[n];
                    src.GetSamples(ch, first, _samples.AsSpan(0, n));
                    var g = new StreamGeometry();
                    using (var ctx = g.Open())
                    {
                        for (int k = 0; k < n; k++)
                        {
                            var p = new Point(XOf(first + k, s, e, size.Width), Y(_samples[k]));
                            if (k == 0) ctx.BeginFigure(p, false, false); else ctx.LineTo(p, true, true);
                        }
                    }
                    g.Freeze();
                    dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(color), 1.4), g);
                    double pxPerSample = size.Width / visible;
                    if (pxPerSample >= 6)
                    {
                        var dot = VintageArt.Frozen(VintageArt.Blend(color, Colors.White, 0.4));
                        for (int k = 0; k < n; k++)
                            dc.DrawEllipse(dot, null, new Point(XOf(first + k, s, e, size.Width), Y(_samples[k])), 2, 2);
                    }
                }
            }
            dc.Pop();
        }

        if (ShowRuler) DrawRuler(dc, size, s, e, src.SampleRate, dpi.PixelsPerDip);
    }

    private static readonly double[] NiceSteps = Steps125.Range(1e-5, 3600);

    private void DrawRuler(DrawingContext dc, Size size, double s, double e, int rate, double ppd)
    {
        double secondsPerPx = (e - s) / rate / size.Width;
        double target = secondsPerPx * 90;
        double step = NiceSteps.FirstOrDefault(v => v >= target, NiceSteps[^1]);
        double t0 = Math.Ceiling(s / rate / step) * step;
        var ink = VintageArt.Frozen(Color.FromRgb(0x9A, 0xA8, 0x9E));
        var tick = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x5A, 0x64, 0x5A)), 1);
        int decimals = Math.Max(0, (int)Math.Ceiling(-Math.Log10(step) - 1e-9));
        for (double t = t0; t * rate <= e; t += step)
        {
            double x = Math.Round(XOf(t * rate, s, e, size.Width)) + 0.5;
            dc.DrawLine(tick, new Point(x, RulerHeight - 6), new Point(x, RulerHeight));
            string label = FormatTime(t, decimals);
            var ft = VintageArt.Text(label, 10.5, ink, FontWeights.Normal, ppd);
            dc.DrawText(ft, new Point(x + 3, 3));
        }
    }

    private static string FormatTime(double t, int decimals)
    {
        var ci = CultureInfo.InvariantCulture;
        int minutes = (int)(t / 60);
        double sec = t - minutes * 60;
        string secText = sec.ToString("F" + decimals, ci);
        return minutes > 0 ? $"{minutes}:{(sec < 10 ? "0" : "")}{secText}" : secText + "s";
    }

    private void DrawOverlay()
    {
        var size = _size;
        using var dc = _overlay.RenderOpen();
        if (Source == null || size.Width < 2) return;
        var (s, e) = EffectiveView;
        double top = Top;

        // Regions: a faint tint, edges, and a bright strip along the top so adjoining clips can be told apart. A muted
        // region is darkened and hatched in grey instead, with grey edges.
        if (Regions is { Count: > 0 } regions)
        {
            foreach (var region in regions)
            {
                double x0 = Math.Clamp(XOf(region.Start, s, e, size.Width), 0, size.Width);
                double x1 = Math.Clamp(XOf(region.End, s, e, size.Width), 0, size.Width);
                if (x1 - x0 < 0.5)
                {
                    continue;
                }
                var color = region.IsMuted ? MutedColor : TraceColor;
                double alpha = region.IsHighlighted ? 1.0 : 0.6;
                var body = new Rect(x0, top, x1 - x0, size.Height - top);
                if (region.IsMuted)
                {
                    DrawMutedBody(dc, body);
                }
                dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(color, region.IsHighlighted ? 0.14 : 0.06)), null, body);
                dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.55 * alpha)), null, new Rect(x0, top, x1 - x0, 3));
                var edge = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.5 * alpha)), 1);
                dc.DrawLine(edge, new Point(Math.Round(x0) + 0.5, top), new Point(Math.Round(x0) + 0.5, size.Height));
                dc.DrawLine(edge, new Point(Math.Round(x1) - 0.5, top), new Point(Math.Round(x1) - 0.5, size.Height));
            }
            // Every label after every curve, so that nothing crosses a label.
            foreach (bool label in new[] { false, true })
                foreach (var region in regions)
                {
                    DrawFade(dc, region, WaveformFadeSide.In, label, s, e, size);
                    DrawFade(dc, region, WaveformFadeSide.Out, label, s, e, size);
                }
            foreach (var region in regions.Where(r => r.IsMuted))
            {
                DrawMutedTag(dc, region, s, e, size);
            }
            foreach (var region in regions)
            {
                DrawRegionLabel(dc, region, s, e, size);
            }
        }

        DrawAnnotations(dc, s, e, size);

        // The selection, and the regions the host has selected, in one look: however a region was selected, it reads the same.
        foreach (var (from, to) in SelectedStretches())
        {
            DrawSelected(dc, from, to, s, e, size);
        }

        DrawTrimHandles(dc, s, e, size);
        DrawFadeHandles(dc, s, e, size);

        double p = Playhead;
        if (!double.IsNaN(p))
        {
            double x = XOf(p, s, e, size.Width);
            if (x >= 0 && x <= size.Width)
            {
                var head = VintageArt.Frozen(Color.FromRgb(0xFF, 0xD2, 0x1E));
                dc.DrawLine(VintageArt.FrozenPen(head, 1.5), new Point(x, top), new Point(x, size.Height));
                var tri = new StreamGeometry();
                using (var ctx = tri.Open())
                {
                    ctx.BeginFigure(new Point(x - 6, Math.Max(0, top - 8)), true, true);
                    ctx.LineTo(new Point(x + 6, Math.Max(0, top - 8)), true, false);
                    ctx.LineTo(new Point(x, top), true, false);
                }
                tri.Freeze();
                dc.DrawGeometry(head, null, tri);
            }
        }

        if (IsKeyboardFocused)
        {
            var focus = new Pen(VintageArt.Frozen(Color.FromArgb(150, 0x6C, 0xF2, 0x4A)), 1) { DashStyle = DashStyles.Dash };
            focus.Freeze();
            dc.DrawRoundedRectangle(null, focus, new Rect(0.5, 0.5, size.Width - 1, size.Height - 1), 4, 4);
        }
    }

    private static readonly Color SelectedColor = Color.FromRgb(0xB8, 0xFF, 0x9C);

    // The selection and the selected regions as stretches of samples, in order, those that overlap (a crossfade, a region
    // inside the selection) joined so no part is washed twice. Stretches that only touch stay apart, keeping their edges.
    internal List<(double From, double To)> SelectedStretches()
    {
        var stretches = new List<(double From, double To)>();
        foreach (var region in Regions ?? [])
        {
            if (region.IsSelected && region.End > region.Start) stretches.Add((region.Start, region.End));
        }
        double a = SelectionStart, b = SelectionEnd;
        if (!double.IsNaN(a) && !double.IsNaN(b) && b != a) stretches.Add((Math.Min(a, b), Math.Max(a, b)));
        stretches.Sort();
        var joined = new List<(double From, double To)>();
        foreach (var stretch in stretches)
        {
            if (joined.Count > 0 && stretch.From < joined[^1].To)
            {
                joined[^1] = (joined[^1].From, Math.Max(joined[^1].To, stretch.To));
            }
            else
            {
                joined.Add(stretch);
            }
        }
        return joined;
    }

    // A selected stretch (the selection, or a selected region): a green wash below the ruler between green edges.
    private void DrawSelected(DrawingContext dc, double from, double to, double s, double e, Size size)
    {
        double x0 = Math.Clamp(XOf(from, s, e, size.Width), 0, size.Width);
        double x1 = Math.Clamp(XOf(to, s, e, size.Width), 0, size.Width);
        if (x1 <= x0) return;
        double top = Top;
        dc.DrawRectangle(VintageArt.Frozen(Color.FromArgb(60, SelectedColor.R, SelectedColor.G, SelectedColor.B)), null, new Rect(x0, top, x1 - x0, size.Height - top));
        var edge = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(160, SelectedColor.R, SelectedColor.G, SelectedColor.B)), 1);
        dc.DrawLine(edge, new Point(x0, top), new Point(x0, size.Height));
        dc.DrawLine(edge, new Point(x1, top), new Point(x1, size.Height));
    }

    private static readonly Color MutedColor = Color.FromRgb(0xA8, 0xA8, 0xA4);
    private static readonly Color MutedTagColor = Color.FromRgb(0xD8, 0x3A, 0x2C);

    // A muted region: the trace under it darkened to about a third, and grey diagonal hatching across it.
    private static void DrawMutedBody(DrawingContext dc, Rect body)
    {
        dc.DrawRectangle(VintageArt.Frozen(Color.FromArgb(165, 0x0A, 0x0A, 0x0A)), null, body);
        dc.PushClip(new RectangleGeometry(body));
        var hatch = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(70, 0xC8, 0xC8, 0xC4)), 1.2);
        const double step = 11;
        // Lines rising to the right, spaced along the bottom edge so they stay put as the region scrolls with its start.
        for (double x = body.Left - body.Height; x < body.Right; x += step)
        {
            dc.DrawLine(hatch, new Point(x, body.Bottom), new Point(x + body.Height, body.Top));
        }
        dc.Pop();
    }

    // The MUTED tag at the region's lower left, clear of the fade labels along the top. A narrow region gets a red block.
    private void DrawMutedTag(DrawingContext dc, WaveformRegion region, double s, double e, Size size)
    {
        double x0 = Math.Clamp(XOf(region.Start, s, e, size.Width), 0, size.Width);
        double x1 = Math.Clamp(XOf(region.End, s, e, size.Width), 0, size.Width);
        double room = x1 - x0 - 6;
        if (room < 8 || size.Height - Top < 24) return;
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ft = VintageArt.Text("MUTED", 11, VintageArt.Frozen(Colors.White), FontWeights.Bold, ppd);
        double w = Math.Min(ft.Width + 12, room);
        var tag = new Rect(x0 + 3, size.Height - 21, w, 17);
        dc.DrawRoundedRectangle(VintageArt.Frozen(MutedTagColor), VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x40, 0x0C, 0x08)), 1), tag, 3, 3);
        if (w >= ft.Width + 12)
        {
            dc.DrawText(ft, new Point(tag.X + 6, tag.Y + (tag.Height - ft.Height) / 2));
        }
    }

    private static readonly Color LabelInk = Color.FromRgb(0xF4, 0xEC, 0xD6);
    private const double LabelSize = 11.5, LabelMinimum = 30;

    /// <summary>
    /// True when the label of region <paramref name="regionIndex"/> (<see cref="WaveformRegion.Label"/>) is not shown in full
    /// at the present view and size: cut short with an ellipsis, left out because the region is too narrow (or the display
    /// too low), or the region is out of view. False for a region without a label, or an index out of range. A host shows
    /// the name another way then, such as in a tooltip.
    /// </summary>
    public bool IsRegionLabelCut(int regionIndex)
    {
        if (Regions is not { } regions || regionIndex < 0 || regionIndex >= regions.Count || string.IsNullOrEmpty(regions[regionIndex].Label))
            return false;
        if (Source is null || _size.Width < 2) return true;
        var (s, e) = EffectiveView;
        return LayOutLabel(regions[regionIndex], s, e, _size, VisualTreeHelper.GetDpi(this).PixelsPerDip) is not { Cut: false };
    }

    // Where a region's label goes: at its lower left, after the MUTED tag of a muted region, on one line cut with an ellipsis
    // to the room there is. Null when there is no label or no room for one.
    private (FormattedText Text, Rect Tag, bool Cut)? LayOutLabel(WaveformRegion region, double s, double e, Size size, double ppd)
    {
        if (string.IsNullOrEmpty(region.Label) || size.Height - Top < 24) return null;
        double x0 = Math.Clamp(XOf(region.Start, s, e, size.Width), 0, size.Width);
        double x1 = Math.Clamp(XOf(region.End, s, e, size.Width), 0, size.Width);
        double left = x0 + 3;
        if (region.IsMuted && x1 - x0 - 6 >= 8)
        {
            var muted = VintageArt.Text("MUTED", 11, VintageArt.Frozen(Colors.White), FontWeights.Bold, ppd);
            left += Math.Min(muted.Width + 12, x1 - x0 - 6) + 4;
        }
        double room = x1 - left - 3;
        if (room < LabelMinimum) return null;
        var ft = VintageArt.Text(region.Label, LabelSize, VintageArt.Frozen(LabelInk), FontWeights.SemiBold, ppd);
        bool cut = ft.Width + 12 > room;
        if (cut)
        {
            ft.MaxTextWidth = Math.Max(1, room - 12);
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }
        double w = Math.Min(ft.Width + 12, room);
        return (ft, new Rect(left, size.Height - 21, w, 17), cut);
    }

    // A region's name on a dark tag with light text at its lower left, so it reads on any trace.
    private void DrawRegionLabel(DrawingContext dc, WaveformRegion region, double s, double e, Size size)
    {
        if (LayOutLabel(region, s, e, size, VisualTreeHelper.GetDpi(this).PixelsPerDip) is not var (ft, tag, _)) return;
        var rim = region.IsMuted ? MutedColor : TraceColor;
        dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromArgb(0xE8, 0x10, 0x0F, 0x0D)),
                                VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(rim, region.IsHighlighted ? 0.95 : 0.7)), 1), tag, 3, 3);
        dc.PushClip(new RectangleGeometry(tag));
        dc.DrawText(ft, new Point(tag.X + 6, tag.Y + (tag.Height - ft.Height) / 2));
        dc.Pop();
    }

    private static readonly Color FadeColor = Color.FromRgb(0xFF, 0xB3, 0x47);
    private static readonly Color CrossfadeColor = Color.FromRgb(0x5C, 0xE0, 0xFF);

    // A fade is drawn as a gain curve from the bottom (silent) to the top (full level). What it takes away (above the
    // curve) is darkened, what it lets through is tinted, and a strip and a label along the top say what it is. In a
    // crossfade nothing is darkened, because the other half fills in what this one takes away.
    private void DrawFade(DrawingContext dc, WaveformRegion region, WaveformFadeSide side, bool label, double s, double e, Size size)
    {
        if (region.Fade(side) is not { } fade) return;
        double from = side == WaveformFadeSide.In ? region.Start : Math.Max(region.Start, fade.Start);
        double to = side == WaveformFadeSide.In ? Math.Min(region.End, fade.End) : region.End;
        double x0 = Math.Clamp(XOf(from, s, e, size.Width), 0, size.Width);
        double x1 = Math.Clamp(XOf(to, s, e, size.Width), 0, size.Width);
        if (x1 - x0 < 0.5) return;

        var color = fade.IsCrossfade ? CrossfadeColor : FadeColor;
        if (label)
        {
            DrawFadeLabel(dc, fade, side, color, x0, x1);
            return;
        }
        double top = Top + 3, height = size.Height - top;
        int steps = Math.Max(2, (int)Math.Ceiling((x1 - x0) / 2));
        var curve = new Point[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            double x = x0 + (x1 - x0) * i / steps;
            curve[i] = new Point(x, size.Height - fade.GainAt(s + x / size.Width * (e - s), side) * height);
        }
        Geometry Area(double edge)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x0, edge), true, true);
                ctx.PolyLineTo(curve, false, false);
                ctx.LineTo(new Point(x1, edge), false, false);
            }
            g.Freeze();
            return g;
        }
        if (!fade.IsCrossfade) dc.DrawGeometry(VintageArt.Frozen(Color.FromArgb(125, 0, 0, 0)), null, Area(top));
        dc.DrawGeometry(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.16)), null, Area(size.Height));
        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(curve[0], false, false);
            ctx.PolyLineTo(curve[1..], true, true);
        }
        line.Freeze();
        dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.25)), 5), line);
        dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(color), 1.8), line);
        dc.DrawRectangle(VintageArt.Frozen(color), null, new Rect(x0, Top, x1 - x0, 4));
    }

    // One label per fade; the fade-out carries it for a crossfade. It names the fade and its curve ("FADE IN · LOG").
    // When that does not fit, the curve's tag alone ("LOG"), and when even that does not fit, a glyph.
    private void DrawFadeLabel(DrawingContext dc, WaveformFade fade, WaveformFadeSide side, Color color, double x0, double x1)
    {
        if (fade.IsCrossfade && side == WaveformFadeSide.In) return;
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ink = VintageArt.Frozen(Color.FromRgb(0x14, 0x10, 0x08));
        string kind = fade.IsCrossfade ? "CROSSFADE" : side == WaveformFadeSide.In ? "FADE IN" : "FADE OUT";
        string tagText = WaveformFadeCurves.Tag(fade.Curve);
        var ft = VintageArt.Text(kind + " · " + tagText, 10, ink, FontWeights.Bold, ppd);
        double room = x1 - x0 - 4;
        bool words = room >= ft.Width + 10;
        if (!words)
        {
            ft = VintageArt.Text(tagText, 10, ink, FontWeights.Bold, ppd);
            words = room >= ft.Width + 10;
        }
        double w = words ? ft.Width + 10 : 16;
        if (room < w) return;
        // It sits where the curve is low, except a crossfade's, which is centred (both curves are lower there).
        double x2 = fade.IsCrossfade ? (x0 + x1 - w) / 2 : side == WaveformFadeSide.In ? x0 + 2 : x1 - w - 2;
        var tag = new Rect(x2, Top + 6, w, 15);
        dc.DrawRoundedRectangle(VintageArt.Frozen(color), null, tag, 3, 3);
        if (words)
        {
            dc.DrawText(ft, new Point(tag.X + 5, tag.Y + (tag.Height - ft.Height) / 2));
            return;
        }
        var glyph = fade.IsCrossfade ? ConsoleGlyphs.Crossfade : side == WaveformFadeSide.In ? ConsoleGlyphs.FadeIn : ConsoleGlyphs.FadeOut;
        dc.PushTransform(new TranslateTransform(tag.X + 2, tag.Y + 1.5));
        dc.PushTransform(new ScaleTransform(0.5, 0.5));
        dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x14, 0x10, 0x08)), 2.6), glyph);
        dc.Pop();
        dc.Pop();
    }

    // The edited fade: a bright line with grips at each end, and its length between them.
    private void DrawFadeHandles(DrawingContext dc, double s, double e, Size size)
    {
        if (EditedFadeEnds() is not var (start, end) || EditedFade is not { } id) return;
        var color = Regions![id.RegionIndex].Fade(id.Side)!.IsCrossfade ? CrossfadeColor : FadeColor;
        var bright = VintageArt.Frozen(VintageArt.Blend(color, Colors.White, 0.6));
        double x0 = XOf(start, s, e, size.Width), x1 = XOf(end, s, e, size.Width);
        dc.PushClip(new RectangleGeometry(new Rect(0, Top, size.Width, Math.Max(1, size.Height - Top))));
        dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.10)), null, new Rect(x0, Top, Math.Max(0, x1 - x0), size.Height - Top));
        foreach (double x in new[] { x0, x1 })
        {
            // At the very edge of the display a handle is still wholly visible.
            double hx = x >= 0 && x <= size.Width ? Math.Clamp(x, 5, Math.Max(5, size.Width - 5)) : x;
            dc.DrawLine(VintageArt.FrozenPen(bright, 2), new Point(hx, Top), new Point(hx, size.Height));
            double cy = (Top + size.Height) / 2;
            var grip = new Rect(hx - 5, cy - 14, 10, 28);
            dc.DrawRoundedRectangle(bright, VintageArt.FrozenPen(VintageArt.Frozen(Colors.Black), 1), grip, 3, 3);
            var groove = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(170, 0, 0, 0)), 1);
            for (int i = -1; i <= 1; i++) dc.DrawLine(groove, new Point(hx - 2.5, cy + i * 4), new Point(hx + 2.5, cy + i * 4));
        }
        dc.Pop();
        if (Source is { SampleRate: > 0 } source)
        {
            string text = ((end - start) / source.SampleRate).ToString("0.000", CultureInfo.InvariantCulture) + " s";
            var ft = VintageArt.Text(text, 11, bright, FontWeights.SemiBold, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            PlotArt.DrawReadoutBox(dc, ft, new Point((x0 + x1 - ft.Width - 10) / 2, size.Height - ft.Height - 8),
                new Rect(0, Top, size.Width, Math.Max(1, size.Height - Top)));
        }
    }

    // Trim handles: a bright bracket at each edge, "[" at the start and "]" at the end, with a grip just inside the region
    // (so two clips that touch show two grips side by side). The handle under the pointer, or being dragged, is brighter;
    // while dragging, the region's length is shown.
    private void DrawTrimHandles(DrawingContext dc, double s, double e, Size size)
    {
        var regions = Regions;
        if (regions is null || (!IsTrimMode && EditedRegion < 0)) return;
        var active = _drag == DragMode.Trim ? _trimEdge : _hoverEdge;
        var color = TraceColor;
        var normal = VintageArt.Frozen(VintageArt.Blend(color, Colors.White, 0.7));
        var lit = VintageArt.Frozen(Colors.White);
        var black = VintageArt.FrozenPen(VintageArt.Frozen(Colors.Black), 1);
        var shadow = VintageArt.Frozen(Color.FromArgb(150, 0, 0, 0));
        var groove = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(170, 0, 0, 0)), 1);
        double bottom = size.Height, cy = (Top + bottom) / 2;
        dc.PushClip(new RectangleGeometry(new Rect(0, Top, size.Width, Math.Max(1, bottom - Top))));
        for (int i = 0; i < regions.Count; i++)
        {
            if (!HasTrimHandles(i)) continue;
            double x0 = XOf(regions[i].Start, s, e, size.Width), x1 = XOf(regions[i].End, s, e, size.Width);
            if (x1 < -12 || x0 > size.Width + 12) continue;
            if (i == EditedRegion && !IsTrimMode)
            {
                dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.08)), null, new Rect(x0, Top, Math.Max(0, x1 - x0), bottom - Top));
            }
            foreach (var edge in new[] { WaveformRegionEdge.Start, WaveformRegionEdge.End })
            {
                bool hot = active is { } a && a.RegionIndex == i && a.Edge == edge;
                var brush = hot ? lit : normal;
                double x = edge == WaveformRegionEdge.Start ? x0 : x1;
                double inward = edge == WaveformRegionEdge.Start ? 1 : -1;
                double width = hot ? 4 : 3;
                if (hot) dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.35)), null, new Rect(x - 5, Top, 10, bottom - Top));
                // A dark edge each side, so the bar stands out over a bright trace or a host's tinted lane.
                dc.DrawRectangle(shadow, null, new Rect(x - width / 2 - 1, Top, width + 2, bottom - Top));
                dc.DrawRectangle(brush, null, new Rect(x - width / 2, Top, width, bottom - Top));
                // The bracket's arms at the top and the bottom, pointing into the region.
                double arm = Math.Min(12, Math.Max(3, Math.Abs(x1 - x0) / 2));
                dc.DrawRectangle(brush, null, new Rect(inward > 0 ? x : x - arm, Top, arm, 4));
                dc.DrawRectangle(brush, null, new Rect(inward > 0 ? x : x - arm, bottom - 4, arm, 4));
                var grip = new Rect(inward > 0 ? x : x - 11, cy - 17, 11, 34);
                dc.DrawRoundedRectangle(brush, black, grip, 2, 2);
                double gx = grip.X + grip.Width / 2;
                for (int g = -1; g <= 1; g++) dc.DrawLine(groove, new Point(gx - 2.5, cy + g * 4), new Point(gx + 2.5, cy + g * 4));
            }
        }
        dc.Pop();
        if (_drag == DragMode.Trim && _trimEdge is { } dragged && dragged.RegionIndex < regions.Count && Source is { SampleRate: > 0 } source)
        {
            var region = regions[dragged.RegionIndex];
            double x0 = XOf(region.Start, s, e, size.Width), x1 = XOf(region.End, s, e, size.Width);
            string text = ((region.End - region.Start) / source.SampleRate).ToString("0.000", CultureInfo.InvariantCulture) + " s";
            var ft = VintageArt.Text(text, 12, lit, FontWeights.SemiBold, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            PlotArt.DrawReadoutBox(dc, ft, new Point((x0 + x1 - ft.Width - 10) / 2, size.Height - ft.Height - 8),
                new Rect(0, Top, size.Width, Math.Max(1, size.Height - Top)));
        }
    }

    // ---------------------------------------------------------------- input

    protected override void OnQueryCursor(QueryCursorEventArgs e)
    {
        base.OnQueryCursor(e);
        double x = e.GetPosition(this).X;
        if (_drag is DragMode.Fade or DragMode.Trim or DragMode.Marker
            || (_drag == DragMode.None && (FadeHandleAt(x) is not null || TrimHandleAt(x) is not null || IsOverMarker(x))))
        {
            e.Cursor = Cursors.SizeWE;
            e.Handled = true;
        }
    }

    // While a fade is edited: grabs a handle, or ignores a click inside the fade. Anywhere else ends the editing, and the
    // click then does what it normally does.
    private bool PressEditedFade(Point p)
    {
        if (EditedFade is not { } id) return false;
        if (FadeHandleAt(p.X) is { } handle && EditedFadeEnds() is var (start, end))
        {
            _dragFade = id;
            _dragHandle = handle;
            _dragFadeOrigin = _dragFadePosition = handle == WaveformFadeHandle.Start ? start : end;
            _dragFadeOffset = _dragFadeOrigin - SampleOf(p.X);   // the end does not jump to the pointer
            _drag = DragMode.Fade;
            CaptureMouse();
            SendFadeChange(WaveformMovePhase.Started);
            return true;
        }
        if (EditedFadeEnds() is var (from, to) && SampleOf(p.X) >= from && SampleOf(p.X) < to) return true;
        SetCurrentValue(EditedFadeProperty, null);
        return false;
    }

    private void SendFadeChange(WaveformMovePhase phase)
    {
        var change = new WaveformFadeChange(_dragFade!, _dragHandle, _dragFadePosition, phase);
        if (FadeChangeCommand is { } command && command.CanExecute(change)) command.Execute(change);
    }

    // Grabs a trim handle. Otherwise a click outside the edited region ends its editing, and the click then does what it
    // normally does.
    private bool PressTrimHandle(Point p)
    {
        if (TrimHandleAt(p.X) is { } edge)
        {
            var region = Regions![edge.RegionIndex];
            _trimEdge = edge;
            _trimOrigin = _trimPosition = edge.Edge == WaveformRegionEdge.Start ? region.Start : region.End;
            _trimOffset = _trimOrigin - SampleOf(p.X);   // the edge does not jump to the pointer
            _drag = DragMode.Trim;
            CaptureMouse();
            SendTrim(WaveformMovePhase.Started);
            DrawOverlay();
            return true;
        }
        if (EditedRegion >= 0 && RegionIndexAt(SampleOf(p.X)) != EditedRegion)
        {
            SetCurrentValue(EditedRegionProperty, -1);
        }
        return false;
    }

    private void SendTrim(WaveformMovePhase phase)
    {
        var request = new WaveformTrimRequest(_trimEdge!, _trimPosition, phase);
        if (TrimCommand is { } command && command.CanExecute(request)) command.Execute(request);
    }

    private void EndTrim(WaveformMovePhase phase)
    {
        _drag = DragMode.None;
        if (phase == WaveformMovePhase.Cancelled) _trimPosition = _trimOrigin;
        SendTrim(phase);
        DrawOverlay();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (Source == null) return;
        PressLeft(e.GetPosition(this), e.ClickCount, Keyboard.Modifiers);
        e.Handled = true;
    }

    private int _clickedRegion = -1;   // ClickSelectsRegion: the region pressed on, selected if the button comes up without a drag

    // The left button went down at `point` (DIPs), the `clickCount`th click of a run, with `modifiers` held. Internal so the
    // tests can drive it without a mouse.
    internal void PressLeft(Point point, int clickCount, ModifierKeys modifiers)
    {
        if (Source == null) return;
        _dragStartPoint = point;
        _dragAnchorSample = SampleOf(point.X);
        _clickedRegion = -1;

        if (PressEditedFade(point) || PressTrimHandle(point) || PressAnnotation(point))
        {
            return;
        }
        // Where clicks select regions, the ruler above them is not part of them: a click there places the playhead.
        int region = ClickSelectsRegion ? RegionIndexAt(point) : RegionIndexAt(_dragAnchorSample);
        if (modifiers == ModifierKeys.Control && region >= 0 && RegionToggleCommand is { } toggle && toggle.CanExecute(region))
        {
            // A Ctrl+double-click toggles the region once: its first click did, and a second toggle would undo that.
            if (clickCount == 1) toggle.Execute(region);
            return;
        }

        // Double-click on a region: select it.
        if (clickCount == 2 && region >= 0)
        {
            SelectRegion(region);
            return;
        }

        // Move mode: grab the selection (pointer inside it) or the region under the pointer.
        if (IsMoveMode && (IsInSelection(_dragAnchorSample) || region >= 0))
        {
            _moveTarget = IsInSelection(_dragAnchorSample) ? WaveformMoveTarget.Selection : WaveformMoveTarget.Region;
            _moveIndex = _moveTarget == WaveformMoveTarget.Region ? region : -1;
            _moveSelectionStart = SelectionStart;
            _moveSelectionEnd = SelectionEnd;
            _moveOrigin = _moveTarget == WaveformMoveTarget.Selection ? Math.Min(SelectionStart, SelectionEnd) : Regions![region].Start;
            _moveDelta = 0;
            _drag = DragMode.Move;
            CaptureMouse();
            SendMove(WaveformMovePhase.Started);
            return;
        }
        _drag = DragMode.Select;
        CaptureMouse();
        if (ClickSelectsRegion && region >= 0)
        {
            // Nothing changes yet: released here, the click selects the region; dragged, it selects from here (DragTo).
            _clickedRegion = region;
            return;
        }
        SetCurrentValue(PlayheadProperty, Math.Clamp(_dragAnchorSample, 0, Source.Length));
        SetCurrentValue(SelectionStartProperty, double.NaN);
        SetCurrentValue(SelectionEndProperty, double.NaN);
    }

    // The selection becomes the region's span.
    private void SelectRegion(int index)
    {
        var r = Regions![index];
        SetCurrentValue(SelectionStartProperty, r.Start);
        SetCurrentValue(SelectionEndProperty, r.End);
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        Focus();
        _dragStartPoint = e.GetPosition(this);
        _panStartView = EffectiveView.Start;
        _drag = DragMode.Pan;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag == DragMode.None)
        {
            SetHoverEdge(Source is null ? null : TrimHandleAt(e.GetPosition(this).X));
        }
        if (_drag == DragMode.None || Source == null) return;
        DragTo(e.GetPosition(this));
    }

    // The pointer moved to `p` (DIPs) with a button held. Internal so the tests can drive it without a mouse.
    internal void DragTo(Point p)
    {
        if (_drag == DragMode.None || Source == null) return;
        if (_drag == DragMode.Marker)
        {
            DragMarker(p);
            return;
        }
        if (_drag == DragMode.Trim)
        {
            double position = Math.Max(0, Math.Round(SampleOf(p.X) + _trimOffset));
            if (position != _trimPosition)
            {
                _trimPosition = position;
                SendTrim(WaveformMovePhase.Moving);
            }
            return;
        }
        if (_drag == DragMode.Fade)
        {
            double position = Math.Max(0, Math.Round(SampleOf(p.X) + _dragFadeOffset));
            if (position != _dragFadePosition)
            {
                _dragFadePosition = position;
                SendFadeChange(WaveformMovePhase.Moving);
            }
            return;
        }
        if (_drag == DragMode.Move)
        {
            double delta = Math.Max(Math.Round(SampleOf(p.X) - _dragAnchorSample), -_moveOrigin);
            if (delta != _moveDelta)
            {
                _moveDelta = delta;
                ShiftSelection(delta);
                SendMove(WaveformMovePhase.Moving);
            }
            return;
        }
        if (_drag == DragMode.Select && Math.Abs(p.X - _dragStartPoint.X) >= 3)
        {
            if (_clickedRegion >= 0)
            {
                // A press on a region became a drag: it selects from where it started, and the playhead goes there, as a
                // press off the regions puts it at once.
                _clickedRegion = -1;
                SetCurrentValue(PlayheadProperty, Math.Clamp(_dragAnchorSample, 0, Source.Length));
            }
            double cur = Math.Clamp(SampleOf(p.X), 0, Source.Length);
            SetCurrentValue(SelectionStartProperty, Math.Min(_dragAnchorSample, cur));
            SetCurrentValue(SelectionEndProperty, Math.Max(_dragAnchorSample, cur));
        }
        else if (_drag == DragMode.Pan)
        {
            var (s, end) = EffectiveView;
            double perPx = (end - s) / Math.Max(1, _size.Width);
            SetView(_panStartView - (p.X - _dragStartPoint.X) * perPx, end - s);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHoverEdge(null);
    }

    // The trim handle under the pointer is drawn brighter.
    private void SetHoverEdge(WaveformEdgeId? edge)
    {
        if (edge != _hoverEdge)
        {
            _hoverEdge = edge;
            DrawOverlay();
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        Release();
    }

    // The button came up: end what it was doing. Internal so the tests can drive it without a mouse.
    internal void Release()
    {
        if (_drag == DragMode.Select && _clickedRegion >= 0)
        {
            int clicked = _clickedRegion;   // a click on a region, released without a drag, selects it
            _clickedRegion = -1;
            _drag = DragMode.None;
            ReleaseMouseCapture();
            if (clicked < (Regions?.Count ?? 0)) SelectRegion(clicked);
            return;
        }
        if (_drag == DragMode.Marker)
        {
            _drag = DragMode.None;   // before releasing the capture, so the lost capture does not cancel it
            ReleaseMouseCapture();
            EndMarker(WaveformMovePhase.Completed);
            return;
        }
        if (_drag == DragMode.Trim)
        {
            _drag = DragMode.None;   // before releasing the capture, so the lost capture does not cancel the trim
            ReleaseMouseCapture();
            EndTrim(WaveformMovePhase.Completed);
            return;
        }
        if (_drag == DragMode.Fade)
        {
            _drag = DragMode.None;
            ReleaseMouseCapture();
            SendFadeChange(WaveformMovePhase.Completed);
            return;
        }
        if (_drag == DragMode.Move)
        {
            _drag = DragMode.None;   // before releasing the capture, so the lost capture does not cancel the move
            ReleaseMouseCapture();
            SendMove(WaveformMovePhase.Completed);
            return;
        }
        if (_drag != DragMode.None)
        {
            _drag = DragMode.None;
            ReleaseMouseCapture();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_drag == DragMode.Move)
        {
            CancelMove();
        }
        else if (_drag == DragMode.Trim)
        {
            EndTrim(WaveformMovePhase.Cancelled);
        }
        else if (_drag == DragMode.Marker)
        {
            EndMarker(WaveformMovePhase.Cancelled);
        }
        else if (_drag == DragMode.Fade)
        {
            _drag = DragMode.None;
            _dragFadePosition = _dragFadeOrigin;
            SendFadeChange(WaveformMovePhase.Cancelled);
        }
        else if (_drag == DragMode.Select)
        {
            _drag = DragMode.None;   // the press was taken away (another window, for example): a click on a region selects nothing
            _clickedRegion = -1;
        }
    }

    private void CancelMove()
    {
        _drag = DragMode.None;
        _moveDelta = 0;
        ShiftSelection(0);
        SendMove(WaveformMovePhase.Cancelled);
    }

    // Keeps a dragged selection under the pointer (the host moves the audio inside it).
    private void ShiftSelection(double delta)
    {
        if (_moveTarget == WaveformMoveTarget.Selection && !double.IsNaN(_moveSelectionStart))
        {
            SetCurrentValue(SelectionStartProperty, _moveSelectionStart + delta);
            SetCurrentValue(SelectionEndProperty, _moveSelectionEnd + delta);
        }
    }

    private void SendMove(WaveformMovePhase phase)
    {
        var request = new WaveformMoveRequest(_moveTarget, _moveIndex, _moveDelta, phase);
        if (MoveCommand is { } command && command.CanExecute(request))
        {
            command.Execute(request);
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Source == null) return;
        var mods = Keyboard.Modifiers;
        int dir = Math.Sign(e.Delta);
        if (mods.HasFlag(ModifierKeys.Control))
            SetCurrentValue(AmplitudeScaleProperty, AmplitudeScale * (dir > 0 ? 1.25 : 0.8));
        else if (mods.HasFlag(ModifierKeys.Shift))
            Scroll(-dir * (EffectiveView.End - EffectiveView.Start) * 0.15);
        else
            Zoom(dir > 0 ? 0.8 : 1.25, SampleOf(e.GetPosition(this).X));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Source == null) return;
        var (s, end) = EffectiveView;
        double span = end - s;
        double anchor = double.IsNaN(Playhead) ? (s + end) / 2 : Playhead;
        switch (e.Key)
        {
            case Key.Left: Scroll(-span * 0.1); break;
            case Key.Right: Scroll(span * 0.1); break;
            case Key.Add: case Key.OemPlus: Zoom(0.8, anchor); break;
            case Key.Subtract: case Key.OemMinus: Zoom(1.25, anchor); break;
            case Key.Home: SetView(0, span); break;
            case Key.End: SetView(Source.Length - span, span); break;
            case Key.D0: case Key.NumPad0: ZoomToFit(); break;
            case Key.Escape when _drag is DragMode.Move or DragMode.Fade or DragMode.Trim or DragMode.Marker:
                ReleaseMouseCapture();   // cancels the drag (OnLostMouseCapture)
                break;
            case Key.Escape when EditedFade is not null:
                SetCurrentValue(EditedFadeProperty, null);
                break;
            case Key.Escape when EditedRegion >= 0:
                SetCurrentValue(EditedRegionProperty, -1);
                break;
            case Key.Escape:
                SetCurrentValue(SelectionStartProperty, double.NaN);
                SetCurrentValue(SelectionEndProperty, double.NaN);
                break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); DrawOverlay(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); DrawOverlay(); }

    protected override AutomationPeer OnCreateAutomationPeer() => new WaveformDisplayAutomationPeer(this);
}

public sealed class WaveformDisplayAutomationPeer : FrameworkElementAutomationPeer
{
    public WaveformDisplayAutomationPeer(WaveformDisplay owner) : base(owner) { }
    protected override string GetClassNameCore() => nameof(WaveformDisplay);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    protected override string GetNameCore()
    {
        string name = base.GetNameCore();
        if (!string.IsNullOrEmpty(name)) return name;
        var w = (WaveformDisplay)Owner;
        var src = w.Source;
        if (src == null) return "Waveform (empty)";
        var (s, e) = w.EffectiveView;
        return string.Format(CultureInfo.InvariantCulture, "Waveform, {0} channel(s), {1:0.00} s, showing {2:0.000}–{3:0.000} s",
            src.ChannelCount, (double)src.Length / src.SampleRate, s / src.SampleRate, e / src.SampleRate);
    }
}
