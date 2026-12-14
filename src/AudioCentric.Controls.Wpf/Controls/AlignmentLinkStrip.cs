using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// A strip between two waveform lanes that shows how one was aligned to the other: each <see cref="AlignmentLink"/> is a
/// line from where a point sits in the original take (the top edge) to where it sits in the aligned one (the bottom edge),
/// coloured by its confidence, and each <see cref="AlignmentLinkSegment"/> a translucent band for a piece of audio, with
/// parallel sides when the piece only moved and converging or spreading ones when it was stretched. Both edges use the
/// same timeline as the lanes (<see cref="VisibleStartSample"/> … <see cref="VisibleEndSample"/>), so a vertical line
/// means nothing moved. It only draws what it is given; a click on a link sends an <see cref="AlignmentLinkRequest"/> to
/// <see cref="LinkCommand"/>. Like <c>WaveformDisplay</c> it fills any size and draws in DIPs.
/// </summary>
public class AlignmentLinkStrip : FrameworkElement
{
    private const double LinkReach = 5;

    private readonly VisualCollection _children;
    private readonly DrawingVisual _layer = new();
    private Size _size;

    public AlignmentLinkStrip()
    {
        _children = new VisualCollection(this) { _layer };
    }

    /// <summary>The first sample shown (the same as the lanes above and below).</summary>
    public double VisibleStartSample { get => (double)GetValue(VisibleStartSampleProperty); set => SetValue(VisibleStartSampleProperty, value); }
    public static readonly DependencyProperty VisibleStartSampleProperty = DependencyProperty.Register(
        nameof(VisibleStartSample), typeof(double), typeof(AlignmentLinkStrip), new FrameworkPropertyMetadata(0.0, OnChanged));

    /// <summary>The sample after the last shown; when it is not after the start, nothing is drawn.</summary>
    public double VisibleEndSample { get => (double)GetValue(VisibleEndSampleProperty); set => SetValue(VisibleEndSampleProperty, value); }
    public static readonly DependencyProperty VisibleEndSampleProperty = DependencyProperty.Register(
        nameof(VisibleEndSample), typeof(double), typeof(AlignmentLinkStrip), new FrameworkPropertyMetadata(0.0, OnChanged));

    /// <summary>The matched points; null = none.</summary>
    public IReadOnlyList<AlignmentLink>? Links { get => (IReadOnlyList<AlignmentLink>?)GetValue(LinksProperty); set => SetValue(LinksProperty, value); }
    public static readonly DependencyProperty LinksProperty = DependencyProperty.Register(
        nameof(Links), typeof(IReadOnlyList<AlignmentLink>), typeof(AlignmentLinkStrip), new FrameworkPropertyMetadata(null, OnChanged));

