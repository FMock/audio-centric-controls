namespace AudioCentric.Controls.Plotting;

/// <summary>Shape of a fade, for drawing.</summary>
public enum WaveformFadeCurve
{
    /// <summary>Straight line.</summary>
    Linear,

    /// <summary>Quarter sine wave.</summary>
    EqualPower,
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
        double u = side == WaveformFadeSide.In ? t : 1 - t;
        return Curve == WaveformFadeCurve.EqualPower ? Math.Sin(Math.PI / 2 * u) : u;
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
