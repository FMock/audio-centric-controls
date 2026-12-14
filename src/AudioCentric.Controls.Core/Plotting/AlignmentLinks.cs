namespace AudioCentric.Controls.Plotting;

/// <summary>What an <see cref="AlignmentLink"/> joins; the strip chooses its shape from it.</summary>
public enum AlignmentLinkKind
{
    /// <summary>An ordinary match: a thin line.</summary>
    Anchor,

    /// <summary>A matched onset: a thicker line.</summary>
    Onset,

    /// <summary>A matched landmark (for example a sibilant): amber, dashed.</summary>
    Landmark,

    /// <summary>A match the user fixed: white.</summary>
    Locked,
}

/// <summary>
/// A matched pair of points drawn by <c>AlignmentLinkStrip</c>: <see cref="Source"/> on the strip's top edge (where the
/// point is in the original take) joined to <see cref="Target"/> on its bottom edge (where it is in the aligned one), both
/// in samples of the shared timeline. <see cref="Confidence"/> (0 … 1) colours it from red through amber to green.
/// </summary>
public sealed record AlignmentLink(double Source, double Target, double Confidence, AlignmentLinkKind Kind = AlignmentLinkKind.Anchor);

/// <summary>
/// A piece of audio drawn by <c>AlignmentLinkStrip</c> as a band from its place in the original take
/// [<see cref="SourceStart"/>, <see cref="SourceEnd"/>) on the top edge to its place in the aligned one
/// [<see cref="TargetStart"/>, <see cref="TargetEnd"/>) on the bottom edge: parallel sides when it only moved, converging
/// or spreading when it was stretched. A flagged piece is red.
/// </summary>
public sealed record AlignmentLinkSegment(double SourceStart, double SourceEnd, double TargetStart, double TargetEnd,
                                          bool IsFlagged = false, bool IsStretched = false);

/// <summary>A click on a link, sent to <c>AlignmentLinkStrip.LinkCommand</c>: its index in <c>Links</c> and the edge nearer the pointer.</summary>
public sealed record AlignmentLinkRequest(int Index, bool AtTarget);

/// <summary>The geometry and colours of <c>AlignmentLinkStrip</c>, without WPF.</summary>
public static class AlignmentLinkMath
{
    private static readonly (double At, byte R, byte G, byte B)[] Stops =
    {
        (0.0, 0xE0, 0x3A, 0x2C), (0.4, 0xE8, 0x8C, 0x2A), (0.6, 0xF0, 0xC8, 0x3A), (0.8, 0x6C, 0xF2, 0x4A), (1.0, 0x6C, 0xF2, 0x4A),
    };

    /// <summary>The colour of a confidence 0 … 1 (clamped; NaN as 0) as 0xFFRRGGBB: red below 0.4, amber, then green from 0.8.</summary>
    public static uint ConfidenceColor(double confidence)
    {
        double c = double.IsNaN(confidence) ? 0.0 : Math.Clamp(confidence, 0.0, 1.0);
        for (int i = 1; i < Stops.Length; i++)
        {
            if (c <= Stops[i].At)
            {
                var (a, b) = (Stops[i - 1], Stops[i]);
                double t = (c - a.At) / (b.At - a.At);
                byte Mix(byte x, byte y) => (byte)Math.Round(x + t * (y - x));
                return 0xFF000000u | (uint)Mix(a.R, b.R) << 16 | (uint)Mix(a.G, b.G) << 8 | Mix(a.B, b.B);
            }
        }
        return 0xFF6CF24Au;
    }

    /// <summary>The x (DIPs) of <paramref name="sample"/> in a view of [<paramref name="viewStart"/>, <paramref name="viewEnd"/>) <paramref name="width"/> wide.</summary>
    public static double XOf(double sample, double viewStart, double viewEnd, double width) =>
        viewEnd > viewStart ? (sample - viewStart) / (viewEnd - viewStart) * width : 0.0;

    /// <summary>
    /// The link whose line passes nearest the point (<paramref name="x"/>, <paramref name="t"/>), where t runs from 0 on the
    /// top edge to 1 on the bottom, within <paramref name="reach"/> DIPs across; −1 when none does.
    /// </summary>
    public static int HitTest(IReadOnlyList<AlignmentLink>? links, double viewStart, double viewEnd, double width,
                              double x, double t, double reach)
    {
        int best = -1;
        double bestDistance = double.MaxValue;
        t = Math.Clamp(t, 0.0, 1.0);
        for (int i = 0; i < (links?.Count ?? 0); i++)
        {
            double x0 = XOf(links![i].Source, viewStart, viewEnd, width), x1 = XOf(links[i].Target, viewStart, viewEnd, width);
            double d = Math.Abs(x - (x0 + (x1 - x0) * t));
            if (d <= reach && d <= bestDistance)
            {
                bestDistance = d;
                best = i;
            }
        }
        return best;
    }

    /// <summary>True when any part of a line from <paramref name="source"/> to <paramref name="target"/> is inside the view.</summary>
    public static bool IsVisible(double source, double target, double viewStart, double viewEnd) =>
        Math.Max(source, target) >= viewStart && Math.Min(source, target) <= viewEnd;
}
