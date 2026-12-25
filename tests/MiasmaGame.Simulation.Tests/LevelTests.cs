using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>Levels as data (Milestone 5): their land, their miasma and winds, and their file.</summary>
public class LevelTests
{
    /// <summary>Bare flat land with a bed along it, to see each piece on its own.</summary>
    internal static LevelData Plain(int size = 48) => new()
    {
        Name = "Plain",
        Land = new LevelLand { Size = size, Wood = 0f, Roughness = 0f },
        Entrance = new(4f, size / 2f),
        Exit = new(size - 4f, size / 2f),
        Settle = 0f,
    };

    private static readonly MiasmaSettings Still = MiasmaSettings.Default with { AmbientWind = 0f };

    [Fact]
    public void ALandAsLargeAsARegion_HasItsWood()
    {
        // At 384 m the number of attempts overflowed and not a tree grew.
        float PerHectare(int size) => new LevelLand { Size = size }.Build(new(size / 2f)).Trees.Count / (size * size / 10000f);
        Assert.InRange(PerHectare(384) / PerHectare(128), 0.8f, 1.25f);
    }

    /// <summary>
    /// The forest of Milestones 1 to 4, taken before levels became data (2026-12-22): the same land and, after 20 s,
    /// bit for bit the same miasma. If a change of the rules is meant to change it, take the new values and say so in the commit.
    /// </summary>
    [Fact]
    public void TheForest_IsStillTheSame()
    {
        LevelData forest = LevelData.Forest(MiasmaSettings.Default);
        MiasmaSimulation sim = forest.NewSimulation(MiasmaSettings.Default);
        sim.Step(400);
        Assert.Equal("FBC268D9BF74E494/398503B7EE5BA01", $"{forest.World.Fingerprint():X}/{sim.Hash():X}");
    }

    [Fact]
    public void ALevelReadBackFromItsFile_IsTheSameLevel()
    {
        LevelData level = Plain() with
        {
            Land = new LevelLand { Size = 48, Forms = [new("bed", new(24, 4), 4f, 3f, -2f, new(24, 44))], Rocks = [new("rock", new(12, 20), new(3, 2, 3), 30f)], Logs = [new("log", new(18, 30), new(30, 30))] },
            Springs = [new("spring", new(24, 8), 5f, 2f, Period: 14f)],
            Sinks = [new("crack", new(24, 42), 4f)],
            Winds = [new("current", new(24, 6), 7f, WindKind.Current, 2f, 14f, To: new(24, 42), Sheltered: true)],
            Determined = [new("lantern", new(6, 24), 6f, 1f)],
            Refuges = [new("rock", new(12, 20))],
        };
        LevelData back = LevelData.FromJson(level.ToJson());
        Assert.Equal(level.World.Fingerprint(), back.World.Fingerprint());
        Assert.Equal(level.NewSimulation(MiasmaSettings.Default).Hash(), back.NewSimulation(MiasmaSettings.Default).Hash());
        MiasmaSimulation a = level.NewSimulation(MiasmaSettings.Default), b = back.NewSimulation(MiasmaSettings.Default);
        a.Step(200);
        b.Step(200);
        Assert.Equal(a.Hash(), b.Hash());
    }

    [Fact]
    public void WhatAFileLeavesOut_TakesItsUsualValue()
    {
        LevelData level = LevelData.FromJson("""{ "Name": "x", "Springs": [ { "Name": "s", "Center": [8, 8], "Radius": 3, "Level": 1 } ], "Land": { "Logs": [ { "Name": "l", "From": [1, 1], "To": [9, 1] } ] } }""");
        Assert.Equal(new MiasmaSpring("s", new(8, 8), 3f, 1f).Rate, level.Springs[0].Rate);
        Assert.Equal(new FallenLog("l", default, default).Radius, level.Land.Logs[0].Radius);
        Assert.Throws<System.Text.Json.JsonException>(() => LevelData.FromJson("""{ "Nmae": "x" }"""));
    }

