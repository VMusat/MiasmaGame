using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>Helpers shared by the simulation tests.</summary>
internal static class Sim
{
    /// <summary>Only transport: no growth, no fading of thin films (the amount must not change at all).</summary>
    public static readonly MiasmaSettings TransportOnly = MiasmaSettings.Default with { GrowthRate = 0f, ThinThreshold = 0f, AmbientWind = 0f };

    /// <summary>Transport with the ambient wind blowing (it must not change the amount either).</summary>
    public static readonly MiasmaSettings TransportWithWind = MiasmaSettings.Default with { GrowthRate = 0f, ThinThreshold = 0f };

    public static IReadOnlyList<MiasmaZone> PrototypeZones => MiasmaZone.ForPrototype(TestWorld.World, TestWorld.Grid);

    /// <summary>Total within a radius of a world point (m³).</summary>
    public static double AmountWithin(MiasmaSimulation sim, Vector2 at, float radius)
    {
        double inside = 0;
        for (int z = 0; z < sim.Grid.Size; z++)
        {
            for (int x = 0; x < sim.Grid.Size; x++)
            {
                if (Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), at) < radius) inside += sim.Density[sim.Grid.Index(x, z)];
            }
        }
        return inside;
    }

    public static int Steps(float seconds, MiasmaSettings? settings = null) =>
        (int)MathF.Round(seconds / (settings ?? MiasmaSettings.Default).Dt);

    public static MiasmaSimulation Uniform(float thickness, MiasmaSettings settings, MiasmaGrid? grid = null)
    {
        var sim = new MiasmaSimulation(grid ?? TestWorld.Grid, settings);
        Array.Fill(sim.Density, thickness);
        return sim;
    }

    /// <summary>Mean thickness over the cells whose centre is within a radius of a world point.</summary>
    public static float MeanWithin(MiasmaSimulation sim, Vector2 at, float radius)
    {
        double sum = 0;
        int cells = 0;
        for (int z = 0; z < sim.Grid.Size; z++)
        {
            for (int x = 0; x < sim.Grid.Size; x++)
            {
                if (Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), at) >= radius) continue;
                sum += sim.Density[sim.Grid.Index(x, z)];
                cells++;
            }
        }
        return (float)(sum / cells);
    }

    /// <summary>Share of the total mass within a radius of a world point.</summary>
    public static double ShareWithin(MiasmaSimulation sim, Vector2 at, float radius)
    {
        double inside = 0;
        for (int z = 0; z < sim.Grid.Size; z++)
        {
            for (int x = 0; x < sim.Grid.Size; x++)
            {
                if (Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), at) < radius) inside += sim.Density[sim.Grid.Index(x, z)];
            }
        }
        return inside / sim.Mass();
    }

    /// <summary>Root-mean-square distance of the mass from a point: how far a blob has spread.</summary>
    public static double SpreadRadius(MiasmaSimulation sim, Vector2 from)
    {
        double sum = 0, mass = 0;
        for (int z = 0; z < sim.Grid.Size; z++)
        {
            for (int x = 0; x < sim.Grid.Size; x++)
            {
                float h = sim.Density[sim.Grid.Index(x, z)];
                sum += h * Vector2.DistanceSquared(new Vector2(x + 0.5f, z + 0.5f), from);
                mass += h;
            }
        }
        return Math.Sqrt(sum / mass);
    }

    /// <summary>Applies a clean Cut, a torn Cut, Whirl, Spin and Push at fixed places (the same every time).</summary>
    public static void AllForces(MiasmaSimulation sim)
    {
        sim.Cut(new Vector2(20f, 30f), new Vector2(40f, 30f), 3f, 4f);
        sim.Cut(new Vector2(30f, 60f), new Vector2(45f, 70f), 3.5f, 9f, 0.8f, seed: 7);
        sim.Whirl(new Vector2(60f, 30f), 6f, 4f);
        sim.Spin(new Vector2(85f, 30f), 6f, 4f);
        sim.Push(new Vector2(50f, 60f), new Vector2(1f, 0f), 1.5f, 1.4f);
    }
}

