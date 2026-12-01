using AudioCentric.Controls.Measurements;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Scales;

namespace AudioCentric.Controls.Core.Tests;

public class AnalysisPlottingTests
{
    [Fact]
    public void EveryDigitAndLetterLooksDifferent()
    {
        // 0 and O, and 5 and S, share a shape, as on real 14-segment displays.
        const string characters = "0123456789ABCDEFGHIJKLMNPQRTUVWXYZ+-/%#*=_°";
        var shapes = characters.Select(SegmentFont.For).ToList();
        Assert.DoesNotContain(Segments.None, shapes);
        Assert.Equal(shapes.Count, shapes.Distinct().Count());
        Assert.Equal(SegmentFont.For('0'), SegmentFont.For('O'));
        Assert.Equal(SegmentFont.For('5'), SegmentFont.For('S'));
        Assert.Equal(SegmentFont.For('A'), SegmentFont.For('a'));
        Assert.Equal(SegmentFont.For('-'), SegmentFont.For('−'));   // hyphen and minus sign
        Assert.Equal(Segments.None, SegmentFont.For(' '));
        Assert.Equal(Segments.None, SegmentFont.For('∞'));
    }

    [Fact]
    public void ThePointSharesACellAndTextIsPaddedOrCut()
    {
        var cells = SegmentFont.Layout("-14.2", 6);
        Assert.Equal(6, cells.Count);
        Assert.Equal(new SegmentCell(Segments.None, false), cells[0]);
        Assert.Equal(new SegmentCell(Segments.None, false), cells[1]);
        Assert.Equal(SegmentFont.For('-'), cells[2].Lit);
        Assert.Equal(new SegmentCell(SegmentFont.For('4'), true), cells[4]);
        Assert.Equal(new SegmentCell(SegmentFont.For('2'), false), cells[5]);

        Assert.Equal(SegmentFont.For('A'), SegmentFont.Layout("A4", 4, alignRight: false)[0].Lit);
        Assert.Equal(3, SegmentFont.Layout("12345", 3).Count);
        Assert.Equal(SegmentFont.For('1'), SegmentFont.Layout("12345", 3)[0].Lit);
        Assert.Equal(2, SegmentFont.Layout("12").Count);
        Assert.Empty(SegmentFont.Layout(null));
        Assert.Equal(new[] { new SegmentCell(Segments.None, true), new SegmentCell(SegmentFont.For('5'), false) }, SegmentFont.Layout(".5"));
        Assert.Equal(3, SegmentFont.Layout("...").Count);   // a cell has only one point
    }

    [Theory]
    [InlineData(SpectrogramPalette.Phosphor)]
    [InlineData(SpectrogramPalette.Ember)]
    public void PalettesGetBrighterAllTheWayUp(SpectrogramPalette palette)
    {
        static double Luma(uint c) => 0.2126 * ((c >> 16) & 255) + 0.7152 * ((c >> 8) & 255) + 0.0722 * (c & 255);
        var table = SpectrogramColors.Table(palette);
        Assert.Equal(256, table.Length);
        for (int i = 1; i < table.Length; i++) Assert.True(Luma(table[i]) >= Luma(table[i - 1]) - 1);   // 1: rounding to whole colour steps
        Assert.True(Luma(table[0]) < 8 && Luma(table[^1]) > 230);
        Assert.All(table, c => Assert.Equal(0xFFu, c >> 24));
        Assert.Equal(table[0], SpectrogramColors.At(palette, double.NaN));
        Assert.Equal(table[0], SpectrogramColors.At(palette, -1));
        Assert.Equal(table[^1], SpectrogramColors.At(palette, 7));
    }

    [Fact]
    public void GoniometerTurnsThePlaneBy45Degrees()
    {
        double d = 1 / Math.Sqrt(2);
        void Check(double left, double right, double x, double y)
        {
            var p = GoniometerMath.Map(left, right);
            Assert.Equal(x, p.X, 12);
            Assert.Equal(y, p.Y, 12);
        }
        Check(1, 1, 0, Math.Sqrt(2));    // mono: straight up
        Check(1, -1, -Math.Sqrt(2), 0);  // antiphase: sideways
        Check(1, 0, -d, d);              // left only: upper left
        Check(0, 1, d, d);               // right only: upper right
    }

    [Fact]
    public void LoudnessScaleMarksTheDeliveryTargets()
    {
        var scale = ScalePresets.Loudness;
        Assert.Equal(0, scale.ToNormalized(-40), 9);
        Assert.Equal(1, scale.ToNormalized(0), 9);
        Assert.Contains(scale.MajorTicks, t => t.Value == -23);
        Assert.Contains(scale.MajorTicks, t => t.Value == -14);
        Assert.Equal("LUFS", MeasurementUnit.Lufs.Symbol());
        for (double v = -40; v < 0; v += 0.5) Assert.True(scale.ToNormalized(v + 0.5) > scale.ToNormalized(v));
    }
}
