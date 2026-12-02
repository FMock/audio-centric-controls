using System.ComponentModel;
using System.Globalization;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>A calibration mark printed round a <see cref="RotaryKnob"/>: a major tick at <paramref name="Value"/>, with its numeral.</summary>
/// <param name="Value">Where the mark is, in the knob's units (placed through its <see cref="RotaryKnob.Mapping"/>).</param>
/// <param name="Label">What is printed, e.g. "0", "+5" or "∞"; empty for a tick without a numeral.</param>
public sealed record KnobScaleMark(double Value, string Label);

/// <summary>
/// Lets XAML write scale marks as one attribute: comma-separated values, each optionally followed by <c>=label</c>; a value
/// alone is printed as written. <c>ScaleMarks="-60=∞,-20,-10,-5,0,+5,+12"</c>.
/// </summary>
public sealed class KnobScaleMarksConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
        value is string s ? Parse(s) : base.ConvertFrom(context, culture, value);

    /// <summary>Parses the attribute form. A minus sign may be written as − (U+2212).</summary>
    /// <exception cref="FormatException">An entry's value is not a number.</exception>
    public static IReadOnlyList<KnobScaleMark> Parse(string text) => text
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(entry =>
        {
            int eq = entry.IndexOf('=');
            string number = (eq < 0 ? entry : entry[..eq]).Trim();
            string label = eq < 0 ? number : entry[(eq + 1)..].Trim();
            if (!double.TryParse(number.Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                throw new FormatException($"'{number}' is not a number (scale mark \"{entry}\").");
            return new KnobScaleMark(v, label);
        })
        .ToArray();
}
