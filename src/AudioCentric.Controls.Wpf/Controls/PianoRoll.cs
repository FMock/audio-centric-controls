using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using AudioCentric.Controls.Midi;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// A piano roll: notes as blocks on a grid of keys (rows) and time (bars, beats and the snap step), coloured by velocity,
/// selected notes outlined, ghost notes of other clips drawn faintly, the area outside the edited clip shaded. Like the
/// response graph it never edits data: every gesture is a request (<see cref="EditCommand"/>, <see cref="SelectCommand"/>)
/// that the host applies, constrains and sends back as new <see cref="Notes"/>.
/// <para>
/// Mouse, by <see cref="Tool"/>: Select clicks and marquees (Shift adds, Ctrl toggles), drags notes (in time and key) or
/// their edges; Draw draws a note in an empty cell (drag for its length) and acts as Select on a note; Erase erases what it
/// passes over; Split and Glue act on the clicked note. Alt is the fine modifier: no snap. Wheel scrolls the keys,
/// Shift+wheel zooms them, Ctrl+wheel zooms time around the pointer, right-drag pans. Esc cancels a gesture. Grabbed notes
/// are sent to <see cref="AuditionCommand"/> so the host can sound them, and their row is lit until the button is released
/// (<see cref="HeldKey"/>; <see cref="HighlightedKey"/> lights one for the host).
/// </para>
/// </summary>
public class PianoRoll : MidiTimelineElement
{
    private readonly DrawingVisual _overlay = new();
    private readonly VisualCollection _children;

    private enum Gesture { None, Move, ResizeStart, ResizeEnd, Draw, Marquee, Erase, Pan }
    private Gesture _gesture;
    private Point _down, _last;
    private bool _moved, _fine, _clickOnSelected;
    private int _downKey, _grabbedId = -1, _auditionKey = -1, _auditionVelocity;
    private PianoRollNote _grabbed;
    private IReadOnlyList<int> _ids = Array.Empty<int>();
    private long _minStart, _minLength, _lastDeltaTicks, _drawTick, _drawLength;
    private int _minKey, _maxKey, _lastDeltaKeys, _drawKey;
    private PianoRollSelectMode _marqueeMode;
    private readonly HashSet<int> _erased = new();
    private double _panStartTick, _panLow;

    static PianoRoll()
    {
        FocusableProperty.OverrideMetadata(typeof(PianoRoll), new FrameworkPropertyMetadata(true));
        FocusVisualStyleProperty.OverrideMetadata(typeof(PianoRoll), new FrameworkPropertyMetadata(null));
        ClipToBoundsProperty.OverrideMetadata(typeof(PianoRoll), new FrameworkPropertyMetadata(true));
    }

    public PianoRoll()
    {
        _children = new VisualCollection(this) { _overlay };
    }

    #region Dependency properties

