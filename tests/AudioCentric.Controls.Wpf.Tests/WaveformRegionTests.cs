using System.Windows;
using System.Windows.Input;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Controls;
using Xunit;

namespace AudioCentric.Controls.Wpf.Tests;

public class WaveformRegionTests
{
    private static InMemoryWaveformSource Source(int frames = 48000)
    {
        var samples = Enumerable.Range(0, frames).Select(i => 0.5f * MathF.Sin(i * 0.05f)).ToArray();
        return new InMemoryWaveformSource(48000, samples);
    }

    [Fact]
    public void RegionIndexAtFindsTheTopmostRegion()
    {
        RenderHelper.RunSta(() =>
        {
            var w = new WaveformDisplay
            {
                Regions = new[] { new WaveformRegion(0, 1000), new WaveformRegion(500, 1500), new WaveformRegion(3000, 4000) },
            };
            Assert.Equal(0, w.RegionIndexAt(100));
            Assert.Equal(1, w.RegionIndexAt(700));    // overlap: the later region is on top
            Assert.Equal(-1, w.RegionIndexAt(2000));
            Assert.Equal(-1, w.RegionIndexAt(1500));  // the end is exclusive
            Assert.Equal(2, w.RegionIndexAt(3999));
        });
    }

    private sealed class Recorder : ICommand
    {
        public List<object?> Received { get; } = new();
        public bool Enabled { get; set; } = true;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => Enabled;
        public void Execute(object? parameter) => Received.Add(parameter);
    }

    [Fact]
    public void RegionToggleSendsTheTopmostRegionsIndex()
    {
        RenderHelper.RunSta(() =>
        {
            var command = new Recorder();
            var w = new WaveformDisplay
            {
                Regions = new[] { new WaveformRegion(0, 1000), new WaveformRegion(500, 1500) },
                SelectionStart = 10,
                SelectionEnd = 20,
            };
            Assert.False(w.RequestRegionToggle(700));   // no command
            w.RegionToggleCommand = command;
            Assert.True(w.RequestRegionToggle(700));
            Assert.True(w.RequestRegionToggle(100));
            Assert.False(w.RequestRegionToggle(5000));  // no region there
            command.Enabled = false;
            Assert.False(w.RequestRegionToggle(700));
            Assert.Equal(new object?[] { 1, 0 }, command.Received);
            Assert.Equal((10.0, 20.0), (w.SelectionStart, w.SelectionEnd));
        });
    }

    [Fact]
    public void SelectionHitTestAndMoveModeCursor()
    {
        RenderHelper.RunSta(() =>
        {
            var w = new WaveformDisplay { SelectionStart = 100, SelectionEnd = 200 };
            Assert.True(w.IsInSelection(150));
            Assert.False(w.IsInSelection(250));
            Assert.Equal(Cursors.IBeam, w.Cursor);
            w.IsMoveMode = true;
            Assert.Equal(Cursors.Hand, w.Cursor);
            w.IsMoveMode = false;
            Assert.Equal(Cursors.IBeam, w.Cursor);
        });
    }

    [Fact]
    public void RegionsRenderOverTheTrace()
    {
        RenderHelper.RunSta(() =>
        {
            var plain = new WaveformDisplay { Source = Source(), ShowRuler = false };
            var withRegions = new WaveformDisplay
            {
                Source = Source(),
                ShowRuler = false,
                Regions = new[] { new WaveformRegion(4800, 20000), new WaveformRegion(26000, 40000, IsHighlighted: true) },
            };
            var a = RenderHelper.Render(plain, new Size(400, 120));
            var b = RenderHelper.Render(withRegions, new Size(400, 120));
            RenderHelper.MaybeSave(b, "waveform-regions");
            Assert.True(RenderHelper.InkCoverage(b) >= RenderHelper.InkCoverage(a));
        });
    }

    [Fact]
    public void MoveRequestCarriesTheGesture()
    {
        var r = new WaveformMoveRequest(WaveformMoveTarget.Region, 2, -480, WaveformMovePhase.Completed);
        Assert.Equal((WaveformMoveTarget.Region, 2, -480.0, WaveformMovePhase.Completed), (r.Target, r.RegionIndex, r.Delta, r.Phase));
        Assert.True(new WaveformRegion(10, 20).Contains(10));
        Assert.False(new WaveformRegion(10, 20).Contains(20));
    }

    [Fact]
    public void HandAndScissorsGlyphsFitTheDesignBox()
    {
        foreach (var g in new[] { ConsoleGlyphs.Hand, ConsoleGlyphs.Scissors, ConsoleGlyphs.Close, ConsoleGlyphs.Power, ConsoleGlyphs.Flatten })
        {
            var b = g.Bounds;
            Assert.True(g.IsFrozen);
            Assert.InRange(b.Left, 0, ConsoleGlyphs.DesignSize);
            Assert.InRange(b.Right, 0, ConsoleGlyphs.DesignSize);
            Assert.InRange(b.Top, 0, ConsoleGlyphs.DesignSize);
            Assert.InRange(b.Bottom, 0, ConsoleGlyphs.DesignSize);
        }
    }
}

public class GainReductionMeterTests
{
    [Fact]
    public void ScaleRestsAtZeroOnTheRightAndRendersInTheMeter()
    {
        var scale = AudioCentric.Controls.Scales.ScalePresets.GainReduction;
        Assert.Equal(1.0, scale.ToNormalized(0), 6);
        Assert.Equal(0.0, scale.ToNormalized(-20), 6);
        Assert.True(scale.ToNormalized(-3) > 0.5);   // spread out near 0, where compressors usually work
        RenderHelper.RunSta(() =>
        {
            var meter = new AnalogMeter { MeterType = AnalogMeterType.GainReduction, Value = -6, Width = 240, Height = 180 };
            var bmp = RenderHelper.Render(meter, new Size(240, 180));
            RenderHelper.MaybeSave(bmp, "gain-reduction-meter");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.3);
        });
    }
}

public class FrequencyResponseGraphColorTests
{
    [Fact]
    public void BandColorsOverrideThePaletteByIndex()
    {
        RenderHelper.RunSta(() =>
        {
            var g = new FrequencyResponseGraph();
            Assert.Equal(FrequencyResponseGraph.DefaultBandColor(1), g.BandColor(1));
            g.BandColors = new[] { System.Windows.Media.Colors.Gray, System.Windows.Media.Colors.Blue };
            Assert.Equal(System.Windows.Media.Colors.Blue, g.BandColor(1));
            Assert.Equal(FrequencyResponseGraph.DefaultBandColor(2), g.BandColor(2));   // past the list: the palette
        });
    }
}
