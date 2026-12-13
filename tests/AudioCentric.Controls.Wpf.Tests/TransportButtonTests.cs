using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using AudioCentric.Controls.Input;
using AudioCentric.Controls.Wpf.Controls;
using Xunit;

namespace AudioCentric.Controls.Wpf.Tests;

public class TransportButtonTests
{
    private static readonly TransportFunction[] Functions = Enum.GetValues<TransportFunction>();
    private static readonly TransportButtonStyle[] Styles = Enum.GetValues<TransportButtonStyle>();

    [Fact]
    public void GlyphsAreFrozenAndFitTheDesignBox()
    {
        foreach (var f in Functions)
        {
            var g = TransportGlyphs.For(f);
            Assert.True(g.IsFrozen);
            var b = g.Bounds;
            Assert.InRange(b.Left, 0, TransportGlyphs.DesignSize);
            Assert.InRange(b.Right, 0, TransportGlyphs.DesignSize);
            Assert.InRange(b.Top, 0, TransportGlyphs.DesignSize);
            Assert.InRange(b.Bottom, 0, TransportGlyphs.DesignSize);
        }
        Assert.Equal(Functions.Length, Functions.Select(TransportGlyphs.For).Distinct().Count());   // one symbol per function
    }

    [Fact]
    public void LampColourFollowsTheFunctionUnlessSet()
    {
        RenderHelper.RunSta(() =>
        {
            var play = new TransportButton { Function = TransportFunction.Play };
            var record = new TransportButton { Function = TransportFunction.Record };
            Assert.Equal(TransportButton.DefaultLampColor(TransportFunction.Play), play.EffectiveLampColor);
            Assert.Equal(Color.FromRgb(0xFF, 0x3A, 0x26), record.EffectiveLampColor);
            Assert.Equal(TransportButton.DefaultLampColor(TransportFunction.Play), TransportButton.DefaultLampColor(TransportFunction.Loop));   // loop is lit green
            play.LampColor = Colors.Blue;
            Assert.Equal(Colors.Blue, play.EffectiveLampColor);
        });
    }

    [Fact]
    public void MomentaryByDefault_LampFollowsTheTransport()
    {
        RenderHelper.RunSta(() =>
        {
            var b = new TransportButton { Function = TransportFunction.Play };
            Assert.Equal(ToggleMode.Momentary, b.Mode);
            Assert.False(b.IsLit);
            b.ActualState = true;                  // the host reports it is playing
            Assert.True(b.IsLit);
            b.IsEnabled = false;
            Assert.False(b.IsLit);                 // a disabled button never shows lit
            b.IsEnabled = true;
            b.ActualState = null;
            b.IsChecked = true;                    // with no host state, the request lights it
            Assert.True(b.IsLit);
        });
    }

    [Fact]
    public void AutomationNameDefaultsToTheFunction()
    {
        RenderHelper.RunSta(() =>
        {
            var ff = new TransportButton { Function = TransportFunction.FastForward };
            var peer = UIElementAutomationPeer.CreatePeerForElement(ff);
            Assert.Equal("Fast forward", peer.GetName());
            System.Windows.Automation.AutomationProperties.SetName(ff, "Spool on");
            Assert.Equal("Spool on", peer.GetName());
        });
    }

    [Fact]
    public void EveryStyleMeasuresToItsDesignSizeAndRenders()
    {
        RenderHelper.RunSta(() =>
        {
            foreach (var style in Styles)
            {
                var design = TransportButton.DesignSizeOf(style);
                var probe = new TransportButton { TransportStyle = style };
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.Equal(design, probe.DesiredSize);
                probe.Measure(new Size(design.Width / 2, 1000));      // scales down uniformly, never past the constraint
                Assert.Equal(design.Width / 2, probe.DesiredSize.Width, 6);
                Assert.Equal(design.Height / 2, probe.DesiredSize.Height, 6);

                var row = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var f in Functions)
                {
                    row.Children.Add(new TransportButton { TransportStyle = style, Function = f, ActualState = f is TransportFunction.Play or TransportFunction.Record });
                }
                var bmp = RenderHelper.Render(row, new Size(design.Width * Functions.Length, design.Height), 144);
                RenderHelper.MaybeSave(bmp, $"transport-{style}-144");
                Assert.True(RenderHelper.InkCoverage(bmp) > 0.3, style.ToString());
            }
        });
    }
}
