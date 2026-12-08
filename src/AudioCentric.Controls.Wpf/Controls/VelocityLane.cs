using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using AudioCentric.Controls.Midi;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// The velocity lane under a piano roll: a stem per note at its start, as tall as its velocity, in the note's colour
/// (selected notes brighter). Dragging draws a straight line from where the button went down: every note whose start it
/// passes over (only selected notes, when some are selected) takes the line's value there. A click without moving sets the
/// notes under the pointer. The lane sends <see cref="VelocityEditRequest"/>s to <see cref="EditCommand"/> while dragging
/// (Started, Moving, then Completed, or Cancelled on Esc) and never changes the notes itself.
/// </summary>
public class VelocityLane : MidiTimelineElement
{
    private bool _dragging;
    private Point _down, _last;

    static VelocityLane()
    {
        FocusableProperty.OverrideMetadata(typeof(VelocityLane), new FrameworkPropertyMetadata(true));
        FocusVisualStyleProperty.OverrideMetadata(typeof(VelocityLane), new FrameworkPropertyMetadata(null));
        ClipToBoundsProperty.OverrideMetadata(typeof(VelocityLane), new FrameworkPropertyMetadata(true));
        CursorProperty.OverrideMetadata(typeof(VelocityLane), new FrameworkPropertyMetadata(Cursors.Pen));
    }

    /// <summary>The notes (the same list as the roll's).</summary>
    public IReadOnlyList<PianoRollNote>? Notes { get => (IReadOnlyList<PianoRollNote>?)GetValue(NotesProperty); set => SetValue(NotesProperty, value); }
    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(
        nameof(Notes), typeof(IReadOnlyList<PianoRollNote>), typeof(VelocityLane), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Receives a <see cref="VelocityEditRequest"/> for each stage of a gesture.</summary>
    public ICommand? EditCommand { get => (ICommand?)GetValue(EditCommandProperty); set => SetValue(EditCommandProperty, value); }
    public static readonly DependencyProperty EditCommandProperty = DependencyProperty.Register(nameof(EditCommand), typeof(ICommand), typeof(VelocityLane));

    protected override AutomationPeer OnCreateAutomationPeer() => new MidiControlAutomationPeer(this, "Velocity lane");

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 90 : availableSize.Height);

    private const double Top = 6, Bottom = 3;

    private double YOf(double velocity) => Top + (1 - velocity / 127.0) * Math.Max(1, RenderSize.Height - Top - Bottom);
    private double VelocityAt(double y) => Math.Clamp(Math.Round(127 * (1 - (y - Top) / Math.Max(1, RenderSize.Height - Top - Bottom))), 1, 127);

    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        if (size.Width < 2 || size.Height < 8) return;
        var area = new Rect(size);
        dc.DrawRectangle(PanelBrush(), null, area);
        DrawTimeGrid(dc, area, showSubdivisions: false);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var guide = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(PlotArt.Graticule, 0.12)), 1);
        foreach (int v in new[] { 32, 64, 96, 127 })
        {
            double y = Math.Round(YOf(v)) + 0.5;
            dc.DrawLine(guide, new Point(0, y), new Point(size.Width, y));
            if (size.Height >= 50)
            {
                var ft = VintageArt.Text(v.ToString(CultureInfo.InvariantCulture), 8.5, PlotArt.LabelBrush(120), FontWeights.Normal, dpi);
                dc.DrawText(ft, new Point(3, y - ft.Height - 0.5));
            }
        }
        if (Notes is { Count: > 0 } notes)
        {
            double baseY = size.Height - Bottom;
            foreach (var n in notes.OrderBy(n => n.IsSelected))
            {
                double x = Math.Round(XOf(n.Start, size.Width)) + 0.5;
                if (x < -4 || x > size.Width + 4) continue;
                var color = ColorOf(VelocityColors.At(n.Velocity));
                if (n.IsSelected) color = VintageArt.Blend(color, Colors.White, 0.35);
                else if (notes.Any(m => m.IsSelected)) color = VintageArt.WithAlpha(color, 0.45);
                var pen = VintageArt.FrozenPen(VintageArt.Frozen(color), n.IsSelected ? 2.2 : 1.6);
                double y = YOf(n.Velocity);
                dc.DrawLine(pen, new Point(x, baseY), new Point(x, y));
                dc.DrawEllipse(VintageArt.Frozen(color), null, new Point(x, y), 2.6, 2.6);
            }
        }
        if (_dragging)
        {
            dc.DrawLine(VintageArt.FrozenPen(VintageArt.Frozen(PlotArt.Amber), 1.2), _down, _last);
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Left) return;
        Focus();
        CaptureMouse();
        BeginGesture(e.GetPosition(this));
        e.Handled = true;
    }

    /// <summary>Starts a line at <paramref name="p"/> (the mouse handler's work; tests call it directly).</summary>
    internal void BeginGesture(Point p)
    {
        _dragging = true;
        _down = p;
        _last = p;
        Send(MidiEditPhase.Started);
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) ContinueGesture(e.GetPosition(this));
    }

    /// <summary>Moves the line's end to <paramref name="p"/>.</summary>
    internal void ContinueGesture(Point p)
    {
        _last = p;
        Send(MidiEditPhase.Moving);
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging || e.ChangedButton != MouseButton.Left) return;
        EndGesture(e.GetPosition(this));
    }

    /// <summary>Finishes the line at <paramref name="p"/>.</summary>
    internal void EndGesture(Point p)
    {
        _last = p;
        Send(MidiEditPhase.Completed);
        _dragging = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
    }

    private void Cancel()
    {
        if (!_dragging) return;
        _dragging = false;
        PianoRoll.Send(EditCommand, new VelocityEditRequest(MidiEditPhase.Cancelled, Array.Empty<NoteVelocity>()));
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        Cancel();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _dragging)
        {
            Cancel();
            e.Handled = true;
        }
    }

    private void Send(MidiEditPhase phase)
    {
        double width = RenderSize.Width;
        double tolerance = Math.Abs(TickAt(4, width) - TickAt(0, width));
        var changes = VelocityLine.Apply(Notes ?? Array.Empty<PianoRollNote>(), TickAt(_down.X, width), VelocityAt(_down.Y), TickAt(_last.X, width), VelocityAt(_last.Y), tolerance);
        PianoRoll.Send(EditCommand, new VelocityEditRequest(phase, changes));
    }
}
