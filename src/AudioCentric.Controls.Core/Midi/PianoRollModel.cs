namespace AudioCentric.Controls.Midi;

/// <summary>
/// A note as the MIDI controls show it: an id the host chooses (the controls send it back in requests), start and length
/// in ticks, key 0 … 127, velocity 1 … 127, and whether it is selected.
/// </summary>
public readonly record struct PianoRollNote(int Id, long Start, long Length, int Key, int Velocity, bool IsSelected = false)
{
    /// <summary>The tick after the note's last.</summary>
    public long End => Start + Length;
}

/// <summary>What a pointer on the piano roll is over.</summary>
public enum PianoRollHitZone
{
    /// <summary>Nothing: an empty cell.</summary>
    None,

    /// <summary>A note's body (move it).</summary>
    Body,

    /// <summary>A note's start edge (resize its start).</summary>
    StartEdge,

    /// <summary>A note's end edge (resize its end).</summary>
    EndEdge,
}

/// <summary>A hit on the piano roll: the note's index in the list (−1 for none) and the zone.</summary>
public readonly record struct PianoRollHit(int Index, PianoRollHitZone Zone);

/// <summary>
/// The piano roll's mapping between ticks and keys and its pixels. Time runs left to right from <see cref="StartTick"/>
/// to <see cref="EndTick"/>; keys run bottom to top, key <c>k</c> filling the band [k, k + 1) of the key axis, which shows
/// <see cref="LowKey"/> at the bottom edge and <see cref="HighKey"/> at the top (fractions allowed while scrolling).
/// </summary>
public readonly record struct PianoRollViewport(double StartTick, double EndTick, double LowKey, double HighKey, double Width, double Height)
{
    private double TickSpan => Math.Max(1e-9, EndTick - StartTick);
    private double KeySpan => Math.Max(1e-9, HighKey - LowKey);

    /// <summary>Pixels per tick.</summary>
    public double PixelsPerTick => Width / TickSpan;

    /// <summary>The height of one key's row, in pixels.</summary>
    public double RowHeight => Height / KeySpan;

    public double XOf(double tick) => (tick - StartTick) / TickSpan * Width;
    public double TickAt(double x) => StartTick + x / Math.Max(1e-9, Width) * TickSpan;

    /// <summary>The y of a point on the key axis (the bottom edge of key <c>k</c>'s row is <c>YOf(k)</c>).</summary>
    public double YOf(double keyCoordinate) => (HighKey - keyCoordinate) / KeySpan * Height;

    /// <summary>The key axis at <paramref name="y"/> (fractional).</summary>
    public double KeyCoordinateAt(double y) => HighKey - y / Math.Max(1e-9, Height) * KeySpan;

    /// <summary>The key whose row holds <paramref name="y"/>, clamped to 0 … 127.</summary>
    public int KeyAt(double y) => Math.Clamp((int)Math.Floor(KeyCoordinateAt(y)), 0, 127);

    /// <summary>The rectangle of a note, as (x, y, width, height); never narrower than one pixel.</summary>
    public (double X, double Y, double Width, double Height) RectOf(long start, long length, int key)
    {
        double x0 = XOf(start), x1 = XOf(start + length);
        double y0 = YOf(key + 1), y1 = YOf(key);
        return (x0, y0, Math.Max(1, x1 - x0), y1 - y0);
    }

    /// <summary>
    /// The topmost note (the last in the list) under (<paramref name="x"/>, <paramref name="y"/>), and whether the
    /// pointer is on its body or within <paramref name="edgeReach"/> pixels of an edge (never more than a third of its width).
    /// </summary>
    public PianoRollHit HitTest(IReadOnlyList<PianoRollNote> notes, double x, double y, double edgeReach = 6)
    {
        int key = (int)Math.Floor(KeyCoordinateAt(y));
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            var n = notes[i];
            if (n.Key != key) continue;
            var (nx, _, nw, _) = RectOf(n.Start, n.Length, n.Key);
            if (x < nx || x > nx + nw) continue;
            double reach = Math.Min(edgeReach, nw / 3);
            if (x <= nx + reach) return new PianoRollHit(i, PianoRollHitZone.StartEdge);
            if (x >= nx + nw - reach) return new PianoRollHit(i, PianoRollHitZone.EndEdge);
            return new PianoRollHit(i, PianoRollHitZone.Body);
        }
        return new PianoRollHit(-1, PianoRollHitZone.None);
    }

    /// <summary>The ids of the notes that overlap the rectangle between two points (a marquee).</summary>
    public IReadOnlyList<int> NotesIn(IReadOnlyList<PianoRollNote> notes, double x0, double y0, double x1, double y1)
    {
        double t0 = TickAt(Math.Min(x0, x1)), t1 = TickAt(Math.Max(x0, x1));
        double k0 = KeyCoordinateAt(Math.Max(y0, y1)), k1 = KeyCoordinateAt(Math.Min(y0, y1));
        var ids = new List<int>();
        foreach (var n in notes)
        {
            if (n.End > t0 && n.Start < t1 && n.Key + 1 > k0 && n.Key < k1) ids.Add(n.Id);
        }
        return ids;
    }
}