    [Fact]
    public void SpringsAndSinks_AreCounted_AndNothingElseChangesTheAmount()
    {
        LevelData level = Plain() with
        {
            Springs = [new("steady", new(12, 24), 5f, 2f), new("waves", new(24, 10), 4f, 1.5f, 1f, 8f)],
            Sinks = [new("crack", new(38, 24), 5f, 1f), new("chimney", new(24, 38), 4f, 1f, Rises: true)],
            Winds = [new("draw", new(24, 38), 12f, WindKind.Chimney, 3f, 10f), new("river", new(10, 24), 6f, WindKind.Current, 3f, 10f, To: new(38, 24))],
        };
        MiasmaSimulation sim = level.NewSimulation(MiasmaSettings.Default);
        sim.Step(1200);
        Assert.True(sim.Sprung > 50 && sim.Drained > 20 && sim.Risen > 0 && sim.Risen < sim.Drained, $"sprung {sim.Sprung}, drained {sim.Drained}, risen {sim.Risen}");
        Assert.True(Math.Abs(sim.Mass() - sim.NetChange) < 1e-3 * sim.Mass(), $"{sim.Mass()} m³ but {sim.NetChange} by the rules");
        Assert.True(sim.MinDensity() >= 0f);
        // Read copies the lot: the copy goes on exactly the same.
        MiasmaSimulation copy = sim.Clone();
        sim.Step(100);
        copy.Step(100);
        Assert.Equal(sim.Hash(), copy.Hash());
    }

    [Fact]
    public void ASpring_FillsToItsLevelAndNoMore_AndLessWhereDeterminationIsHigh()
    {
        LevelData level = Plain() with { Springs = [new("spring", new(24, 24), 6f, 1.5f, 1f)] };
        MiasmaSimulation sim = level.NewSimulation(Still);
        float most = 0f;
        for (int k = 0; k < 600; k++) { sim.Step(); most = MathF.Max(most, sim.MaxDensity()); }
        Assert.InRange(most, 0.5f, 1.5f);
        MiasmaSimulation damped = (level with { Determined = [new("lantern", new(24, 24), 14f, 0.6f)] }).NewSimulation(Still);
        damped.Step(600);
        Assert.True(damped.Sprung < 0.7 * sim.Sprung, $"{damped.Sprung} of {sim.Sprung} m³");
    }

    [Fact]
    public void ACurrent_CarriesItAlong_AndABurstOnlyBlowsForAMoment()
    {
        MiasmaZone pool = new("pool", new(14, 24), 5f, 1.5f);
        float Reach(WindNode wind)
        {
            MiasmaSimulation sim = (Plain() with { Zones = [pool], Winds = [wind] }).NewSimulation(Still);
            sim.Step(200);
            return CentreX(sim);
        }
        var current = new WindNode("current", new(8, 24), 8f, WindKind.Current, 3f, 10f, To: new(44, 24));
        Assert.True(Reach(current) > Reach(current with { Strength = 0f }) + 4f);
        WindNode burst = current with { Kind = WindKind.Burst, Period = 10f };
        int blowing = 0;
        for (int k = 0; k < 100; k++) blowing += burst.WindAt(new(20, 24), k * 0.1f).Length() > 0f ? 1 : 0;
        Assert.InRange(blowing, 10, 16);
    }

    private static float CentreX(MiasmaSimulation sim)
    {
        double sum = 0, moment = 0;
        for (int i = 0; i < sim.Density.Length; i++) { sum += sim.Density[i]; moment += sim.Density[i] * (i % sim.Grid.Size + 0.5); }
        return (float)(moment / sum);
    }

    [Fact]
    public void BehindARock_ThereIsAWindShadow_OnTheSideTheWindDoesNotComeFrom()
    {
        LevelData level = Plain() with { Land = new LevelLand { Size = 48, Wood = 0f, Roughness = 0f, Rocks = [new("rock", new(24, 24), new(3, 2.5f, 5))] } };
        MiasmaGrid grid = level.NewGrid(Still);
        var gust = new WindShadow(grid, new WindNode("gust", new(24, 24), 20f, WindKind.Gust, 5f, 10f, Direction: 0f, Sheltered: true));
        Assert.True(gust.Open(28, 24, 0f) < 0.4f, $"behind {gust.Open(28, 24, 0f)}");
        Assert.True(gust.Open(18, 24, 0f) > 0.95f, "in front");
        Assert.True(gust.Open(28, 36, 0f) > 0.95f, "to one side");
        Assert.True(gust.Open(18, 24, MathF.PI) < 0.4f, "and with the wind turned round, the other way");
        Assert.InRange(gust.Open(38, 24, 0f), 0.9f, 1f); // it does not last for ever
    }

