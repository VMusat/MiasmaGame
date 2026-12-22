using System.Diagnostics;
using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The companions' paths through a changing miasma (Milestone 6, risk G2).</summary>
public class CompanionPathfinderTests
{
    private const int N = 128;
    private static readonly WalkabilityMap Map = new(TestWorld.World, characterRadius: 0.6f);
    // Both sides of the clearing, which is flat and has no trees.
    private static readonly Vector2 West = new(18.5f, 96.5f), East = new(38.5f, 96.5f);

    private static float[] Disc(Vector2 at, float radius, float thickness, float[]? into = null)
    {
        float[] h = into ?? new float[N * N];
        for (int i = 0; i < h.Length; i++)
        {
            if (Vector2.Distance(at, new Vector2(i % N + 0.5f, i / N + 0.5f)) < radius) h[i] = thickness;
        }
        return h;
    }

    private static List<Vector2> Path(Vector2 from, Vector2 to, float[] h, MiasmaAversion aversion)
    {
        var path = new List<Vector2>();
        Assert.True(new CompanionPathfinder(Map).Find(from, to, h, aversion, path), "no path");
        return path;
    }

    private static float Length(List<Vector2> path)
    {
        float sum = 0f;
        for (int k = 1; k < path.Count; k++) sum += Vector2.Distance(path[k - 1], path[k]);
        return sum;
    }

    private static float Thickest(List<Vector2> path, float[] h)
    {
        float worst = 0f;
        for (int k = 1; k < path.Count; k++)
        {
            for (float t = 0f; t <= 1f; t += 0.02f)
            {
                Vector2 p = Vector2.Lerp(path[k - 1], path[k], t);
                worst = MathF.Max(worst, h[(int)p.Y * N + (int)p.X]);
            }
        }
        return worst;
    }

    [Fact]
    public void WithNothingInTheWay_ItGoesStraight()
    {
        List<Vector2> path = Path(West, East, new float[N * N], MiasmaAversion.Careful);
        Assert.Equal(2, path.Count);
        Assert.Equal(20f, Length(path), 1f);
    }

    [Fact]
    public void ACarefulWalkerGoesRoundAPocket_ABoldOneCrossesMist()
    {
        float[] pocket = Disc(new Vector2(28.5f, 96.5f), 3.5f, 1.2f);
        List<Vector2> round = Path(West, East, pocket, MiasmaAversion.Careful);
        Assert.Equal(0f, Thickest(round, pocket));
        Assert.InRange(Length(round), 20.3f, 26f);

        float[] mist = Disc(new Vector2(28.5f, 96.5f), 3.5f, 0.25f);
        Assert.Equal(0f, Thickest(Path(West, East, mist, MiasmaAversion.Careful), mist));
        Assert.Equal(2, Path(West, East, mist, MiasmaAversion.Bold).Count);
    }

    [Fact]
    public void WithNoWayRound_ItCrossesWhereItIsThinnest()
    {
        // A wall of heart from edge to edge, with a stretch of plain fog.
        var h = new float[N * N];
        for (int z = 0; z < N; z++)
        {
            for (int x = 27; x < 30; x++) h[z * N + x] = z is >= 100 and < 104 ? 0.8f : 3.5f;
        }
        foreach (MiasmaAversion aversion in new[] { MiasmaAversion.Careful, MiasmaAversion.Bold })
        {
            Assert.Equal(0.8f, Thickest(Path(West, East, h, aversion), h));
        }
    }

    [Fact]
    public void ThroughTheForest_EveryStepIsWalkable()
    {
        var finder = new CompanionPathfinder(Map);
        var path = new List<Vector2>();
        Vector2 hollow = new(88f, 80f);
        Assert.True(finder.Find(West, hollow, TestWorldMiasma(), MiasmaAversion.Careful, path));
        for (int k = 1; k < path.Count; k++) Assert.True(finder.IsClear(path[k - 1], path[k]), $"blocked between {path[k - 1]} and {path[k]}");
        Assert.True(Vector2.Distance(path[0], West) < 1f && Vector2.Distance(path[^1], hollow) < 3f);
    }

