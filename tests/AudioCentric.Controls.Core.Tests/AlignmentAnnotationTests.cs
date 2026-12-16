using AudioCentric.Controls.Plotting;

namespace AudioCentric.Controls.Core.Tests;

public class AlignmentAnnotationTests
{
    [Fact]
    public void SpansAndMarkersAreFoundTopmostAndNearest()
    {
        var spans = new[] { new WaveformSpan(0, 100, WaveformSpanKind.Sibilance), new WaveformSpan(50, 150, WaveformSpanKind.Flagged) };
        Assert.Equal(0, WaveformAnnotations.SpanAt(spans, 10));
        Assert.Equal(1, WaveformAnnotations.SpanAt(spans, 60));     // overlap: the later is on top
        Assert.Equal(-1, WaveformAnnotations.SpanAt(spans, 150));   // the end is exclusive
        Assert.Equal(-1, WaveformAnnotations.SpanAt(null, 10));

        var markers = new[] { new WaveformMarker(100), new WaveformMarker(110), new WaveformMarker(400) };
        Assert.Equal(0, WaveformAnnotations.MarkerNear(markers, 102, 10));
        Assert.Equal(1, WaveformAnnotations.MarkerNear(markers, 105, 10));   // a tie goes to the later
        Assert.Equal(2, WaveformAnnotations.MarkerNear(markers, 395, 10));
        Assert.Equal(-1, WaveformAnnotations.MarkerNear(markers, 250, 10));
        Assert.Equal(-1, WaveformAnnotations.MarkerNear(null, 100, 10));

        // A boundary only shows where pieces meet: it is passed over when grabbing, so the anchor behind it is reached.
        var mixed = new[] { new WaveformMarker(100), new WaveformMarker(104, WaveformMarkerKind.Boundary) };
        Assert.Equal(1, WaveformAnnotations.MarkerNear(mixed, 104, 10));
        Assert.Equal(0, WaveformAnnotations.MarkerNear(mixed, 104, 10, grabbableOnly: true));
        Assert.Equal(-1, WaveformAnnotations.MarkerNear([new WaveformMarker(104, WaveformMarkerKind.Boundary)], 104, 10, grabbableOnly: true));
    }

    [Fact]
    public void ACurveHoldsEachValueOverItsStepAndKeepsPeaksWhenReduced()
    {
        // A gain reduction every 10 samples from sample 1000: 0, −2, −9, NaN, −1.
        var curve = new WaveformCurve(1000, 10, new[] { 0f, -2f, -9f, float.NaN, -1f }, -12, 0);
        Assert.Equal(0.0, curve.Baseline);
        Assert.Equal(1050.0, curve.End);
        Assert.True(double.IsNaN(curve.ValueAt(999)));
        Assert.Equal(-2.0, curve.ValueAt(1015));
        Assert.True(double.IsNaN(curve.ValueAt(1035)));
        Assert.True(double.IsNaN(curve.ValueAt(1050)));
        // A column covering several values shows the one furthest from the baseline: the deepest reduction.
        Assert.Equal(-9.0, curve.Extreme(990, 1060));
        Assert.Equal(-2.0, curve.Extreme(1010, 1020));
        Assert.True(double.IsNaN(curve.Extreme(1030, 1040)));
        Assert.True(double.IsNaN(curve.Extreme(0, 500)));
        Assert.Equal(0.0, curve.Fraction(0));
        Assert.Equal(1.0, curve.Fraction(-12));
        Assert.Equal(0.5, curve.Fraction(-6));
        Assert.Equal(1.0, curve.Fraction(-30));   // clamped

        // A level is filled from the bottom, so its extreme is the highest value.
        var level = curve with { Kind = WaveformCurveKind.Level };
        Assert.Equal(-12.0, level.Baseline);
        Assert.Equal(0.0, level.Extreme(990, 1060));
    }

    [Fact]
    public void ConfidenceRunsFromRedThroughAmberToGreen()
    {
        static (int R, int G, int B) Rgb(uint c) => ((int)(c >> 16) & 0xFF, (int)(c >> 8) & 0xFF, (int)c & 0xFF);
        var low = Rgb(AlignmentLinkMath.ConfidenceColor(0.1));
        var mid = Rgb(AlignmentLinkMath.ConfidenceColor(0.6));
        var high = Rgb(AlignmentLinkMath.ConfidenceColor(0.95));
        Assert.True(low.R > low.G * 2);
        Assert.True(mid.R > 0xC0 && mid.G > 0xB0);
        Assert.True(high.G > high.R * 2);
        Assert.Equal(AlignmentLinkMath.ConfidenceColor(0), AlignmentLinkMath.ConfidenceColor(double.NaN));
        Assert.Equal(AlignmentLinkMath.ConfidenceColor(1), AlignmentLinkMath.ConfidenceColor(7));
        Assert.Equal(0xFFu, AlignmentLinkMath.ConfidenceColor(0.5) >> 24);
    }

    [Fact]
    public void ALinkIsHitAlongItsSlantedLine()
    {
        // View 0 … 1000 samples over 100 DIPs: a link from 200 (x 20) on top to 600 (x 60) at the bottom.
        var links = new[] { new AlignmentLink(200, 600, 0.9), new AlignmentLink(800, 800, 0.9) };
        Assert.Equal(0, AlignmentLinkMath.HitTest(links, 0, 1000, 100, 20, 0, 3));
        Assert.Equal(0, AlignmentLinkMath.HitTest(links, 0, 1000, 100, 40, 0.5, 3));   // half way down, half way across
        Assert.Equal(0, AlignmentLinkMath.HitTest(links, 0, 1000, 100, 60, 1, 3));
        Assert.Equal(-1, AlignmentLinkMath.HitTest(links, 0, 1000, 100, 20, 1, 3));    // the top's x at the bottom misses
        Assert.Equal(1, AlignmentLinkMath.HitTest(links, 0, 1000, 100, 81, 0.3, 3));
        Assert.Equal(-1, AlignmentLinkMath.HitTest(null, 0, 1000, 100, 20, 0, 3));
        Assert.True(AlignmentLinkMath.IsVisible(900, 1100, 0, 1000));
        Assert.False(AlignmentLinkMath.IsVisible(1100, 1200, 0, 1000));
        Assert.Equal(0.0, AlignmentLinkMath.XOf(5, 10, 10, 100));   // an empty view
    }
}
