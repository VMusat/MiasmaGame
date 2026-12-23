using MiasmaGame.Simulation.Sound;

namespace MiasmaGame.Simulation.Tests;

/// <summary>What can be known of a sound without hearing it.</summary>
public class AbilitySoundsTests
{
    public static TheoryData<string> Names => new("Focus", "Pulse", "Brush", "Rip", "Empty", "Break", "Closing", "Reaching", "Growl", "Threat", "Snap");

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
    public void TheWhistleOfAWind_IsAudible_AndLoopsWithoutAClick()
    {
        float[] low = AbilitySounds.Whistle(260f), high = AbilitySounds.Whistle(980f);
        foreach (float[] sound in new[] { low, high })
        {
            Assert.InRange(sound.Max(MathF.Abs), 0.3f, 1f);
            Assert.True(MathF.Sqrt(sound.Average(s => s * s)) > 0.03f, "too quiet");
            Assert.True(MathF.Abs(sound[0] - sound[^1]) < 0.01f);
        }
        int Turns(float[] s) => s.Zip(s.Skip(1)).Count(p => p.First < 0f != p.Second < 0f);
        Assert.True(Turns(high) > Turns(low) * 1.5, "one cannot tell one wind from another");
    }

    [Fact]
    public void TheCutHitsAtOnce()
    {
        float[] rip = AbilitySounds.Rip();
        int loudest = Array.FindIndex(rip, s => MathF.Abs(s) > 0.6f);
        Assert.InRange(loudest / (float)AbilitySounds.Rate, 0f, 0.1f);
    }
}
