using System.Windows;
using System.Windows.Media;
using AudioCentric.Controls.Input;
using AudioCentric.Controls.Measurements;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Controls;

namespace AudioCentric.Controls.Wpf.Tests;

/// <summary>Spectrum overlays and markers, the spectrogram, the goniometer, the segment display and the loudness dial.</summary>
public class AudioAnalysisControlTests
{
    private const int Rate = 48000, N = 4096;

    private static SpectrumSnapshot Spectrum(double toneHz, double toneDb = -10, double floorDb = -90, long start = 0)
    {
        var f = Enumerable.Range(0, N / 2 + 1).Select(k => (double)k * Rate / N).ToArray();
        var l = Enumerable.Repeat(floorDb, f.Length).ToArray();
        l[(int)Math.Round(toneHz * N / Rate)] = toneDb;
        return new SpectrumSnapshot(Rate, 0, f, l) { FftSize = N, Window = "Hann", NoiseBandwidthBins = 1.5, StartSample = start };
    }

    [Theory]
    [InlineData(SpectrumDisplayMode.Line)]
    [InlineData(SpectrumDisplayMode.Bars)]
    public void SpectrumOverlaysAreReducedLikeTheLiveTraceAndCached(SpectrumDisplayMode mode)
    {
        RenderHelper.RunSta(() =>
        {
            var stored = new SpectrumOverlay("A", Spectrum(5000, -30), Colors.Orange);
            var s = new SpectrumAnalyzer
            {
                DisplayMode = mode,
                Spectrum = Spectrum(1000),
                Overlays = new[] { stored, new SpectrumOverlay("B", Spectrum(200, -20), Colors.SkyBlue, IsDashed: true) },
                Markers = new[] { new SpectrumMarker(1000, "1", Colors.White), new SpectrumMarker(1010, "2", Colors.White), new SpectrumMarker(99999, "X", Colors.Red) },
                SelectedFrequency = 440,
            };
            var bmp = RenderHelper.Render(s, new Size(760, 300), 144);
            RenderHelper.MaybeSave(bmp, $"spectrum-overlays-{mode}");
            var levels = s.OverlayLevels(stored);
            Assert.Equal(s.DisplayedLevels.Count, levels.Count);
            Assert.Equal(-30, levels.Where(v => !double.IsNaN(v)).Max(), 9);
            Assert.Same(levels, s.OverlayLevels(stored));

            RenderHelper.Render(s, new Size(400, 200));   // a new size reduces them again
            Assert.Equal(s.DisplayedLevels.Count, s.OverlayLevels(stored).Count);
            s.Overlays = null;
            s.Markers = null;
            s.SelectedFrequency = double.NaN;
            RenderHelper.Render(s, new Size(400, 201));
        });
    }

    [Fact]
    public void SpectrogramScrollsByTimeAndShowsTheToneInItsRow()
    {
        RenderHelper.RunSta(() =>
        {
            var g = new Spectrogram { TimeSpanSeconds = 4 };
            RenderHelper.Render(g, new Size(600, 260));
            Assert.True(g.ColumnCount > 400);
            uint dark = SpectrogramColors.At(SpectrogramPalette.Phosphor, 0);

            g.Spectrum = Spectrum(1000, start: 0);
            Assert.Equal(1, g.ColumnsWritten);
            Assert.Equal(dark, g.ColorAt(0, 8000));
            Assert.NotEqual(dark, g.ColorAt(0, 1000));

            // One second later is a quarter of the width (within a column).
            g.Spectrum = Spectrum(4000, start: Rate);
            Assert.InRange(g.ColumnsWritten - 1, g.ColumnCount / 4 - 1, g.ColumnCount / 4 + 1);
            Assert.NotEqual(dark, g.ColorAt(0, 4000));
            Assert.Equal(dark, g.ColorAt(0, 1000));
            Assert.NotEqual(dark, g.ColorAt((int)g.ColumnsWritten - 1, 1000));   // the first frame has moved left

            // Many short steps add up to the same time as one long one, and a gap longer than the picture fills it once.
            long before = g.ColumnsWritten;
            for (int i = 1; i <= 100; i++) g.Spectrum = Spectrum(2000, start: Rate + i * Rate / 100);
            Assert.InRange(g.ColumnsWritten - before, g.ColumnCount / 4 - 1, g.ColumnCount / 4 + 1);
            before = g.ColumnsWritten;
            g.Spectrum = Spectrum(500, start: 100L * Rate);
            Assert.Equal(g.ColumnCount, g.ColumnsWritten - before);

            // A restarted source (an earlier start) adds a column or two, not a jump.
            before = g.ColumnsWritten;
            g.Spectrum = Spectrum(500, start: 0);
            Assert.InRange(g.ColumnsWritten - before, 1, 2);
            RenderHelper.MaybeSave(RenderHelper.Render(g, new Size(600, 260)), "spectrogram");

            g.Clear();
            Assert.Equal(0, g.ColumnsWritten);
            Assert.Equal(dark, g.ColorAt(0, 500));
        });
    }

