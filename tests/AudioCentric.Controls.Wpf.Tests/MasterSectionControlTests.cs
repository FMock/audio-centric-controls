using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AudioCentric.Controls.Wpf.Controls;

namespace AudioCentric.Controls.Wpf.Tests;

/// <summary>Master-section parts: the twin-needle meter and the ganged stereo master fader.</summary>
public class MasterSectionControlTests
{
    private static Brush Plate()
    {
        var b = new SolidColorBrush(Color.FromRgb(0x3A, 0x3D, 0x41));
        b.Freeze();
        return b;
    }

    [Fact]
    public void TwinNeedle_IsOffUntilASecondReadingArrives()
    {
        RenderHelper.RunSta(() =>
        {
            var m = new AnalogMeter { MeterType = AnalogMeterType.PeakPcm, NeedleDynamics = Dynamics.NeedleDynamicsMode.None, Value = -6 };
            Assert.False(m.IsTwinNeedle);
            Assert.True(double.IsNaN(m.Value2));

            m.Value2 = -30;
            Assert.True(m.IsTwinNeedle);
            // Not loaded: values apply at once. The quieter right channel sits further left.
            Assert.True(m.Needle2Angle < m.NeedleAngle);

            m.Value2 = -6;
            Assert.Equal(m.NeedleAngle, m.Needle2Angle, 9);   // same reading, same scale, same angle
        });
    }

    [Fact]
    public void TwinNeedle_EitherChannelLightsTheLamp()
    {
        RenderHelper.RunSta(() =>
        {
            var m = new AnalogMeter { MeterType = AnalogMeterType.PeakPcm, Value = -20, Value2 = -1 };
            Assert.False(m.IsOverloadLit);
            m.IsOverloaded2 = true;
            Assert.True(m.IsOverloadLit);
            m.IsOverloaded2 = false;
            Assert.True(m.IsOverloadLit);   // latched until reset
            m.ResetOverload();
            Assert.False(m.IsOverloadLit);
        });
    }

    [Fact]
    public void StereoMasterFader_SharesTheTaper()
    {
        RenderHelper.RunSta(() =>
        {
            var f = new ConsoleFader { FaderStyle = FaderStyle.StereoMaster, ValueDb = 0 };
            Assert.Equal(0.75, f.Position, 9);
            f.ValueDb = double.NegativeInfinity;
            Assert.Equal(0, f.Gain);
        });
    }

    [Fact]
    public void MasterSectionPartsRender()
    {
        RenderHelper.RunSta(() =>
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Plate() };
            row.Children.Add(new AnalogMeter
            {
                MeterType = AnalogMeterType.PeakPcm, NeedleDynamics = Dynamics.NeedleDynamicsMode.None, Width = 220, Height = 220,
                Value = -8, Value2 = -14, FaceColor = Color.FromRgb(0xE8, 0xE0, 0xC4),
            });
            row.Children.Add(new ConsoleFader
            {
                FaderStyle = FaderStyle.StereoMaster, Width = 110, Height = 300, ValueDb = 0,
                CapColor = Color.FromRgb(0x9A, 0x22, 0x1A), IndicatorColor = Colors.White,
            });
            row.Children.Add(new ConsoleFader
            {
                FaderStyle = FaderStyle.LongThrow, Width = 80, Height = 300, ValueDb = -6,
                CapColor = Color.FromRgb(0x9A, 0x22, 0x1A), IndicatorColor = Colors.White,
            });
            var bmp = RenderHelper.Render(row, new Size(420, 300), 144);
            RenderHelper.MaybeSave(bmp, "master-section-144");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.3);
        });
    }
}

/// <summary>Icon-only switches: <see cref="IlluminatedToggle.Glyph"/> and the <see cref="ConsoleGlyphs"/> presets.</summary>
public class GlyphSwitchTests
{
    [Fact]
    public void PresetsFitTheDesignBox()
    {
        foreach (var g in new[] { ConsoleGlyphs.Load, ConsoleGlyphs.Export, ConsoleGlyphs.Tape, ConsoleGlyphs.Folder,
                                   ConsoleGlyphs.FadeIn, ConsoleGlyphs.FadeOut, ConsoleGlyphs.Crossfade, ConsoleGlyphs.Trash, ConsoleGlyphs.FullScreen })
        {
            var b = g.Bounds;
            Assert.True(g.IsFrozen);
            Assert.InRange(b.Left, 0, ConsoleGlyphs.DesignSize);
            Assert.InRange(b.Right, 0, ConsoleGlyphs.DesignSize);
            Assert.InRange(b.Top, 0, ConsoleGlyphs.DesignSize);
            Assert.InRange(b.Bottom, 0, ConsoleGlyphs.DesignSize);
        }
    }

    [Fact]
    public void GlyphButtonsRender()
    {
        RenderHelper.RunSta(() =>
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.DimGray };
            row.Children.Add(new IlluminatedToggle { SwitchStyle = IlluminatedToggleStyle.SquareCap, Width = 48, Height = 48, Glyph = ConsoleGlyphs.Load });
            row.Children.Add(new IlluminatedToggle { SwitchStyle = IlluminatedToggleStyle.SquareCap, Width = 48, Height = 48, Glyph = ConsoleGlyphs.Tape, IsChecked = true });
            row.Children.Add(new IlluminatedToggle { Glyph = ConsoleGlyphs.Folder });
            row.Children.Add(new IlluminatedToggle { SwitchStyle = IlluminatedToggleStyle.SquareCap, Width = 48, Height = 48, Glyph = ConsoleGlyphs.Trash });
            var bmp = RenderHelper.Render(row, new Size(250, 48), 144);
            RenderHelper.MaybeSave(bmp, "glyph-switches-144");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.3);

            // Without a glyph the legend is drawn as before; a glyph button measures to a compact pill.
            var push = new IlluminatedToggle { Glyph = ConsoleGlyphs.Load };
            push.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.Equal(64, push.DesiredSize.Width);
        });
    }
}
