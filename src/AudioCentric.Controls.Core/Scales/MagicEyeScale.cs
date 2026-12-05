namespace AudioCentric.Controls.Scales;

/// <summary>
/// The scale of an electron-ray tuning indicator ("magic eye"): how far its dark shadow is open for a level. The
/// shadow is fully open (1) at or below <see cref="MinimumDb"/>, closes linearly in dB and is shut (0) at
/// <see cref="MaximumDb"/>. Above that the two glowing edges cross and overlap, brighter where they do, down to
/// −<see cref="MaxOverlap"/> at <see cref="MaximumDb"/> + <see cref="OverlapDb"/>. Silence (−∞) leaves it open; NaN means
/// no reading and gives NaN, which a renderer shows as an unlit tube.
/// </summary>
public sealed class MagicEyeScale
{
    /// <summary>A scale from <paramref name="minimumDb"/> (open) to <paramref name="maximumDb"/> (closed).</summary>
    /// <exception cref="ArgumentException">The range is empty or not finite.</exception>
    public MagicEyeScale(double minimumDb = -30.0, double maximumDb = 0.0, double overlapDb = 6.0, double maxOverlap = 0.35)
    {
        if (!double.IsFinite(minimumDb) || !double.IsFinite(maximumDb) || maximumDb <= minimumDb)
        {
            throw new ArgumentException("The scale needs finite limits with maximum > minimum.");
        }
        if (!double.IsFinite(overlapDb) || overlapDb < 0 || !double.IsFinite(maxOverlap) || maxOverlap < 0 || maxOverlap > 1)
        {
            throw new ArgumentException("Overlap must be finite, ≥ 0 dB, and 0 … 1.");
        }
        MinimumDb = minimumDb;
        MaximumDb = maximumDb;
        OverlapDb = overlapDb;
        MaxOverlap = maxOverlap;
    }

    /// <summary>The level at which the shadow starts to close.</summary>
    public double MinimumDb { get; }

    /// <summary>The level at which the shadow is shut.</summary>
    public double MaximumDb { get; }

    /// <summary>How far above <see cref="MaximumDb"/> the overlap reaches its limit.</summary>
    public double OverlapDb { get; }

    /// <summary>The largest overlap, as a fraction of the fully open shadow.</summary>
    public double MaxOverlap { get; }

    /// <summary>
    /// The shadow's opening for a level: 1 fully open … 0 shut … −<see cref="MaxOverlap"/> overlapped; NaN for NaN.
    /// </summary>
    public double Opening(double levelDb)
    {
        if (double.IsNaN(levelDb)) return double.NaN;
        if (levelDb <= MinimumDb) return 1.0;
        if (levelDb <= MaximumDb) return (MaximumDb - levelDb) / (MaximumDb - MinimumDb);
        if (OverlapDb <= 0 || MaxOverlap <= 0) return 0.0;
        return -MaxOverlap * Math.Min(1.0, (levelDb - MaximumDb) / OverlapDb);
    }
}