[Trait("Category", TestCategories.Conservation)]
public class ConservationTests
{
    [Fact]
    public void MovingIt_NeverCreatesOrDestroysIt()
    {
        var sim = Sim.Uniform(1f, Sim.TransportOnly);
        double before = sim.Mass();
        for (int k = 0; k < 2400; k++)
        {
            if (k % 100 < 30) Sim.AllForces(sim);
            sim.Step();
        }
        double error = Math.Abs(sim.Mass() - before) / before;
        Assert.True(error <= 1e-6, $"relative mass error {error:E2} after 2400 steps with forces");
        Assert.True(sim.MinDensity() >= 0f, $"negative density {sim.MinDensity()}");
    }

    [Fact]
    public void TheAmbientWind_MovesItWithoutChangingTheAmount()
    {
        var sim = Sim.Uniform(1f, Sim.TransportWithWind);
        var still = Sim.Uniform(1f, Sim.TransportOnly);
        double before = sim.Mass();
        sim.Step(2400);
        still.Step(2400);
        double error = Math.Abs(sim.Mass() - before) / before;
        Assert.True(error <= 1e-6, $"relative mass error {error:E2} with ambient wind");
        Assert.True(sim.MinDensity() >= 0f, $"negative density {sim.MinDensity()}");
        double difference = 0;
        for (int i = 0; i < sim.Density.Length; i++) difference += Math.Abs(sim.Density[i] - still.Density[i]);
        Assert.True(difference / before > 0.01, $"the wind moved only {difference / before:P2} of the miasma");
    }

    [Fact]
    public void WindNodesAndATornCut_MoveItWithoutChangingTheAmount()
    {
        var sim = Sim.Uniform(1f, Sim.TransportWithWind);
        sim.WindNodes = MiasmaZone.WindForPrototype(Sim.PrototypeZones);
        double before = sim.Mass();
        for (int k = 0; k < 2400; k++)
        {
            if (k % 200 < 40) sim.Cut(new Vector2(30f, 60f), new Vector2(45f, 70f), 3.5f, 9f, 0.8f, k / 200);
            sim.Step();
        }
        double error = Math.Abs(sim.Mass() - before) / before;
        Assert.True(error <= 1e-6, $"relative mass error {error:E2}");
        Assert.True(sim.MinDensity() >= 0f, $"negative density {sim.MinDensity()}");
    }

    [Fact]
    public void WithGrowthReleasesAndFading_MassIsTheInitialPlusTheNetChange()
    {
        // Every rule that changes the amount and every force at once, wind nodes included.
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default with { GrowthRate = 0.01f });
        sim.Reset(Sim.PrototypeZones);
        sim.WindNodes = MiasmaZone.WindForPrototype(Sim.PrototypeZones);
        double initial = sim.Mass();
        Assert.True(initial > 100, $"initial mist {initial:0} m³");
        for (int k = 0; k < 2400; k++)
        {
            if (k == 100) sim.Release(new Vector2(60f, 60f), 4f, 2f);
            if (k % 100 < 20) Sim.AllForces(sim);
            sim.Step();
        }
        Assert.True(sim.Grown > 0, "it grew");
        Assert.True(sim.Released > 0, "a release was counted");
        Assert.True(sim.Dissipated > 0, "thin films faded");
        double expected = initial + sim.NetChange;
        double error = Math.Abs(sim.Mass() - expected) / expected;
        Assert.True(error <= 1e-6, $"relative mass error {error:E2}");
    }

    [Theory]
    [InlineData(0.02f, 1)]
    [InlineData(0.3f, 2)]
    [InlineData(4f, 3)]
    public void ExtremeForces_NeverMakeItNegativeOrChangeTheAmount(float thickness, int seed)
    {
        // Far beyond anything the game sends: a torn Cut at 60 m/s, a whirl and a spin at 40 m/s, on a thin film,
        // a mist and a deep layer, with the wind nodes on top.
        var sim = Sim.Uniform(thickness, Sim.TransportWithWind);
        sim.WindNodes = MiasmaZone.WindForPrototype(Sim.PrototypeZones);
        double before = sim.Mass();
        float worst = 0f;
        for (int k = 0; k < 600; k++)
        {
            sim.Cut(new Vector2(40f, 40f), new Vector2(90f, 80f), 6f, 60f, 1f, seed + k / 50);
            sim.Whirl(new Vector2(64f, 64f), 10f, 40f);
            sim.Spin(new Vector2(30f, 90f), 10f, 40f);
            sim.Step();
            worst = MathF.Min(worst, sim.MinDensity());
        }
        Assert.True(worst >= 0f, $"negative density {worst}");
        double error = Math.Abs(sim.Mass() - before) / before;
        Assert.True(error <= 1e-6, $"relative mass error {error:E2}");
    }

    [Fact]
    public void Release_AddsExactlyWhatItReports()
    {
        var sim = new MiasmaSimulation(TestWorld.Grid, Sim.TransportOnly);
        double added = sim.Release(new Vector2(64f, 64f), 4f, 2f);
        Assert.Equal(added, sim.Mass(), 6);
        Assert.Equal(added, sim.Released, 9);
    }
}

