namespace MiasmaGame.Simulation.Tests;

/// <summary>Dissolution: rises inside the miasma, faster the thicker; falls outside; five levels; deterministic.</summary>
public class DissolutionTests
{
    private static float SecondsToAssimilation(float thickness)
    {
        var d = new Dissolution();
        float t = 0f;
        while (!d.Assimilated && t < 1000f)
        {
            d.Update(thickness, 0f, 0.1f);
            t += 0.1f;
        }
        return t;
    }

    [Fact]
    public void TheThickerTheFaster_HeartIsNearDeadlyInSeconds()
    {
        float mist = SecondsToAssimilation(0.3f), fog = SecondsToAssimilation(1f), heart = SecondsToAssimilation(3f);
        Assert.True(mist > fog && fog > heart, $"mist {mist:0} s, fog {fog:0} s, heart {heart:0} s");
        Assert.InRange(heart, 1.5f, 3f);
        Assert.InRange(fog, 5f, 12f);
        Assert.True(mist > 45f, $"mist assimilates in {mist:0} s: it should be slow");
    }

    [Fact]
    public void OutsideItNeverRises_AndRecovers()
    {
        var d = new Dissolution();
        d.Set(0.5f);
        d.Update(0f, 0f, 10f);
        Assert.False(d.Inside);
        Assert.Equal(0.25f, d.Value, 3);
        d.Update(2f, 3f, 10f); // a thick layer, but the feet are above it (on a rock)
        Assert.False(d.Inside);
        Assert.True(d.Value < 0.25f, "it rose with the feet above the miasma");
        d.Update(0f, 0f, 100f);
        Assert.Equal(0f, d.Value);
    }

    [Fact]
    public void MoreOfTheBodyCoveredRisesFaster()
    {
        var ankles = new Dissolution();
        var chest = new Dissolution();
        ankles.Update(1f, 0.8f, 1f); // 0.2 m over the feet
        chest.Update(1f, 0f, 1f);    // 1 m over the feet
        Assert.True(ankles.Inside && chest.Inside);
        Assert.True(chest.Value > ankles.Value * 1.5f, $"chest {chest.Value:0.000}, ankles {ankles.Value:0.000}");
    }

    [Fact]
    public void BrokenInputsChangeNothingOrCountAsOutside()
    {
        var d = new Dissolution();
        d.Set(0.5f);
        d.Update(2f, 0f, 0f);
        d.Update(2f, 0f, -1f);
        d.Update(2f, 0f, float.NaN);
        Assert.Equal(0.5f, d.Value);
        d.Update(float.NaN, float.NaN, 1f);
        Assert.False(float.IsNaN(d.Value));
        Assert.True(d.Value < 0.5f, "a NaN thickness should count as no miasma");
        d.Update(3f, 0f, 1000f); // a huge spike saturates, no overshoot
        Assert.Equal(1f, d.Value);
    }

    [Fact]
    public void InsideStartsAtTheThreshold()
    {
        var d = new Dissolution();
        d.Update(0.05f, 0f, 1f); // 0.05 m of 1.8 m = 2.8 %: under the 3 % threshold
        Assert.False(d.Inside);
        d.Update(0.06f, 0f, 1f); // 3.3 %
        Assert.True(d.Inside);
    }

    [Fact]
    public void FiveLevelsOfOneFifth()
    {
        var d = new Dissolution();
        float[] at = [0f, 0.19f, 0.2f, 0.39f, 0.4f, 0.6f, 0.8f, 0.99f, 1f];
        int[] level = [0, 0, 1, 1, 2, 3, 4, 4, 5];
        for (int k = 0; k < at.Length; k++)
        {
            d.Set(at[k]);
            Assert.Equal(level[k], d.Level);
        }
        Assert.True(d.Assimilated);
        d.Reset();
        Assert.Equal(0f, d.Value);
        Assert.False(d.Assimilated);
    }

    [Fact]
    [Trait("Category", TestCategories.Determinism)]
    public void SameExposureGivesTheSameValue()
    {
        float Run()
        {
            var d = new Dissolution();
            for (int k = 0; k < 600; k++) d.Update(MathF.Abs(MathF.Sin(k * 0.05f)) * 2.5f, 0f, 1f / 60f);
            return d.Value;
        }
        Assert.Equal(BitConverter.SingleToInt32Bits(Run()), BitConverter.SingleToInt32Bits(Run()));
    }
}
