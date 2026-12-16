namespace AudioCentric.Controls.Plotting;

/// <summary>What a <see cref="WaveformMarker"/> marks; the display chooses its colour and shape from it.</summary>
public enum WaveformMarkerKind
{
    /// <summary>An ordinary point (an alignment anchor): a thin line, brighter for a higher strength.</summary>
    Anchor,

    /// <summary>An onset (the start of a note or word): a line with a small triangle at its foot.</summary>
    Onset,

    /// <summary>A landmark (for example a sibilant's start matched in two takes): amber, with a diamond at its foot.</summary>
    Landmark,

    /// <summary>A point the user fixed: white, with a square at its foot.</summary>
    Locked,

    /// <summary>A boundary (where a piece of audio was cut): a dashed line the full height of the lanes.</summary>
    Boundary,

    /// <summary>Something to look at: red, with a flag at its top.</summary>
    Warning,
}

/// <summary>
/// A vertical marker over a <c>WaveformDisplay</c>'s lanes at <see cref="Position"/> (in samples of the source).
/// <see cref="Strength"/> (0 … 1, for example a confidence) sets how bright it is; <see cref="Label"/>, when given, is
/// written beside its top while there is room.
/// </summary>
public sealed record WaveformMarker(double Position, WaveformMarkerKind Kind = WaveformMarkerKind.Anchor, double Strength = 1.0, string? Label = null);

/// <summary>
/// A gesture on a marker, sent to <c>WaveformDisplay.MarkerCommand</c>: <see cref="Index"/> in <c>Markers</c> and the
/// position (a whole number of samples, never before 0) it is being dragged to. A click without moving sends
/// <c>Started</c> and then <c>Completed</c> at the marker's own position (the host may locate there). <c>Cancelled</c>
/// (Esc, a lost capture) carries the position it started at. The host moves its data and replaces <c>Markers</c>.
/// </summary>
public sealed record WaveformMarkerRequest(int Index, double Position, WaveformMovePhase Phase);

/// <summary>What a <see cref="WaveformSpan"/> marks; the display chooses its colour from it.</summary>
public enum WaveformSpanKind
{
    /// <summary>Needs a look (low confidence, not followed): red, hatched.</summary>
    Flagged,

    /// <summary>A sibilant (S, SH, Z …): amber.</summary>
    Sibilance,

    /// <summary>Stretched or compressed in time: blue.</summary>
    Stretched,

    /// <summary>Kept as it is (never cut or stretched): white.</summary>
    Protected,

    /// <summary>Found in only one take: grey, hatched.</summary>
    Unmatched,

    /// <summary>Anything else worth showing: green.</summary>
    Note,
}

/// <summary>
/// A range [<see cref="Start"/>, <see cref="End"/>) of the source, in samples, drawn over a <c>WaveformDisplay</c>'s lanes
/// as a faint tint with a solid bar along their foot (and its <see cref="Label"/> on the bar while there is room). Later
/// spans are on top.
/// </summary>
public sealed record WaveformSpan(double Start, double End, WaveformSpanKind Kind, string? Label = null)
{
    /// <summary>True when <paramref name="sample"/> lies in [<see cref="Start"/>, <see cref="End"/>).</summary>
    public bool Contains(double sample) => sample >= Start && sample < End;
}

/// <summary>A click on a span, sent to <c>WaveformDisplay.SpanCommand</c>: its index in <c>Spans</c> and the sample clicked.</summary>
public sealed record WaveformSpanRequest(int Index, double Sample);

/// <summary>What a <see cref="WaveformCurve"/> shows; the display chooses its colour from it.</summary>
public enum WaveformCurveKind
{
    /// <summary>A gain reduction in dB (0 at the top, hanging down): red-orange, filled from the top.</summary>
    GainReduction,

    /// <summary>A level: green, filled from the bottom.</summary>
    Level,

    /// <summary>A confidence or other 0 … 1 measure: cyan, filled from the bottom.</summary>
    Confidence,
}

