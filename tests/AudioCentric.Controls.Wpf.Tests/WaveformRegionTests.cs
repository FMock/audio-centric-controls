using System.Windows.Media.Imaging;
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
    public void FadesAreFoundDrawnAndHaveHandlesWhileEdited()
    {
        RenderHelper.RunSta(() =>
        {
            // Two clips crossfading over 20000–28000, with a fade at each outer end.
            var regions = new[]
            {
                new WaveformRegion(2000, 28000)
                {
                    FadeIn = new WaveformFade(2000, 10000),
                    FadeOut = new WaveformFade(20000, 28000, WaveformFadeCurve.EqualPower, IsCrossfade: true),
                },
                new WaveformRegion(20000, 46000)
                {
                    FadeIn = new WaveformFade(20000, 28000, WaveformFadeCurve.EqualPower, IsCrossfade: true),
                    FadeOut = new WaveformFade(38000, 44000),
                },
            };
            var w = new WaveformDisplay { Source = Source(), Regions = regions, ShowRuler = true };
            RenderHelper.MaybeSave(RenderHelper.Render(w, new Size(960, 200), 144), "waveform-fades");

            Assert.Equal(new WaveformFadeId(0, WaveformFadeSide.In), w.FadeAt(5000.0));
            Assert.Null(w.FadeAt(10000.0));
            Assert.Equal(new WaveformFadeId(1, WaveformFadeSide.In), w.FadeAt(24000.0));   // the topmost region's
            Assert.Equal(new WaveformFadeId(1, WaveformFadeSide.Out), w.FadeAt(45000.0));  // the silent part after the fade
            Assert.Null(w.FadeAt(47000.0));
            Assert.Equal(new WaveformFadeId(0, WaveformFadeSide.In), w.FadeAt(new Point(100, 50)));   // sample 5000

            Assert.Null(w.FadeHandleAt(40));
            w.EditedFade = new WaveformFadeId(0, WaveformFadeSide.In);   // handles at 2000 and 10000: x = 40 and 200
            Assert.Equal(WaveformFadeHandle.Start, w.FadeHandleAt(43));
            Assert.Equal(WaveformFadeHandle.End, w.FadeHandleAt(194));
            Assert.Null(w.FadeHandleAt(120));
            RenderHelper.MaybeSave(RenderHelper.Render(w, new Size(960, 201), 144), "waveform-fade-edited");

            w.EditedFade = new WaveformFadeId(0, WaveformFadeSide.Out);
            RenderHelper.MaybeSave(RenderHelper.Render(w, new Size(960, 200), 144), "waveform-crossfade-edited");
            w.Regions = new[] { new WaveformRegion(0, 100) };   // the fade is gone
            Assert.Null(w.FadeHandleAt(40));
            w.EditedFade = new WaveformFadeId(7, WaveformFadeSide.In);
            RenderHelper.Render(w, new Size(300, 100));
        });
    }

    [Fact]
    public void FadeGainsFollowTheirCurveAndStayInRange()
    {
        var linear = new WaveformFade(100, 200);
        Assert.Equal(0.25, linear.GainAt(125, WaveformFadeSide.In), 12);
        Assert.Equal(0.75, linear.GainAt(125, WaveformFadeSide.Out), 12);
        Assert.Equal((0.0, 1.0), (linear.GainAt(0, WaveformFadeSide.In), linear.GainAt(999, WaveformFadeSide.In)));
        Assert.Equal((1.0, 0.0), (linear.GainAt(0, WaveformFadeSide.Out), linear.GainAt(999, WaveformFadeSide.Out)));
        var power = new WaveformFade(100, 200, WaveformFadeCurve.EqualPower);
        double a = power.GainAt(130, WaveformFadeSide.In), b = power.GainAt(130, WaveformFadeSide.Out);
        Assert.Equal(1, a * a + b * b, 12);
        Assert.Equal((0.0, 1.0), (new WaveformFade(5, 5).GainAt(4, WaveformFadeSide.In), new WaveformFade(5, 5).GainAt(5, WaveformFadeSide.In)));
    }

    [Fact]
    public void EveryCurveMatchesTheDspFormulasAndIsNamed()
    {
        // The same formulas as the DSP library's FadeCurve (values 0 … 4), so the drawing matches what is heard.
        Assert.Equal(Math.Log10(50.5) / 2, new WaveformFade(0, 100, WaveformFadeCurve.Logarithmic).GainAt(50, WaveformFadeSide.In), 12);
        Assert.Equal(9.0 / 99.0, new WaveformFade(0, 100, WaveformFadeCurve.Exponential).GainAt(50, WaveformFadeSide.In), 12);
        Assert.Equal(0.5, new WaveformFade(0, 100, WaveformFadeCurve.SCurve).GainAt(50, WaveformFadeSide.Out), 12);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, WaveformFadeCurves.All.Select(c => (int)c));
        foreach (var curve in WaveformFadeCurves.All)
        {
            var fade = new WaveformFade(0, 1000, curve);
            Assert.Equal((0.0, 1.0), (fade.GainAt(0, WaveformFadeSide.In), fade.GainAt(1000, WaveformFadeSide.In)));
            Assert.Equal(fade.GainAt(300, WaveformFadeSide.In), fade.GainAt(700, WaveformFadeSide.Out), 12);   // a fade-out is a fade-in backwards
        }
        Assert.Equal(new[] { "Linear", "Equal power", "Logarithmic", "Exponential", "S-curve" }, WaveformFadeCurves.All.Select(WaveformFadeCurves.Name));
        Assert.Equal(new[] { "LIN", "EQP", "LOG", "EXP", "S" }, WaveformFadeCurves.All.Select(WaveformFadeCurves.Tag));
    }

    [Fact]
    public void TrimHandlesAppearInTrimModeOrOnTheEditedRegion()
    {
        RenderHelper.RunSta(() =>
        {
            // 48000 samples across 960 DIPs: 50 samples a DIP. Regions at x 100–300 and 300–500 (touching), and 700–720.
            var w = new WaveformDisplay
            {
                Source = Source(),
                ShowRuler = false,
                Regions = new[] { new WaveformRegion(5000, 15000), new WaveformRegion(15000, 25000), new WaveformRegion(35000, 36000) },
            };
            RenderHelper.Render(w, new Size(960, 120));
            Assert.Null(w.TrimHandleAt(100));          // no handles yet
            Assert.False(w.HasTrimHandles(0));
            w.EditedRegion = 1;
            Assert.Null(w.TrimHandleAt(100));
            Assert.Equal(new WaveformEdgeId(1, WaveformRegionEdge.Start), w.TrimHandleAt(296));   // only the edited region's
            Assert.Equal(new WaveformEdgeId(1, WaveformRegionEdge.End), w.TrimHandleAt(505));
            w.EditedRegion = -1;
            w.IsTrimMode = true;
            Assert.Equal(new WaveformEdgeId(0, WaveformRegionEdge.Start), w.TrimHandleAt(95));
            Assert.Equal(new WaveformEdgeId(0, WaveformRegionEdge.End), w.TrimHandleAt(297));    // where two meet: the region the pointer is over
            Assert.Equal(new WaveformEdgeId(1, WaveformRegionEdge.Start), w.TrimHandleAt(303));
            Assert.Null(w.TrimHandleAt(200));
            Assert.Equal(new WaveformEdgeId(2, WaveformRegionEdge.Start), w.TrimHandleAt(708));  // narrow: the side of its middle
            Assert.Equal(new WaveformEdgeId(2, WaveformRegionEdge.End), w.TrimHandleAt(712));
            var bmp = RenderHelper.Render(w, new Size(960, 120));
            RenderHelper.MaybeSave(bmp, "waveform-trim-handles");
        });
    }

    [Fact]
    public void TrimRequestCarriesTheGesture()
    {
        var r = new WaveformTrimRequest(new WaveformEdgeId(3, WaveformRegionEdge.End), 1234, WaveformMovePhase.Moving);
        Assert.Equal((3, WaveformRegionEdge.End, 1234.0, WaveformMovePhase.Moving), (r.Edge.RegionIndex, r.Edge.Edge, r.Position, r.Phase));
        Assert.True(ConsoleGlyphs.Trim.IsFrozen);
        var b = ConsoleGlyphs.Trim.Bounds;
        Assert.True(b.Left >= 0 && b.Right <= ConsoleGlyphs.DesignSize && b.Top >= 0 && b.Bottom <= ConsoleGlyphs.DesignSize);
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
    public void AMutedRegionIsDarkenedAndTaggedInRed()
    {
        RenderHelper.RunSta(() =>
        {
            WaveformDisplay Display(bool muted) => new()
            {
                Source = Source(),
                ShowRuler = false,
                Regions = new[] { new WaveformRegion(0, 48000) { IsMuted = muted } },
            };
            var playing = RenderHelper.Render(Display(false), new Size(400, 120));
            var muted = RenderHelper.Render(Display(true), new Size(400, 120));
            RenderHelper.MaybeSave(muted, "waveform-muted");
            static (double Brightness, int Red) Measure(BitmapSource bmp)
            {
                var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
                bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
                double sum = 0;
                int red = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    sum += px[i] + px[i + 1] + px[i + 2];
                    if (px[i + 2] > 180 && px[i + 1] < 90 && px[i] < 90) red++;   // BGRA: the tag's red
                }
                return (sum / (px.Length / 4 * 3), red);
            }
            var a = Measure(playing);
            var b = Measure(muted);
            Assert.True(b.Brightness < a.Brightness * 0.8, $"muted {b.Brightness:0.0} vs playing {a.Brightness:0.0}");
            Assert.True(b.Red > 200, $"red pixels {b.Red}");   // the MUTED tag
            Assert.True(a.Red < b.Red / 4);
        });
    }

    [Fact]
    public void ARegionsLabelIsDrawnAndReportedCutWhenItDoesNotFit()
    {
        RenderHelper.RunSta(() =>
        {
            // A wide region, a narrow one (the name cut short) and a sliver (no room for a label); 48000 samples over 400 px.
            var regions = new[]
            {
                new WaveformRegion(0, 30000) { Label = "Vocals001A" },
                new WaveformRegion(30000, 36000) { Label = "Vocals001B with a long name" },
                new WaveformRegion(36000, 37000) { Label = "Vocals001C" },
                new WaveformRegion(40000, 48000),
            };
            var w = new WaveformDisplay { Source = Source(), ShowRuler = false, Regions = regions };
            var labelled = RenderHelper.Render(w, new Size(400, 120));
            RenderHelper.MaybeSave(labelled, "waveform-labels");
            Assert.False(w.IsRegionLabelCut(0));
            Assert.True(w.IsRegionLabelCut(1));
            Assert.True(w.IsRegionLabelCut(2));
            Assert.False(w.IsRegionLabelCut(3));   // no label
            Assert.False(w.IsRegionLabelCut(9));   // no such region
            Assert.Equal(1, w.RegionIndexAt(new Point(270, 60)));
            var plain = RenderHelper.Render(new WaveformDisplay { Source = Source(), ShowRuler = false, Regions = regions.Select(r => r with { Label = null }).ToArray() },
                                            new Size(400, 120));
            static int Ivory(BitmapSource bmp)
            {
                var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
                bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
                int n = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i] > 170 && px[i + 1] > 190 && px[i + 2] > 200) n++;   // BGRA: the labels' light ink (the trace is green)
                }
                return n;
            }
            Assert.True(Ivory(labelled) > Ivory(plain) + 40, $"ivory {Ivory(labelled)} vs {Ivory(plain)}");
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

    // 48000 samples over 480 px (100 samples a pixel), a 20 px ruler, two regions and the playhead at 2000.
    private static WaveformDisplay Clickable(bool clickSelects)
    {
        var w = new WaveformDisplay
        {
            Source = Source(),
            Regions = new[] { new WaveformRegion(10000, 20000), new WaveformRegion(30000, 40000) },
            ClickSelectsRegion = clickSelects,
            Playhead = 2000,
        };
        RenderHelper.Render(w, new Size(480, 120));
        return w;
    }

    private static (double, double) SelectionOf(WaveformDisplay w) => (w.SelectionStart, w.SelectionEnd);

    [Fact]
    public void WithClickSelectsRegionAClickOnARegionSelectsItAndNeverMovesThePlayhead()
    {
        RenderHelper.RunSta(() =>
        {
            var w = Clickable(clickSelects: true);
            // Pressed on the first region: nothing changes until the button comes up.
            w.PressLeft(new Point(150, 60), 1, ModifierKeys.None);
            Assert.Equal(2000, w.Playhead);
            Assert.Equal((double.NaN, double.NaN), SelectionOf(w));
            w.Release();
            Assert.Equal((10000.0, 20000.0), SelectionOf(w));
            Assert.Equal(2000, w.Playhead);
            // A double-click's second click selects it again; the playhead stays where it was through both.
            w.PressLeft(new Point(150, 60), 2, ModifierKeys.None);
            w.Release();
            Assert.Equal((10000.0, 20000.0), SelectionOf(w));
            Assert.Equal(2000, w.Playhead);
            // Another region.
            w.PressLeft(new Point(350, 60), 1, ModifierKeys.None);
            w.Release();
            Assert.Equal((30000.0, 40000.0), SelectionOf(w));
            Assert.Equal(2000, w.Playhead);
            // Empty space places the playhead (at once) and clears the selection.
            w.PressLeft(new Point(250, 60), 1, ModifierKeys.None);
            Assert.Equal(25000, w.Playhead);
            Assert.Equal((double.NaN, double.NaN), SelectionOf(w));
            w.Release();
            // So does the ruler, even above a region (regions are drawn below it).
            w.PressLeft(new Point(150, 10), 1, ModifierKeys.None);
            w.Release();
            Assert.Equal(15000, w.Playhead);
            Assert.Equal((double.NaN, double.NaN), SelectionOf(w));
            Assert.Equal(-1, w.RegionIndexAt(new Point(150, 10)));
            Assert.Equal(0, w.RegionIndexAt(new Point(150, 60)));
        });
    }

    [Fact]
    public void WithClickSelectsRegionADragFromARegionSelectsARangeFromWhereItStarted()
    {
        RenderHelper.RunSta(() =>
        {
            var w = Clickable(clickSelects: true);
            w.PressLeft(new Point(150, 60), 1, ModifierKeys.None);
            w.DragTo(new Point(151, 60));   // under 3 px: still a click
            Assert.Equal(2000, w.Playhead);
            w.DragTo(new Point(170, 60));
            Assert.Equal((15000.0, 17000.0), SelectionOf(w));
            Assert.Equal(15000, w.Playhead);   // a drag places the playhead where it started, as anywhere else
            w.Release();
            Assert.Equal((15000.0, 17000.0), SelectionOf(w));   // not the whole region
        });
    }

    [Fact]
    public void WithoutClickSelectsRegionEveryClickPlacesThePlayhead()
    {
        RenderHelper.RunSta(() =>
        {
            var w = Clickable(clickSelects: false);
            w.PressLeft(new Point(150, 60), 1, ModifierKeys.None);
            Assert.Equal(15000, w.Playhead);
            Assert.Equal((double.NaN, double.NaN), SelectionOf(w));
            w.Release();
            Assert.Equal((double.NaN, double.NaN), SelectionOf(w));
            w.PressLeft(new Point(150, 60), 2, ModifierKeys.None);   // a double-click selects the region
            w.Release();
            Assert.Equal((10000.0, 20000.0), SelectionOf(w));
        });
    }

    [Fact]
    public void ACtrlDoubleClickTogglesARegionOnce()
    {
        RenderHelper.RunSta(() =>
        {
            foreach (bool clickSelects in new[] { true, false })
            {
                var w = Clickable(clickSelects);
                var command = new Recorder();
                w.RegionToggleCommand = command;
                w.PressLeft(new Point(350, 60), 1, ModifierKeys.Control);
                w.Release();
                w.PressLeft(new Point(350, 60), 2, ModifierKeys.Control);
                w.Release();
                Assert.Equal(new object?[] { 1 }, command.Received);
                w.PressLeft(new Point(150, 60), 1, ModifierKeys.Control);
                w.Release();
                Assert.Equal(new object?[] { 1, 0 }, command.Received);
                Assert.Equal(2000, w.Playhead);
                Assert.Equal((double.NaN, double.NaN), SelectionOf(w));
            }
        });
    }

    [Fact]
    public void ASelectedRegionIsDrawnExactlyAsTheSelection()
    {
        RenderHelper.RunSta(() =>
        {
            var plain = new WaveformRegion(10000, 20000) { Label = "Take001" };
            var asSelection = new WaveformDisplay { Source = Source(), Regions = new[] { plain }, SelectionStart = 10000, SelectionEnd = 20000 };
            var asRegion = new WaveformDisplay { Source = Source(), Regions = new[] { plain with { IsSelected = true } } };
            var unselected = new WaveformDisplay { Source = Source(), Regions = new[] { plain } };
            var a = RenderHelper.Render(asSelection, new Size(480, 120));
            var b = RenderHelper.Render(asRegion, new Size(480, 120));
            var c = RenderHelper.Render(unselected, new Size(480, 120));
            RenderHelper.MaybeSave(b, "waveform-selected-region");
            static byte[] Pixels(BitmapSource bmp)
            {
                var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
                bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
                return px;
            }
            Assert.Equal(Pixels(a), Pixels(b));
            Assert.NotEqual(Pixels(c), Pixels(b));
        });
    }

    [Fact]
    public void OverlappingSelectedStretchesAreWashedOnce()
    {
        RenderHelper.RunSta(() =>
        {
            var w = new WaveformDisplay
            {
                Source = Source(),
                Regions = new[]
                {
                    new WaveformRegion(10000, 20000) { IsSelected = true },
                    new WaveformRegion(18000, 26000) { IsSelected = true },   // a crossfade with the first
                    new WaveformRegion(26000, 30000) { IsSelected = true },   // touches the second: its edge stays
                    new WaveformRegion(40000, 44000),
                },
                SelectionStart = 12000,
                SelectionEnd = 14000,   // inside the first
            };
            Assert.Equal(new[] { (10000.0, 26000.0), (26000.0, 30000.0) }, w.SelectedStretches());
        });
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