    [Fact]
    public void SpectrogramRendersASweep()
    {
        RenderHelper.RunSta(() =>
        {
            foreach (var palette in Enum.GetValues<SpectrogramPalette>())
            {
                var g = new Spectrogram { TimeSpanSeconds = 2, Palette = palette };
                RenderHelper.Render(g, new Size(640, 240), 144);
                for (int i = 0; i < 150; i++) g.Spectrum = Spectrum(60 * Math.Pow(2, i / 18.0), -12, -78, i * 600L);
                var bmp = RenderHelper.Render(g, new Size(640, 240), 144);
                RenderHelper.MaybeSave(bmp, $"spectrogram-sweep-{palette}");
                Assert.True(RenderHelper.InkCoverage(bmp) > 0.9);
            }
        });
    }

    [Fact]
    public void GoniometerScalesToThePeakAndRenders()
    {
        RenderHelper.RunSta(() =>
        {
            StereoSnapshot Block(double amplitude) => new(Rate, 0,
                Enumerable.Range(0, 1024).Select(i => (float)(amplitude * Math.Sin(i * 0.05))).ToArray(),
                Enumerable.Range(0, 1024).Select(i => (float)(amplitude * Math.Sin(i * 0.05 + 0.8))).ToArray());
            var g = new Goniometer { Samples = Block(0.1) };
            var bmp = RenderHelper.Render(g, new Size(260, 260), 144);
            RenderHelper.MaybeSave(bmp, "goniometer");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.6);
            double quiet = g.CurrentScale;
            g.Samples = Block(0.2);
            Assert.Equal(quiet / 2, g.CurrentScale, 3);   // twice as loud: half the magnification

            g.Samples = Block(0.00001);
            Assert.Equal(quiet / 2, g.CurrentScale, 3);   // noise far below −60 dBFS is not blown up
            g.IsAutoScaled = false;
            Assert.Equal(1, g.CurrentScale);
            g.Zoom = 4;
            Assert.Equal(4, g.CurrentScale);
            g.Samples = new StereoSnapshot(Rate, 0, new[] { float.NaN, 0f }, new[] { 0f, 1f });   // must not throw
            g.Samples = null;
            RenderHelper.Render(g, new Size(120, 300));
        });
    }

    [Fact]
    public void SegmentDisplayKeepsItsWidthAndRenders()
    {
        RenderHelper.RunSta(() =>
        {
            Size Measured(string text, int cells)
            {
                var d = new SegmentDisplay { Text = text, CellCount = cells, Label = "INTEGRATED", Unit = "LUFS" };
                d.Measure(new Size(double.PositiveInfinity, 80));
                return d.DesiredSize;
            }
            Assert.Equal(Measured("-8.5", 6).Width, Measured("-23.12", 6).Width, 6);
            Assert.True(Measured("12", 0).Width < Measured("12345", 0).Width);
            Assert.Equal(80, Measured("12", 6).Height, 6);

            foreach (var (text, name) in new[] { ("-14.2", "number"), ("C#4", "note"), ("ABCDEFGHIJKLM", "letters-1"), ("NOPQRSTUVWXYZ", "letters-2"), ("0123456789+-/%", "digits") })
            {
                var d = new SegmentDisplay { Text = text, CellCount = text.Length < 6 ? 6 : 0, Label = "SEGMENTS", Unit = text.Length < 6 ? "dB" : "" };
                var size = new Size(text.Length < 6 ? 240 : 620, 80);
                var bmp = RenderHelper.Render(d, size, 144);
                RenderHelper.MaybeSave(bmp, $"segments-{name}");
                Assert.True(RenderHelper.InkCoverage(bmp) > 0.5);
            }
        });
    }

    [Fact]
    public void LoudnessMeterAndNewBandTypesRender()
    {
        RenderHelper.RunSta(() =>
        {
            var meter = new AnalogMeter { MeterType = AnalogMeterType.Loudness, Value = -14, NeedleDynamics = AudioCentric.Controls.Dynamics.NeedleDynamicsMode.None };
            Assert.Equal(-40, meter.EffectiveScale.Minimum);
            var bmp = RenderHelper.Render(meter, new Size(240, 180), 144);
            RenderHelper.MaybeSave(bmp, "loudness-meter");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.3);

            Assert.False(new EqBand(EqBandType.Notch, 1000).HasGain);
            Assert.False(new EqBand(EqBandType.BandPass, 1000).HasGain);
            var graph = new FrequencyResponseGraph
            {
                Bands = new[] { new EqBand(EqBandType.Notch, 1000, 0, 8), new EqBand(EqBandType.BandPass, 3000, 0, 4) },
                SelectedBandIndex = 0,
                BandLabels = new[] { "HP" },
            };
            Assert.Equal("HP", graph.BandLabel(0));
            Assert.Equal("2", graph.BandLabel(1));   // no label: its number
            Assert.True(RenderHelper.InkCoverage(RenderHelper.Render(graph, new Size(500, 200))) > 0.8);
        });
    }
}
