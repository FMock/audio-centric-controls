using System.Globalization;

namespace AudioCentric.Controls.Midi;

/// <summary>How strong a line of the musical grid is.</summary>
public enum GridLineLevel
{
    /// <summary>The start of a bar.</summary>
    Bar,

    /// <summary>A beat inside a bar.</summary>
    Beat,

    /// <summary>A subdivision of a beat (the snap step).</summary>
    Subdivision,
}

/// <summary>A line of the musical grid: its tick, its level and (for bars) the bar's number from 1.</summary>
public readonly record struct GridLine(long Tick, GridLineLevel Level, int Bar);

/// <summary>
/// Musical time for the MIDI controls: ticks per quarter note and the time signature (a bar of
/// <see cref="BeatsPerBar"/> beats of a 1/<see cref="BeatUnit"/> note). Tick 0 is the start of bar 1. The controls work
/// in ticks throughout, so the tempo never matters to them.
/// </summary>
public sealed record MusicalGrid
{
    /// <summary>A 4/4 grid at 960 ticks per quarter note.</summary>
    public static MusicalGrid Default { get; } = new();

    /// <param name="ticksPerQuarter">Ticks per quarter note, 1 or more.</param>
    /// <param name="beatsPerBar">Beats per bar, 1 … 64.</param>
    /// <param name="beatUnit">The note value of a beat: 1, 2, 4, 8, 16, 32 or 64.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value outside its range.</exception>
    public MusicalGrid(int ticksPerQuarter = 960, int beatsPerBar = 4, int beatUnit = 4)
    {
        if (ticksPerQuarter < 1) throw new ArgumentOutOfRangeException(nameof(ticksPerQuarter));
        if (beatsPerBar is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(beatsPerBar));
        if (beatUnit is < 1 or > 64 || (beatUnit & (beatUnit - 1)) != 0) throw new ArgumentOutOfRangeException(nameof(beatUnit));
        TicksPerQuarter = ticksPerQuarter;
        BeatsPerBar = beatsPerBar;
        BeatUnit = beatUnit;
    }

    public int TicksPerQuarter { get; }
    public int BeatsPerBar { get; }
    public int BeatUnit { get; }

    /// <summary>Ticks in one beat (at least 1).</summary>
    public long TicksPerBeat => Math.Max(1, TicksPerQuarter * 4L / BeatUnit);

    /// <summary>Ticks in one bar.</summary>
    public long TicksPerBar => TicksPerBeat * BeatsPerBar;

    /// <summary>The bar (from 1), beat (from 1) and tick within the beat of <paramref name="tick"/> (0 or later).</summary>
    public (long Bar, int Beat, long Tick) PositionOf(long tick)
    {
        tick = Math.Max(0, tick);
        long bar = tick / TicksPerBar, inBar = tick % TicksPerBar;
        return (bar + 1, (int)(inBar / TicksPerBeat) + 1, inBar % TicksPerBeat);
    }

    /// <summary>"bar.beat" ("3.2"), or "bar" alone when the tick is on a bar line and <paramref name="barsOnly"/> is set.</summary>
    public string Format(long tick, bool barsOnly = false)
    {
        var (bar, beat, _) = PositionOf(tick);
        return barsOnly && beat == 1 ? bar.ToString(CultureInfo.InvariantCulture) : $"{bar}.{beat}";
    }

    /// <summary>"bar.beat.tick" ("3.2.240").</summary>
    public string FormatFull(long tick)
    {
        var (bar, beat, t) = PositionOf(tick);
        return string.Create(CultureInfo.InvariantCulture, $"{bar}.{beat}.{t}");
    }

    /// <summary>
    /// The nearest multiple of <paramref name="step"/> to <paramref name="tick"/> (halfway goes to the later one); with no
    /// step (0 or less), the nearest tick.
    /// </summary>
    public static long Snap(double tick, long step) =>
        step <= 0 ? (long)Math.Round(tick, MidpointRounding.AwayFromZero) : (long)Math.Round(tick / step, MidpointRounding.AwayFromZero) * step;

    /// <summary>The multiple of <paramref name="step"/> at or before <paramref name="tick"/>; with no step, the tick at or before it.</summary>
    public static long SnapDown(double tick, long step) => step <= 0 ? (long)Math.Floor(tick) : (long)Math.Floor(tick / step) * step;

    /// <summary>
    /// The grid lines in [<paramref name="startTick"/>, <paramref name="endTick"/>] at <paramref name="pixelsPerTick"/>:
    /// bars always (every second, fourth … bar when they would be closer than <paramref name="minSpacing"/> pixels), beats
    /// and subdivisions of <paramref name="subdivisionTicks"/> (0 = none) only when they are at least that far apart.
    /// </summary>
    public IEnumerable<GridLine> Lines(double startTick, double endTick, double pixelsPerTick, long subdivisionTicks = 0, double minSpacing = 6)
    {
        if (!(pixelsPerTick > 0) || !(endTick >= startTick)) yield break;
        long barStep = 1;
        while (TicksPerBar * barStep * pixelsPerTick < minSpacing && barStep < 1L << 20) barStep *= 2;
        bool beats = TicksPerBeat * pixelsPerTick >= minSpacing && TicksPerBeat < TicksPerBar;
        bool subs = subdivisionTicks > 0 && subdivisionTicks * pixelsPerTick >= minSpacing && subdivisionTicks < TicksPerBeat;
        long step = subs ? subdivisionTicks : beats ? TicksPerBeat : TicksPerBar * barStep;
        long first = (long)Math.Ceiling(Math.Max(0, startTick) / step) * step;
        for (long t = first; t <= endTick; t += step)
        {
            if (t % TicksPerBar == 0)
            {
                long bar = t / TicksPerBar;
                if (bar % barStep == 0) yield return new GridLine(t, GridLineLevel.Bar, (int)Math.Min(int.MaxValue, bar + 1));
            }
            else if (t % TicksPerBeat == 0)
            {
                yield return new GridLine(t, GridLineLevel.Beat, 0);
            }
            else
            {
                yield return new GridLine(t, GridLineLevel.Subdivision, 0);
            }
        }
    }
}
