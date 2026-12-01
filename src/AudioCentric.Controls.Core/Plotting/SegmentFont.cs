namespace AudioCentric.Controls.Plotting;

/// <summary>
/// The segments of a 14-segment ("starburst") character cell, as on alphanumeric fluorescent displays of the late
/// 1970s and 1980s.
/// </summary>
[Flags]
public enum Segments
{
    None = 0,
    Top = 1 << 0,
    UpperRight = 1 << 1,
    LowerRight = 1 << 2,
    Bottom = 1 << 3,
    LowerLeft = 1 << 4,
    UpperLeft = 1 << 5,
    MiddleLeft = 1 << 6,
    MiddleRight = 1 << 7,
    DiagonalUpperLeft = 1 << 8,
    VerticalUpper = 1 << 9,
    DiagonalUpperRight = 1 << 10,
    DiagonalLowerLeft = 1 << 11,
    VerticalLower = 1 << 12,
    DiagonalLowerRight = 1 << 13,
    All = (1 << 14) - 1,
}

/// <summary>One cell of a segment display: its lit segments, and the point that belongs to it.</summary>
/// <param name="Lit">Lit segments.</param>
/// <param name="Point">The decimal point at the cell's lower right is lit.</param>
public readonly record struct SegmentCell(Segments Lit, bool Point);

/// <summary>
/// The 14-segment character set: digits, letters (shown as capitals) and the signs measurements need
/// (− + . / % # * = _ °). Any other character shows a blank cell. A full stop takes no cell of its own: it lights the
/// point of the cell before it.
/// </summary>
public static class SegmentFont
{
    private const Segments Mid = Segments.MiddleLeft | Segments.MiddleRight;
    private const Segments Left = Segments.UpperLeft | Segments.LowerLeft;
    private const Segments Right = Segments.UpperRight | Segments.LowerRight;
    private const Segments Vertical = Segments.VerticalUpper | Segments.VerticalLower;
    private const Segments Box = Segments.Top | Segments.Bottom | Left | Right;

    /// <summary>The lit segments for a character.</summary>
    public static Segments For(char c) => char.ToUpperInvariant(c) switch
    {
        '0' or 'O' => Box,
        '1' => Right,
        '2' => Segments.Top | Segments.UpperRight | Mid | Segments.LowerLeft | Segments.Bottom,
        '3' => Segments.Top | Right | Mid | Segments.Bottom,
        '4' => Segments.UpperLeft | Mid | Right,
        '5' or 'S' => Segments.Top | Segments.UpperLeft | Mid | Segments.LowerRight | Segments.Bottom,
        '6' => Segments.Top | Left | Mid | Segments.LowerRight | Segments.Bottom,
        '7' => Segments.Top | Right,
        '8' => Box | Mid,
        '9' => Segments.Top | Segments.UpperLeft | Mid | Right | Segments.Bottom,
        'A' => Segments.Top | Left | Right | Mid,
        'B' => Segments.Top | Right | Segments.Bottom | Segments.MiddleRight | Vertical,
        'C' => Segments.Top | Left | Segments.Bottom,
        'D' => Segments.Top | Right | Segments.Bottom | Vertical,
        'E' => Segments.Top | Left | Segments.Bottom | Mid,
        'F' => Segments.Top | Left | Mid,
        'G' => Segments.Top | Left | Segments.Bottom | Segments.LowerRight | Segments.MiddleRight,
        'H' => Left | Right | Mid,
        'I' => Segments.Top | Segments.Bottom | Vertical,
        'J' => Right | Segments.Bottom | Segments.LowerLeft,
        'K' => Left | Segments.MiddleLeft | Segments.DiagonalUpperRight | Segments.DiagonalLowerRight,
        'L' => Left | Segments.Bottom,
        'M' => Left | Right | Segments.DiagonalUpperLeft | Segments.DiagonalUpperRight,
        'N' => Left | Right | Segments.DiagonalUpperLeft | Segments.DiagonalLowerRight,
        'P' => Segments.Top | Left | Segments.UpperRight | Mid,
        'Q' => Box | Segments.DiagonalLowerRight,
        'R' => Segments.Top | Left | Segments.UpperRight | Mid | Segments.DiagonalLowerRight,
        'T' => Segments.Top | Vertical,
        'U' => Left | Right | Segments.Bottom,
        'V' => Left | Segments.DiagonalLowerLeft | Segments.DiagonalUpperRight,
        'W' => Left | Right | Segments.DiagonalLowerLeft | Segments.DiagonalLowerRight,
        'X' => Segments.DiagonalUpperLeft | Segments.DiagonalUpperRight | Segments.DiagonalLowerLeft | Segments.DiagonalLowerRight,
        'Y' => Segments.DiagonalUpperLeft | Segments.DiagonalUpperRight | Segments.VerticalLower,
        'Z' => Segments.Top | Segments.DiagonalUpperRight | Segments.DiagonalLowerLeft | Segments.Bottom,
        '-' or '−' or '–' => Mid,
        '+' => Mid | Vertical,
        '/' => Segments.DiagonalUpperRight | Segments.DiagonalLowerLeft,
        '%' => Segments.UpperLeft | Segments.LowerRight | Segments.DiagonalUpperRight | Segments.DiagonalLowerLeft,
        '#' => Vertical | Right | Mid | Segments.Bottom,
        '*' => Segments.All & ~Box,
        '=' => Mid | Segments.Bottom,
        '_' => Segments.Bottom,
        '°' => Segments.Top | Segments.UpperLeft | Segments.UpperRight | Mid,
        _ => Segments.None,
    };

    /// <summary>
    /// Lays <paramref name="text"/> out in cells. With <paramref name="cells"/> above 0 the result has exactly that many:
    /// short text is padded with blanks (on the left when <paramref name="alignRight"/>), and long text loses its end.
    /// </summary>
    public static IReadOnlyList<SegmentCell> Layout(string? text, int cells = 0, bool alignRight = true)
    {
        var result = new List<SegmentCell>();
        foreach (char c in text ?? "")
        {
            if (c == '.' && result.Count > 0 && !result[^1].Point) result[^1] = result[^1] with { Point = true };
            else if (c == '.') result.Add(new SegmentCell(Segments.None, true));
            else result.Add(new SegmentCell(For(c), false));
        }
        if (cells <= 0) return result;
        if (result.Count > cells) result.RemoveRange(cells, result.Count - cells);
        var blanks = Enumerable.Repeat(new SegmentCell(Segments.None, false), cells - result.Count);
        if (alignRight) result.InsertRange(0, blanks);
        else result.AddRange(blanks);
        return result;
    }
}