[Trait("Category", TestCategories.Determinism)]
public class DeterminismTests
{
    private static ulong Run(int steps)
    {
        // Zones with sources, wind nodes, growth, a release and every force (torn Cut included).
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default with { GrowthRate = 0.01f });
        sim.Reset(Sim.PrototypeZones);
        sim.WindNodes = MiasmaZone.WindForPrototype(Sim.PrototypeZones);
        for (int k = 0; k < steps; k++)
        {
            if (k == 50) sim.Release(new Vector2(60f, 60f), 4f, 2f);
            if (k % 60 < 20) Sim.AllForces(sim);
            sim.Step();
        }
        return sim.Hash();
    }

    [Fact]
    public void SameStartAndInputs_GiveTheSameBits()
    {
        Assert.Equal(Run(600), Run(600));
    }

    [Fact]
    public void ACopyRunAhead_MatchesTheRealFuture()
    {
        // What the Read ability relies on: a clone simulated ahead shows exactly what will happen.
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default);
        sim.Reset(Sim.PrototypeZones);
        sim.WindNodes = MiasmaZone.WindForPrototype(Sim.PrototypeZones);
        Sim.AllForces(sim);
        sim.Step(100);
        MiasmaSimulation future = sim.Clone();
        future.Step(Sim.Steps(10f));
        sim.Step(Sim.Steps(10f));
        Assert.Equal(sim.Hash(), future.Hash());
        Assert.Equal(sim.StepCount, future.StepCount);
    }

    [Fact]
    public void Reset_AlwaysGivesTheSameStart()
    {
        var a = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default);
        var b = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default);
        a.Reset(Sim.PrototypeZones);
        b.Release(new Vector2(30f, 30f), 5f, 1f);
        b.Step(10);
        b.Reset(Sim.PrototypeZones);
        Assert.Equal(a.Hash(), b.Hash());
    }
}

public class StabilityTests
{
    /// <summary>The worst case of the comparison: 1.5 m everywhere, one minute. No oscillation, nothing negative.</summary>
    [Theory]
    [InlineData(0.05f)]
    [InlineData(0.1f)]
    public void ThickLayerEverywhere_SettlesWithoutOscillating(float dt)
    {
        var settings = Sim.TransportOnly with { Dt = dt };
        var sim = Sim.Uniform(1.5f, settings);
        sim.Step(Sim.Steps(60f, settings) - 10);
        float[] before = (float[])sim.Density.Clone();
        sim.Step(10);
        double jitter = 0;
        for (int i = 0; i < before.Length; i++) jitter += Math.Abs(sim.Density[i] - before[i]);
        jitter /= before.Length * 10.0;

        Assert.True(sim.MinDensity() >= 0f, $"negative density {sim.MinDensity()}");
        Assert.False(float.IsNaN(sim.MaxDensity()), "NaN");
        Assert.True(sim.MaxDensity() < 8f, $"runaway pile {sim.MaxDensity():0.0} m");
        Assert.True(jitter < 1e-3, $"still moving {jitter:E2} m per step after a minute");
    }
}

