using MiasmaGame.Simulation.Bodies;

namespace MiasmaGame.Simulation.Tests;

/// <summary>Crossing a log, played by simulated people: they see the lean late, and answer by pressing one key
/// until it is coming back.</summary>
public class BalanceTests(ITestOutputHelper output)
{
    private const float Dt = 1f / 60f, Log = 26f;

    /// <summary>Metres crossed before falling. The person reacts <paramref name="delay"/> seconds late.</summary>
    private static float Cross(float speed, float start, float delay, bool steady = false, bool corrects = true, float clumsy = 1f, Action<float, float>? each = null)
    {
        var b = new Balance { Clumsiness = clumsy };
        // Elsewhere on the log, other steps.
        b.Update(1f, start, 0f, steady: true);
        b.Reset();
        var seen = new Queue<(float Lean, float Rate)>();
        for (int k = 0; k < (int)(delay / Dt); k++) seen.Enqueue(default);
        float key = 0f, x = 0f, before = 0f;
        while (x < Log && !b.Lost)
        {
            seen.Enqueue((b.Lean, (b.Lean - before) / Dt));
            before = b.Lean;
            (float lean, float rate) = seen.Dequeue();
            if (key == 0f && MathF.Abs(lean) > 0.25f && lean * rate >= 0f) key = -MathF.Sign(lean);
            else if (key != 0f && (lean * -key < 0.08f || rate * key > 1.45f * MathF.Abs(lean))) key = 0f;
            b.Update(Dt, speed, corrects ? key : 0f, steady);
            each?.Invoke(b.Lean, x / speed);
            x += speed * Dt;
        }
        return x;
    }

    private static double Share(Func<float, float> cross) => Enumerable.Range(0, 100).Count(k => cross(k * 1.37f) >= Log) / 100.0;

    [Fact]
    public void Steady_NeverFalls_EvenPressingAnything() => Assert.Equal(1.0, Share(s => Cross(2f, s, 0.25f, steady: true, clumsy: 2f)));

    [Fact]
    public void Walking_IsCrossedByCorrecting_AndNotWithout()
    {
        double corrected = Share(s => Cross(3.4f, s, 0.25f)), slow = Share(s => Cross(3.4f, s, 0.35f)), alone = Share(s => Cross(3.4f, s, 0.25f, corrects: false));
        output.WriteLine($"walking: {corrected:P0} correcting, {slow:P0} correcting late, {alone:P0} without");
        Assert.True(corrected >= 0.97, $"only {corrected:P0} cross correcting");
        Assert.True(alone <= 0.1, $"{alone:P0} cross without doing anything");
    }

    [Fact]
    public void Running_IsAGamble()
    {
        double quick = Share(s => Cross(6.6f, s, 0.18f)), usual = Share(s => Cross(6.6f, s, 0.25f));
        output.WriteLine($"running: {quick:P0} with quick hands, {usual:P0} with usual ones");
        Assert.InRange(usual, 0.1, 0.7);
        Assert.True(quick >= usual);
    }

    /// <summary>No fall without a warning: from a lean that shows to losing it there is time to answer.</summary>
    [Fact]
    public void AWalkersFall_IsSeenComing()
    {
        float shortest = float.MaxValue;
        for (int k = 0; k < 100; k++)
        {
            float since = -1f;
            Cross(3.4f, k * 1.37f, 0.25f, corrects: false, each: (lean, t) =>
            {
                if (MathF.Abs(lean) < 0.25f) since = -1f;
                else if (since < 0f) since = t;
                if (MathF.Abs(lean) >= 1f) shortest = MathF.Min(shortest, t - since);
            });
        }
        output.WriteLine($"shortest warning {shortest:0.00} s");
        Assert.True(shortest > 0.6f, $"only {shortest:0.00} s of warning");
    }
}
