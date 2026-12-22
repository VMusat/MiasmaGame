using System.Diagnostics;
using System.Numerics;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The high ambient layer (visual only): over the base, higher among trees, lagging, deterministic, cheap.</summary>
public class AmbientLayerTests
{
    private static (MiasmaSimulation Sim, AmbientLayer Layer) Pockets()
    {
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default);
        sim.Reset(Sim.PrototypeZones);
        var layer = new AmbientLayer(sim.Grid);
        layer.Reset(sim);
        return (sim, layer);
    }

    [Fact]
    public void ItNeverGoesBelowTheBase()
    {
        var (sim, layer) = Pockets();
        sim.WindNodes = MiasmaZone.WindForPrototype(Sim.PrototypeZones);
        for (int k = 0; k < 300; k++)
        {
            sim.Step(2);
            layer.Update(sim);
            for (int i = 0; i < layer.Top.Length; i++)
            {
                float baseTop = sim.Grid.Ground[i] + sim.Density[i];
                Assert.True(layer.Top[i] >= baseTop, $"cell {i}: high top {layer.Top[i]} under the base top {baseTop}");
            }
        }
    }

    [Fact]
    public void ItRisesHigherAmongTreesThanInTheOpen()
    {
        // The same deep layer everywhere on flat ground: only the forest changes the height.
        MiasmaGrid flat = TestWorld.Grid.WithFlatGround(0f);
        var sim = Sim.Uniform(1.5f, Sim.TransportOnly, flat);
        var layer = new AmbientLayer(flat, AmbientLayerSettings.Default with { BlurRadius = 0, Lag = 1f });
        layer.Reset(sim);
        layer.Update(sim);
        int open = 0, forest = 0;
        for (int i = 0; i < flat.Forest.Length; i++)
        {
            if (flat.Forest[i] < flat.Forest[open]) open = i;
            if (flat.Forest[i] > flat.Forest[forest]) forest = i;
        }
        float openRise = layer.Top[open] - 1.5f, forestRise = layer.Top[forest] - 1.5f;
        float expected = AmbientLayerSettings.Default.OpenHeight;
        Assert.True(Math.Abs(openRise - expected) < 0.01f, $"open rise {openRise:0.00} m, expected {expected}");
        Assert.True(forestRise > openRise + 5f, $"forest rise {forestRise:0.00} m vs open {openRise:0.00} m");
    }

    [Fact]
    public void ThereIsNoHighLayerWithoutMiasma()
    {
        var sim = Sim.Uniform(0f, Sim.TransportOnly);
        var layer = new AmbientLayer(sim.Grid);
        layer.Reset(sim);
        for (int k = 0; k < 50; k++) layer.Update(sim);
        for (int i = 0; i < layer.Top.Length; i++) Assert.Equal(sim.Grid.Ground[i], layer.Top[i]);
    }

    [Fact]
    public void ItDriftsAfterTheBaseSlowly()
    {
        var sim = Sim.Uniform(1.5f, Sim.TransportOnly, TestWorld.Grid.WithFlatGround(0f));
        var layer = new AmbientLayer(sim.Grid);
        layer.Reset(sim);
        int centre = sim.Grid.Index(64, 64);
        layer.Update(sim);
        float first = layer.Top[centre] - 1.5f;
        for (int k = 0; k < 200; k++) layer.Update(sim);
        float settled = layer.Top[centre] - 1.5f;
        Assert.True(first < 0.1f * settled, $"after one update it rose {first:0.00} m of {settled:0.00} m: no lag");
        Assert.True(settled > 2.5f, $"it only rose {settled:0.00} m after 20 s");
    }

    [Fact]
    public void FrostStaysWhereTheMiasmaWasThenMelts()
    {
        var sim = Sim.Uniform(0f, Sim.TransportOnly);
        int cell = sim.Grid.Index(70, 70), elsewhere = sim.Grid.Index(20, 20);
        sim.Density[cell] = 1f;
        var layer = new AmbientLayer(sim.Grid);
        layer.Reset(sim);
        layer.Update(sim);
        Assert.Equal(1f, layer.Frost[cell], 3);
        Assert.Equal(0f, layer.Frost[elsewhere]);
        Assert.Equal(sim.Grid.Ground[cell] + 1f, layer.FrostTop[cell], 3);

        sim.Density[cell] = 0f; // the miasma moves away
        for (int k = 0; k < 50; k++) layer.Update(sim); // 5 s
        Assert.True(layer.Frost[cell] > 0.7f, $"frost melted too fast: {layer.Frost[cell]:0.00} after 5 s");
        for (int k = 0; k < 1500; k++) layer.Update(sim); // 2.5 min
        Assert.True(layer.Frost[cell] < 0.01f, $"frost never melts: {layer.Frost[cell]:0.00}");
        Assert.True(layer.FrostTop[cell] - sim.Grid.Ground[cell] < 0.01f, "the frost's height did not come down");
    }

    [Fact]
    [Trait("Category", TestCategories.Determinism)]
    public void SameBaseGivesTheSameBits()
    {
        float[] Run()
        {
            var (sim, layer) = Pockets();
            for (int k = 0; k < 100; k++)
            {
                sim.Step(2);
                layer.Update(sim);
            }
            return [.. layer.Top, .. layer.Frost, .. layer.FrostTop];
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    [Trait("Category", TestCategories.Performance)]
    public void UpdateAllocatesNothingAndFitsTheBudget()
    {
        var (sim, layer) = Pockets();
        layer.Update(sim);
        var watch = new Stopwatch(); // created before counting: a Stopwatch is an allocation itself
        long before = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        for (int k = 0; k < 200; k++) layer.Update(sim);
        watch.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        double ms = watch.Elapsed.TotalMilliseconds / 200;
        Assert.Equal(0, allocated);
        TestContext.Current.TestOutputHelper?.WriteLine($"AmbientLayer.Update at 128²: {ms:0.000} ms");
#if !DEBUG
        Assert.True(ms <= 0.2, $"{ms:0.000} ms per update at 128² (budget 0.2 ms)");
#endif
    }
}

/// <summary>Lines of sight through the base layer (the character's silhouette in the fog).</summary>
public class LineOfSightTests
{
    [Fact]
    public void MetresInside_CountsOnlyThePartUnderTheLayersTop()
    {
        var sim = Sim.Uniform(0f, Sim.TransportOnly, TestWorld.Grid.WithFlatGround(0f));
        for (int x = 40; x < 60; x++)
        {
            for (int z = 0; z < 128; z++) sim.Density[sim.Grid.Index(x, z)] = 2f; // a 20 m wide, 2 m deep band
        }
        // Along the ground at 1 m, crossing the band: 20 m inside.
        Assert.Equal(20f, sim.MetresInside(new Vector3(30f, 1f, 64f), new Vector3(70f, 1f, 64f), 400), 0.2f);
        // Above the band's top: nothing.
        Assert.Equal(0f, sim.MetresInside(new Vector3(30f, 3f, 64f), new Vector3(70f, 3f, 64f), 400));
        // Outside the band: nothing.
        Assert.Equal(0f, sim.MetresInside(new Vector3(10f, 1f, 64f), new Vector3(30f, 1f, 64f)));
        Assert.Equal(0f, sim.MetresInside(new Vector3(10f, 1f, 64f), new Vector3(10f, 1f, 64f)));
    }
}