/// <summary>How it moves: downhill, held by the forest, cut and blown.</summary>
public class BehaviourTests
{
    private static WorldLayout Layout => TestWorld.World.Layout;

    [Fact]
    public void ALayerEverywhere_DrainsIntoTheHollowAndLeavesTheClearing()
    {
        var sim = Sim.Uniform(0.5f, Sim.TransportOnly);
        sim.Step(Sim.Steps(60f));
        float clearing = Sim.MeanWithin(sim, Layout.ClearingCenter, Layout.ClearingRadius * 0.8f);
        float hollow = Sim.MeanWithin(sim, Layout.HollowCenter, Layout.HollowRadius * 0.5f);
        Assert.True(clearing < 0.05f, $"clearing still holds {clearing:0.000} m");
        // The forest holds part of the layer where it is (ForestYield), so the hollow gathers ~2.7 × the mean, not more.
        Assert.True(hollow > 2f * 0.5f, $"hollow holds only {hollow:0.00} m (map mean 0.5 m)");
    }

    [Fact]
    [Trait("Category", TestCategories.Slow)]
    public void ABlobOnTheHillFlank_RunsDownToTheHollow()
    {
        var sim = new MiasmaSimulation(TestWorld.Grid, Sim.TransportOnly);
        sim.Release(new Vector2(70f, 98f), 8f, 2.5f); // the prototype's release on the hill's east flank
        sim.Step(Sim.Steps(300f));
        double share = Sim.ShareWithin(sim, Layout.HollowCenter, Layout.HollowRadius);
        // The forest on the flank holds the thin front back (ForestYield): ~20 % arrives in 5 minutes, 54 % without it.
        Assert.True(share > 0.15, $"only {share:P0} reached the hollow in 5 minutes");
    }

    [Fact]
    public void TheForest_HoldsItBackComparedWithOpenGround()
    {
        MiasmaGrid flat = TestWorld.Grid.WithFlatGround(Layout.BaseHeight);
        Vector2 open = MostOpen(flat), forest = DeepestForest(flat);
        double Spread(Vector2 at)
        {
            var sim = new MiasmaSimulation(flat, Sim.TransportOnly);
            sim.Release(at, 3f, 2.5f);
            sim.Step(Sim.Steps(20f));
            return Sim.SpreadRadius(sim, at);
        }
        double inOpen = Spread(open), inForest = Spread(forest);
        Assert.True(inForest < 0.9 * inOpen, $"spread after 20 s: forest {inForest:0.0} m, open {inOpen:0.0} m");
    }

    [Fact]
    public void ACut_OpensACorridorThatClosesAgain()
    {
        MiasmaGrid flat = TestWorld.Grid.WithFlatGround(Layout.BaseHeight);
        var sim = Sim.Uniform(1f, Sim.TransportOnly, flat);
        Vector2 at = MostOpen(flat), a = at - new Vector2(6f, 0f), b = at + new Vector2(6f, 0f);
        sim.Step(Sim.Steps(5f));
        float before = Sim.MeanWithin(sim, at, 1.5f);
        for (int k = 0; k < Sim.Steps(1.5f); k++)
        {
            sim.Cut(a, b, 3f, 4f);
            sim.Step();
        }
        float opened = Sim.MeanWithin(sim, at, 1.5f);
        sim.Step(Sim.Steps(15f));
        float closed = Sim.MeanWithin(sim, at, 1.5f);
        Assert.True(opened < 0.3f * before, $"the corridor holds {opened / before:P0} right after the cut");
        Assert.True(closed > 0.8f * before, $"the corridor holds only {closed / before:P0} 15 s later");
    }

