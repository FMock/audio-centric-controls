using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

// Markers, spans and curves: annotations a host lays over the lanes (for example an alignment's anchors, the pieces it
// flagged or stretched, its sibilants and a de-esser's gain reduction). The display only draws them and reports gestures.
public partial class WaveformDisplay
{
    private const double MarkerReach = 6;
    private const double SpanBarHeight = 6;
    private const double SpanHitHeight = 18;

    private int _markerIndex = -1;
    private double _markerOrigin, _markerOffset, _markerPosition;
    private bool _markerMoved;

    /// <summary>Vertical markers over the lanes, in source samples (see <see cref="WaveformMarker"/>); null = none.</summary>
    public IReadOnlyList<WaveformMarker>? Markers { get => (IReadOnlyList<WaveformMarker>?)GetValue(MarkersProperty); set => SetValue(MarkersProperty, value); }
    public static readonly DependencyProperty MarkersProperty = DependencyProperty.Register(
        nameof(Markers), typeof(IReadOnlyList<WaveformMarker>), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(null, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>
    /// Receives a <see cref="WaveformMarkerRequest"/> for each stage of clicking or dragging a marker (a click is Started
    /// then Completed at the same position). Boundary markers are never grabbed. When this is null, markers are only drawn
    /// and the mouse does what it otherwise does.
    /// </summary>
    public ICommand? MarkerCommand { get => (ICommand?)GetValue(MarkerCommandProperty); set => SetValue(MarkerCommandProperty, value); }
    public static readonly DependencyProperty MarkerCommandProperty = DependencyProperty.Register(
        nameof(MarkerCommand), typeof(ICommand), typeof(WaveformDisplay), new FrameworkPropertyMetadata(null));

    /// <summary>
    /// The index of the marker the host has selected (−1 = none, the default): drawn brighter and wider, with a handle at
    /// its top, so a person can see which one an edit will act on.
    /// </summary>
    public int SelectedMarker { get => (int)GetValue(SelectedMarkerProperty); set => SetValue(SelectedMarkerProperty, value); }
    public static readonly DependencyProperty SelectedMarkerProperty = DependencyProperty.Register(
        nameof(SelectedMarker), typeof(int), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(-1, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>Ranges tinted over the lanes with a bar along their foot (see <see cref="WaveformSpan"/>); null = none.</summary>
    public IReadOnlyList<WaveformSpan>? Spans { get => (IReadOnlyList<WaveformSpan>?)GetValue(SpansProperty); set => SetValue(SpansProperty, value); }
    public static readonly DependencyProperty SpansProperty = DependencyProperty.Register(
        nameof(Spans), typeof(IReadOnlyList<WaveformSpan>), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(null, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>
    /// Receives a <see cref="WaveformSpanRequest"/> when a span's bar (the lowest 18 DIPs of the lanes inside it) is
    /// clicked; the click then neither moves the playhead nor selects. When this is null, spans are only drawn.
    /// </summary>
    public ICommand? SpanCommand { get => (ICommand?)GetValue(SpanCommandProperty); set => SetValue(SpanCommandProperty, value); }
    public static readonly DependencyProperty SpanCommandProperty = DependencyProperty.Register(
        nameof(SpanCommand), typeof(ICommand), typeof(WaveformDisplay), new FrameworkPropertyMetadata(null));

    /// <summary>Curves drawn over the lanes (see <see cref="WaveformCurve"/>); null = none.</summary>
    public IReadOnlyList<WaveformCurve>? Curves { get => (IReadOnlyList<WaveformCurve>?)GetValue(CurvesProperty); set => SetValue(CurvesProperty, value); }
    public static readonly DependencyProperty CurvesProperty = DependencyProperty.Register(
        nameof(Curves), typeof(IReadOnlyList<WaveformCurve>), typeof(WaveformDisplay),
        new FrameworkPropertyMetadata(null, (d, _) => ((WaveformDisplay)d).DrawOverlay()));

    /// <summary>The marker a press at <paramref name="x"/> (DIPs) would grab, or −1 (boundary markers are never grabbed).</summary>
    public int MarkerIndexAt(double x)
    {
        if (Source is null || _size.Width <= 0) return -1;
        var (s, e) = EffectiveView;
        double perDip = (e - s) / Math.Max(1, _size.Width);
        return WaveformAnnotations.MarkerNear(Markers, SampleOf(x), MarkerReach * perDip, grabbableOnly: true);
    }

    /// <summary>The topmost span whose bar is under the point (DIPs), or −1.</summary>
    public int SpanBarAt(Point p)
    {
        if (Source is null || Spans is not { Count: > 0 } || p.Y < _size.Height - SpanHitHeight) return -1;
        return WaveformAnnotations.SpanAt(Spans, SampleOf(p.X));
    }

    // ---------------------------------------------------------------- drawing

    private static Color SpanColor(WaveformSpanKind kind) => kind switch
    {
        WaveformSpanKind.Flagged => Color.FromRgb(0xFF, 0x5A, 0x3A),
        WaveformSpanKind.Sibilance => Color.FromRgb(0xFF, 0xB4, 0x3A),
        WaveformSpanKind.Stretched => Color.FromRgb(0x5A, 0xA8, 0xFF),
        WaveformSpanKind.Protected => Color.FromRgb(0xF4, 0xF1, 0xE6),
        WaveformSpanKind.Unmatched => Color.FromRgb(0xA8, 0xA8, 0xA4),
        _ => Color.FromRgb(0x6C, 0xF2, 0x4A),
    };

    private static Color MarkerColor(WaveformMarkerKind kind) => kind switch
    {
        WaveformMarkerKind.Onset => Color.FromRgb(0x7C, 0xE8, 0xD8),
        WaveformMarkerKind.Landmark => Color.FromRgb(0xFF, 0xB4, 0x3A),
        WaveformMarkerKind.Locked => Color.FromRgb(0xF4, 0xF1, 0xE6),
        WaveformMarkerKind.Boundary => Color.FromRgb(0xC8, 0xC4, 0xB0),
        WaveformMarkerKind.Warning => Color.FromRgb(0xFF, 0x5A, 0x3A),
        _ => Color.FromRgb(0x6C, 0xF2, 0x4A),
    };

    private static Color CurveColor(WaveformCurveKind kind) => kind switch
    {
        WaveformCurveKind.Level => Color.FromRgb(0x6C, 0xF2, 0x4A),
        WaveformCurveKind.Confidence => Color.FromRgb(0x5A, 0xD8, 0xF0),
        _ => Color.FromRgb(0xFF, 0x6A, 0x3A),
    };

    // Spans first (under everything), then curves, then markers.
    private void DrawAnnotations(DrawingContext dc, double s, double e, Size size)
    {
        double top = Top, bottom = size.Height;
        if (bottom - top < 2) return;
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.PushClip(new RectangleGeometry(new Rect(0, top, size.Width, bottom - top)));
        DrawSpans(dc, s, e, size, top, bottom, ppd);
        DrawCurves(dc, s, e, size, top, bottom, ppd);
        DrawMarkers(dc, s, e, size, top, bottom, ppd);
        dc.Pop();
    }

    private void DrawSpans(DrawingContext dc, double s, double e, Size size, double top, double bottom, double ppd)
    {
        if (Spans is not { Count: > 0 } spans) return;
        double labelRight = double.NegativeInfinity;
        foreach (var span in spans)
        {
            double x0 = Math.Clamp(XOf(span.Start, s, e, size.Width), 0, size.Width);
            double x1 = Math.Clamp(XOf(span.End, s, e, size.Width), 0, size.Width);
            if (x1 <= 0 || x0 >= size.Width || span.End <= span.Start) continue;
            x1 = Math.Max(x1, x0 + 2);   // a span narrower than a pixel stays visible
            var color = SpanColor(span.Kind);
            var body = new Rect(x0, top, x1 - x0, bottom - top);
            dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.10)), null, body);
            if (span.Kind is WaveformSpanKind.Flagged or WaveformSpanKind.Unmatched)
            {
                dc.PushClip(new RectangleGeometry(body));
                var hatch = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.28)), 1.2);
                for (double x = body.Left - body.Height; x < body.Right; x += 12)
                {
                    dc.DrawLine(hatch, new Point(x, body.Top), new Point(x + body.Height, body.Bottom));
                }
                dc.Pop();
            }
            var edge = VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.45)), 1);
            dc.DrawLine(edge, new Point(Math.Round(x0) + 0.5, top), new Point(Math.Round(x0) + 0.5, bottom));
            dc.DrawLine(edge, new Point(Math.Round(x1) - 0.5, top), new Point(Math.Round(x1) - 0.5, bottom));
            dc.DrawRectangle(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.9)), null, new Rect(x0, bottom - SpanBarHeight, x1 - x0, SpanBarHeight));
            if (!string.IsNullOrEmpty(span.Label) && x0 >= labelRight)
            {
                var ft = VintageArt.Text(span.Label, 12, VintageArt.Frozen(color), FontWeights.SemiBold, ppd);
                if (ft.Width + 8 <= x1 - x0)
                {
                    var box = new Rect(x0 + 2, bottom - SpanBarHeight - ft.Height - 4, ft.Width + 6, ft.Height + 2);
                    dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromArgb(200, 0x08, 0x0B, 0x08)), null, box, 2, 2);
                    dc.DrawText(ft, new Point(box.X + 3, box.Y + 1));
                    labelRight = box.Right + 4;
                }
            }
        }
    }

    private void DrawCurves(DrawingContext dc, double s, double e, Size size, double top, double bottom, double ppd)
    {
        if (Curves is not { Count: > 0 } curves) return;
        double h = bottom - top, perPx = (e - s) / Math.Max(1, size.Width);
        int columns = (int)Math.Ceiling(size.Width);
        double labelY = top + 4;
        foreach (var curve in curves)
        {
            if (curve.Values.Count == 0 || curve.Step <= 0) continue;
            var color = CurveColor(curve.Kind);
            double baseY = top + curve.Fraction(curve.Baseline) * h;
            var line = new StreamGeometry();
            var fill = new StreamGeometry();
            using (var lc = line.Open())
            using (var fc = fill.Open())
            {
                var run = new List<Point>();
                void Flush()
                {
                    if (run.Count == 0) return;
                    lc.BeginFigure(run[0], false, false);
                    lc.PolyLineTo(run.Skip(1).Append(new Point(run[^1].X + 1, run[^1].Y)).ToList(), true, true);
                    fc.BeginFigure(new Point(run[0].X, baseY), true, true);
                    fc.PolyLineTo(run.Append(new Point(run[^1].X + 1, run[^1].Y)).Append(new Point(run[^1].X + 1, baseY)).ToList(), true, false);
                    run.Clear();
                }
                for (int x = 0; x < columns; x++)
                {
                    double from = s + x * perPx;
                    double v = curve.Extreme(from, from + Math.Max(perPx, 1e-9));
                    if (double.IsNaN(v))
                    {
                        Flush();
                        continue;
                    }
                    run.Add(new Point(x, top + curve.Fraction(v) * h));
                }
                Flush();
            }
            line.Freeze();
            fill.Freeze();
            dc.DrawGeometry(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.22)), null, fill);
            dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(color), 1.6), line);
            if (!string.IsNullOrEmpty(curve.Label))
            {
                var ft = VintageArt.Text(curve.Label, 12, VintageArt.Frozen(color), FontWeights.SemiBold, ppd);
                var box = new Rect(size.Width - ft.Width - 12, labelY, ft.Width + 6, ft.Height + 2);
                dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromArgb(200, 0x08, 0x0B, 0x08)), null, box, 2, 2);
                dc.DrawText(ft, new Point(box.X + 3, box.Y + 1));
                labelY = box.Bottom + 3;
            }
        }
    }

    private void DrawMarkers(DrawingContext dc, double s, double e, Size size, double top, double bottom, double ppd)
    {
        var markers = Markers;
        double labelRight = double.NegativeInfinity;
        if (markers is { Count: > 0 })
        {
            for (int i = 0; i < markers.Count; i++)
            {
                var marker = markers[i];
                double x = XOf(i == _markerIndex && _drag == DragMode.Marker ? _markerPosition : marker.Position, s, e, size.Width);
                if (x < -8 || x > size.Width + 8) continue;
                if (i == SelectedMarker) DrawSelection(dc, marker, x, top, bottom);
                DrawMarker(dc, marker, x, top, bottom, i == _markerIndex && _drag == DragMode.Marker || i == SelectedMarker);
                if (!string.IsNullOrEmpty(marker.Label) && x + 3 >= labelRight)
                {
                    var ft = VintageArt.Text(marker.Label, 11, VintageArt.Frozen(MarkerColor(marker.Kind)), FontWeights.SemiBold, ppd);
                    var box = new Rect(x + 3, top + 2, ft.Width + 6, ft.Height + 2);
                    dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromArgb(190, 0x08, 0x0B, 0x08)), null, box, 2, 2);
                    dc.DrawText(ft, new Point(box.X + 3, box.Y + 1));
                    labelRight = box.Right + 2;
                }
            }
        }
        if (_drag == DragMode.Marker && Source is { SampleRate: > 0 } source)
        {
            double x = XOf(_markerPosition, s, e, size.Width);
            string text = (_markerPosition / source.SampleRate).ToString("0.000", CultureInfo.InvariantCulture) + " s";
            var ft = VintageArt.Text(text, 12, VintageArt.Frozen(Color.FromRgb(0xF4, 0xF1, 0xE6)), FontWeights.SemiBold, ppd);
            PlotArt.DrawReadoutBox(dc, ft, new Point(x + 6, bottom - ft.Height - 14), new Rect(0, top, size.Width, Math.Max(1, bottom - top)));
        }
    }

    // A broad halo behind the selected marker and a square handle at its top, in its own colour.
    private static void DrawSelection(DrawingContext dc, WaveformMarker marker, double x, double top, double bottom)
    {
        var color = MarkerColor(marker.Kind);
        var halo = new Pen(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.28)), 7);
        halo.Freeze();
        double px = Math.Round(x) + 0.5;
        dc.DrawLine(halo, new Point(px, top), new Point(px, bottom));
        var edge = new Pen(VintageArt.Frozen(Color.FromRgb(0xF4, 0xF1, 0xE6)), 1.5);
        edge.Freeze();
        dc.DrawRectangle(VintageArt.Frozen(color), edge, new Rect(px - 5, top + 1, 10, 10));
    }

    private static void DrawMarker(DrawingContext dc, WaveformMarker marker, double x, double top, double bottom, bool dragged)
    {
        var color = MarkerColor(marker.Kind);
        double alpha = dragged ? 1.0 : 0.3 + 0.7 * Math.Clamp(double.IsNaN(marker.Strength) ? 0 : marker.Strength, 0, 1);
        var brush = VintageArt.Frozen(VintageArt.WithAlpha(color, alpha));
        double thickness = marker.Kind switch
        {
            WaveformMarkerKind.Anchor or WaveformMarkerKind.Boundary => 1.0,
            WaveformMarkerKind.Locked or WaveformMarkerKind.Warning => 2.0,
            _ => 1.5,
        };
        var pen = new Pen(brush, dragged ? thickness + 1 : thickness);
        if (marker.Kind == WaveformMarkerKind.Boundary) pen.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
        pen.Freeze();
        double px = Math.Round(x) + 0.5;
        dc.DrawLine(pen, new Point(px, top), new Point(px, bottom));
        var solid = VintageArt.Frozen(VintageArt.WithAlpha(color, Math.Max(alpha, 0.8)));
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            switch (marker.Kind)
            {
                case WaveformMarkerKind.Onset:
                    g.BeginFigure(new Point(px - 5, bottom), true, true);
                    g.LineTo(new Point(px + 5, bottom), true, false);
                    g.LineTo(new Point(px, bottom - 8), true, false);
                    break;
                case WaveformMarkerKind.Landmark:
                    g.BeginFigure(new Point(px, bottom - 12), true, true);
                    g.LineTo(new Point(px + 5, bottom - 6), true, false);
                    g.LineTo(new Point(px, bottom), true, false);
                    g.LineTo(new Point(px - 5, bottom - 6), true, false);
                    break;
                case WaveformMarkerKind.Locked:
                    g.BeginFigure(new Point(px - 4, bottom - 9), true, true);
                    g.LineTo(new Point(px + 4, bottom - 9), true, false);
                    g.LineTo(new Point(px + 4, bottom - 1), true, false);
                    g.LineTo(new Point(px - 4, bottom - 1), true, false);
                    break;
                case WaveformMarkerKind.Warning:
                    g.BeginFigure(new Point(px, top), true, true);
                    g.LineTo(new Point(px + 10, top + 5), true, false);
                    g.LineTo(new Point(px, top + 10), true, false);
                    break;
            }
        }
        shape.Freeze();
        dc.DrawGeometry(solid, null, shape);
    }

    // ---------------------------------------------------------------- input

    // Grabs a marker (when the host listens), or sends a click on a span's bar. True when the click was taken.
    private bool PressAnnotation(Point p)
    {
        if (MarkerCommand is not null && MarkerIndexAt(p.X) is var index and >= 0)
        {
            _markerIndex = index;
            _markerOrigin = _markerPosition = Markers![index].Position;
            _markerOffset = _markerOrigin - SampleOf(p.X);   // the marker does not jump to the pointer
            _markerMoved = false;
            _drag = DragMode.Marker;
            CaptureMouse();
            SendMarker(WaveformMovePhase.Started);
            DrawOverlay();
            return true;
        }
        if (SpanCommand is { } command && SpanBarAt(p) is var span and >= 0)
        {
            var request = new WaveformSpanRequest(span, Math.Round(SampleOf(p.X)));
            if (command.CanExecute(request))
            {
                command.Execute(request);
                return true;
            }
        }
        return false;
    }

    private void DragMarker(Point p)
    {
        double position = Math.Max(0, Math.Round(SampleOf(p.X) + _markerOffset));
        if (Math.Abs(p.X - _dragStartPoint.X) < 3 && !_markerMoved) return;   // a click, not a drag yet
        if (position != _markerPosition)
        {
            _markerMoved = true;
            _markerPosition = position;
            SendMarker(WaveformMovePhase.Moving);
            DrawOverlay();
        }
    }

    private void EndMarker(WaveformMovePhase phase)
    {
        _drag = DragMode.None;
        if (phase == WaveformMovePhase.Cancelled || !_markerMoved) _markerPosition = _markerOrigin;
        SendMarker(phase);
        _markerIndex = -1;
        DrawOverlay();
    }

    private void SendMarker(WaveformMovePhase phase)
    {
        var request = new WaveformMarkerRequest(_markerIndex, _markerPosition, phase);
        if (MarkerCommand is { } command && command.CanExecute(request)) command.Execute(request);
    }

    private bool IsOverMarker(double x) => MarkerCommand is not null && MarkerIndexAt(x) >= 0;
}
