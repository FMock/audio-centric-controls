namespace AudioCentric.Controls.Scales;

/// <summary>
/// The taper of a console level pot (an aux send, a return level), in dB: most of the travel is given to the useful
/// range around unity, as on hardware, where 0 dB sits at about two o'clock and the bottom of the sweep is off.
/// Anchors (dB, position): (minimum, 0), (−40, 0.10), (−30, 0.18), (−20, 0.30), (−10, 0.50), (−5, 0.625), (0, 0.75),
/// (maximum, 1), with straight lines in dB between them; anchors outside the range are left out. Requires
/// minimum &lt; 0 &lt; maximum. −∞ maps to 0.
/// </summary>
public sealed class AudioTaperMapping : IValueMapping
{
    private static readonly (double Db, double U)[] Anchors = [(-40, 0.10), (-30, 0.18), (-20, 0.30), (-10, 0.50), (-5, 0.625), (0, 0.75)];
    private readonly (double Db, double U)[] _points;

    public AudioTaperMapping(double minimum, double maximum)
    {
        if (!(minimum < 0 && maximum > 0)) throw new ArgumentException("An audio taper needs a minimum below 0 dB and a maximum above it.");
        Minimum = minimum;
        Maximum = maximum;
        _points = [(minimum, 0), .. Anchors.Where(a => a.Db > minimum), (maximum, 1)];
    }

    public double Minimum { get; }
    public double Maximum { get; }

    public double ToNormalized(double value)
    {
        if (double.IsNaN(value) || value <= Minimum) return 0;
        if (value >= Maximum) return 1;
        int i = 1;
        while (_points[i].Db < value) i++;
        var (d0, u0) = _points[i - 1];
        var (d1, u1) = _points[i];
        return u0 + (value - d0) / (d1 - d0) * (u1 - u0);
    }

    public double FromNormalized(double normalized)
    {
        double u = MappingMath.Clamp01(normalized);
        int i = 1;
        while (i < _points.Length - 1 && _points[i].U < u) i++;
        var (d0, u0) = _points[i - 1];
        var (d1, u1) = _points[i];
        return d0 + (u - u0) / (u1 - u0) * (d1 - d0);
    }
}
