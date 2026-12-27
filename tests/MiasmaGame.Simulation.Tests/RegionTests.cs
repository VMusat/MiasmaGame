using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The region of Milestone 8 as data: its passes are the levels as they are, and one gets everywhere, only through them.</summary>
public class RegionTests(ITestOutputHelper output)
{
    internal static LevelData Level(string id) => LevelData.FromJson(File.ReadAllText(Path.Combine(LevelFilesTests.Folder(), id + ".json")));

    private static readonly RegionData Data = RegionData.FromJson(File.ReadAllText(Path.Combine(LevelFilesTests.Folder(), "regions", "twisted_wood.json")));

    // Building it takes a moment, and nobody changes it.
    private static readonly Lazy<Region> Wood = new(() => Data.Build(Level));
    private static readonly Lazy<WalkabilityMap> Walk = new(() => new WalkabilityMap(Wood.Value.World));

    public static TheoryData<string> Passes() => [.. Data.Passes.Select(p => p.Level)];

    [Theory]
    [MemberData(nameof(Passes))]
    public void APass_IsTheSameLandAsOnItsOwn(string id)
    {
        PassInRegion pass = Pass(id);
        WorldData alone = pass.Level.World, here = RegionLand.Crop(Wood.Value.World, pass.Land);
        Assert.Equal(alone.Terrain.Heights, here.Terrain.Heights);
        Assert.Equal(alone.Trees.Count, here.Trees.Count);
        Assert.Equal(alone.Obstacles.Count, here.Obstacles.Count);
        // Far from 0,0 a float has fewer decimals: hundredths of a millimetre.
        Assert.All(alone.Trees.Zip(here.Trees), t => Assert.True(Vector3.Distance(t.First.Base, t.Second.Base) < 1e-4f && t.First.Radius == t.Second.Radius));
        Assert.All(alone.Obstacles.Zip(here.Obstacles), o => Assert.True(Vector3.Distance(o.First.Center, o.Second.Center) < 1e-4f && o.Second.Name.EndsWith(o.First.Name, StringComparison.Ordinal)));
    }

    [Theory]
    [MemberData(nameof(Passes))]
    public void TheMiasmaOfAPass_DoesTheSameAsOnItsOwn(string id)
    {
        PassInRegion pass = Pass(id);
        MiasmaSettings settings = MiasmaSettings.Default;
        LevelData level = pass.Level;
        MiasmaSimulation alone = level.NewSimulation(settings);
        var grid = MiasmaGrid.FromWorld(RegionLand.Crop(Wood.Value.World, pass.Land), settings, new DeterminationMap(level.Land.Size, level.Determined));
        foreach (MiasmaWall wall in level.Walls) grid.Raise(wall, settings);
        MiasmaSimulation here = level.NewSimulation(settings, grid);
        alone.Step(400);
        here.Step(400);
        float worst = alone.Density.Zip(here.Density, (a, b) => MathF.Abs(a - b)).Max();
        output.WriteLine($"{id}: {worst * 1000f:0.000} mm apart at most; {Edges(alone)}");
        Assert.True(worst < 0.005f, $"{worst} m apart");
    }

    [Fact]
    public void OneGetsOnFoot_FromTheCamp_ToEveryPlace()
    {
        WalkabilityMap walk = Walk.Value;
        Vector2 camp = Data.Place(RegionPlaceKind.Camp).At;
        foreach (RegionPlace place in Data.Places)
        {
            int length = walk.PathLength(camp, place.At);
            output.WriteLine($"{place.Name}: {length} cells, about {length / 4.5f:0} s");
            Assert.True(length >= 0, place.Name);
        }
        foreach (PassInRegion pass in Wood.Value.Passes)
        {
            Assert.True(walk.IsConnected(camp, pass.Entrance), $"to {pass.Land.Name}");
            Assert.True(walk.IsConnected(pass.Exit, camp), $"from {pass.Land.Name}");
        }
    }

