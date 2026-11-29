using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// Pan pot: a small <see cref="KnobStyle.Marconi"/> console knob from hard left (−1) through centre (0) to hard right (+1),
/// with a centre detent and L, C and R printed on the panel. It publishes the requested position in <see cref="RotaryKnob.Value"/>;
/// the host applies its pan law (for example −3 dB constant power for a mono source, or balance for a stereo one).
/// Double-click returns it to centre.
/// </summary>
public class PanKnob : RotaryKnob
{
    private static readonly IReadOnlyList<string> PanLabels = new[] { "L", "C", "R" };

    static PanKnob()
    {
        MinimumProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(-1.0));
        MaximumProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(1.0));
        DefaultValueProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(0.0));
        DetentProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(0.0));
        StepProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(0.01));
        KnobStyleProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(KnobStyle.Marconi));
        KnobColorProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(Color.FromRgb(0x8A, 0x90, 0x96)));
        ShowValueArcProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(false));
        ScaleLabelsProperty.OverrideMetadata(typeof(PanKnob), new FrameworkPropertyMetadata(PanLabels));
    }

    /// <summary>Formats a pan position for readouts: "C" at centre, otherwise "L35" or "R100" (percent of full pan).</summary>
    public static string FormatPosition(double pan)
    {
        if (double.IsNaN(pan)) return "";
        int percent = (int)Math.Round(Math.Abs(Math.Clamp(pan, -1, 1)) * 100, MidpointRounding.AwayFromZero);
        if (percent == 0) return "C";
        return (pan < 0 ? "L" : "R") + percent.ToString(CultureInfo.InvariantCulture);
    }
}
