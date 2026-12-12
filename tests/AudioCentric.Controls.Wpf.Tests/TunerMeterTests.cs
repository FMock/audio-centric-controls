using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media.Imaging;
using AudioCentric.Controls.Dynamics;
using AudioCentric.Controls.Scales;
using AudioCentric.Controls.Wpf.Controls;
using Xunit;

namespace AudioCentric.Controls.Wpf.Tests;

public class TunerMeterTests
{
    private static byte[] Pixel(BitmapSource bmp, double fx, double fy)
    {
        var px = new byte[4];
        bmp.CopyPixels(new Int32Rect((int)(bmp.PixelWidth * fx), (int)(bmp.PixelHeight * fy), 1, 1), px, 4, 0);
        return px;   // B, G, R, A
    }

    // The lamp's centre in the 1000 × 720 design: (500, 86).
    private const double LampX = 0.5, LampY = 86.0 / 720;

    [Fact]
    public void TheLampTurnsRedYellowGreenAsTheNoteComesIntoTune()
    {
        RenderHelper.RunSta(() =>
        {
            var m = new TunerMeter { NeedleDynamics = NeedleDynamicsMode.None };
            var size = new Size(500, 360);

            var none = RenderHelper.Render(m, size);
            RenderHelper.MaybeSave(none, "tuner-no-pitch");
            var dark = Pixel(none, LampX, LampY);
            m.Note = "E"; m.Octave = 2; m.Frequency = 80.0; m.Cents = -40;
            Assert.Equal(TuningState.Far, m.State);
            var far = RenderHelper.Render(m, size);
            m.Cents = -9;
            Assert.Equal(TuningState.Near, m.State);
            var near = RenderHelper.Render(m, size);
            m.Cents = 1;
            Assert.Equal(TuningState.InTune, m.State);
            var inTune = RenderHelper.Render(m, size);
            RenderHelper.MaybeSave(far, "tuner-far");
            RenderHelper.MaybeSave(near, "tuner-near");
            RenderHelper.MaybeSave(inTune, "tuner-in-tune");

            var r = Pixel(far, LampX, LampY); var y = Pixel(near, LampX, LampY); var g = Pixel(inTune, LampX, LampY);
            Assert.True(r[2] > 200 && r[1] < 160, $"red lamp {r[2]},{r[1]},{r[0]}");
            Assert.True(y[2] > 200 && y[1] > 180 && y[0] < 160, $"yellow lamp {y[2]},{y[1]},{y[0]}");
            Assert.True(g[1] > 200 && g[2] < 180, $"green lamp {g[2]},{g[1]},{g[0]}");
            Assert.True(dark[1] < 120 && dark[2] < 120, "without a pitch the lamp is dark");
        });
    }

    [Fact]
    public void TheNeedleFollowsTheCentsAndRestsAtTheCentreWithoutAPitch()
    {
        RenderHelper.RunSta(() =>
        {
            var m = new TunerMeter { NeedleDynamics = NeedleDynamicsMode.None };
            Assert.Equal(0, m.NeedleDeflection, 9);                // at rest in the centre
            m.Cents = 0;
            Assert.Equal(0, m.NeedleDeflection, 9);
            m.Cents = 50;
            Assert.Equal(1, m.NeedleDeflection, 9);
            m.Cents = -12;
            Assert.Equal(new TunerScale().Deflection(-12), m.NeedleDeflection, 9);
            m.Cents = double.NaN;
            Assert.Equal(0, m.NeedleDeflection, 9);                // back to the centre
            Assert.Equal(TuningState.None, m.State);
        });
    }

    [Fact]
    public void TheNoteIsDrawnLargeAndNamedForScreenReaders()
    {
        RenderHelper.RunSta(() =>
        {
            var m = new TunerMeter { NeedleDynamics = NeedleDynamicsMode.None, Note = "C♯", Octave = 4, Frequency = 277.2, Cents = 2 };
            var bmp = RenderHelper.Render(m, new Size(1000, 720));
            RenderHelper.MaybeSave(bmp, "tuner-note");
            // The middle of the note window holds bright ink (the letter), the dark glass elsewhere.
            int lit = 0;
            for (int x = 420; x < 560; x += 4)
            {
                if (Pixel(bmp, x / 1000.0, 593 / 720.0)[2] > 180) lit++;
            }
            Assert.True(lit > 3, $"only {lit} bright samples across the note");
            var peer = (TunerMeterAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(m);
            Assert.Contains("C♯4", peer.GetName());
            Assert.Contains("in tune", peer.GetName());
            Assert.Equal(("C", 1), TunerMeter.SplitNote("c#"));
            Assert.Equal(("E", -1), TunerMeter.SplitNote("E♭"));
            Assert.Equal(((string?)null, 0), TunerMeter.SplitNote(" "));
        });
    }

    [Fact]
    public void ItKeepsItsProportions()
    {
        RenderHelper.RunSta(() =>
        {
            var m = new TunerMeter();
            m.Measure(new Size(800, double.PositiveInfinity));
            Assert.Equal(800, m.DesiredSize.Width, 6);
            Assert.Equal(576, m.DesiredSize.Height, 6);
        });
    }
}
