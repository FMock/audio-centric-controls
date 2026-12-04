namespace AudioCentric.Controls.Plotting;

/// <summary>
/// Shape of a fade, for drawing. The values match the Audio-Centric-DSP library's <c>FadeCurve</c>, and the formulas
/// are the same, written for u, the distance from the silent end (0 … 1), so a fade-out is a fade-in drawn backwards.
/// </summary>
public enum WaveformFadeCurve
{
    /// <summary>Straight line: u.</summary>
    Linear = 0,

    /// <summary>Quarter sine wave: sin(πu/2).</summary>
    EqualPower = 1,

    /// <summary>log10(1 + 99u) / 2: leaves silence quickly, then eases into full level.</summary>
    Logarithmic = 2,

    /// <summary>(100^u − 1) / 99: stays low, then rises quickly into full level.</summary>
    Exponential = 3,

    /// <summary>(1 − cos πu) / 2: gentle at both ends.</summary>
    SCurve = 4,
}

/// <summary>Names of the fade curves, the same wherever they are shown.</summary>
public static class WaveformFadeCurves
{
    /// <summary>Every curve, in menu order.</summary>
    public static IReadOnlyList<WaveformFadeCurve> All { get; } =
        [WaveformFadeCurve.Linear, WaveformFadeCurve.EqualPower, WaveformFadeCurve.Logarithmic, WaveformFadeCurve.Exponential, WaveformFadeCurve.SCurve];

    /// <summary>The name for menus and tooltips, e.g. "Equal power".</summary>
    public static string Name(WaveformFadeCurve curve) => curve switch
    {
        WaveformFadeCurve.EqualPower => "Equal power",
        WaveformFadeCurve.Logarithmic => "Logarithmic",
        WaveformFadeCurve.Exponential => "Exponential",
        WaveformFadeCurve.SCurve => "S-curve",
        _ => "Linear",
    };

    /// <summary>The short silk-screen tag drawn on the fade, e.g. "EQP".</summary>
    public static string Tag(WaveformFadeCurve curve) => curve switch
    {
        WaveformFadeCurve.EqualPower => "EQP",
        WaveformFadeCurve.Logarithmic => "LOG",
        WaveformFadeCurve.Exponential => "EXP",
        WaveformFadeCurve.SCurve => "S",
        _ => "LIN",
    };

    /// <summary>The gain at <paramref name="u"/>, the distance from the silent end (held within 0 … 1).</summary>
    public static double Gain(WaveformFadeCurve curve, double u)
    {
        u = Math.Clamp(u, 0, 1);
        return curve switch
        {
            WaveformFadeCurve.EqualPower => Math.Sin(Math.PI / 2 * u),
            WaveformFadeCurve.Logarithmic => 0.5 * Math.Log10(1 + 99 * u),
            WaveformFadeCurve.Exponential => (Math.Pow(100, u) - 1) / 99,
            WaveformFadeCurve.SCurve => 0.5 * (1 - Math.Cos(Math.PI * u)),
            _ => u,
        };
    }
}

/// <summary>Which end of its region a fade belongs to.</summary>
public enum WaveformFadeSide
{
    /// <summary>A fade-in, at the region's start.</summary>
    In,

    /// <summary>A fade-out, at the region's end.</summary>
    Out,
}

/// <summary>
/// A fade of a <see cref="WaveformRegion"/>, in samples of the source. A fade-in is silent before <see cref="Start"/> and
/// at full level from <see cref="End"/>; a fade-out is the reverse. Either end may lie outside the region, for example
/// when a fade was cut in two; only the part inside the region is drawn.
/// </summary>
/// <param name="Start">Where the gain starts to change.</param>
/// <param name="End">Where the gain stops changing.</param>
/// <param name="Curve">Its shape.</param>
/// <param name="IsCrossfade">It is half of a crossfade with another region, so it is drawn in the crossfade colour.</param>
public sealed record WaveformFade(double Start, double End, WaveformFadeCurve Curve = WaveformFadeCurve.Linear, bool IsCrossfade = false)
{
    /// <summary>The gain at <paramref name="sample"/>, 0 … 1.</summary>
    public double GainAt(double sample, WaveformFadeSide side)
    {
        double t = End > Start ? Math.Clamp((sample - Start) / (End - Start), 0, 1) : sample >= End ? 1 : 0;
        return WaveformFadeCurves.Gain(Curve, side == WaveformFadeSide.In ? t : 1 - t);
    }
}

/// <summary>Identifies a fade: the index of its region in <c>WaveformDisplay.Regions</c>, and the side it is on.</summary>
public sealed record WaveformFadeId(int RegionIndex, WaveformFadeSide Side);

/// <summary>An end of a fade that can be dragged.</summary>
public enum WaveformFadeHandle
{
    Start,
    End,
}

/// <summary>
/// An end of the edited fade being dragged, sent to the host's <c>WaveformDisplay.FadeChangeCommand</c>.
/// <see cref="Position"/> is the whole sample asked for. The host decides what is possible and replaces
/// <c>Regions</c>; the handle follows those. When the phase is <see cref="WaveformMovePhase.Cancelled"/> (Esc or a lost
/// capture), the position is where the end was when the drag started.
/// </summary>
public sealed record WaveformFadeChange(WaveformFadeId Fade, WaveformFadeHandle Handle, double Position, WaveformMovePhase Phase);