    /// <summary>
    /// Valentin (2026-12-21): in the forest it gathers in dense pockets, on open ground it spreads thin. The same blob
    /// on flat ground, two minutes later: thicker and more compact among trees than in the open.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Slow)]
    public void InTheForest_ItGathersDense_InTheOpen_ItSpreadsThin()
    {
        MiasmaGrid flat = TestWorld.Grid.WithFlatGround(Layout.BaseHeight);
        (float Peak, int Area) Blob(Vector2 at)
        {
            var sim = new MiasmaSimulation(flat, MiasmaSettings.Default);
            sim.Release(at, 6f, 1.2f);
            sim.Step(Sim.Steps(120f));
            float peak = 0f;
            int area = 0;
            for (int z = 0; z < flat.Size; z++)
            {
                for (int x = 0; x < flat.Size; x++)
                {
                    if (Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), at) >= 15f) continue;
                    float h = sim.Density[flat.Index(x, z)];
                    peak = MathF.Max(peak, h);
                    if (h > 0.05f) area++;
                }
            }
            return (peak, area);
        }
        var forest = Blob(DeepestForest(flat));
        var open = Blob(MostOpen(flat));
        Assert.True(forest.Peak > 2f * open.Peak, $"peak: forest {forest.Peak:0.00} m, open {open.Peak:0.00} m");
        Assert.True(forest.Area < open.Area, $"area above 5 cm: forest {forest.Area}, open {open.Area} cells");
    }

    /// <summary>A breathing wind node clears its middle and fills it again, in cycles (Valentin, 2026-12-21).</summary>
    [Fact]
    public void ABreathingWindNode_ClearsAndFillsItsMiddleInCycles()
    {
        MiasmaGrid flat = TestWorld.Grid.WithFlatGround(Layout.BaseHeight);
        Vector2 at = MostOpen(flat);
        var settings = Sim.TransportOnly with { ForestYield = 0f };
        var sim = Sim.Uniform(0.8f, settings, flat);
        const float period = 40f;
        sim.WindNodes = [new WindNode("test breath", at, 14f, WindKind.Breath, 2f, period)];
        sim.Step(Sim.Steps(period / 2f, settings)); // end of the outward half
        float cleared = Sim.MeanWithin(sim, at, 3f);
        sim.Step(Sim.Steps(period / 2f, settings)); // end of the inward half
        float filled = Sim.MeanWithin(sim, at, 3f);
        Assert.True(cleared < 0.8f * 0.8f, $"middle holds {cleared:0.00} m after breathing out (from 0.8)");
        Assert.True(filled > 1.3f * cleared, $"middle holds {filled:0.00} m after breathing in, {cleared:0.00} m before");
    }

    /// <summary>A torn Cut (turbulence) opens a ragged corridor, not a clean strip: its edge wavers along the line.</summary>
    [Fact]
    public void ATornCut_OpensARaggedCorridor()
    {
        MiasmaGrid flat = TestWorld.Grid.WithFlatGround(Layout.BaseHeight);
        Vector2 at = MostOpen(flat);
        float Roughness(float turbulence)
        {
            var sim = Sim.Uniform(1f, Sim.TransportOnly with { ForestYield = 0f }, flat);
            for (int k = 0; k < Sim.Steps(1f); k++)
            {
                sim.Cut(at - new Vector2(8f, 0f), at + new Vector2(8f, 0f), 3.5f, 9f, turbulence, 7);
                sim.Step();
            }
            // Thickness along a line 2.5 m beside the cut: a clean strip gives the same value all along.
            var values = Enumerable.Range(-6, 13).Select(dx => sim.DensityAt(at + new Vector2(dx, 2.5f))).ToArray();
            float mean = values.Average();
            return values.Select(v => MathF.Abs(v - mean)).Average();
        }
        float clean = Roughness(0f), torn = Roughness(0.8f);
        Assert.True(torn > 2f * clean + 0.01f, $"edge variation: torn {torn:0.000} m, clean {clean:0.000} m");
    }

    [Fact]
    public void AThinFilm_FadesAwayAndIsCounted()
    {
        // On flat ground, so the film cannot gather into puddles thicker than the threshold.
        // ... and without wind, which would gather it too.
        var sim = Sim.Uniform(0.03f, MiasmaSettings.Default with { AmbientWind = 0f }, TestWorld.Grid.WithFlatGround(Layout.BaseHeight));
        double initial = sim.Mass();
        sim.Step(Sim.Steps(120f));
        // A little gathers above the threshold at the clearing's rim (the determination pushes it there) and stays.
        Assert.True(sim.Mass() < 0.05 * initial, $"{sim.Mass() / initial:P1} of the film is left after 2 minutes");
        Assert.Equal(initial - sim.Mass(), sim.Dissipated, 1);
    }

    private static Vector2 MostOpen(MiasmaGrid grid) => BestCell(grid, forest => -forest);

    private static Vector2 DeepestForest(MiasmaGrid grid) => BestCell(grid, forest => forest);

    /// <summary>The cell (away from the borders and the clearing) whose 5 m surroundings score best on forest density.</summary>
    private static Vector2 BestCell(MiasmaGrid grid, Func<float, float> score)
    {
        Vector2 best = default;
        float bestScore = float.MinValue;
        for (int z = 12; z < grid.Size - 12; z += 2)
        {
            for (int x = 12; x < grid.Size - 12; x += 2)
            {
                var centre = new Vector2(x + 0.5f, z + 0.5f);
                if (Vector2.Distance(centre, Layout.ClearingCenter) < Layout.ClearingRadius + 15f) continue;
                float sum = 0f;
                for (int dz = -5; dz <= 5; dz++)
                    for (int dx = -5; dx <= 5; dx++) sum += grid.Forest[grid.Index(x + dx, z + dz)];
                float s = score(sum);
                if (s > bestScore) { bestScore = s; best = centre; }
            }
        }
        return best;
    }
}

