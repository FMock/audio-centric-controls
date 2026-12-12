namespace AudioCentric.Controls.Scales;

/// <summary>How close a note is to its pitch, as a tuner's lamp shows it.</summary>
public enum TuningState
{
    /// <summary>No pitch: the lamp is dark.</summary>
    None,

    /// <summary>More than <see cref="TunerScale.NearCents"/> off: red.</summary>
    Far,

    /// <summary>Within <see cref="TunerScale.NearCents"/> but not yet in tune: yellow.</summary>
    Near,

    /// <summary>Within <see cref="TunerScale.InTuneCents"/>: green.</summary>
    InTune,
}

/// <summary>
/// The scale of a needle tuner: where the needle stands for a pitch error in cents, and which colour its lamp shows.
/// The needle's deflection runs from −1 (<see cref="RangeCents"/> flat) through 0 (in tune) to +1 (<see cref="RangeCents"/>
/// sharp). The centre is expanded (deflection = sign × (|cents| / range)^<see cref="Exponent"/>), so the last few cents
/// before the note is in tune move the needle visibly, as on tuners made to be read from a distance. Beyond the range the
/// needle stops a little past the end mark (<see cref="StopDeflection"/>). NaN (no pitch) gives NaN.
/// </summary>
public sealed class TunerScale
{
    /// <summary>A scale of ±<paramref name="rangeCents"/>, green within ±<paramref name="inTuneCents"/>, yellow within ±<paramref name="nearCents"/>.</summary>
    /// <exception cref="ArgumentException">The limits are not finite, or not 0 &lt; in tune &lt; near ≤ range; or the exponent is not in (0, 1].</exception>
    public TunerScale(double rangeCents = 50, double inTuneCents = 3, double nearCents = 15, double exponent = 0.75)
    {
        if (!double.IsFinite(rangeCents) || !double.IsFinite(inTuneCents) || !double.IsFinite(nearCents)
            || inTuneCents <= 0 || nearCents <= inTuneCents || rangeCents < nearCents)
        {
            throw new ArgumentException("The tuner scale needs finite limits with 0 < in tune < near ≤ range.");
        }
        if (!double.IsFinite(exponent) || exponent <= 0 || exponent > 1)
        {
            throw new ArgumentException("The exponent must be in (0, 1].", nameof(exponent));
        }
        RangeCents = rangeCents;
        InTuneCents = inTuneCents;
        NearCents = nearCents;
        Exponent = exponent;
    }

    /// <summary>The cents at either end of the scale (the needle's full deflection).</summary>
    public double RangeCents { get; }

    /// <summary>Within this many cents the note is in tune (green).</summary>
    public double InTuneCents { get; }

    /// <summary>Within this many cents the note is near (yellow); beyond it, far (red).</summary>
    public double NearCents { get; }

    /// <summary>How much the centre is expanded: 1 = linear, smaller = more.</summary>
    public double Exponent { get; }

    /// <summary>Where the needle stops beyond the end marks (as a deflection).</summary>
    public const double StopDeflection = 1.08;

    /// <summary>The needle's deflection for <paramref name="cents"/>: −1 … +1 across the range, ±<see cref="StopDeflection"/> beyond it; NaN for NaN.</summary>
    public double Deflection(double cents)
    {
        if (double.IsNaN(cents)) return double.NaN;
        double a = Math.Abs(cents) / RangeCents;
        double d = a >= 1 ? Math.Min(StopDeflection, 1 + (a - 1) * 0.5) : Math.Pow(a, Exponent);
        return Math.CopySign(d, cents);
    }

    /// <summary>The lamp's state for <paramref name="cents"/>: none for NaN, then in tune, near or far.</summary>
    public TuningState StateOf(double cents)
    {
        if (double.IsNaN(cents)) return TuningState.None;
        double a = Math.Abs(cents);
        return a <= InTuneCents ? TuningState.InTune : a <= NearCents ? TuningState.Near : TuningState.Far;
    }
}
