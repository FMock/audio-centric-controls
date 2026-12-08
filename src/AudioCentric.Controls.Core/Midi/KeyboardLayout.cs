namespace AudioCentric.Controls.Midi;

/// <summary>A key of a horizontal keyboard: its MIDI key and rectangle.</summary>
public readonly record struct KeyRect(int Key, bool IsBlack, double X, double Y, double Width, double Height);

/// <summary>Piano keyboard geometry and key names, shared by the keyboard and the piano roll.</summary>
public static class KeyboardLayout
{
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    // A black key's centre, from the edge between its white neighbours, in white-key widths (as on a piano: C# and F# sit
    // a little left, D# and A# a little right).
    private static readonly double[] BlackOffset = [0, -0.10, 0, 0.10, 0, 0, -0.13, 0, 0, 0, 0.13, 0];

    /// <summary>The share of a key's length a black key covers.</summary>
    public const double BlackLength = 0.62;

    /// <summary>True for the five black keys of an octave.</summary>
    public static bool IsBlack(int key) => (0b010101001010 >> (((key % 12) + 12) % 12) & 1) != 0;

    /// <summary>The key's name with its octave, middle C (key 60) in octave <paramref name="middleCOctave"/>: "C4", "F#2".</summary>
    public static string Name(int key, int middleCOctave = 4) => Names[((key % 12) + 12) % 12] + (Math.Floor(key / 12.0) - 5 + middleCOctave);

    /// <summary>
    /// Parses a key name ("C4", "f#2", "Bb-1", case ignored) or a number 0 … 127; false for anything else or outside 0 … 127.
    /// </summary>
    public static bool TryParse(string text, out int key, int middleCOctave = 4)
    {
        key = -1;
        text = text.Trim();
        if (int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int number))
        {
            key = number;
            return number is >= 0 and <= 127;
        }
        if (text.Length < 2) return false;
        int semitone = char.ToUpperInvariant(text[0]) switch { 'C' => 0, 'D' => 2, 'E' => 4, 'F' => 5, 'G' => 7, 'A' => 9, 'B' => 11, _ => -1 };
        if (semitone < 0) return false;
        int i = 1;
        if (text[i] == '#') { semitone++; i++; }
        else if (text[i] is 'b' && i + 1 < text.Length) { semitone--; i++; }
        if (!int.TryParse(text.AsSpan(i), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int octave)) return false;
        key = (octave + 5 - middleCOctave) * 12 + semitone;
        return key is >= 0 and <= 127;
    }

    /// <summary>
    /// The keys <paramref name="low"/> … <paramref name="high"/> of a horizontal keyboard <paramref name="width"/> ×
    /// <paramref name="height"/>: white keys first (equal widths), then the black keys over them. A range that starts or ends
    /// on a black key is widened to the white key beside it.
    /// </summary>
    public static IReadOnlyList<KeyRect> Horizontal(int low, int high, double width, double height)
    {
        low = Math.Clamp(low, 0, 127);
        high = Math.Clamp(high, low, 127);
        if (IsBlack(low) && low > 0) low--;
        if (IsBlack(high) && high < 127) high++;
        int whites = 0;
        for (int k = low; k <= high; k++) if (!IsBlack(k)) whites++;
        double w = width / Math.Max(1, whites);
        var white = new List<KeyRect>();
        var black = new List<KeyRect>();
        int index = 0;
        for (int k = low; k <= high; k++)
        {
            if (!IsBlack(k))
            {
                white.Add(new KeyRect(k, false, index * w, 0, w, height));
                index++;
            }
            else
            {
                double bw = w * 0.6;
                double centre = (index + BlackOffset[k % 12]) * w;   // index * w is the edge after the white key below
                black.Add(new KeyRect(k, true, centre - bw / 2, 0, bw, height * BlackLength));
            }
        }
        white.AddRange(black);
        return white;
    }

    /// <summary>The key of a horizontal layout at a point (black keys first), or −1.</summary>
    public static int KeyAt(IReadOnlyList<KeyRect> keys, double x, double y)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var r in keys)
            {
                if (r.IsBlack == (pass == 0) && x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + r.Height) return r.Key;
            }
        }
        return -1;
    }

    /// <summary>
    /// The key of a vertical keyboard whose rows follow the piano roll (key <c>k</c> fills [k, k + 1) of the key axis) at
    /// a key-axis position and a fraction 0 … 1 across the keyboard from its back (left) edge: a black key's row past the
    /// black key belongs to the white key above or below, by the half it is in.
    /// </summary>
    public static int VerticalKeyAt(double keyCoordinate, double across)
    {
        int key = Math.Clamp((int)Math.Floor(keyCoordinate), 0, 127);
        if (!IsBlack(key) || across < BlackLength) return key;
        return keyCoordinate - key >= 0.5 ? Math.Min(127, key + 1) : Math.Max(0, key - 1);
    }

    /// <summary>
    /// A velocity from where a key was struck, as a fraction 0 … 1 along it from its back to its tip: soft at the back,
    /// loud at the tip (16 … 127).
    /// </summary>
    public static int VelocityAt(double along) => (int)Math.Round(16 + 111 * Math.Clamp(along, 0, 1));
}