    [Fact]
    public void AlmostAllTheGroundOneCanStandOn_IsReached_AndTheRestIsOnlyOnTopOfTheCliffs()
    {
        bool[] reached = Reached(_ => true);
        WalkabilityMap walk = Walk.Value;
        int all = 0, cut = 0;
        for (int z = 0; z < walk.Cells; z++)
        {
            for (int x = 0; x < walk.Cells; x++)
            {
                if (!walk.IsWalkable(x, z) || Data.Cliffs.Any(c => c.Share(new(x + 0.5f, z + 0.5f)) > 0f)) continue;
                all++;
                if (!reached[z * walk.Cells + x]) cut++;
            }
        }
        output.WriteLine($"{cut} of {all} m² out of reach");
        Assert.True(cut < all * 0.01, $"{cut} of {all} m² out of reach");
        // Nor does anybody get up them.
        Assert.False(reached[138 * walk.Cells + 200]);
        Assert.False(reached[200 * walk.Cells + 4]);
    }

    [Fact]
    public void ThereIsNoWayRoundThePasses()
    {
        IReadOnlyList<PassInRegion> passes = Wood.Value.Passes;
        bool[] reached = Reached(p => passes.All(pass => pass.Land.Distance(p) > 0f));
        Assert.All(Data.Places.Where(p => p.Kind == RegionPlaceKind.Outpost), p => Assert.False(reached[(int)p.At.Y * Walk.Value.Cells + (int)p.At.X], p.Name));
        // And with only one of them open, all three outposts can be reached.
        foreach (PassInRegion open in passes)
        {
            bool[] by = Reached(p => passes.All(pass => pass == open || pass.Land.Distance(p) > 0f));
            Assert.All(Data.Places, p => Assert.True(by[(int)p.At.Y * Walk.Value.Cells + (int)p.At.X], $"{p.Name} by {open.Land.Name}"));
        }
    }

    [Fact]
    public void TheSameData_GiveTheSameRegion_AndSurviveTheFile()
    {
        Region again = RegionData.FromJson(Data.ToJson()).Build(Level);
        Assert.Equal(Wood.Value.World.Fingerprint(), again.World.Fingerprint());
        Assert.InRange(again.World.Trees.Count, 4000, 12000);
        output.WriteLine($"{again.World.Trees.Count} trees, {again.World.Obstacles.Count} obstacles");
    }

    [Fact]
    public void PassesOnTopOfEachOther_AreNotAccepted()
    {
        RegionData wrong = Data with { Passes = [Data.Passes[0], Data.Passes[1] with { At = Data.Passes[0].At + new Vector2(20, 40) }] };
        Assert.Throws<InvalidOperationException>(() => wrong.Build(Level));
    }

    private static PassInRegion Pass(string id) => Wood.Value.Passes[Data.Passes.ToList().FindIndex(p => p.Level == id)];

    /// <summary>Where one gets from the camp, walking only where allowed.</summary>
    private static bool[] Reached(Func<Vector2, bool> allowed)
    {
        WalkabilityMap walk = Walk.Value;
        int n = walk.Cells;
        var seen = new bool[n * n];
        Vector2 camp = Data.Place(RegionPlaceKind.Camp).At;
        var queue = new Queue<int>([(int)camp.Y * n + (int)camp.X]);
        seen[queue.Peek()] = true;
        while (queue.TryDequeue(out int i))
        {
            foreach ((int dx, int dz) in (ReadOnlySpan<(int, int)>)[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                int x = i % n + dx, z = i / n + dz;
                if (!walk.IsWalkable(x, z) || seen[z * n + x] || !allowed(new(x + 0.5f, z + 0.5f))) continue;
                seen[z * n + x] = true;
                queue.Enqueue(z * n + x);
            }
        }
        return seen;
    }

    private static string Edges(MiasmaSimulation sim)
    {
        int n = sim.Grid.Size;
        float Most(Func<int, int> cell) => Enumerable.Range(0, n).Max(k => sim.Density[cell(k)]);
        return $"thickest at the edge: north {Most(k => k):0.0}, south {Most(k => (n - 1) * n + k):0.0}, west {Most(k => k * n):0.0}, east {Most(k => k * n + n - 1):0.0} m";
    }
}