/// <summary>The placed pockets over a long time (its own class: xUnit runs classes side by side, and these are the slowest).</summary>
public class PocketsStayTests
{
    private static WorldLayout Layout => TestWorld.World.Layout;

    /// <summary>
    /// Risk S8 and Valentin's rules (2026-12-21): the prototype's pockets, placed by level design, settle and stay.
    /// After 15 simulated minutes the amount has levelled off, each pocket keeps most of its miasma, the clearing is
    /// clear and the books balance (only thin films faded).
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Slow)]
    public void PlacedPockets_SettleAndStay()
    {
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default);
        IReadOnlyList<MiasmaZone> zones = Sim.PrototypeZones;
        sim.Reset(zones);
        double initial = sim.Mass();
        double[] start = zones.Select(z => Sim.AmountWithin(sim, z.Center, z.Radius + 2f)).ToArray();
        sim.Step(Sim.Steps(10f * 60f));
        double at10 = sim.Mass();
        sim.Step(Sim.Steps(5f * 60f));
        double at15 = sim.Mass();

        // The ambient wind keeps teasing thin wisps out of the pockets, which fade: a slow leak (~0.5 % per minute),
        // to be balanced by level design (sources, or less wind). Without wind the amount levels off (< 1 %).
        Assert.True(Math.Abs(at15 - at10) / at15 < 0.03, $"amount still changing: {at10:0} → {at15:0} m³ in the last 5 minutes");
        for (int k = 0; k < zones.Count; k++)
        {
            double kept = Sim.AmountWithin(sim, zones[k].Center, zones[k].Radius + 2f) / start[k];
            Assert.True(kept > 0.5, $"{zones[k].Name} kept only {kept:P0}");
        }
        float clearing = Sim.MeanWithin(sim, Layout.ClearingCenter, Layout.ClearingRadius * 0.8f);
        Assert.True(clearing < 0.05f, $"clearing holds {clearing:0.000} m");
        Assert.True(sim.MinDensity() >= 0f, $"negative density {sim.MinDensity()}");
        // Float rounding of the transport alone gives ~3e-5 here (little mass, thick pools moving); 1e-4 still catches
        // any real leak.
        double error = Math.Abs(at15 - (initial + sim.NetChange)) / at15;
        Assert.True(error <= 1e-4, $"relative mass error {error:E2}");
    }
}

