namespace MiasmaGame.Simulation.Tests;

public class CompanionUneaseTests
{
    private const float Dt = 1f / 60f;

    [Fact]
    public void TheNimble_NeverFall()
    {
        var u = new CompanionUnease();
        for (int k = 0; k < 6000; k++) u.Update(Dt, 0.3f, hurried: true);
        Assert.Equal(0f, u.Value);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.7f)]
    [InlineData(1f)]
    public void Hurried_ItWarnsWellBeforeFalling(float clumsiness)
    {
        var u = new CompanionUnease();
        float t = 0f, warned = -1f;
        for (; !u.Falls && t < 60f; t += Dt)
        {
            u.Update(Dt, clumsiness, hurried: true);
            if (u.Warns) warned = t;
        }
        Assert.InRange(t, 2f, 8f);
        Assert.Equal(CompanionUnease.SecondsToFall(clumsiness), t, 0.1f);
        Assert.True(t - warned > 1.2f, $"only {t - warned:0.0} s of warning");
    }

    [Fact]
    public void WaitingForIt_CalmsItDown()
    {
        var u = new CompanionUnease();
        while (!u.Warns) u.Update(Dt, 1f, hurried: true);
        // The player takes a second to react.
        for (int k = 0; k < 60; k++) u.Update(Dt, 1f, hurried: true);
        Assert.False(u.Falls);
        for (int k = 0; k < 180; k++) u.Update(Dt, 1f, hurried: false);
        Assert.Equal(0f, u.Value);
    }
}