    /// <summary>The edited notes (ids chosen by the host).</summary>
    public IReadOnlyList<PianoRollNote>? Notes { get => (IReadOnlyList<PianoRollNote>?)GetValue(NotesProperty); set => SetValue(NotesProperty, value); }
    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(
        nameof(Notes), typeof(IReadOnlyList<PianoRollNote>), typeof(PianoRoll), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Notes of other clips or tracks, drawn faintly behind and never edited.</summary>
    public IReadOnlyList<PianoRollNote>? GhostNotes { get => (IReadOnlyList<PianoRollNote>?)GetValue(GhostNotesProperty); set => SetValue(GhostNotesProperty, value); }
    public static readonly DependencyProperty GhostNotesProperty = DependencyProperty.Register(
        nameof(GhostNotes), typeof(IReadOnlyList<PianoRollNote>), typeof(PianoRoll), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The key axis at the bottom edge (key k fills [k, k + 1)).</summary>
    public double LowKey { get => (double)GetValue(LowKeyProperty); set => SetValue(LowKeyProperty, value); }
    public static readonly DependencyProperty LowKeyProperty = DependencyProperty.Register(
        nameof(LowKey), typeof(double), typeof(PianoRoll),
        new FrameworkPropertyMetadata(36.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The key axis at the top edge; up to 128.</summary>
    public double HighKey { get => (double)GetValue(HighKeyProperty); set => SetValue(HighKeyProperty, value); }
    public static readonly DependencyProperty HighKeyProperty = DependencyProperty.Register(
        nameof(HighKey), typeof(double), typeof(PianoRoll),
        new FrameworkPropertyMetadata(84.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>What the left button does.</summary>
    public PianoRollTool Tool { get => (PianoRollTool)GetValue(ToolProperty); set => SetValue(ToolProperty, value); }
    public static readonly DependencyProperty ToolProperty = DependencyProperty.Register(
        nameof(Tool), typeof(PianoRollTool), typeof(PianoRoll), new FrameworkPropertyMetadata(PianoRollTool.Select, (d, _) => ((PianoRoll)d).UpdateCursor(null)));

    /// <summary>The edited clip's first tick; the area before it is shaded. NaN = no shading.</summary>
    public double ClipStartTick { get => (double)GetValue(ClipStartTickProperty); set => SetValue(ClipStartTickProperty, value); }
    public static readonly DependencyProperty ClipStartTickProperty = DependencyProperty.Register(
        nameof(ClipStartTick), typeof(double), typeof(PianoRoll), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The tick after the edited clip; the area after it is shaded. NaN = no shading.</summary>
    public double ClipEndTick { get => (double)GetValue(ClipEndTickProperty); set => SetValue(ClipEndTickProperty, value); }
    public static readonly DependencyProperty ClipEndTickProperty = DependencyProperty.Register(
        nameof(ClipEndTick), typeof(double), typeof(PianoRoll), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The length of a note drawn with a click (0 = the snap step, or a quarter note when snap is off).</summary>
    public long DefaultNoteLength { get => (long)GetValue(DefaultNoteLengthProperty); set => SetValue(DefaultNoteLengthProperty, value); }
    public static readonly DependencyProperty DefaultNoteLengthProperty = DependencyProperty.Register(
        nameof(DefaultNoteLength), typeof(long), typeof(PianoRoll), new FrameworkPropertyMetadata(0L));

    /// <summary>Middle C's octave number in note names (C4 by default; some hosts call it C3).</summary>
    public int MiddleCOctave { get => (int)GetValue(MiddleCOctaveProperty); set => SetValue(MiddleCOctaveProperty, value); }
    public static readonly DependencyProperty MiddleCOctaveProperty = DependencyProperty.Register(
        nameof(MiddleCOctave), typeof(int), typeof(PianoRoll), new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// A key whose row is lit (−1 = none), for a key held elsewhere, such as on the <see cref="PianoKeyboard"/> beside the
    /// roll. The roll lights the row of a note it is grabbing or drawing by itself (<see cref="HeldKey"/>).
    /// </summary>
    public int HighlightedKey { get => (int)GetValue(HighlightedKeyProperty); set => SetValue(HighlightedKeyProperty, value); }
    public static readonly DependencyProperty HighlightedKeyProperty = DependencyProperty.Register(
        nameof(HighlightedKey), typeof(int), typeof(PianoRoll), new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Receives a <see cref="PianoRollEditRequest"/> for each stage of an edit gesture.</summary>
    public ICommand? EditCommand { get => (ICommand?)GetValue(EditCommandProperty); set => SetValue(EditCommandProperty, value); }
    public static readonly DependencyProperty EditCommandProperty = DependencyProperty.Register(nameof(EditCommand), typeof(ICommand), typeof(PianoRoll));

    /// <summary>Receives a <see cref="PianoRollSelectRequest"/> for each click or marquee.</summary>
    public ICommand? SelectCommand { get => (ICommand?)GetValue(SelectCommandProperty); set => SetValue(SelectCommandProperty, value); }
    public static readonly DependencyProperty SelectCommandProperty = DependencyProperty.Register(nameof(SelectCommand), typeof(ICommand), typeof(PianoRoll));

    /// <summary>Receives a <see cref="PianoKeyEvent"/> when a note is grabbed, changes key while dragged, or is let go.</summary>
    public ICommand? AuditionCommand { get => (ICommand?)GetValue(AuditionCommandProperty); set => SetValue(AuditionCommandProperty, value); }
    public static readonly DependencyProperty AuditionCommandProperty = DependencyProperty.Register(nameof(AuditionCommand), typeof(ICommand), typeof(PianoRoll));

    #endregion

    /// <summary>The current mapping between ticks, keys and pixels.</summary>
    public PianoRollViewport Viewport
    {
        get
        {
            var (s, e) = EffectiveRange;
            double low = Math.Clamp(LowKey, 0, 127), high = Math.Clamp(HighKey, low + 1, 128);
            return new PianoRollViewport(s, e, low, high, RenderSize.Width, RenderSize.Height);
        }
    }

    /// <summary>Scrolls the key axis by <paramref name="keys"/> (positive = up), keeping it inside 0 … 128.</summary>
    public void ScrollKeys(double keys)
    {
        double span = Math.Max(1, HighKey - LowKey);
        double low = Math.Clamp(LowKey + keys, 0, 128 - span);
        SetCurrentValue(LowKeyProperty, low);
        SetCurrentValue(HighKeyProperty, low + span);
    }

    /// <summary>Zooms the key axis by <paramref name="factor"/> (&lt; 1 zooms in) around <paramref name="anchorKey"/>.</summary>
    public void ZoomKeys(double factor, double anchorKey)
    {
        double low = LowKey, high = HighKey, span = Math.Clamp((high - low) * factor, 6, 128);
        double t = (anchorKey - low) / Math.Max(1e-9, high - low);
        low = Math.Clamp(anchorKey - t * span, 0, 128 - span);
        SetCurrentValue(LowKeyProperty, low);
        SetCurrentValue(HighKeyProperty, low + span);
    }

    /// <summary>Shows ticks [<paramref name="start"/>, <paramref name="end"/>) and the keys <paramref name="lowKey"/> … <paramref name="highKey"/> with a margin (at least an octave).</summary>
    public void FitTo(long start, long end, int lowKey, int highKey)
    {
        double span = Math.Max(end - start, Grid.TicksPerBeat);
        double first = Math.Max(0, start - span * 0.02);
        SetCurrentValue(VisibleStartTickProperty, first);
        SetCurrentValue(VisibleEndTickProperty, first + span * 1.04);
        double keys = Math.Clamp(highKey - lowKey + 5, 12, 128);
        double low = Math.Clamp((lowKey + highKey + 1) / 2.0 - keys / 2, 0, 128 - keys);
        SetCurrentValue(LowKeyProperty, low);
        SetCurrentValue(HighKeyProperty, low + keys);
    }

    protected override int VisualChildrenCount => _children.Count;
    protected override Visual GetVisualChild(int index) => _children[index];
    protected override AutomationPeer OnCreateAutomationPeer() => new MidiControlAutomationPeer(this, "Piano roll");

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 300 : availableSize.Height);

    protected override void OnPlayheadChanged() => DrawOverlay();

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        DrawOverlay();
    }

    // ---------------------------------------------------------------- drawing

    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        if (size.Width < 2 || size.Height < 2) return;
        var area = new Rect(size);
        var vp = Viewport;
        dc.DrawRectangle(PanelBrush(), null, area);

        // The area outside the edited clip is shaded under the rows and the grid, so the grid reads
        // the same on both sides of the clip's edges (drawn over it, it dimmed every line there).
        var shade = VintageArt.Frozen(Color.FromArgb(110, 0, 0, 0));
        double clipStartX = double.IsNaN(ClipStartTick) ? double.NaN : Math.Clamp(vp.XOf(ClipStartTick), 0, size.Width);
        double clipEndX = double.IsNaN(ClipEndTick) ? double.NaN : Math.Clamp(vp.XOf(ClipEndTick), 0, size.Width);
        if (clipStartX > 0) dc.DrawRectangle(shade, null, new Rect(0, 0, clipStartX, size.Height));
        if (clipEndX < size.Width) dc.DrawRectangle(shade, null, new Rect(clipEndX, 0, size.Width - clipEndX, size.Height));

        // Key rows: black keys darker, a line under every C.
        var blackRow = VintageArt.Frozen(Color.FromArgb(90, 0, 0, 0));
        var cLine = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, 0.45)), 1);
        var rowLine = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, 0.20)), 1);
        double rowHeight = vp.RowHeight;
        for (int k = Math.Max(0, (int)Math.Floor(vp.LowKey)); k < Math.Min(128, (int)Math.Ceiling(vp.HighKey)); k++)
        {
            double y0 = vp.YOf(k + 1), y1 = vp.YOf(k);
            if (KeyboardLayout.IsBlack(k)) dc.DrawRectangle(blackRow, null, new Rect(0, y0, size.Width, y1 - y0));
            double y = Math.Round(y1) - 0.5;
            if (k % 12 == 0) dc.DrawLine(cLine, new Point(0, y), new Point(size.Width, y));
            else if (rowHeight >= 7) dc.DrawLine(rowLine, new Point(0, y), new Point(size.Width, y));
        }

        DrawTimeGrid(dc, area);

        // The held row(s): the key of the note being grabbed, resized or drawn, and the host's HighlightedKey.
        int held = HeldKey;
        if (held >= 0) DrawRowHighlight(dc, vp, held, size);
        if (HighlightedKey is >= 0 and <= 127 && HighlightedKey != held) DrawRowHighlight(dc, vp, HighlightedKey, size);

        // The edited clip's edges, over the grid.
        var clipEdge = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Amber, 0.45)), 1);
        if (!double.IsNaN(clipStartX))
            dc.DrawLine(clipEdge, new Point(Math.Round(clipStartX) + 0.5, 0), new Point(Math.Round(clipStartX) + 0.5, size.Height));
        if (!double.IsNaN(clipEndX))
            dc.DrawLine(clipEdge, new Point(Math.Round(clipEndX) - 0.5, 0), new Point(Math.Round(clipEndX) - 0.5, size.Height));

        // Ghost notes, then the notes.
        if (GhostNotes is { Count: > 0 } ghosts)
        {
            var fill = VintageArt.Frozen(Color.FromArgb(40, 0xC8, 0xD0, 0xC8));
            var edge = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(80, 0xC8, 0xD0, 0xC8)), 1);
            foreach (var n in ghosts) DrawNoteRect(dc, vp, n, fill, edge, size);
        }
        if (Notes is { Count: > 0 } notes)
        {
            double textSize = Math.Clamp(rowHeight * 0.68, 7, 11);
            var dark = VintageArt.Frozen(Color.FromArgb(220, 0x10, 0x14, 0x10));
            var selectedEdge = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0xF4, 0xEE, 0xDC)), 1.6);
            var normalEdge = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(150, 0, 0, 0)), 1);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            foreach (var n in notes)
            {
                var color = ColorOf(VelocityColors.At(n.Velocity));
                bool erased = _gesture == Gesture.Erase && _erased.Contains(n.Id);
                if (n.IsSelected) color = VintageArt.Blend(color, Colors.White, 0.35);
                var fill = VintageArt.Frozen(VintageArt.WithAlpha(color, erased ? 0.2 : 0.9));
                if (DrawNoteRect(dc, vp, n, fill, n.IsSelected ? selectedEdge : normalEdge, size) is { } rect && rect.Width > 26 && rect.Height >= 11 && !erased)
                {
                    var ft = VintageArt.Text(KeyboardLayout.Name(n.Key, MiddleCOctave), textSize, dark, FontWeights.SemiBold, dpi);
                    dc.PushClip(new RectangleGeometry(rect));
                    dc.DrawText(ft, new Point(rect.Left + 3, rect.Top + (rect.Height - ft.Height) / 2));
                    dc.Pop();
                }
            }
        }
    }

    /// <summary>
    /// The key whose row the roll's own gesture holds lit (−1 = none): the grabbed note's key, following it while dragged,
    /// or the key a note is being drawn on, until the button is released.
    /// </summary>
    public int HeldKey => _gesture is Gesture.Move or Gesture.ResizeStart or Gesture.ResizeEnd or Gesture.Draw ? _auditionKey : -1;

    private static void DrawRowHighlight(DrawingContext dc, PianoRollViewport vp, int key, Size size)
    {
        double top = vp.YOf(key + 1), bottom = vp.YOf(key);
        if (bottom < 0 || top > size.Height) return;
        dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, 0.20)), null, new Rect(0, top, size.Width, bottom - top));
        var edge = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, 0.55)), 1);
        double y0 = Math.Round(top) + 0.5, y1 = Math.Round(bottom) - 0.5;
        dc.DrawLine(edge, new Point(0, y0), new Point(size.Width, y0));
        dc.DrawLine(edge, new Point(0, y1), new Point(size.Width, y1));
    }

    private static Rect? DrawNoteRect(DrawingContext dc, PianoRollViewport vp, PianoRollNote n, Brush fill, Pen edge, Size size)
    {
        var (x, y, w, h) = vp.RectOf(n.Start, n.Length, n.Key);
        if (x > size.Width || x + w < 0 || y > size.Height || y + h < 0) return null;
        var rect = new Rect(x + 0.5, y + 0.5, Math.Max(1, w - 1), Math.Max(1, h - 1));
        double r = Math.Min(2, rect.Height / 3);
        dc.DrawRoundedRectangle(fill, edge, rect, r, r);
        return rect;
    }

    private void DrawOverlay()
    {
        using var dc = _overlay.RenderOpen();
        DrawPlayhead(dc, new Rect(RenderSize));
        if (_gesture == Gesture.Marquee && _moved)
        {
            dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Amber, 0.10)),
                             VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Amber, 0.8)), 1), new Rect(_down, _last));
        }
    }

    // ---------------------------------------------------------------- gestures

    private IReadOnlyList<PianoRollNote> CurrentNotes => Notes ?? Array.Empty<PianoRollNote>();

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (_gesture != Gesture.None) return;
        var p = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Right)
        {
            Begin(Gesture.Pan, p);
            _panStartTick = EffectiveRange.Start;
            _panLow = LowKey;
            e.Handled = true;
            return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        e.Handled = true;
        BeginGesture(p, Keyboard.Modifiers);
    }

    /// <summary>Starts a left-button gesture at <paramref name="p"/> (the mouse handler's work; tests call it directly).</summary>
    internal void BeginGesture(Point p, ModifierKeys modifiers)
    {
        var vp = Viewport;
        var notes = CurrentNotes;
        var hit = vp.HitTest(notes, p.X, p.Y);
        bool shift = (modifiers & ModifierKeys.Shift) != 0, ctrl = (modifiers & ModifierKeys.Control) != 0;
        _fine = (modifiers & ModifierKeys.Alt) != 0;
        var tool = Tool;
        if (hit.Index >= 0 && tool is PianoRollTool.Select or PianoRollTool.Draw)
        {
            var note = notes[hit.Index];
            if (ctrl)
            {
                Send(SelectCommand, new PianoRollSelectRequest([note.Id], PianoRollSelectMode.Toggle));
                return;
            }
            _clickOnSelected = note.IsSelected && !shift;
            List<int> ids;
            if (note.IsSelected)
            {
                ids = notes.Where(n => n.IsSelected).Select(n => n.Id).ToList();
            }
            else if (shift)
            {
                Send(SelectCommand, new PianoRollSelectRequest([note.Id], PianoRollSelectMode.Add));
                ids = notes.Where(n => n.IsSelected).Select(n => n.Id).Append(note.Id).Distinct().ToList();
            }
            else
            {
                Send(SelectCommand, new PianoRollSelectRequest([note.Id], PianoRollSelectMode.Replace));
                ids = [note.Id];
            }
            var moving = notes.Where(n => ids.Contains(n.Id)).ToList();
            if (moving.Count == 0) moving.Add(note);
            _grabbed = note;
            _grabbedId = note.Id;
            _ids = ids;
            _minStart = moving.Min(n => n.Start);
            _minLength = moving.Min(n => n.Length);
            _minKey = moving.Min(n => n.Key);
            _maxKey = moving.Max(n => n.Key);
            _lastDeltaTicks = 0;
            _lastDeltaKeys = 0;
            var gesture = hit.Zone switch { PianoRollHitZone.StartEdge => Gesture.ResizeStart, PianoRollHitZone.EndEdge => Gesture.ResizeEnd, _ => Gesture.Move };
            Begin(gesture, p);
            _downKey = vp.KeyAt(p.Y);
            SendEdit(EditKindOf(gesture), MidiEditPhase.Started);
            Audition(note.Key, note.Velocity);
            return;
        }
        switch (tool)
        {
            case PianoRollTool.Select:
                _marqueeMode = shift ? PianoRollSelectMode.Add : ctrl ? PianoRollSelectMode.Toggle : PianoRollSelectMode.Replace;
                Begin(Gesture.Marquee, p);
                break;
            case PianoRollTool.Draw:
                _drawTick = Math.Max(0, MusicalGrid.SnapDown(vp.TickAt(p.X), _fine ? 0 : SnapTicks));
                _drawKey = vp.KeyAt(p.Y);
                _drawLength = DefaultLength;
                Begin(Gesture.Draw, p);
                SendDraw(MidiEditPhase.Started);
                Audition(_drawKey, 100);
                break;
            case PianoRollTool.Erase:
                _erased.Clear();
                if (hit.Index >= 0) _erased.Add(notes[hit.Index].Id);
                Begin(Gesture.Erase, p);
                InvalidateVisual();
                break;
            case PianoRollTool.Split when hit.Index >= 0:
            {
                var n = notes[hit.Index];
                long tick = Snapped(vp.TickAt(p.X), _fine);
                if (tick > n.Start && tick < n.End)
                    Send(EditCommand, new PianoRollEditRequest(PianoRollEditKind.Split, MidiEditPhase.Completed, [n.Id], Tick: tick, Key: n.Key, IsFine: _fine));
                break;
            }
            case PianoRollTool.Glue when hit.Index >= 0:
                Send(EditCommand, new PianoRollEditRequest(PianoRollEditKind.Glue, MidiEditPhase.Completed, [notes[hit.Index].Id], Key: notes[hit.Index].Key));
                break;
        }
    }

    private long DefaultLength => DefaultNoteLength > 0 ? DefaultNoteLength : SnapTicks > 0 ? SnapTicks : Grid.TicksPerQuarter;

    private void Begin(Gesture gesture, Point p)
    {
        _gesture = gesture;
        _down = p;
        _last = p;
        _moved = false;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (_gesture == Gesture.None)
        {
            UpdateCursor(p);
            return;
        }
        ContinueGesture(p, Keyboard.Modifiers);
    }

    /// <summary>Continues the gesture at <paramref name="p"/> (the mouse handler's work; tests call it directly).</summary>
    internal void ContinueGesture(Point p, ModifierKeys modifiers)
    {
        _last = p;
        if (!_moved && (Math.Abs(p.X - _down.X) >= 3 || Math.Abs(p.Y - _down.Y) >= 3)) _moved = true;
        _fine = (modifiers & ModifierKeys.Alt) != 0;
        var vp = Viewport;
        double rawTicks = vp.TickAt(p.X) - vp.TickAt(_down.X);
        switch (_gesture)
        {
            case Gesture.Pan:
            {
                double start = Math.Max(0, _panStartTick - rawTicks);
                var (s, e) = EffectiveRange;
                SetCurrentValue(VisibleStartTickProperty, start);
                SetCurrentValue(VisibleEndTickProperty, start + (e - s));
                double span = HighKey - LowKey;
                double low = Math.Clamp(_panLow + (p.Y - _down.Y) / Math.Max(1e-9, vp.RowHeight), 0, 128 - span);
                SetCurrentValue(LowKeyProperty, low);
                SetCurrentValue(HighKeyProperty, low + span);
                break;
            }
            case Gesture.Move when _moved:
            {
                long dt = Math.Max(Snapped(_grabbed.Start + rawTicks, _fine) - _grabbed.Start, -_minStart);
                int dk = Math.Clamp(vp.KeyAt(p.Y) - _downKey, -_minKey, 127 - _maxKey);
                if (dt != _lastDeltaTicks || dk != _lastDeltaKeys)
                {
                    bool keyChanged = dk != _lastDeltaKeys;
                    _lastDeltaTicks = dt;
                    _lastDeltaKeys = dk;
                    SendEdit(PianoRollEditKind.Move, MidiEditPhase.Moving);
                    if (keyChanged) Audition(_grabbed.Key + dk, _grabbed.Velocity);
                }
                break;
            }
            case Gesture.ResizeEnd when _moved:
            {
                long dt = Math.Max(Snapped(_grabbed.End + rawTicks, _fine) - _grabbed.End, 1 - _minLength);
                if (dt != _lastDeltaTicks)
                {
                    _lastDeltaTicks = dt;
                    SendEdit(PianoRollEditKind.ResizeEnd, MidiEditPhase.Moving);
                }
                break;
            }
            case Gesture.ResizeStart when _moved:
            {
                long dt = Math.Clamp(Snapped(_grabbed.Start + rawTicks, _fine) - _grabbed.Start, -_minStart, _minLength - 1);
                if (dt != _lastDeltaTicks)
                {
                    _lastDeltaTicks = dt;
                    SendEdit(PianoRollEditKind.ResizeStart, MidiEditPhase.Moving);
                }
                break;
            }
            case Gesture.Draw when _moved:
            {
                long end = Snapped(vp.TickAt(p.X), _fine);
                long min = _fine || SnapTicks <= 0 ? 1 : SnapTicks;
                long length = p.X - _down.X < 3 ? DefaultLength : Math.Max(min, end - _drawTick);
                if (length != _drawLength)
                {
                    _drawLength = length;
                    SendDraw(MidiEditPhase.Moving);
                }
                break;
            }
            case Gesture.Marquee:
                DrawOverlay();
                break;
            case Gesture.Erase:
            {
                var hit = vp.HitTest(CurrentNotes, p.X, p.Y);
                if (hit.Index >= 0 && _erased.Add(CurrentNotes[hit.Index].Id)) InvalidateVisual();
                break;
            }
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_gesture == Gesture.None) return;
        if ((_gesture == Gesture.Pan) != (e.ChangedButton == MouseButton.Right)) return;
        EndGesture(e.GetPosition(this));
        e.Handled = true;
    }

    /// <summary>Finishes the gesture at <paramref name="p"/> (the mouse handler's work; tests call it directly).</summary>
    internal void EndGesture(Point p)
    {
        var gesture = _gesture;
        _gesture = Gesture.None;
        switch (gesture)
        {
            case Gesture.Move or Gesture.ResizeStart or Gesture.ResizeEnd:
                SendEdit(EditKindOf(gesture), MidiEditPhase.Completed);
                if (gesture == Gesture.Move && !_moved && _clickOnSelected)
                    Send(SelectCommand, new PianoRollSelectRequest([_grabbedId], PianoRollSelectMode.Replace));
                break;
            case Gesture.Draw:
                SendDraw(MidiEditPhase.Completed);
                break;
            case Gesture.Marquee:
                var ids = _moved ? Viewport.NotesIn(CurrentNotes, _down.X, _down.Y, p.X, p.Y) : Array.Empty<int>();
                if (_moved || _marqueeMode == PianoRollSelectMode.Replace) Send(SelectCommand, new PianoRollSelectRequest(ids, _marqueeMode));
                break;
            case Gesture.Erase:
                if (_erased.Count > 0) Send(EditCommand, new PianoRollEditRequest(PianoRollEditKind.Erase, MidiEditPhase.Completed, _erased.ToList()));
                _erased.Clear();
                InvalidateVisual();
                break;
        }
        EndAudition();
        if (IsMouseCaptured) ReleaseMouseCapture();
        DrawOverlay();
    }

    /// <summary>Abandons the gesture: an edit in progress is cancelled (Esc, a lost capture).</summary>
    public void CancelGesture()
    {
        var gesture = _gesture;
        if (gesture == Gesture.None) return;
        _gesture = Gesture.None;
        if (gesture is Gesture.Move or Gesture.ResizeStart or Gesture.ResizeEnd) SendEdit(EditKindOf(gesture), MidiEditPhase.Cancelled);
        else if (gesture == Gesture.Draw) SendDraw(MidiEditPhase.Cancelled);
        _erased.Clear();
        EndAudition();
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
        DrawOverlay();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        CancelGesture();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _gesture != Gesture.None)
        {
            CancelGesture();
            e.Handled = true;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var p = e.GetPosition(this);
        var vp = Viewport;
        double notches = e.Delta / 120.0;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) ZoomTime(Math.Pow(0.8, notches), vp.TickAt(p.X));
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) ZoomKeys(Math.Pow(0.85, notches), vp.KeyCoordinateAt(p.Y));
        else ScrollKeys(3 * notches);
        e.Handled = true;
    }

    private static PianoRollEditKind EditKindOf(Gesture g) => g switch
    {
        Gesture.ResizeStart => PianoRollEditKind.ResizeStart,
        Gesture.ResizeEnd => PianoRollEditKind.ResizeEnd,
        _ => PianoRollEditKind.Move,
    };

    private void SendEdit(PianoRollEditKind kind, MidiEditPhase phase) =>
        Send(EditCommand, new PianoRollEditRequest(kind, phase, _ids, _lastDeltaTicks, kind == PianoRollEditKind.Move ? _lastDeltaKeys : 0,
                                                   _grabbed.Start, _grabbed.Key, _grabbed.Length, _fine));

    private void SendDraw(MidiEditPhase phase) =>
        Send(EditCommand, new PianoRollEditRequest(PianoRollEditKind.Draw, phase, Array.Empty<int>(), Tick: _drawTick, Key: _drawKey, Length: _drawLength, IsFine: _fine));

    internal static void Send(ICommand? command, object request)
    {
        if (command is not null && command.CanExecute(request)) command.Execute(request);
    }

    private void Audition(int key, int velocity)
    {
        if (key == _auditionKey) return;
        EndAudition();
        _auditionKey = key;
        _auditionVelocity = velocity;
        Send(AuditionCommand, new PianoKeyEvent(key, velocity, true));
        InvalidateVisual();   // the held row follows the key
    }

    private void EndAudition()
    {
        if (_auditionKey < 0) return;
        Send(AuditionCommand, new PianoKeyEvent(_auditionKey, _auditionVelocity, false));
        _auditionKey = -1;
        InvalidateVisual();
    }

    private void UpdateCursor(Point? p)
    {
        Cursor cursor = Tool switch
        {
            PianoRollTool.Draw => Cursors.Pen,
            PianoRollTool.Erase => Cursors.No,
            PianoRollTool.Split => Cursors.IBeam,
            PianoRollTool.Glue => Cursors.Hand,
            _ => Cursors.Arrow,
        };
        if (p is { } point && Tool is PianoRollTool.Select or PianoRollTool.Draw)
        {
            cursor = Viewport.HitTest(CurrentNotes, point.X, point.Y).Zone switch
            {
                PianoRollHitZone.StartEdge or PianoRollHitZone.EndEdge => Cursors.SizeWE,
                PianoRollHitZone.Body => Cursors.SizeAll,
                _ => cursor,
            };
        }
        if (Cursor != cursor) Cursor = cursor;
    }
}

/// <summary>An automation peer for the MIDI controls: a named custom control.</summary>
internal sealed class MidiControlAutomationPeer(FrameworkElement owner, string name) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
    protected override string GetClassNameCore() => Owner.GetType().Name;
    protected override string GetNameCore() => string.IsNullOrEmpty(base.GetNameCore()) ? name : base.GetNameCore();
}
