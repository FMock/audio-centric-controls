using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AudioCentric.Controls.Wpf.Controls;

namespace AudioCentric.Controls.Wpf.Tests;

/// <summary>The vintage channel-strip parts: Marconi knob, pan knob, long-throw and miniature faders.</summary>
public class ConsoleStripControlTests
{
    // The blue-grey faceplate these parts are designed to sit on. Frozen: each test runs on its own STA thread.
    private static readonly Brush Faceplate = CreateFaceplate();

    private static Brush CreateFaceplate()
    {
        var b = new SolidColorBrush(Color.FromRgb(0x5B, 0x69, 0x77));
        b.Freeze();
        return b;
    }

    [Fact]
    public void PanKnob_DefaultsToACentredBipolarMarconiKnob()
    {
        RenderHelper.RunSta(() =>
        {
            var pan = new PanKnob();
            Assert.Equal(-1, pan.Minimum);
            Assert.Equal(1, pan.Maximum);
            Assert.Equal(0, pan.Value);
            Assert.Equal(0, pan.DefaultValue);
            Assert.Equal(0, pan.Detent);
            Assert.Equal(KnobStyle.Marconi, pan.KnobStyle);
            Assert.False(pan.ShowValueArc);
            Assert.Equal(new[] { "L", "C", "R" }, pan.ScaleLabels);
            Assert.Equal(0, pan.IndicatorAngle, 9);   // centre points to 12 o'clock

            pan.Value = -1;
            Assert.Equal(-135, pan.IndicatorAngle, 9);
            pan.Value = 3;   // clamped to hard right
            Assert.Equal(1, pan.Value);
            Assert.Equal(135, pan.IndicatorAngle, 9);

            // Plain knobs keep their own defaults.
            var plain = new RotaryKnob();
            Assert.Equal(0, plain.Minimum);
            Assert.Equal(KnobStyle.Knurled, plain.KnobStyle);
        });
    }

    [Theory]
    [InlineData(0.0, "C")]
    [InlineData(0.004, "C")]
    [InlineData(-0.35, "L35")]
    [InlineData(1.0, "R100")]
    [InlineData(-2.0, "L100")]
    [InlineData(0.255, "R26")]
    public void PanKnob_FormatsPositions(double pan, string text) => Assert.Equal(text, PanKnob.FormatPosition(pan));

    [Fact]
    public void MarconiKnobAndPanKnobRender()
    {
        RenderHelper.RunSta(() =>
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Faceplate };
            row.Children.Add(new RotaryKnob { KnobStyle = KnobStyle.Marconi, KnobColor = Color.FromRgb(0x8E, 0x2A, 0x22), ShowValueArc = false, Value = 0.7, Width = 120, Height = 120 });
            row.Children.Add(new PanKnob { Value = -0.5, Width = 120, Height = 120 });
            row.Children.Add(new PanKnob { Value = 0, Width = 60, Height = 60 });
            var bmp = RenderHelper.Render(row, new Size(300, 120), 144);
            RenderHelper.MaybeSave(bmp, "marconi-pan-144");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.2);
        });
    }

    [Fact]
    public void FaderStylesShareTheTaperAndInput()
    {
        RenderHelper.RunSta(() =>
        {
            foreach (var style in new[] { FaderStyle.Console, FaderStyle.LongThrow, FaderStyle.Miniature })
            {
                var f = new ConsoleFader { FaderStyle = style, ValueDb = 0 };
                Assert.Equal(0.75, f.Position, 9);
                f.ValueDb = double.NegativeInfinity;
                Assert.Equal(0, f.Position);
                Assert.Equal(0, f.Gain);
                f.ValueDb = 30;   // coerced to the top of the taper
                Assert.Equal(10, f.ValueDb);
            }
            Assert.Equal(FaderStyle.Console, new ConsoleFader().FaderStyle);
        });
    }

    [Fact]
    public void LongThrowAndMiniatureFadersRender()
    {
        RenderHelper.RunSta(() =>
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Background = Faceplate };
            panel.Children.Add(new ConsoleFader { FaderStyle = FaderStyle.LongThrow, ValueDb = 0, Width = 80, Height = 300, IndicatorColor = Colors.White });
            panel.Children.Add(new ConsoleFader { FaderStyle = FaderStyle.LongThrow, ValueDb = -12, IsMuted = true, Width = 80, Height = 300 });
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10) };
            column.Children.Add(new ConsoleFader { FaderStyle = FaderStyle.Miniature, Orientation = Orientation.Horizontal, ValueDb = 0, Width = 160, Height = 28, IndicatorColor = Colors.White });
            column.Children.Add(new ConsoleFader { FaderStyle = FaderStyle.Miniature, Orientation = Orientation.Horizontal, ValueDb = -20, Width = 160, Height = 28, Margin = new Thickness(0, 10, 0, 0) });
            panel.Children.Add(column);
            var bmp = RenderHelper.Render(panel, new Size(360, 300), 144);
            RenderHelper.MaybeSave(bmp, "vintage-faders-144");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.2);
        });
    }
}
