namespace MiasmaGame.Simulation.Tests;

public class HealthTests
{
    [Fact]
    public void FourBitesOfAQuarterEndIt()
    {
        var health = new Health();
        for (int k = 0; k < 3; k++) health.Hurt(25f);
        Assert.False(health.Empty);
        Assert.Equal(0.25f, health.Share);
        Assert.Equal(25f, health.Hurt(40f));
        Assert.True(health.Empty);
        Assert.Equal(4, health.Wounds);
        Assert.Equal(0f, health.Hurt(10f));
    }

    [Fact]
    public void ItOnlyComesBackAtARefuge_AndNotAtOnce()
    {
        var health = new Health();
        health.Hurt(50f);
        for (int k = 0; k < 600; k++) health.Update(0.1f, resting: false);
        Assert.Equal(50f, health.Current);
        health.Hurt(10f);
        for (int k = 0; k < 40; k++) health.Update(0.1f, resting: true);
        Assert.Equal(40f, health.Current);
        for (int k = 0; k < 100; k++) health.Update(0.1f, resting: true);
        Assert.InRange(health.Current, 55f, 61f);
    }

    [Fact]
    public void ACompanionWithNoLifeFalls_AndGetsUpWithSome()
    {
        var fate = new CompanionFate();
        fate.Health.Hurt(100f);
        fate.Update(0f, 0f, 0.1f);
        Assert.Equal(CompanionState.Fallen, fate.State);
        for (int k = 0; k < 25; k++) fate.Update(0f, 0f, 0.1f, helped: true);
        Assert.Equal(CompanionState.Standing, fate.State);
        Assert.InRange(fate.Health.Share, 0.3f, 0.5f);
        Assert.True(fate.Dissolution.Value < 0.01f); // it was not the miasma: it is not dissolved for it
    }
}
