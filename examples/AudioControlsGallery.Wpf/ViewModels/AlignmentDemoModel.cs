using AudioCentric.Controls.Plotting;

namespace AudioControlsGallery.ViewModels;

/// <summary>
/// Plays the host for the gallery's alignment section: a reference take of four sung words, a second take sung a little
/// early or late word by word, and the second take as an aligner would leave it, with the anchors as markers, the
/// sibilants, flagged and stretched pieces as spans, a de-esser's gain reduction as a curve, and the links between the
/// original and the aligned take. Dragging a marker moves it (a host would refit); a click on a link or a span's bar
/// moves the playhead there.
/// </summary>
public sealed class AlignmentDemoModel : ObservableObject
{
    private const int Rate = 48000;
    private const int Length = 2 * Rate;
    private static readonly (double At, double F0, double Formant, bool Hiss)[] Words =
        { (0.12, 220, 700, false), (0.55, 247, 500, true), (1.02, 196, 900, false), (1.45, 233, 600, true) };
    private static readonly double[] Moves = { 0.025, -0.018, 0.040, 0.012 };   // how early (−) or late the second take sings

    private double _start, _end = Length, _playhead = double.NaN;
    private IReadOnlyList<WaveformMarker> _markers;
    private IReadOnlyList<WaveformMarker>? _markersAtStart;
    private int _selected = -1;

    public AlignmentDemoModel()
    {
        Reference = new InMemoryWaveformSource(Rate, Sing(new double[Words.Length]));
        Original = new InMemoryWaveformSource(Rate, Sing(Moves));
        Aligned = new InMemoryWaveformSource(Rate, Sing(new[] { 0.0, 0.0, 0.004, 0.0 }));   // the third word not quite followed

        var links = new List<AlignmentLink>();
        var segments = new List<AlignmentLinkSegment>();
        var markers = new List<WaveformMarker>();
        double cut = 0;
        for (int w = 0; w < Words.Length; w++)
        {
            double source = (Words[w].At + Moves[w]) * Rate, target = Words[w].At * Rate;
            links.Add(new AlignmentLink(source, target, w == 2 ? 0.45 : 0.92, AlignmentLinkKind.Onset));
            links.Add(new AlignmentLink(source + 0.15 * Rate, target + 0.15 * Rate, w == 2 ? 0.35 : 0.8));
            markers.Add(new WaveformMarker(target, WaveformMarkerKind.Onset, w == 2 ? 0.45 : 0.92, $"W{w + 1}"));
            markers.Add(new WaveformMarker(target + 0.15 * Rate, WaveformMarkerKind.Anchor, 0.8));
            if (Words[w].Hiss)
            {
                links.Add(new AlignmentLink(source + 0.30 * Rate, target + 0.30 * Rate, 0.85, AlignmentLinkKind.Landmark));
                markers.Add(new WaveformMarker(target + 0.30 * Rate, WaveformMarkerKind.Landmark, 0.85));
            }
            double end = w + 1 < Words.Length ? (Words[w].At + 0.38) * Rate : Length;
            segments.Add(new AlignmentLinkSegment(cut + Moves[w] * Rate, end + Moves[w] * Rate, cut, end, IsFlagged: w == 2, IsStretched: w == 3));
            if (w + 1 < Words.Length) markers.Add(new WaveformMarker(end, WaveformMarkerKind.Boundary));
            cut = end;
        }
        markers.Add(new WaveformMarker(Words[2].At * Rate + 0.08 * Rate, WaveformMarkerKind.Warning, 1, "CHECK"));
        Links = links;
        Segments = segments;
        _markers = markers;
        Spans = new[]
        {
            new WaveformSpan((Words[1].At + 0.30) * Rate, (Words[1].At + 0.38) * Rate, WaveformSpanKind.Sibilance, "S"),
            new WaveformSpan(Words[2].At * Rate, (Words[2].At + 0.38) * Rate, WaveformSpanKind.Flagged, "LOW CONFIDENCE"),
            new WaveformSpan(Words[3].At * Rate, (Words[3].At + 0.30) * Rate, WaveformSpanKind.Stretched, "×1.04"),
            new WaveformSpan((Words[3].At + 0.30) * Rate, (Words[3].At + 0.38) * Rate, WaveformSpanKind.Sibilance, "S"),
        };
        // A de-esser's gain reduction (dB, every millisecond) over the two sibilants.
        var reduction = new float[Length / 48];
        foreach (var w in Words.Where(w => w.Hiss))
        {
            for (int i = (int)((w.At + 0.30) * 1000); i < (int)((w.At + 0.38) * 1000); i++)
            {
                double t = (i - (w.At + 0.30) * 1000) / 80.0;
                reduction[i] = (float)(-7.5 * Math.Sin(Math.PI * t));
            }
        }
        Curves = new[] { new WaveformCurve(0, 48, reduction, -12, 0, WaveformCurveKind.GainReduction, "GR 0…−12 dB") };
        MarkerCommand = new RelayCommand(p => MoveMarker((WaveformMarkerRequest)p!));
        LinkCommand = new RelayCommand(p =>
        {
            var request = (AlignmentLinkRequest)p!;
            Playhead = request.AtTarget ? Links[request.Index].Target : Links[request.Index].Source;
        });
        SpanCommand = new RelayCommand(p => Playhead = Spans[((WaveformSpanRequest)p!).Index].Start);
    }

