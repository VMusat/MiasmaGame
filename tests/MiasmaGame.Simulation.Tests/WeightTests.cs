using MiasmaGame.Simulation.Bodies;

namespace MiasmaGame.Simulation.Tests;

public class WeightTests
{
    [Theory]
    [InlineData(1.2f, 7f, WeightAction.None)] // a jump on the level
    [InlineData(1.8f, 4.5f, WeightAction.Heavy)]
    [InlineData(3f, 2f, WeightAction.Hands)]
    [InlineData(3f, 6f, WeightAction.Roll)]
    public void ALanding_WeighsByItsHeight(float fallen, float speed, WeightAction expected)
    {
        var w = new Weight();
        w.Landed(fallen, speed);
        Assert.Equal(expected, w.Action);
        float t = 0f;
        for (; w.Action != WeightAction.None; t += 0.02f) w.Update(0.02f, 0f, speed);
        Assert.True(t <= 1f, $"it takes {t:0.0} s");
        Assert.Equal(1f, w.Pace);
    }

    [Fact]
    public void Walking_NeverStumblesOrSlips()
    {
        var w = new Weight();
        for (int k = 0; k < 3000; k++)
        {
            w.Stepped(0.42f, 4.5f);
            w.Update(0.02f, 44f, 4.5f);
            Assert.Equal(WeightAction.None, w.Action);
        }
    }

    [Fact]
    public void Running_StumblesOnRealStepsOnly_WithARespiteBetween()
    {
        var w = new Weight();
        w.Stepped(0.12f, 7f);
        Assert.Equal(WeightAction.None, w.Action);
        float last = -100f;
        for (float t = 0f; t < 30f; t += 0.02f)
        {
            int before = w.Counts[(int)WeightAction.Stumble];
            w.Stepped(0.35f, 7f);
            if (w.Counts[(int)WeightAction.Stumble] > before)
            {
                Assert.True(t - last >= 4.9f, $"{t - last:0.0} s after the last one");
                last = t;
            }
            w.Update(0.02f, 0f, 7f);
        }
        Assert.InRange(w.Counts[(int)WeightAction.Stumble], 5, 7);
    }
}
