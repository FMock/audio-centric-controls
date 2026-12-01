namespace AudioCentric.Controls.Plotting;

/// <summary>Colours of a spectrogram, from silence to the top of the range.</summary>
public enum SpectrogramPalette
{
    /// <summary>A green cathode-ray phosphor: black, deep green, bright green, then nearly white.</summary>
    Phosphor,

    /// <summary>Heated metal: black, deep red, amber, then pale yellow.</summary>
    Ember,
}

/// <summary>Maps levels to spectrogram colours. Brightness always rises with level, so the picture also reads in grey.</summary>
public static class SpectrogramColors
{
    private static readonly (double At, byte R, byte G, byte B)[] PhosphorStops =
    {
        (0.00, 0x02, 0x06, 0x03), (0.30, 0x06, 0x30, 0x12), (0.60, 0x1C, 0x96, 0x2E), (0.82, 0x7C, 0xFF, 0x5A), (1.00, 0xF6, 0xFF, 0xD8),
    };

    private static readonly (double At, byte R, byte G, byte B)[] EmberStops =
    {
        (0.00, 0x05, 0x03, 0x02), (0.30, 0x4A, 0x0E, 0x06), (0.60, 0xC4, 0x46, 0x10), (0.82, 0xFF, 0xB0, 0x2E), (1.00, 0xFF, 0xF6, 0xD0),
    };

    /// <summary>The colour at <paramref name="t"/> (0 … 1, clamped; NaN counts as 0) as 0xFFRRGGBB.</summary>
    public static uint At(SpectrogramPalette palette, double t)
    {
        var stops = palette == SpectrogramPalette.Ember ? EmberStops : PhosphorStops;
        t = double.IsNaN(t) ? 0 : Math.Clamp(t, 0, 1);
        int i = 1;
        while (i < stops.Length - 1 && t > stops[i].At) i++;
        var (a, b) = (stops[i - 1], stops[i]);
        double u = (t - a.At) / (b.At - a.At);
        uint Mix(byte x, byte y) => (uint)Math.Round(x + (y - x) * u);
        return 0xFF000000u | (Mix(a.R, b.R) << 16) | (Mix(a.G, b.G) << 8) | Mix(a.B, b.B);
    }

    /// <summary>A lookup table of <paramref name="count"/> colours from silence to the top.</summary>
    public static uint[] Table(SpectrogramPalette palette, int count = 256)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 2);
        return Enumerable.Range(0, count).Select(i => At(palette, (double)i / (count - 1))).ToArray();
    }
}

/// <summary>
/// The geometry of a goniometer (stereo vectorscope): the left/right plane turned by 45°, so a mono signal draws a
/// vertical line, a signal in antiphase a horizontal one, left alone leans to the upper left and right alone to the
/// upper right.
/// </summary>
public static class GoniometerMath
{
    /// <summary>
    /// Position of one sample pair: X = (R − L)/√2 (positive to the right), Y = (L + R)/√2 (positive upwards). The length
    /// is kept, so a full-scale sample in one channel lies on the unit circle, and one in both at √2.
    /// </summary>
    public static (double X, double Y) Map(double left, double right) => ((right - left) / Math.Sqrt(2), (left + right) / Math.Sqrt(2));
}
