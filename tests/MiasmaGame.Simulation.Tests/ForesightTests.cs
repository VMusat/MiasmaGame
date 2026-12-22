using System.Numerics;

namespace MiasmaGame.Simulation.Tests;

/// <summary>Read shows what will really happen (risk S6).</summary>
public class ForesightTests
{
    private const float Step = 0.05f;

    private static MiasmaSimulation Level()
    {
        MiasmaGrid grid = TestWorld.Grid;
        var sim = new MiasmaSimulation(grid, MiasmaSettings.Default with { Dt = Step * 0.35f });
        IReadOnlyList<MiasmaZone> zones = MiasmaZone.ForPrototype(TestWorld.World, grid);
        sim.Reset(zones);
        sim.WindNodes = MiasmaZone.WindForPrototype(zones);
        for (int k = 0; k < 400; k++) sim.Step();
        return sim;
    }

    [Fact]
    public void WhatItShows_IsExactlyWhatHappens_WindAndCutsIncluded()
    {
        MiasmaSimulation sim = Level();
        var cuts = new CutForces();
        cuts.Start(new Vector2(70f, 48f), new Vector2(82f, 54f), new CutStrength());
        for (int k = 0; k < 7; k++)
        {
            cuts.Apply(sim, Step);
            sim.Step();
        }
        using var ahead = new Foresight(sim, 16);
        ahead.Start(sim, cuts, Step);
        ahead.Finish();
        var shown = new float[sim.Density.Length];
        for (int k = 1; k <= 160; k++)
        {
            cuts.Apply(sim, Step);
            sim.Step();
            if (k % 20 != 0) continue;
            Assert.True(ahead.Look(sim.StepCount, shown));
            Assert.Equal(sim.Density, shown);
        }
        Assert.False(ahead.Look(sim.StepCount + 1, shown));
    }

    [Fact]
    public void TheRealOneGoesOnMeanwhile_AndItCanStartAgain()
    {
        MiasmaSimulation sim = Level(), same = sim.Clone();
        using var ahead = new Foresight(sim, 30);
        for (int round = 0; round < 5; round++)
        {
            ahead.Start(sim, new CutForces(), Step);
            for (int k = 0; k < 10; k++)
            {
                sim.Step();
                same.Step();
            }
        }
        Assert.Equal(same.Hash(), sim.Hash());
    }

    [Fact]
    public void TheFlowPointsWhereTheMiasmaGoes()
    {
        var sim = new MiasmaSimulation(TestWorld.Grid.WithFlatGround(4f), MiasmaSettings.Default with { Dt = Step * 0.35f, AmbientWind = 0f });
        sim.Release(new Vector2(28f, 96f), 5f, 3f);
        for (int k = 0; k < 10; k++) sim.Step();
        Assert.True(sim.VelocityAt(new Vector2(32.5f, 96.5f)).X > 0.05f);
        Assert.True(sim.VelocityAt(new Vector2(23.5f, 96.5f)).X < -0.05f);
        Assert.Equal(Vector2.Zero, sim.VelocityAt(new Vector2(-5f, 3f)));
    }
}
