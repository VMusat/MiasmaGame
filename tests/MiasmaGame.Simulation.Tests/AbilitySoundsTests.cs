using MiasmaGame.Simulation.Sound;

namespace MiasmaGame.Simulation.Tests;

/// <summary>What can be known of a sound without hearing it.</summary>
public class AbilitySoundsTests
{
    public static TheoryData<string> Names => new("Focus", "Pulse", "Brush", "Rip", "Empty", "Break", "Closing");

    private static float[] Make(string name) => (float[])typeof(AbilitySounds).GetMethod(name)!.Invoke(null, null)!;

    [Theory, MemberData(nameof(Names))]
    public void EverySound_IsAudible_NeverTooLoud_StartsAndEndsInSilence_AndIsAlwaysTheSame(string name)
    {
        float[] sound = Make(name);
        Assert.All(sound, s => Assert.True(float.IsFinite(s)));
        Assert.InRange(sound.Max(MathF.Abs), 0.3f, 1f);
        Assert.True(MathF.Sqrt(sound.Average(s => s * s)) > 0.01f, "too quiet");
        Assert.Equal(0f, sound[0]);
        Assert.Equal(0f, sound[^1]);
        Assert.Equal(sound, Make(name));
    }

    [Fact]
    public void TheCutHitsAtOnce()
    {
        float[] rip = AbilitySounds.Rip();
        int loudest = Array.FindIndex(rip, s => MathF.Abs(s) > 0.6f);
        Assert.InRange(loudest / (float)AbilitySounds.Rate, 0f, 0.1f);
    }
}
