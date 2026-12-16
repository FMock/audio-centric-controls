using System.Windows;
using System.Windows.Input;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Controls;
using Xunit;

namespace AudioCentric.Controls.Wpf.Tests;

public class AlignmentControlTests
{
    private static InMemoryWaveformSource Source(int frames = 48000)
    {
        var samples = Enumerable.Range(0, frames).Select(i => 0.5f * MathF.Sin(i * 0.05f) * (i % 9600 < 4800 ? 1f : 0.2f)).ToArray();
        return new InMemoryWaveformSource(48000, samples);
    }

    private sealed class Recorder : ICommand
    {
        public List<object?> Received { get; } = new();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Received.Add(parameter);
    }

    private static WaveformDisplay Annotated() => new()
    {
        Source = Source(),
        VisibleStartSample = 0,
        VisibleEndSample = 48000,
        Spans = new[]
        {
            new WaveformSpan(4000, 9000, WaveformSpanKind.Sibilance, "S"),
            new WaveformSpan(20000, 26000, WaveformSpanKind.Flagged, "LOW CONFIDENCE"),
            new WaveformSpan(30000, 36000, WaveformSpanKind.Stretched, "×1.06"),
        },
        Markers = new[]
        {
            new WaveformMarker(2400, WaveformMarkerKind.Onset, 0.9),
            new WaveformMarker(12000, WaveformMarkerKind.Anchor, 0.4),
            new WaveformMarker(19200, WaveformMarkerKind.Boundary),
            new WaveformMarker(24000, WaveformMarkerKind.Warning, 1, "CHECK"),
            new WaveformMarker(4000, WaveformMarkerKind.Landmark, 0.8),
            new WaveformMarker(40000, WaveformMarkerKind.Locked),
        },
        Curves = new[]
        {
            new WaveformCurve(4000, 48, Enumerable.Range(0, 104).Select(i => -6f * MathF.Sin(i / 104f * MathF.PI)).ToArray(), -12, 0, WaveformCurveKind.GainReduction, "GR"),
        },
    };

    [Fact]
    public void AnnotationsAreDrawn()
    {
        RenderHelper.RunSta(() =>
        {
            var plain = new WaveformDisplay { Source = Source(), VisibleStartSample = 0, VisibleEndSample = 48000 };
            var annotated = Annotated();
            var a = RenderHelper.Render(plain, new Size(800, 220));
            var b = RenderHelper.Render(annotated, new Size(800, 220));
            RenderHelper.MaybeSave(b, "waveform-annotations");
            Assert.True(RenderHelper.InkCoverage(b) > RenderHelper.InkCoverage(a));
        });
    }

    [Fact]
    public void MarkersAreFoundByPixelAndSpanBarsAtTheFoot()
    {
        RenderHelper.RunSta(() =>
        {
            var w = Annotated();
            RenderHelper.Render(w, new Size(800, 220));
            // 60 samples a DIP: the marker at 12000 is at x 200.
            Assert.Equal(1, w.MarkerIndexAt(200));
            Assert.Equal(1, w.MarkerIndexAt(205));
            Assert.Equal(-1, w.MarkerIndexAt(215));
            Assert.Equal(1, w.SpanBarAt(new Point(380, 215)));     // 22800 at the foot: the flagged span
            Assert.Equal(-1, w.SpanBarAt(new Point(380, 100)));    // the same place higher up is not the bar
            Assert.Equal(-1, w.SpanBarAt(new Point(250, 215)));    // no span at 15000
        });
    }

    [Fact]
    public void ASelectedMarkerIsDrawnWiderWithAHandle()
    {
        RenderHelper.RunSta(() =>
        {
            var w = Annotated();
            var plain = RenderHelper.Render(w, new Size(800, 220));
            w.SelectedMarker = 1;
            var selected = RenderHelper.Render(w, new Size(800, 220));
            RenderHelper.MaybeSave(selected, "waveform-selected-marker");
            Assert.True(RenderHelper.InkCoverage(selected) > RenderHelper.InkCoverage(plain));
            w.SelectedMarker = 99;   // out of range: drawn as none
            Assert.Equal(RenderHelper.InkCoverage(plain), RenderHelper.InkCoverage(RenderHelper.Render(w, new Size(800, 220))), 6);
        });
    }

    [Fact]
    public void TheLinkStripDrawsAndSendsClickedLinks()
    {
        RenderHelper.RunSta(() =>
        {
            var command = new Recorder();
            var strip = new AlignmentLinkStrip
            {
                VisibleStartSample = 0,
                VisibleEndSample = 48000,
                Links = new[]
                {
                    new AlignmentLink(2400, 3000, 0.95, AlignmentLinkKind.Onset),
                    new AlignmentLink(12000, 11400, 0.3),
                    new AlignmentLink(24000, 24600, 0.8, AlignmentLinkKind.Landmark),
                },
                Segments = new[]
                {
                    new AlignmentLinkSegment(0, 18000, 600, 18600),
                    new AlignmentLinkSegment(18000, 30000, 18600, 31000, IsStretched: true),
                    new AlignmentLinkSegment(30000, 48000, 31000, 49000, IsFlagged: true),
                },
                LinkCommand = command,
            };
            var empty = RenderHelper.Render(new AlignmentLinkStrip { VisibleStartSample = 0, VisibleEndSample = 48000 }, new Size(800, 60));
            var bmp = RenderHelper.Render(strip, new Size(800, 60));
            RenderHelper.MaybeSave(bmp, "alignment-link-strip");
            Assert.True(RenderHelper.InkCoverage(bmp) > RenderHelper.InkCoverage(empty));
            // 60 samples a DIP: link 1 runs from x 200 on top to x 190 at the bottom.
            Assert.Equal(1, strip.LinkIndexAt(new Point(195, 30)));
            Assert.Equal(-1, strip.LinkIndexAt(new Point(300, 30)));
            Assert.Equal(0, strip.LinkIndexAt(new Point(50, 60)));
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(strip);
            Assert.Contains("3 matched point(s), 3 piece(s)", peer.GetName());
        });
    }
}
