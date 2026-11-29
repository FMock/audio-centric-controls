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

    /// <summary>A folder (open a location).</summary>
    public static Geometry Folder { get; } = Make("M3,6 L9,6 L11,8 L21,8 L21,19 L3,19 Z");

    private static Geometry Make(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }
}