    /// <summary>The pieces of audio; null = none.</summary>
    public IReadOnlyList<AlignmentLinkSegment>? Segments { get => (IReadOnlyList<AlignmentLinkSegment>?)GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IReadOnlyList<AlignmentLinkSegment>), typeof(AlignmentLinkStrip), new FrameworkPropertyMetadata(null, OnChanged));

    /// <summary>The caption at the top edge's left ("ORIGINAL" by default); empty = none.</summary>
    public string TopCaption { get => (string)GetValue(TopCaptionProperty); set => SetValue(TopCaptionProperty, value); }
    public static readonly DependencyProperty TopCaptionProperty = DependencyProperty.Register(
        nameof(TopCaption), typeof(string), typeof(AlignmentLinkStrip), new FrameworkPropertyMetadata("ORIGINAL", OnChanged));

    /// <summary>The caption at the bottom edge's left ("ALIGNED" by default); empty = none.</summary>
    public string BottomCaption { get => (string)GetValue(BottomCaptionProperty); set => SetValue(BottomCaptionProperty, value); }
    public static readonly DependencyProperty BottomCaptionProperty = DependencyProperty.Register(
        nameof(BottomCaption), typeof(string), typeof(AlignmentLinkStrip), new FrameworkPropertyMetadata("ALIGNED", OnChanged));

    /// <summary>Receives an <see cref="AlignmentLinkRequest"/> when a link is clicked; null = clicks do nothing.</summary>
    public ICommand? LinkCommand { get => (ICommand?)GetValue(LinkCommandProperty); set => SetValue(LinkCommandProperty, value); }
    public static readonly DependencyProperty LinkCommandProperty = DependencyProperty.Register(
        nameof(LinkCommand), typeof(ICommand), typeof(AlignmentLinkStrip), new FrameworkPropertyMetadata(null));

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((AlignmentLinkStrip)d).Draw();

    /// <summary>The link under the point (DIPs), or −1.</summary>
    public int LinkIndexAt(Point p) =>
        _size.Height <= 0 ? -1
            : AlignmentLinkMath.HitTest(Links, VisibleStartSample, VisibleEndSample, _size.Width, p.X, p.Y / _size.Height, LinkReach);

    protected override int VisualChildrenCount => _children.Count;
    protected override Visual GetVisualChild(int index) => _children[index];

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 48 : availableSize.Height);

    protected override Size ArrangeOverride(Size finalSize)
    {
        _size = finalSize;
        Draw();
        return finalSize;
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) =>
        new Rect(RenderSize).Contains(hitTestParameters.HitPoint) ? new PointHitTestResult(this, hitTestParameters.HitPoint) : null;

    private static Color ColorOf(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private void Draw()
    {
        var size = _size;
        using var dc = _layer.RenderOpen();
        if (size.Width < 2 || size.Height < 2) return;
        var panel = new LinearGradientBrush(Color.FromRgb(0x0A, 0x0E, 0x0A), Color.FromRgb(0x05, 0x07, 0x05), 90);
        panel.Freeze();
        dc.DrawRectangle(panel, null, new Rect(size));
        var rail = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x2C, 0x32, 0x2C)), 1);
        dc.DrawLine(rail, new Point(0, 0.5), new Point(size.Width, 0.5));
        dc.DrawLine(rail, new Point(0, size.Height - 0.5), new Point(size.Width, size.Height - 0.5));
        double s = VisibleStartSample, e = VisibleEndSample, w = size.Width, h = size.Height;
        if (e <= s) return;
        dc.PushClip(new RectangleGeometry(new Rect(size)));

        if (Segments is { Count: > 0 } segments)
        {
            foreach (var seg in segments)
            {
                if (!AlignmentLinkMath.IsVisible(Math.Min(seg.SourceStart, seg.TargetStart), Math.Max(seg.SourceEnd, seg.TargetEnd), s, e)) continue;
                double a0 = AlignmentLinkMath.XOf(seg.SourceStart, s, e, w), a1 = AlignmentLinkMath.XOf(seg.SourceEnd, s, e, w);
                double b0 = AlignmentLinkMath.XOf(seg.TargetStart, s, e, w), b1 = AlignmentLinkMath.XOf(seg.TargetEnd, s, e, w);
                var color = seg.IsFlagged ? Color.FromRgb(0xFF, 0x5A, 0x3A)
                          : seg.IsStretched ? Color.FromRgb(0x5A, 0xA8, 0xFF)
                          : Color.FromRgb(0x6C, 0xF2, 0x4A);
                var band = new StreamGeometry();
                using (var g = band.Open())
                {
                    g.BeginFigure(new Point(a0, 0), true, true);
                    g.LineTo(new Point(a1, 0), true, false);
                    g.LineTo(new Point(b1, h), true, false);
                    g.LineTo(new Point(b0, h), true, false);
                }
                band.Freeze();
                dc.DrawGeometry(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.13)), VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.35)), 1), band);
            }
        }

        if (Links is { Count: > 0 } links)
        {
            foreach (var link in links)
            {
                if (!AlignmentLinkMath.IsVisible(link.Source, link.Target, s, e)) continue;
                double x0 = AlignmentLinkMath.XOf(link.Source, s, e, w), x1 = AlignmentLinkMath.XOf(link.Target, s, e, w);
                var color = link.Kind switch
                {
                    AlignmentLinkKind.Landmark => Color.FromRgb(0xFF, 0xB4, 0x3A),
                    AlignmentLinkKind.Locked => Color.FromRgb(0xF4, 0xF1, 0xE6),
                    _ => ColorOf(AlignmentLinkMath.ConfidenceColor(link.Confidence)),
                };
                double thickness = link.Kind switch { AlignmentLinkKind.Anchor => 1.0, AlignmentLinkKind.Locked => 2.0, _ => 1.6 };
                var pen = new Pen(VintageArt.Frozen(VintageArt.WithAlpha(color, link.Kind == AlignmentLinkKind.Anchor ? 0.75 : 0.95)), thickness);
                if (link.Kind == AlignmentLinkKind.Landmark) pen.DashStyle = new DashStyle(new double[] { 3, 2 }, 0);
                pen.Freeze();
                dc.DrawLine(pen, new Point(x0, 0), new Point(x1, h));
                var dot = VintageArt.Frozen(color);
                dc.DrawEllipse(dot, null, new Point(x0, 1.5), 2, 2);
                dc.DrawEllipse(dot, null, new Point(x1, h - 1.5), 2, 2);
            }
        }

        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var caption = VintageArt.Frozen(Color.FromRgb(0xC8, 0xC4, 0xB0));
        if (!string.IsNullOrEmpty(TopCaption))
        {
            var ft = VintageArt.Text(TopCaption, 11, caption, FontWeights.SemiBold, ppd);
            DrawCaption(dc, ft, new Point(4, 2));
        }
        if (!string.IsNullOrEmpty(BottomCaption))
        {
            var ft = VintageArt.Text(BottomCaption, 11, caption, FontWeights.SemiBold, ppd);
            DrawCaption(dc, ft, new Point(4, h - ft.Height - 4));
        }
        dc.Pop();
    }

    private static void DrawCaption(DrawingContext dc, FormattedText ft, Point at)
    {
        dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromArgb(200, 0x08, 0x0B, 0x08)), null, new Rect(at.X, at.Y, ft.Width + 6, ft.Height + 2), 2, 2);
        dc.DrawText(ft, new Point(at.X + 3, at.Y + 1));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var p = e.GetPosition(this);
        int index = LinkIndexAt(p);
        if (index < 0 || LinkCommand is not { } command) return;
        var request = new AlignmentLinkRequest(index, p.Y >= _size.Height / 2);
        if (command.CanExecute(request))
        {
            command.Execute(request);
            e.Handled = true;
        }
    }

    protected override void OnQueryCursor(QueryCursorEventArgs e)
    {
        base.OnQueryCursor(e);
        if (LinkCommand is not null && LinkIndexAt(e.GetPosition(this)) >= 0)
        {
            e.Cursor = Cursors.Hand;
            e.Handled = true;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new AlignmentLinkStripAutomationPeer(this);
}

public sealed class AlignmentLinkStripAutomationPeer : FrameworkElementAutomationPeer
{
    public AlignmentLinkStripAutomationPeer(AlignmentLinkStrip owner) : base(owner) { }
    protected override string GetClassNameCore() => nameof(AlignmentLinkStrip);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    protected override string GetNameCore()
    {
        string name = base.GetNameCore();
        if (!string.IsNullOrEmpty(name)) return name;
        var strip = (AlignmentLinkStrip)Owner;
        return string.Format(CultureInfo.InvariantCulture, "Alignment links, {0} matched point(s), {1} piece(s)",
            strip.Links?.Count ?? 0, strip.Segments?.Count ?? 0);
    }
}