/// <summary>What holds a pocket, and what keeps it moving.</summary>
public class PocketHoldTests
{
    [Fact]
    [Trait("Category", TestCategories.Slow)]
    public void TheForest_HoldsAPocketThatWouldOtherwiseDrainAway()
    {
        MiasmaZone pocket = Sim.PrototypeZones[1] with { Refill = 0f }; // no source: measure the hold alone
        double Kept(MiasmaSettings settings)
        {
            var sim = new MiasmaSimulation(TestWorld.Grid, settings);
            sim.Reset([pocket]);
            double start = Sim.AmountWithin(sim, pocket.Center, pocket.Radius + 2f);
            sim.Step(Sim.Steps(10f * 60f));
            return Sim.AmountWithin(sim, pocket.Center, pocket.Radius + 2f) / start;
        }
        // Two separate simulations over the same read-only grid.
        double held = 0, free = 0;
        Parallel.Invoke(
            () => held = Kept(MiasmaSettings.Default),
            () => free = Kept(MiasmaSettings.Default with { ForestYield = 0f, ForestAttraction = 0f, ForestThickening = 0f }));
        Assert.True(held > 0.5, $"held pocket kept {held:P0}");
        Assert.True(free < 0.2, $"without the forest's hold, pull and thickening it kept {free:P0}");
    }

    /// <summary>
    /// Valentin (2026-12-21): the miasma must always move, in cycles the player can learn. With the prototype's wind
    /// nodes, long after the start, the hollow's middle still swings between thin and thick every breath.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Slow)]
    public void ThePrototypesWind_KeepsCyclingLongAfterTheStart()
    {
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default);
        IReadOnlyList<MiasmaZone> zones = Sim.PrototypeZones;
        sim.Reset(zones);
        sim.WindNodes = MiasmaZone.WindForPrototype(zones);
        sim.Step(Sim.Steps(240f)); // four minutes of miasma time
        float min = float.MaxValue, max = 0f;
        for (int k = 0; k < Sim.Steps(24f); k++) // two breaths
        {
            sim.Step();
            float v = Sim.MeanWithin(sim, zones[0].Center, 3f);
            min = MathF.Min(min, v);
            max = MathF.Max(max, v);
        }
        Assert.True(max > 2f * min + 0.5f, $"the hollow's middle only swings {min:0.00}–{max:0.00} m after four minutes");
    }
}

/// <summary>Rules that change the amount: growth and sources.</summary>
public class LevelAmountTests
{
    private static WorldLayout Layout => TestWorld.World.Layout;

    [Fact]
    [Trait("Category", TestCategories.Slow)]
    public void Growth_WhenOn_HappensInTheForestNotInTheClearing()
    {
        // Off in the prototype (level design places the miasma), kept for events: it must still behave.
        // Every rule that changes the amount and every force at once, wind nodes included.
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default with { GrowthRate = 0.01f });
        sim.Reset(Sim.PrototypeZones);
        sim.WindNodes = MiasmaZone.WindForPrototype(Sim.PrototypeZones);
        double initial = sim.Mass();
        sim.Step(Sim.Steps(300f));
        Assert.True(sim.Grown > 0.05 * initial, $"grew only {sim.Grown:0} m³ from {initial:0} m³ in 5 minutes");
        float clearing = Sim.MeanWithin(sim, Layout.ClearingCenter, Layout.ClearingRadius * 0.8f);
        Assert.True(clearing < 0.05f, $"clearing holds {clearing:0.000} m");
    }

    /// <summary>Sources replace only what faded: however long it runs, the level keeps the amount it was laid with.</summary>
    [Fact]
    [Trait("Category", TestCategories.Slow)]
    public void Sources_KeepTheLevelsAmount()
    {
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default);
        IReadOnlyList<MiasmaZone> zones = Sim.PrototypeZones;
        sim.Reset(zones);
        sim.WindNodes = MiasmaZone.WindForPrototype(zones);
        double initial = sim.Mass();
        sim.Step(Sim.Steps(300f));
        Assert.True(sim.Refilled > 0, "the sources never refilled");
        Assert.True(sim.Refilled <= sim.Dissipated + 1e-6, $"refilled {sim.Refilled:0.0} m³, more than the {sim.Dissipated:0.0} m³ that faded");
        double change = Math.Abs(sim.Mass() - initial) / initial;
        Assert.True(change < 0.02, $"the level's amount changed {change:P1} in five minutes");
    }
}
