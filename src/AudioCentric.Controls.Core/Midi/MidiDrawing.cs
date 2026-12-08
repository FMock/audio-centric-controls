namespace AudioCentric.Controls.Midi;

/// <summary>Velocity lines on the velocity lane: the velocities a straight line drawn over the notes gives them.</summary>
public static class VelocityLine
{
    /// <summary>
    /// The notes whose start lies within the line's tick range (widened by <paramref name="toleranceTicks"/> on each side),
    /// each with the line's value at its start (1 … 127). When any note is selected, only selected notes are changed.
    /// </summary>
    public static IReadOnlyList<NoteVelocity> Apply(IReadOnlyList<PianoRollNote> notes, double tick0, double velocity0, double tick1, double velocity1, double toleranceTicks)
    {
        if (tick1 < tick0)
        {
            (tick0, tick1) = (tick1, tick0);
            (velocity0, velocity1) = (velocity1, velocity0);
        }
        bool onlySelected = notes.Any(n => n.IsSelected);
        var changes = new List<NoteVelocity>();
        foreach (var n in notes)
        {
            if (onlySelected && !n.IsSelected) continue;
            if (n.Start < tick0 - toleranceTicks || n.Start > tick1 + toleranceTicks) continue;
            double t = tick1 > tick0 ? Math.Clamp((n.Start - tick0) / (tick1 - tick0), 0, 1) : 0;
            changes.Add(new NoteVelocity(n.Id, (int)Math.Clamp(Math.Round(velocity0 + t * (velocity1 - velocity0)), 1, 127)));
        }
        return changes;
    }
}

/// <summary>Turns a drawn stroke on a controller lane into controller points.</summary>
public static class ControllerStroke
{
    /// <summary>
    /// A straight ramp from (<paramref name="tick0"/>, <paramref name="value0"/>) to (<paramref name="tick1"/>,
    /// <paramref name="value1"/>): a point every <paramref name="stepTicks"/> ticks (and at both ends), each rounded to a
    /// whole value, leaving out points that repeat the value before.
    /// </summary>
    public static IReadOnlyList<ControllerPoint> Line(long tick0, double value0, long tick1, double value1, long stepTicks)
    {
        if (tick1 < tick0)
        {
            (tick0, tick1) = (tick1, tick0);
            (value0, value1) = (value1, value0);
        }
        stepTicks = Math.Max(1, stepTicks);
        var points = new List<ControllerPoint>();
        for (long t = tick0; ; t = Math.Min(t + stepTicks, tick1))
        {
            double f = tick1 > tick0 ? (t - tick0) / (double)(tick1 - tick0) : 1;
            int v = (int)Math.Round(value0 + f * (value1 - value0));
            if (points.Count == 0 || points[^1].Value != v) points.Add(new ControllerPoint(t, v));
            if (t >= tick1) break;
        }
        return points;
    }

    /// <summary>
    /// A freehand stroke: sorted by tick, one point per <paramref name="resolutionTicks"/> (the last drawn in each wins),
    /// values clamped to [<paramref name="minimum"/>, <paramref name="maximum"/>] and repeats of the value before left out.
    /// </summary>
    public static IReadOnlyList<ControllerPoint> Normalize(IEnumerable<ControllerPoint> stroke, long resolutionTicks, int minimum, int maximum)
    {
        resolutionTicks = Math.Max(1, resolutionTicks);
        var byCell = new SortedDictionary<long, int>();
        foreach (var p in stroke) byCell[MusicalGrid.SnapDown(Math.Max(0, p.Tick), resolutionTicks)] = Math.Clamp(p.Value, minimum, maximum);
        var points = new List<ControllerPoint>();
        foreach (var (tick, value) in byCell)
        {
            if (points.Count == 0 || points[^1].Value != value) points.Add(new ControllerPoint(tick, value));
        }
        return points;
    }
}

/// <summary>Note colours by velocity: soft notes blue, then green, amber and red at full velocity (brighter as louder).</summary>
public static class VelocityColors
{
    private static readonly (double At, byte R, byte G, byte B)[] Stops =
    {
        (1, 0x2E, 0x6E, 0xB8), (48, 0x3C, 0xB4, 0xC8), (80, 0x5C, 0xD8, 0x6A), (108, 0xFF, 0xC0, 0x3A), (127, 0xFF, 0x5A, 0x3A),
    };

    /// <summary>The colour of velocity 1 … 127 (clamped) as 0xFFRRGGBB.</summary>
    public static uint At(int velocity)
    {
        double v = Math.Clamp(velocity, 1, 127);
        for (int i = 1; i < Stops.Length; i++)
        {
            if (v <= Stops[i].At)
            {
                var (a, b) = (Stops[i - 1], Stops[i]);
                double t = (v - a.At) / (b.At - a.At);
                byte Mix(byte x, byte y) => (byte)Math.Round(x + t * (y - x));
                return 0xFF000000u | (uint)Mix(a.R, b.R) << 16 | (uint)Mix(a.G, b.G) << 8 | Mix(a.B, b.B);
            }
        }
        return 0xFFFF5A3Au;
    }
}
