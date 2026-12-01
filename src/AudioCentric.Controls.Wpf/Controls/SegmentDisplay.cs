using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// Alphanumeric readout with 14-segment characters behind a smoked window, modelled on the vacuum-fluorescent displays
/// of late-1970s and 1980s studio equipment. The unlit segments stay faintly visible. The host formats
/// <see cref="Text"/>; the control shows digits, letters and the usual signs (see <see cref="SegmentFont"/>), an engraved
/// <see cref="Label"/> above and a <see cref="Unit"/> at the right.
/// </summary>
public class SegmentDisplay : FrameworkElement
{
    // Design units: a cell is 60 × 100 with a 16-unit gap after it (which holds the point); segments are 9 thick.
    private const double CellW = 60, CellH = 100, Pitch = 78, Thickness = 9, Slant = 0.1, Pad = 16;

    #region Dependency properties

    /// <summary>The characters to show. A full stop shares the cell before it.</summary>
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(SegmentDisplay),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Number of character cells (a fixed width, so the display does not jump). 0 = as many as the text needs. Default 6.</summary>
    public int CellCount { get => (int)GetValue(CellCountProperty); set => SetValue(CellCountProperty, value); }
    public static readonly DependencyProperty CellCountProperty = DependencyProperty.Register(
        nameof(CellCount), typeof(int), typeof(SegmentDisplay),
        new FrameworkPropertyMetadata(6, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure), v => (int)v is >= 0 and <= 64);

