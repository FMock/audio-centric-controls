using System.Windows.Media;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// Engraved line icons for <see cref="IlluminatedToggle.Glyph"/>, drawn in a 24 × 24 design box and stroked
/// (not filled) like the silk-screened legends on a console panel. Any other geometry in the same box works too.
/// </summary>
public static class ConsoleGlyphs
{
    /// <summary>The design box every glyph is drawn in (24 × 24, origin at the top left).</summary>
    public const double DesignSize = 24;

    /// <summary>Load / import: an arrow coming down into an open tray.</summary>
    public static Geometry Load { get; } = Make("M12,3 L12,14 M7.5,9.5 L12,14 L16.5,9.5 M4,14 L4,20 L20,20 L20,14");

    /// <summary>Export / bounce: an arrow rising out of an open tray.</summary>
    public static Geometry Export { get; } = Make("M12,14 L12,3 M7.5,7.5 L12,3 L16.5,7.5 M4,14 L4,20 L20,20 L20,14");

    /// <summary>
    /// Tape (mix down, record to tape): a tape cassette with its two hubs, the window between them and the head
    /// opening along the bottom edge.
    /// </summary>
    public static Geometry Tape { get; } = Make(
        "M3.5,5 L20.5,5 Q22,5 22,6.5 L22,17.5 Q22,19 20.5,19 L3.5,19 Q2,19 2,17.5 L2,6.5 Q2,5 3.5,5 Z " +
        "M5.5,11 A2.5,2.5 0 1 1 10.5,11 A2.5,2.5 0 1 1 5.5,11 Z M13.5,11 A2.5,2.5 0 1 1 18.5,11 A2.5,2.5 0 1 1 13.5,11 Z " +
        "M10.5,9.5 L13.5,9.5 M10.5,12.5 L13.5,12.5 M6.5,19 L8,15.5 L16,15.5 L17.5,19");

    /// <summary>
    /// An open hand (the move tool: grab audio and drag it): four fingers, the thumb out to the left, the heel of the palm
    /// below.
    /// </summary>
    public static Geometry Hand { get; } = Make(
        "M8,13 L8,6 Q8,4.6 9.25,4.6 Q10.5,4.6 10.5,6 L10.5,11.5 M10.5,11 L10.5,4 Q10.5,2.6 11.75,2.6 Q13,2.6 13,4 L13,11 " +
        "M13,11 L13,4.8 Q13,3.4 14.25,3.4 Q15.5,3.4 15.5,4.8 L15.5,11.5 M15.5,11.5 L15.5,7 Q15.5,5.6 16.75,5.6 Q18,5.6 18,7 " +
        "L18,15 Q18,21.4 12.5,21.4 Q9.2,21.4 7.6,18.6 L4.6,13.4 Q3.9,12 5.1,11.3 Q6.3,10.7 7.1,11.8 L8,13");

    /// <summary>Scissors (cut).</summary>
    public static Geometry Scissors { get; } = Make(
        "M4,7 A2.6,2.6 0 1 1 9.2,7 A2.6,2.6 0 1 1 4,7 Z M4,17 A2.6,2.6 0 1 1 9.2,17 A2.6,2.6 0 1 1 4,17 Z " +
        "M8.6,8.4 L20,16.5 M8.6,15.6 L20,7.5");

    /// <summary>Fade-in: a wedge that opens to the right.</summary>
    public static Geometry FadeIn { get; } = Make("M3,19 L21,5 L21,19 Z M15,10 L15,19");

    /// <summary>Fade-out: a wedge that closes to the right.</summary>
    public static Geometry FadeOut { get; } = Make("M21,19 L3,5 L3,19 Z M9,10 L9,19");

    /// <summary>Crossfade: one curve falling while another rises, over a baseline.</summary>
    public static Geometry Crossfade { get; } = Make("M3,5 C10,5 14,18 21,18 M3,18 C10,18 14,5 21,5 M3,21 L21,21");

    /// <summary>Close (a window or panel): an X.</summary>
    public static Geometry Close { get; } = Make("M6,6 L18,18 M18,6 L6,18");

    /// <summary>
    /// Power / active (IEC 60417 standby symbol): a circle broken at the top with a bar through the gap. On an effect: in
    /// (processing) when lit, out (bypassed) when dark.
    /// </summary>
    public static Geometry Power { get; } = Make("M8.2,6.6 A7,7 0 1 0 15.8,6.6 M12,3 L12,11.5");

    /// <summary>Flatten (reset to flat): arrows pressing a curve down onto a straight line.</summary>
    public static Geometry Flatten { get; } = Make("M3,18 L21,18 M7,4 L7,13 M4.5,10.5 L7,13 L9.5,10.5 M17,4 L17,13 M14.5,10.5 L17,13 L19.5,10.5");

    /// <summary>Pointer (the select tool): an arrow head with its tail.</summary>
    public static Geometry Pointer { get; } = Make("M6,3 L6,19 L10,15 L13,21 L15.5,20 L12.5,14 L18,14 Z");

    /// <summary>Pencil (the draw tool): a pencil laid at an angle, its point at the lower left.</summary>
    public static Geometry Pencil { get; } = Make("M4,20 L5,15 L16,4 L20,8 L9,19 Z M5,15 L9,19 M14,6 L18,10");

    /// <summary>Eraser (the erase tool): a block eraser tilted on a line.</summary>
    public static Geometry Eraser { get; } = Make("M9,19 L3.5,13.5 L13,4 L20.5,11.5 L12.5,19.5 M8,9 L15,16 M9,19 L21,19");

    /// <summary>Glue (join): two blocks pushed together by arrows from either side.</summary>
    public static Geometry Glue { get; } = Make("M3,12 L8,12 M6,9.5 L8.5,12 L6,14.5 M21,12 L16,12 M18,9.5 L15.5,12 L18,14.5 M10,7 L10,17 L14,17 L14,7 Z");

    /// <summary>Trash (clear or delete): a waste bin with its lid and handle, two ribs on its side.</summary>
    public static Geometry Trash { get; } = Make("M4,6 L20,6 M9.5,6 L9.5,3.5 L14.5,3.5 L14.5,6 M6,6 L7.2,21 L16.8,21 L18,6 M10,9.5 L10.3,17.5 M14,9.5 L13.7,17.5");

    /// <summary>Full screen: four corners with arrows pointing out (show a display as large as the screen allows).</summary>
    public static Geometry FullScreen { get; } = Make("M3,9 L3,3 L9,3 M3,3 L9.5,9.5 M15,3 L21,3 L21,9 M21,3 L14.5,9.5 M21,15 L21,21 L15,21 M21,21 L14.5,14.5 M9,21 L3,21 L3,15 M3,21 L9.5,14.5");

    /// <summary>The trim tool: a clip's two edges as brackets, with a double arrow between them (0.20.0).</summary>
    public static Geometry Trim { get; } = Make("M9,4 L4,4 L4,20 L9,20 M15,4 L20,4 L20,20 L15,20 M8,12 L16,12 M10.5,9.5 L8,12 L10.5,14.5 M13.5,9.5 L16,12 L13.5,14.5");

    /// <summary>A folder (open a location).</summary>
    public static Geometry Folder { get; } = Make("M3,6 L9,6 L11,8 L21,8 L21,19 L3,19 Z");

    private static Geometry Make(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }
}