    [Fact]
    public void EndsInsideATrunkMoveToTheNearestFreeCell_AndNonsenseIsRefused()
    {
        var finder = new CompanionPathfinder(Map);
        TreeTrunk tree = TestWorld.World.Trees[0];
        var inside = new Vector2(tree.Base.X, tree.Base.Z);
        Assert.True(finder.NearestReachable(West, inside, out Vector2 free));
        Assert.True(Map.IsWalkable((int)free.X, (int)free.Y));
        Assert.InRange(Vector2.Distance(free, inside), 0.01f, 4f);
        var path = new List<Vector2>();
        Assert.True(finder.Find(inside, inside, new float[N * N], MiasmaAversion.Careful, path));
        Assert.False(finder.Find(new Vector2(float.NaN, 0f), East, new float[N * N], MiasmaAversion.Careful, path));
        Assert.Empty(path);
        Assert.False(finder.NearestReachable(West, new Vector2(float.NaN, 0f), out _));
    }

    [Fact]
    public void AGapClosedOffByTrunks_IsNotAPlaceToGo()
    {
        // Walkable cells with no walkable neighbour: they exist in the dense forest.
        var finder = new CompanionPathfinder(Map);
        var path = new List<Vector2>();
        int closed = 0;
        for (int z = 1; z < N - 1; z++)
        {
            for (int x = 1; x < N - 1; x++)
            {
                if (!Map.IsWalkable(x, z) || Map.IsWalkable(x - 1, z) || Map.IsWalkable(x + 1, z) || Map.IsWalkable(x, z - 1) || Map.IsWalkable(x, z + 1)) continue;
                closed++;
                var gap = new Vector2(x + 0.5f, z + 0.5f);
                Assert.True(finder.NearestReachable(West, gap, out Vector2 near));
                Assert.NotEqual(gap, near);
                Assert.True(finder.Find(West, gap, new float[N * N], MiasmaAversion.Careful, path));
                Assert.Equal(near, path[^1]);
                if (closed >= 5) return;
            }
        }
        Assert.True(closed > 0, "the test forest has no closed gap: this test checks nothing");
    }

    [Fact]
    [Trait("Category", TestCategories.Determinism)]
    public void SameMiasmaGivesTheSamePath_WhateverWasSearchedBefore()
    {
        float[] h = TestWorldMiasma();
        List<Vector2> fresh = Path(West, new Vector2(88f, 80f), h, MiasmaAversion.Careful);
        var used = new CompanionPathfinder(Map);
        var path = new List<Vector2>();
        used.Find(new Vector2(90f, 50f), new Vector2(20f, 60f), h, MiasmaAversion.Bold, path);
        used.Find(West, new Vector2(88f, 80f), h, MiasmaAversion.Careful, path);
        Assert.Equal(fresh, path);
    }

    [Fact]
    [Trait("Category", TestCategories.Performance)]
    public void ASearchAllocatesNothingAndFitsTheBudget()
    {
        float[] h = TestWorldMiasma();
        var finder = new CompanionPathfinder(Map);
        var path = new List<Vector2>(256);
        void Near() => finder.Find(new Vector2(60f, 60f), new Vector2(72f, 56f), h, MiasmaAversion.Careful, path);
        void Far() => finder.Find(West, new Vector2(100f, 50f), h, MiasmaAversion.Careful, path);
        for (int k = 0; k < 30; k++) { Near(); Far(); }
        var watch = new Stopwatch();
        double near = double.MaxValue, far = double.MaxValue; // best of 3: other processes only ever make it slower
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 3; round++)
        {
            watch.Restart();
            for (int k = 0; k < 40; k++) finder.Find(new Vector2(60f, 60f), new Vector2(72f, 56f), h, MiasmaAversion.Careful, path);
            near = Math.Min(near, watch.Elapsed.TotalMilliseconds / 40);
            watch.Restart();
            for (int k = 0; k < 40; k++) finder.Find(West, new Vector2(100f, 50f), h, MiasmaAversion.Careful, path);
            far = Math.Min(far, watch.Elapsed.TotalMilliseconds / 40);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        TestContext.Current.TestOutputHelper?.WriteLine($"Companion path: {near:0.000} ms following (14 m), {far:0.000} ms across the map");
#if !DEBUG
        Assert.True(near <= 0.3 && far <= 1.0, $"{near:0.000} ms near (budget 0.3), {far:0.000} ms far (budget 1.0)");
#endif
    }

    /// <summary>The prototype's miasma after ten seconds.</summary>
    private static float[] TestWorldMiasma()
    {
        var sim = new MiasmaSimulation(TestWorld.Grid, MiasmaSettings.Default);
        sim.Reset(Sim.PrototypeZones);
        sim.Step(200);
        return [.. sim.Density];
    }
}