    /// <summary>Legend above the characters, or empty.</summary>
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(SegmentDisplay),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Unit printed at the right of the characters, or empty.</summary>
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(SegmentDisplay),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Right-aligns short text in the cells (default), as for numbers; false aligns it left, as for words.</summary>
    public bool AlignRight { get => (bool)GetValue(AlignRightProperty); set => SetValue(AlignRightProperty, value); }
    public static readonly DependencyProperty AlignRightProperty = DependencyProperty.Register(
        nameof(AlignRight), typeof(bool), typeof(SegmentDisplay), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Colour of the lit segments (default: the blue-green of fluorescent displays).</summary>
    public Color SegmentColor { get => (Color)GetValue(SegmentColorProperty); set => SetValue(SegmentColorProperty, value); }
    public static readonly DependencyProperty SegmentColorProperty = DependencyProperty.Register(
        nameof(SegmentColor), typeof(Color), typeof(SegmentDisplay),
        new FrameworkPropertyMetadata(Color.FromRgb(0x5C, 0xFF, 0xC8), FrameworkPropertyMetadataOptions.AffectsRender));

    #endregion

    private double LabelHeight => string.IsNullOrEmpty(Label) ? 0 : 34;

    private int Cells => Math.Max(1, SegmentFont.Layout(Text, CellCount, AlignRight).Count);

    private Size DesignSize()
    {
        double unit = string.IsNullOrEmpty(Unit) ? 0 : UnitText(1).Width + 10;
        return new Size(2 * Pad + Cells * Pitch + CellH * Slant + unit, 2 * Pad + LabelHeight + CellH);
    }

    private FormattedText UnitText(double pixelsPerDip) =>
        VintageArt.Text(Unit, 34, VintageArt.Frozen(VintageArt.WithAlpha(SegmentColor, 0.85)), FontWeights.SemiBold, pixelsPerDip);

    protected override Size MeasureOverride(Size availableSize)
    {
        var d = DesignSize();
        double scale = Math.Min(availableSize.Width / d.Width, availableSize.Height / d.Height);
        if (double.IsInfinity(scale)) scale = 0.4;
        return new Size(d.Width * scale, d.Height * scale);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var d = DesignSize();
        double scale = Math.Min(ActualWidth / d.Width, ActualHeight / d.Height);
        if (!(scale > 0) || double.IsInfinity(scale)) return;
        var dpi = VisualTreeHelper.GetDpi(this);

        // The window fills the control; the characters are scaled uniformly and centred in it.
        var window = new Rect(0, 0, ActualWidth, ActualHeight);
        double radius = 6 * scale;
        var glass = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromRgb(0x10, 0x16, 0x15), 0), new(Color.FromRgb(0x05, 0x09, 0x08), 0.5), new(Color.FromRgb(0x0A, 0x10, 0x0F), 1),
        }, 90);
        glass.Freeze();
        dc.DrawRoundedRectangle(glass, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x02, 0x03, 0x03)), Math.Max(1, 3 * scale)), window, radius, radius);

        dc.PushTransform(new TranslateTransform((ActualWidth - d.Width * scale) / 2, (ActualHeight - d.Height * scale) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        if (LabelHeight > 0)
            dc.DrawText(VintageArt.Text(Label, 25, VintageArt.Frozen(Color.FromRgb(0xB9, 0xC4, 0xB4)), FontWeights.SemiBold, dpi.PixelsPerDip), new Point(Pad, Pad - 8));

        double top = Pad + LabelHeight;
        var lit = new GeometryGroup { FillRule = FillRule.Nonzero };
        var dark = new GeometryGroup { FillRule = FillRule.Nonzero };
        double x = Pad;
        foreach (var cell in SegmentFont.Layout(Text, CellCount, AlignRight))
        {
            foreach (var (segment, shape) in Shapes)
                (cell.Lit.HasFlag(segment) ? lit : dark).Children.Add(Place(shape, x, top));
            (cell.Point ? lit : dark).Children.Add(Place(PointShape, x, top));
            x += Pitch;
        }
        lit.Freeze();
        dark.Freeze();
        var color = SegmentColor;
        dc.DrawGeometry(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.055)), null, dark);
        // Two wide, faint strokes make the glow without a bitmap effect.
        dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.10)), 18, PenLineCap.Round), lit);
        dc.DrawGeometry(null, VintageArt.FrozenPen(VintageArt.Frozen(VintageArt.WithAlpha(color, 0.18)), 8, PenLineCap.Round), lit);
        dc.DrawGeometry(VintageArt.Frozen(VintageArt.Blend(color, Colors.White, 0.25)), null, lit);

        if (!string.IsNullOrEmpty(Unit))
        {
            var unit = UnitText(dpi.PixelsPerDip);
            dc.DrawText(unit, new Point(x + CellH * Slant, top + CellH - unit.Height + 4));
        }
        dc.Pop();
        dc.Pop();

        var shine = new LinearGradientBrush(Color.FromArgb(24, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), new Point(0, 0), new Point(0.15, 1));
        shine.Freeze();
        dc.DrawRoundedRectangle(shine, null, window, radius, radius);
    }

    // ---------------------------------------------------------------- segment shapes

    private static readonly (Segments Segment, Geometry Shape)[] Shapes = BuildShapes();
    private static readonly Geometry PointShape = Frozen(new EllipseGeometry(new Point(CellW + 8, CellH - 5), 5.5, 5.5));

    private static Geometry Frozen(Geometry g)
    {
        g.Freeze();
        return g;
    }

    // Moves a shape to its cell and slants it to the right about the cell's bottom.
    private static Geometry Place(Geometry shape, double x, double top)
    {
        var placed = shape.Clone();
        placed.Transform = new MatrixTransform(1, 0, -Slant, 1, x + CellH * Slant, top);
        return placed;
    }

    private static (Segments, Geometry)[] BuildShapes()
    {
        const double t = Thickness, h = t / 2, gap = 1.6;
        const double l = h, r = CellW - h, c = CellW / 2, y0 = h, y1 = CellH / 2, y2 = CellH - h;

        // A bar with pointed ends from (x, y) to (x2, y2), horizontal or vertical.
        static Geometry Bar(double ax, double ay, double bx, double by)
        {
            bool horizontal = Math.Abs(ay - by) < 1e-9;
            Point[] p = horizontal
                ? new Point[] { new(ax + gap, ay), new(ax + gap + h, ay - h), new(bx - gap - h, ay - h), new(bx - gap, ay), new(bx - gap - h, ay + h), new(ax + gap + h, ay + h) }
                : new Point[] { new(ax, ay + gap), new(ax + h, ay + gap + h), new(ax + h, by - gap - h), new(ax, by - gap), new(ax - h, by - gap - h), new(ax - h, ay + gap + h) };
            return Polygon(p);
        }

        // A slanted stroke filling one quarter of the cell, from its outer corner to the centre.
        static Geometry Diagonal(double cornerX, double cornerY)
        {
            double sx = cornerX < c ? 1 : -1, sy = cornerY < y1 ? 1 : -1;
            double ox = cornerX + sx * (h + 2.5), oy = cornerY + sy * (h + 2.5);   // outer end
            double ix = c - sx * (h + 2.5), iy = y1 - sy * (h + 2.5);             // inner end
            return Polygon(new Point[] { new(ox, oy), new(ox + sx * 6, oy), new(ix, iy - sy * 11), new(ix, iy), new(ix - sx * 6, iy), new(ox, oy + sy * 11) });
        }

        return new[]
        {
            (Segments.Top, Bar(l, y0, r, y0)),
            (Segments.UpperRight, Bar(r, y0, r, y1)),
            (Segments.LowerRight, Bar(r, y1, r, y2)),
            (Segments.Bottom, Bar(l, y2, r, y2)),
            (Segments.LowerLeft, Bar(l, y1, l, y2)),
            (Segments.UpperLeft, Bar(l, y0, l, y1)),
            (Segments.MiddleLeft, Bar(l, y1, c, y1)),
            (Segments.MiddleRight, Bar(c, y1, r, y1)),
            (Segments.DiagonalUpperLeft, Diagonal(l, y0)),
            (Segments.VerticalUpper, Bar(c, y0 + h, c, y1)),
            (Segments.DiagonalUpperRight, Diagonal(r, y0)),
            (Segments.DiagonalLowerLeft, Diagonal(l, y2)),
            (Segments.VerticalLower, Bar(c, y1, c, y2 - h)),
            (Segments.DiagonalLowerRight, Diagonal(r, y2)),
        };
    }

    private static Geometry Polygon(Point[] points)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(points[0], true, true);
            ctx.PolyLineTo(points[1..], false, false);
        }
        g.Freeze();
        return g;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SegmentDisplayAutomationPeer(this);
}

public sealed class SegmentDisplayAutomationPeer : FrameworkElementAutomationPeer
{
    public SegmentDisplayAutomationPeer(SegmentDisplay owner) : base(owner) { }
    protected override string GetClassNameCore() => nameof(SegmentDisplay);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
    protected override string GetNameCore()
    {
        var o = (SegmentDisplay)Owner;
        string name = base.GetNameCore();
        return $"{(string.IsNullOrEmpty(name) ? o.Label : name)} {o.Text} {o.Unit}".Trim();
    }
}
