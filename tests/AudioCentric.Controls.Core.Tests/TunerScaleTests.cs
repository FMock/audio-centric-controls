using AudioCentric.Controls.Scales;

namespace AudioCentric.Controls.Core.Tests;

public class TunerScaleTests
{
    [Fact]
    public void DeflectionIsSymmetricMonotonicAndExpandedAtTheCentre()
    {
        var s = new TunerScale();
        Assert.Equal(0, s.Deflection(0));
        Assert.Equal(1, s.Deflection(50), 12);
        Assert.Equal(-1, s.Deflection(-50), 12);
        Assert.Equal(-s.Deflection(7), s.Deflection(-7), 12);
        double previous = -2;
        for (double c = -60; c <= 60; c += 0.5)
        {
            double d = s.Deflection(c);
            Assert.True(d >= previous, $"not monotonic at {c}");
            previous = d;
        }
        // The centre is expanded: 3 cents moves the needle more than 3/50 of the way.
        Assert.True(s.Deflection(3) > 0.1);
        // Beyond the range the needle stops just past the end mark.
        Assert.Equal(TunerScale.StopDeflection, s.Deflection(500), 12);
        Assert.True(double.IsNaN(s.Deflection(double.NaN)));
    }

    [Fact]
    public void StatesFollowTheThresholds()
    {
        var s = new TunerScale(50, 3, 15);
        Assert.Equal(TuningState.None, s.StateOf(double.NaN));
        Assert.Equal(TuningState.InTune, s.StateOf(0));
        Assert.Equal(TuningState.InTune, s.StateOf(-3));
        Assert.Equal(TuningState.Near, s.StateOf(3.5));
        Assert.Equal(TuningState.Near, s.StateOf(-15));
        Assert.Equal(TuningState.Far, s.StateOf(15.5));
        Assert.Equal(TuningState.Far, s.StateOf(-80));
    }

    [Theory]
    [InlineData(50, 3, 3)]
    [InlineData(50, 0, 15)]
    [InlineData(10, 3, 15)]
    [InlineData(double.NaN, 3, 15)]
    public void InconsistentLimitsAreRefused(double range, double inTune, double near) =>
        Assert.Throws<ArgumentException>(() => new TunerScale(range, inTune, near));
}
