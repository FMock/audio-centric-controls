using System.Windows.Media;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// The tape-transport symbols (IEC 60417 style: a triangle for play, a square for stop, a circle for record,
/// paired triangles for the spooling modes, two arrows round a loop for repeat), as <em>filled</em> shapes in the same 24 × 24 design box as
/// <see cref="ConsoleGlyphs"/>. <see cref="TransportButton"/> draws them; they work anywhere else a glyph is wanted.
/// </summary>
public static class TransportGlyphs
{
    /// <summary>The design box every glyph is drawn in (24 × 24, origin at the top left).</summary>
    public const double DesignSize = ConsoleGlyphs.DesignSize;

    /// <summary>Play: a triangle pointing the way the tape runs.</summary>
    public static Geometry Play { get; } = Make("M7.5,5 L19,12 L7.5,19 Z");

    /// <summary>Stop: a square.</summary>
    public static Geometry Stop { get; } = Make("M6.5,6.5 L17.5,6.5 L17.5,17.5 L6.5,17.5 Z");

    /// <summary>Record: a circle.</summary>
    public static Geometry Record { get; } = Make("M6,12 A6,6 0 1 1 18,12 A6,6 0 1 1 6,12 Z");

    /// <summary>Pause: two bars.</summary>
    public static Geometry Pause { get; } = Make("M6.5,5.5 L10.5,5.5 L10.5,18.5 L6.5,18.5 Z M13.5,5.5 L17.5,5.5 L17.5,18.5 L13.5,18.5 Z");

    /// <summary>Rewind (fast spool back): two triangles pointing left.</summary>
    public static Geometry Rewind { get; } = Make("M12,6 L3,12 L12,18 Z M21,6 L12,12 L21,18 Z");

    /// <summary>Fast forward (fast spool on): two triangles pointing right.</summary>
    public static Geometry FastForward { get; } = Make("M3,6 L12,12 L3,18 Z M12,6 L21,12 L12,18 Z");

    /// <summary>Return to zero (locate to the start): a bar and two triangles pointing at it.</summary>
    public static Geometry ReturnToZero { get; } = Make("M3,6 L5.5,6 L5.5,18 L3,18 Z M13.5,6 L5.5,12 L13.5,18 Z M21.5,6 L13.5,12 L21.5,18 Z");

    /// <summary>
    /// Loop (repeat): two bands round a rounded loop, the upper running right and the lower running left, each ending in
    /// a solid arrowhead, so the eye follows them round.
    /// </summary>
    public static Geometry Loop { get; } = MakeLoop();

    /// <summary>The symbol for <paramref name="function"/>.</summary>
    public static Geometry For(TransportFunction function) => function switch
    {
        TransportFunction.Stop => Stop,
        TransportFunction.Record => Record,
        TransportFunction.Pause => Pause,
        TransportFunction.Rewind => Rewind,
        TransportFunction.FastForward => FastForward,
        TransportFunction.ReturnToZero => ReturnToZero,
        TransportFunction.Loop => Loop,
        _ => Play,
    };

    // The two bands are stroked paths widened into filled outlines (flat ends, 2.6 units thick), joined with the
    // arrowheads in one group, so the glyph fills like the others.
    private static Geometry MakeLoop()
    {
        var pen = new Pen(Brushes.Black, 2.6) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round };
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        group.Children.Add(Geometry.Parse("M4.3,14 L4.3,11 A4,4 0 0 1 8.3,7 L15,7").GetWidenedPathGeometry(pen));
        group.Children.Add(Geometry.Parse("M19.7,10 L19.7,13 A4,4 0 0 1 15.7,17 L9,17").GetWidenedPathGeometry(pen));
        group.Children.Add(Geometry.Parse("M14.5,2.8 L20.5,7 L14.5,11.2 Z"));
        group.Children.Add(Geometry.Parse("M9.5,12.8 L3.5,17 L9.5,21.2 Z"));
        group.Freeze();
        return group;
    }

    private static Geometry Make(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }
}