/// <summary>
/// A curve over a <c>WaveformDisplay</c>'s lanes: <see cref="Values"/>[i] holds at samples
/// [<see cref="Start"/> + i·<see cref="Step"/>, <see cref="Start"/> + (i + 1)·<see cref="Step"/>). The lanes' height runs
/// from <see cref="Maximum"/> at the top to <see cref="Minimum"/> at the bottom, and the area between the curve and its
/// <see cref="Baseline"/> is tinted. NaN values leave gaps. Zoomed out, each pixel column shows the value furthest from the
/// baseline within it, so a short peak is never lost.
/// </summary>
public sealed record WaveformCurve(double Start, double Step, IReadOnlyList<float> Values, double Minimum, double Maximum,
                                   WaveformCurveKind Kind = WaveformCurveKind.GainReduction, string? Label = null)
{
    /// <summary>The value the fill starts from: <see cref="Maximum"/> for a gain reduction, else <see cref="Minimum"/>.</summary>
    public double Baseline => Kind == WaveformCurveKind.GainReduction ? Maximum : Minimum;

    /// <summary>The sample after the last value.</summary>
    public double End => Start + Step * Values.Count;

    /// <summary>The value at <paramref name="sample"/>, or NaN outside the curve.</summary>
    public double ValueAt(double sample)
    {
        if (Step <= 0 || sample < Start || sample >= End) return double.NaN;
        return Values[Math.Min(Values.Count - 1, (int)((sample - Start) / Step))];
    }

    /// <summary>
    /// The value furthest from the <see cref="Baseline"/> among those that hold anywhere in [<paramref name="from"/>,
    /// <paramref name="to"/>), or NaN when none does (or all are NaN).
    /// </summary>
    public double Extreme(double from, double to)
    {
        if (Step <= 0 || Values.Count == 0 || to <= Start || from >= End) return double.NaN;
        int first = Math.Max(0, (int)Math.Floor((from - Start) / Step));
        int last = Math.Min(Values.Count - 1, (int)Math.Ceiling((to - Start) / Step) - 1);
        double best = double.NaN, distance = -1, baseline = Baseline;
        for (int i = first; i <= Math.Max(first, last); i++)
        {
            double v = Values[i];
            if (double.IsNaN(v)) continue;
            double d = Math.Abs(v - baseline);
            if (d > distance)
            {
                distance = d;
                best = v;
            }
        }
        return best;
    }

    /// <summary>Where <paramref name="value"/> sits in the lanes' height: 0 at <see cref="Maximum"/> (top), 1 at <see cref="Minimum"/> (bottom), clamped.</summary>
    public double Fraction(double value) =>
        Maximum <= Minimum ? 0.5 : Math.Clamp((Maximum - value) / (Maximum - Minimum), 0.0, 1.0);
}

/// <summary>Look-ups shared by the displays that draw markers and spans.</summary>
public static class WaveformAnnotations
{
    /// <summary>The topmost (last) span containing <paramref name="sample"/>, or −1.</summary>
    public static int SpanAt(IReadOnlyList<WaveformSpan>? spans, double sample)
    {
        for (int i = (spans?.Count ?? 0) - 1; i >= 0; i--)
        {
            if (spans![i].Contains(sample)) return i;
        }
        return -1;
    }

    /// <summary>The marker nearest <paramref name="sample"/> within <paramref name="reach"/> samples, or −1; ties go to the later (topmost).</summary>
    public static int MarkerNear(IReadOnlyList<WaveformMarker>? markers, double sample, double reach) => MarkerNear(markers, sample, reach, false);

    /// <summary>
    /// As the other overload; with <paramref name="grabbableOnly"/>, <see cref="WaveformMarkerKind.Boundary"/> markers
    /// (which only show where pieces meet) are passed over, so a press reaches the marker or lane behind them.
    /// </summary>
    public static int MarkerNear(IReadOnlyList<WaveformMarker>? markers, double sample, double reach, bool grabbableOnly)
    {
        int best = -1;
        double bestDistance = double.MaxValue;
        for (int i = 0; i < (markers?.Count ?? 0); i++)
        {
            if (grabbableOnly && markers![i].Kind == WaveformMarkerKind.Boundary) continue;
            double d = Math.Abs(markers![i].Position - sample);
            if (d <= reach && d <= bestDistance)
            {
                bestDistance = d;
                best = i;
            }
        }
        return best;
    }
}