    [Fact]
    public void ALantern_KeepsTheMiasmaOff()
    {
        LevelData level = Plain() with { Zones = [new("pool", new(24, 24), 14f, 1.5f)] };
        MiasmaSimulation bare = level.NewSimulation(Still), lit = (level with { Determined = [new("lantern", new(24, 24), 8f, 1f)] }).NewSimulation(Still);
        bare.Step(600);
        lit.Step(600);
        Assert.True(bare.DensityAt(new(24, 24)) > 0.2f);
        Assert.True(lit.DensityAt(new(24, 24)) < 0.03f, $"{lit.DensityAt(new(24, 24))} m at the lantern");
    }
}

/// <summary>The way finder in space and time.</summary>
public class LevelSolverTests
{
    private static readonly LevelData Level = LevelTests.Plain(32);
    private static readonly LevelSolver Solver = new(Level.World);

    /// <summary>A wall of miasma across the way (x 14 to 18), there except for some frames.</summary>
    private static Forecast Gate(int frames, Func<int, bool> open, float thickness = 4f)
    {
        var all = new List<float[]>();
        for (int k = 0; k < frames; k++)
        {
            var frame = new float[32 * 32];
            for (int i = 0; i < frame.Length; i++) if (!open(k) && i % 32 is >= 14 and <= 18) frame[i] = thickness;
            all.Add(frame);
        }
        return new Forecast(all, 0.5f, true);
    }

    private static (int From, int To) Ends => (Solver.NodeAt(Level.Entrance), Solver.NodeAt(Level.Exit));

    [Fact]
    public void WithNothingInTheWay_ItWalksStraight()
    {
        List<TimedStep> way = Solver.Find(Ends.From, Ends.To, Gate(10, _ => true), 0, Crossers.Escort, 20f)!;
        Assert.InRange(way[^1].Seconds, 22f / 4.5f, 25f / 4.5f);
        Assert.Equal(0f, way[^1].Dissolution);
    }

    [Fact]
    public void ItWaitsForTheGateToOpen_AndSaysSoIfItNeverDoes()
    {
        // Open from 15 s to 25 s of a 30 s cycle.
        Forecast gate = Gate(60, k => k is >= 30 and < 50);
        List<TimedStep> way = Solver.Find(Ends.From, Ends.To, gate, 0, Crossers.Escort, 40f)!;
        TimedStep inside = way.First(s => s.Position.X > 14f);
        Assert.InRange(inside.Seconds, 14f, 17f);
        Assert.True(way.Max(s => s.Dissolution) <= 0.1f);
        Assert.Null(Solver.Find(Ends.From, Ends.To, Gate(60, _ => false), 0, Crossers.Escort, 40f));
        // Thin miasma is walked through by whoever puts up with it.
        Assert.NotNull(Solver.Find(Ends.From, Ends.To, Gate(60, _ => false, 0.5f), 0, Crossers.Escort, 40f));
    }

    [Fact]
    public void TheWindow_IsAsLongAsTheGateMinusTheCrossing()
    {
        Window window = Solver.WindowBetween(Ends.From, Ends.To, Gate(60, k => k is >= 30 and < 50), Crossers.Escort);
        // 10 s open, less 1.1 s to cross it and 1.5 s for the last of the group, plus the 2.7 s they may dawdle on the way
        // and the half second at each end that 10 % of dissolution buys.
        Assert.InRange(window.Open, 9f, 12f);
        Assert.InRange(window.LongestWait, 18f, 24f);
        Assert.Equal(0f, Solver.WindowBetween(Ends.From, Ends.To, Gate(60, _ => false), Crossers.Escort).Open);
        Assert.Equal(1f, Solver.WindowBetween(Ends.From, Ends.To, Gate(60, _ => true), Crossers.Escort).Share);
    }

    [Fact]
    public void OnlyThoseWhoClimb_GoOverARock_AndOnlyThoseWhoDare_AlongALog()
    {
        // A cliff-sided trench across the level, full of miasma, with a log over it.
        LevelData trench = LevelTests.Plain(32) with
        {
            Land = new LevelLand { Size = 32, Wood = 0f, Roughness = 0f, Forms = [new("trench", new(16, 0), 3f, 1f, -6f, new(16, 32))], Logs = [new("log", new(9, 16), new(23, 16))] },
        };
        var solver = new LevelSolver(trench.World);
        int from = solver.NodeAt(trench.Entrance), to = solver.NodeAt(trench.Exit);
        Assert.True(float.IsInfinity(solver.SecondsTo(to, Crossers.Escort)[from]));
        Assert.InRange(solver.SecondsTo(to, Crossers.Escort with { Logs = true, Climb = 1.9f })[from], 5f, 14f);
    }
}