    public IWaveformSource Reference { get; }
    public IWaveformSource Original { get; }
    public IWaveformSource Aligned { get; }
    public IReadOnlyList<AlignmentLink> Links { get; }
    public IReadOnlyList<AlignmentLinkSegment> Segments { get; }
    public IReadOnlyList<WaveformSpan> Spans { get; }
    public IReadOnlyList<WaveformCurve> Curves { get; }
    public IReadOnlyList<WaveformMarker> Markers { get => _markers; private set => Set(ref _markers, value); }
    public RelayCommand MarkerCommand { get; }

    /// <summary>The marker last clicked or dragged (drawn with a handle), −1 = none.</summary>
    public int SelectedMarker { get => _selected; private set => Set(ref _selected, value); }
    public RelayCommand LinkCommand { get; }
    public RelayCommand SpanCommand { get; }

    /// <summary>The view shared by the three lanes and the link strip.</summary>
    public double ViewStart { get => _start; set => Set(ref _start, value); }
    public double ViewEnd { get => _end; set => Set(ref _end, value); }
    public double Playhead { get => _playhead; set => Set(ref _playhead, value); }

    private void MoveMarker(WaveformMarkerRequest request)
    {
        if (request.Phase == WaveformMovePhase.Started)
        {
            _markersAtStart = Markers;
            Playhead = request.Position;
            SelectedMarker = request.Index;
            return;
        }
        if (_markersAtStart is null) return;
        var moved = _markersAtStart.ToArray();
        moved[request.Index] = moved[request.Index] with
        {
            Position = request.Position,
            Kind = request.Phase == WaveformMovePhase.Completed && request.Position != _markersAtStart[request.Index].Position
                ? WaveformMarkerKind.Locked : moved[request.Index].Kind,
        };
        Markers = request.Phase == WaveformMovePhase.Cancelled ? _markersAtStart : moved;
        if (request.Phase != WaveformMovePhase.Moving) _markersAtStart = null;
    }

    // Four sung words (harmonics under a formant, with a breathy sibilant after two of them), each moved by its amount.
    private static float[] Sing(double[] moves)
    {
        var x = new float[Length];
        var noise = new Random(7);
        for (int w = 0; w < Words.Length; w++)
        {
            var (at, f0, formant, hiss) = Words[w];
            int start = (int)((at + moves[w]) * Rate), length = (int)(0.3 * Rate);
            for (int n = 0; n < length && start + n < Length; n++)
            {
                double t = n / (double)Rate;
                double envelope = Math.Min(1, t / 0.02) * Math.Min(1, (length - n) / (double)Rate / 0.05);
                double v = 0;
                for (int h = 1; h * f0 < 5000; h++) v += Math.Sin(2 * Math.PI * h * f0 * t) / (1 + Math.Pow((h * f0 - formant) / 180, 2));
                x[start + n] += (float)(0.18 * envelope * v);
            }
            if (!hiss) continue;
            for (int n = (int)(0.30 * Rate); n < (int)(0.38 * Rate) && start + n < Length; n++)
            {
                double t = (n - 0.30 * Rate) / (0.08 * Rate);
                x[start + n] += (float)(0.25 * Math.Sin(Math.PI * t) * (noise.NextDouble() * 2 - 1));
            }
        }
        return x;
    }
}
