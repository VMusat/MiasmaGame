using System.Numerics;
using MiasmaGame.Workshop;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The levels one can play (those with a scene; the others are drafts from before the miasma got deadlier): anybody can get through, at least once per cycle and with no aspect spent (risk G10).</summary>
public class LevelFilesTests
{
    internal static string Folder()
    {
        string? at = AppContext.BaseDirectory;
        while (at is not null && !File.Exists(Path.Combine(at, "MiasmaGame.sln"))) at = Path.GetDirectoryName(at);
        return Path.Combine(at!, "levels");
    }

    public static TheoryData<string> Files() => [.. Directory.GetFiles(Path.Combine(Folder(), "..", "game", "scenes", "levels"), "*.tscn").Select(f => Path.GetFileNameWithoutExtension(f)!)];

    [Theory]
    [MemberData(nameof(Files))]
    public void EveryCompulsoryStretch_HasAFairWindow_AndTheRefugesAreSafe(string id)
    {
        LevelData level = LevelData.FromJson(File.ReadAllText(Path.Combine(Folder(), id + ".json")));
        (_, _, List<Stretch> stretches, List<string> unsafeStops) = Score.Fairness(level, Recording.Of(level));
        Assert.All(stretches, s => Assert.True(s.Fair, $"{s.From} -> {s.To}: {s.Window}"));
        Assert.Empty(unsafeStops);
    }

    [Fact]
    public void ALevelBlockedOnPurpose_IsFoundOut()
    {
        // A pool that never leaves, from side to side.
        LevelData level = LevelTests.Plain(32) with { Springs = [new("wall", new(16, 6), 7f, 4f, 3f), new("wall 2", new(16, 16), 7f, 4f, 3f), new("wall 3", new(16, 26), 7f, 4f, 3f)] };
        (_, _, List<Stretch> stretches, _) = Score.Fairness(level, Recording.Of(level));
        Assert.False(stretches[0].Fair, stretches[0].Window.ToString());
    }

    [Fact]
    public void ARuinedWall_AlwaysFallsTheSameWay_AndHoldsTheMiasmaBack()
    {
        var wall = new RuinWall("wall", new(20, 2), new(20, 46), 4f, 0.3f);
        Assert.Equal(LevelLand.Pieces(wall), LevelLand.Pieces(wall));
        Assert.All(LevelLand.Pieces(wall), p => Assert.InRange(p.Size.Y, 2.7f, 4f));
        LevelData open = LevelTests.Plain() with { Zones = [new("pool", new(11, 24), 7f, 2f)] };
        LevelData shut = open with { Land = open.Land with { Walls = [wall] } };
        double Beyond(LevelData level)
        {
            MiasmaSimulation sim = level.NewSimulation(MiasmaSettings.Default with { AmbientWind = 0f });
            sim.Step(400);
            return Enumerable.Range(0, sim.Density.Length).Where(i => i % sim.Grid.Size > 21).Sum(i => (double)sim.Density[i]);
        }
        Assert.True(Beyond(shut) < 0.2 * Beyond(open), $"{Beyond(shut)} of {Beyond(open)} m³ got past");
    }

    [Fact]
    public void OldSteps_AreWalkedUpToTheTopOfATower()
    {
        LevelData level = LevelTests.Plain(32) with
        {
            Land = new LevelLand { Size = 32, Wood = 0f, Roughness = 0f, Rocks = [new("tower", new(16, 8), new(4, 3, 4))], Steps = [new("steps", new(16, 16), new(16, 10), 3f)] },
        };
        var solver = new LevelSolver(level.World);
        int top = solver.NodeAt(new Vector2(16, 8), true);
        Assert.True(solver.PositionOf(top).Y > level.World.Terrain.SampleHeight(16, 8) + 2.8f);
        Assert.InRange(solver.SecondsTo(top, Crossers.Escort)[solver.NodeAt(new Vector2(16, 24))], 2f, 6f);
    }
}
