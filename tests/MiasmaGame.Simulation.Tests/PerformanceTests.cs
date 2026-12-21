using System.Diagnostics;

namespace MiasmaGame.Simulation.Tests;

/// <summary>
/// The per-step budget of the miasma (risk S2, experiments/miasma-models/REPORT.md): ≤ 1 ms at 128² and ≤ 2 ms at 256²
/// on one thread, no allocation per step. Times only mean something in Release:
/// <c>dotnet test -c Release --filter "Category=Performance"</c>. In Debug the timing tests are skipped.
/// </summary>
[Trait("Category", TestCategories.Performance)]
public class PerformanceTests
{
    private static MiasmaSimulation Prepared(MiasmaGrid grid)
    {
        var sim = new MiasmaSimulation(grid, MiasmaSettings.Default);
        Array.Fill(sim.Density, 0.5f);
        sim.Step(100); // warm-up (tiered JIT) and a moving layer
        return sim;
    }

    private static double MillisecondsPerStep(MiasmaSimulation sim, int steps)
    {
        var watch = Stopwatch.StartNew();
        sim.Step(steps);
        return watch.Elapsed.TotalMilliseconds / steps;
    }

    private static void RequireRelease()
    {
#if DEBUG
        Assert.Skip("Timing budgets are checked in Release only: dotnet test -c Release --filter \"Category=Performance\"");
#endif
    }

    [Fact]
    public void Step_At128_IsWithinOneMillisecond()
    {
        RequireRelease();
        double ms = MillisecondsPerStep(Prepared(TestWorld.Grid), 2000);
        TestContext.Current.TestOutputHelper?.WriteLine($"128²: {ms:0.000} ms per step");
        Assert.True(ms <= 1.0, $"{ms:0.000} ms per step at 128² (budget 1 ms)");
    }

    [Fact]
    public void Step_At256_IsWithinTwoMilliseconds()
    {
        RequireRelease();
        double ms = MillisecondsPerStep(Prepared(TestWorld.Grid.MirrorTiled(256)), 500);
        TestContext.Current.TestOutputHelper?.WriteLine($"256²: {ms:0.000} ms per step");
        Assert.True(ms <= 2.0, $"{ms:0.000} ms per step at 256² (budget 2 ms)");
    }

    [Fact]
    public void ReadAhead_TenSecondsAt128_IsWithinOneHundredMilliseconds()
    {
        RequireRelease();
        MiasmaSimulation sim = Prepared(TestWorld.Grid);
        var future = new MiasmaSimulation(sim.Grid, sim.Settings);
        var watch = Stopwatch.StartNew();
        sim.CopyTo(future);
        future.Step(Sim.Steps(10f));
        double ms = watch.Elapsed.TotalMilliseconds;
        TestContext.Current.TestOutputHelper?.WriteLine($"Read (copy + 10 s ahead): {ms:0.0} ms");
        Assert.True(ms <= 100.0, $"{ms:0.0} ms to copy and run 10 s ahead (budget 100 ms)");
    }

    [Fact]
    public void Step_AllocatesNothing()
    {
        MiasmaSimulation sim = Prepared(TestWorld.Grid);
        var future = new MiasmaSimulation(sim.Grid, sim.Settings);
        long before = GC.GetAllocatedBytesForCurrentThread();
        sim.Step(200);
        sim.CopyTo(future);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }
}
