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
        foreach (var g in new[] { ConsoleGlyphs.Hand, ConsoleGlyphs.Scissors })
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
