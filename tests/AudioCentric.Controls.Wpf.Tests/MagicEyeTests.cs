using System.Windows;
using System.Windows.Media.Imaging;
using AudioCentric.Controls.Wpf.Controls;

namespace AudioCentric.Controls.Wpf.Tests;

public class MagicEyeTests
{
    // The green channel of the pixel at (fx, fy) as fractions of the bitmap.
    private static int Green(BitmapSource bmp, double fx, double fy)
    {
        var px = new byte[4];
        bmp.CopyPixels(new Int32Rect((int)(bmp.PixelWidth * fx), (int)(bmp.PixelHeight * fy), 1, 1), px, 4, 0);
        return px[1];
    }

    [Fact]
    public void ShadowClosesAsTheLevelRisesAndTheTubeIsDarkWithoutAReading()
    {
        RenderHelper.RunSta(() =>
        {
            var eye = new MagicEye { Minimum = -30, Maximum = 0 };
            Assert.Equal(1.0, eye.Opening);                                    // silence: fully open
            var open = RenderHelper.Render(eye, new Size(160, 160), 144);

            eye.Value = -15;                                                   // not animating off-screen: applied at once
            Assert.Equal(0.5, eye.Opening, 9);
            eye.Value = 0;
            Assert.Equal(0.0, eye.Opening, 9);
            var closed = RenderHelper.Render(eye, new Size(160, 160), 144);
            // Just below the top of the target (inside the open shadow's wedge): dark when open, lit when shut.
            Assert.True(Green(closed, 0.5, 0.22) > Green(open, 0.5, 0.22) + 60, $"{Green(closed, 0.5, 0.22)} vs {Green(open, 0.5, 0.22)}");

            eye.Value = 3;
            Assert.True(eye.Opening < 0);                                      // above the maximum the edges overlap

            eye.Value = double.NaN;
            Assert.True(double.IsNaN(eye.Opening));
            var unlit = RenderHelper.Render(eye, new Size(160, 160), 144);
            Assert.True(Green(unlit, 0.5, 0.75) < Green(closed, 0.5, 0.75) - 60); // the lower target is dark when unlit

            RenderHelper.MaybeSave(open, "magic-eye-open-144");
            RenderHelper.MaybeSave(closed, "magic-eye-closed-144");
            RenderHelper.MaybeSave(unlit, "magic-eye-unlit-144");
        });
    }

    [Fact]
    public void RibbonKeepsItsAspectAndShowsTheGapInTheMiddle()
    {
        RenderHelper.RunSta(() =>
        {
            var eye = new MagicEye { EyeStyle = MagicEyeStyle.Ribbon };
            eye.Measure(new Size(240, double.PositiveInfinity));
            Assert.Equal(240, eye.DesiredSize.Width, 6);
            Assert.Equal(90, eye.DesiredSize.Height, 6);                      // the ribbon's 240 × 90 design
            var open = RenderHelper.Render(eye, new Size(240, 90), 144);
            eye.Value = 0;
            var closed = RenderHelper.Render(eye, new Size(240, 90), 144);
            Assert.True(Green(closed, 0.5, 0.5) > Green(open, 0.5, 0.5) + 60);
            Assert.True(Green(open, 0.12, 0.5) > 120);                        // the end bars stay lit when open
            RenderHelper.MaybeSave(open, "magic-eye-ribbon-open-144");
            RenderHelper.MaybeSave(closed, "magic-eye-ribbon-closed-144");
        });
    }
}
