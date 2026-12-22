namespace MiasmaGame.Simulation.Tests;

/// <summary>A companion in the miasma (Milestone 6): falls, can be rescued for a while, then scars and is lost.</summary>
public class CompanionFateTests
{
    private const float Dt = 1f / 60f;

    private static void Run(CompanionFate fate, float seconds, float thickness, bool helped = false)
    {
        int ticks = (int)MathF.Round(seconds / Dt);
        for (int k = 0; k < ticks; k++) fate.Update(thickness, 0f, Dt, helped);
    }

    private static CompanionFate Fallen()
    {
        var fate = new CompanionFate();
        fate.Dissolution.Set(0.999f);
        Run(fate, 1f, 2f);
        Assert.Equal(CompanionState.Fallen, fate.State);
        return fate;
    }

    [Fact]
    public void OnItsFeetItDissolvesLikeThePlayer()
    {
        var fate = new CompanionFate();
        var player = new Dissolution();
        for (int k = 0; k < 600; k++)
        {
            fate.Update(0.8f, 0f, Dt);
            player.Update(0.8f, 0f, Dt);
        }
        Assert.Equal(player.Value, fate.Dissolution.Value);
        Assert.Equal(CompanionState.Standing, fate.State);
        Assert.Equal(0f, fate.SecondsLeft);
    }

    [Fact]
    public void WithoutHelp_ItFalls_Scars_AndIsLostForGood()
    {
        CompanionFate fate = Fallen();
        Assert.InRange(fate.SecondsLeft, 18.5f, 20f);
        Run(fate, 18f, 2f);
        Assert.Equal(CompanionState.Fallen, fate.State);
        Assert.Equal(0f, fate.Scars);
        Run(fate, 9f, 2f);
        Assert.Equal(CompanionState.Assimilating, fate.State);
        Assert.InRange(fate.Scars, 0.4f, 0.65f);
        Run(fate, 9f, 2f);
        Assert.Equal(CompanionState.Lost, fate.State);
        Assert.Equal(1f, fate.Scars);
        Run(fate, 10f, 0f, helped: true); // too late
        Assert.Equal(CompanionState.Lost, fate.State);
    }

    [Fact]
    public void RescuedInTime_ItGetsUpUnscarred()
    {
        CompanionFate fate = Fallen();
        Run(fate, 1.9f, 0.1f, helped: true);
        Assert.Equal(CompanionState.Fallen, fate.State);
        Run(fate, 0.2f, 0.1f, helped: true);
        Assert.Equal(CompanionState.Standing, fate.State);
        Assert.Equal(0f, fate.Scars);
        Assert.Equal(0.6f, fate.Dissolution.Value, 0.02f);
    }

    [Fact]
    public void RescuedLate_TheScarsStay_AndTheNextTimeTheyGoOnFromThere()
    {
        CompanionFate fate = Fallen();
        Run(fate, 26f, 2f);
        float scars = fate.Scars;
        Assert.InRange(scars, 0.3f, 0.6f);
        Run(fate, 2.1f, 0f, helped: true);
        Assert.Equal(CompanionState.Standing, fate.State);
        float kept = fate.Scars;
        Assert.InRange(kept, scars, 0.7f);
        Run(fate, 120f, 0f);
        Assert.Equal(kept, fate.Scars);

        fate.Dissolution.Set(0.999f);
        Run(fate, 21f, 2f);
        Assert.True(fate.Scars >= kept, "the scars shrank when it fell again");
        Run(fate, 16f, 2f);
        Assert.Equal(CompanionState.Lost, fate.State);
    }

    [Fact]
    public void UnderThickMiasmaItCannotBeHelped_AndLettingGoLosesTheProgress()
    {
        CompanionFate fate = Fallen();
        Run(fate, 5f, 1f, helped: true);
        Assert.Equal(CompanionState.Fallen, fate.State);
        Assert.Equal(0f, fate.Help);
        Run(fate, 1f, 0f, helped: true);
        Assert.InRange(fate.Help, 0.45f, 0.55f);
        Run(fate, 1.5f, 0f);
        Assert.Equal(0f, fate.Help);
    }

    [Fact]
    public void BrokenTimeStepsChangeNothing()
    {
        CompanionFate fate = Fallen();
        float left = fate.SecondsLeft;
        foreach (float dt in new[] { 0f, -1f, float.NaN, float.PositiveInfinity }) fate.Update(1f, 0f, dt, true);
        Assert.Equal(left, fate.SecondsLeft);
        fate.Reset();
        Assert.Equal(CompanionState.Standing, fate.State);
        Assert.Equal(0f, fate.Dissolution.Value);
    }
}
