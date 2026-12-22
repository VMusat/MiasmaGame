using System.Diagnostics;
using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The companions' paths through a changing miasma (Milestone 6, risk G2).</summary>
public class CompanionPathfinderTests
{
    private const int N = 128;
    private static readonly WalkabilityMap Map = new(TestWorld.World, characterRadius: 0.6f);
    private static readonly WalkSurfaces Surfaces = new(TestWorld.World, Map);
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

    private static Vector3 Ground(Vector2 p) => new(p.X, TestWorld.World.Terrain.SampleHeight(p.X, p.Y), p.Y);

    private static List<Vector2> Path(Vector2 from, Vector2 to, float[] h, MiasmaAversion aversion)
    {
        var path = new List<PathStep>();
        Assert.Equal(PathResult.Full, new CompanionPathfinder(Surfaces, WalkerAbility.Full).Find(Ground(from), Ground(to), h, aversion, path));
        return [.. path.Select(s => s.Flat)];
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
        var finder = new CompanionPathfinder(Surfaces, WalkerAbility.Full);
        var path = new List<PathStep>();
        Vector2 hollow = new(88f, 80f);
        Assert.Equal(PathResult.Full, finder.Find(Ground(West), Ground(hollow), TestWorldMiasma(), MiasmaAversion.Careful, path));
        for (int k = 1; k < path.Count; k++)
        {
            if (path[k].Raised || path[k - 1].Raised) continue;
            Assert.True(finder.IsClear(path[k - 1].Flat, path[k].Flat), $"blocked between {path[k - 1]} and {path[k]}");
        }
        Assert.True(Vector2.Distance(path[0].Flat, West) < 1f && Vector2.Distance(path[^1].Flat, hollow) < 3f);
    }

    [Fact]
    public void EndsInsideATrunkMoveToTheNearestFreeCell_AndNonsenseIsRefused()
    {
        var finder = new CompanionPathfinder(Surfaces, WalkerAbility.Full);
        TreeTrunk tree = TestWorld.World.Trees[0];
        var inside = new Vector2(tree.Base.X, tree.Base.Z);
        Assert.True(finder.NearestReachable(Ground(West), Ground(inside), out Vector3 free));
        Assert.True(Map.IsWalkable((int)free.X, (int)free.Z));
        Assert.InRange(Vector2.Distance(new Vector2(free.X, free.Z), inside), 0.01f, 4f);
        var path = new List<PathStep>();
        Assert.Equal(PathResult.Full, finder.Find(Ground(inside), Ground(inside), new float[N * N], MiasmaAversion.Careful, path));
        Assert.Equal(PathResult.None, finder.Find(new Vector3(float.NaN, 0f, 0f), Ground(East), new float[N * N], MiasmaAversion.Careful, path));
        Assert.Empty(path);
        Assert.False(finder.NearestReachable(Ground(West), new Vector3(float.NaN, 0f, 0f), out _));
    }

    [Fact]
    public void AGapClosedOffByTrunks_IsNotAPlaceToGo()
    {
        // Walkable cells with no walkable neighbour: they exist in the dense forest.
        var finder = new CompanionPathfinder(Surfaces, WalkerAbility.Full);
        var path = new List<PathStep>();
        int closed = 0;
        for (int z = 1; z < N - 1; z++)
        {
            for (int x = 1; x < N - 1; x++)
            {
                if (!Map.IsWalkable(x, z) || Map.IsWalkable(x - 1, z) || Map.IsWalkable(x + 1, z) || Map.IsWalkable(x, z - 1) || Map.IsWalkable(x, z + 1)) continue;
                closed++;
                var gap = new Vector2(x + 0.5f, z + 0.5f);
                Assert.True(finder.NearestReachable(Ground(West), Ground(gap), out Vector3 near));
                Assert.NotEqual(gap, new Vector2(near.X, near.Z));
                Assert.Equal(PathResult.Full, finder.Find(Ground(West), Ground(gap), new float[N * N], MiasmaAversion.Careful, path));
                Assert.Equal(near, path[^1].Position);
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
        var used = new CompanionPathfinder(Surfaces, WalkerAbility.Full);
        var path = new List<PathStep>();
        used.Find(Ground(new Vector2(90f, 50f)), Ground(new Vector2(20f, 60f)), h, MiasmaAversion.Bold, path);
        used.Find(Ground(West), Ground(new Vector2(88f, 80f)), h, MiasmaAversion.Careful, path);
        Assert.Equal(fresh, path.Select(s => s.Flat));
    }

    [Fact]
    [Trait("Category", TestCategories.Performance)]
    public void ASearchAllocatesNothingAndFitsTheBudget()
    {
        float[] h = TestWorldMiasma();
        var finder = new CompanionPathfinder(Surfaces, WalkerAbility.Full);
        var path = new List<PathStep>(256);
        Vector3 a = Ground(new Vector2(60f, 60f)), b = Ground(new Vector2(72f, 56f)), c = Ground(West), d = Ground(new Vector2(100f, 50f));
        void Near() => finder.Find(a, b, h, MiasmaAversion.Careful, path);
        void Far() => finder.Find(c, d, h, MiasmaAversion.Careful, path);
        // The JIT swaps in its optimised code in the background, about 0.1 s after the 30th call: wait for it, or the
        // timing is of the unoptimised code some times and not others.
        for (int round = 0; round < 3; round++)
        {
            for (int k = 0; k < 40; k++) { Near(); Far(); }
            Thread.Sleep(150);
        }
        var watch = new Stopwatch();
        double near = double.MaxValue, far = double.MaxValue; // best of 3: other processes only ever make it slower
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 3; round++)
        {
            watch.Restart();
            for (int k = 0; k < 40; k++) finder.Find(a, b, h, MiasmaAversion.Careful, path);
            near = Math.Min(near, watch.Elapsed.TotalMilliseconds / 40);
            watch.Restart();
            for (int k = 0; k < 40; k++) finder.Find(c, d, h, MiasmaAversion.Careful, path);
            far = Math.Min(far, watch.Elapsed.TotalMilliseconds / 40);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        TestContext.Current.TestOutputHelper?.WriteLine($"Companion path: {near:0.000} ms following (14 m), {far:0.000} ms across the map");
#if !DEBUG
        Assert.True(near <= 0.3 && far <= 1.0, $"{near:0.000} ms near (budget 0.3), {far:0.000} ms far (budget 1.0)");
#endif
    }

    // ---- More than one height.

    private static Obstacle Bridge => TestWorld.World.Obstacle("log_bridge");

    private static Vector3 OnBridge(float share) =>
        Vector3.Lerp(Bridge.Start, Bridge.End, share) + new Vector3(0f, Bridge.Radius, 0f);

    /// <summary>The hollow filled up to 1.2 m below its rim.</summary>
    private static float[] Pool()
    {
        var h = new float[N * N];
        float level = TestWorld.World.Layout.BaseHeight - 1.2f;
        for (int i = 0; i < h.Length; i++)
        {
            var p = new Vector2(i % N + 0.5f, i / N + 0.5f);
            if (Vector2.Distance(p, new Vector2(88f, 80f)) < 16f) h[i] = MathF.Max(0f, level - Ground(p).Y);
        }
        return h;
    }

    /// <summary>Just past each end of the bridge, on the rim.</summary>
    private static Vector3 Rim(bool west) => Ground(new Vector2(west ? Bridge.Start.X - 3f : Bridge.End.X + 3f, Bridge.Start.Z));

    private static (PathResult Result, List<PathStep> Path) Search(Vector3 from, Vector3 to, float[] h, WalkerAbility ability, Leash leash = default)
    {
        var path = new List<PathStep>();
        return (new CompanionPathfinder(Surfaces, ability).Find(from, to, h, MiasmaAversion.Careful, path, leash), path);
    }

    [Fact]
    public void WithMiasmaInTheHollow_TheWayAcrossIsTheLog()
    {
        float[] h = Pool();
        var (result, path) = Search(Rim(true), Rim(false), h, WalkerAbility.Full);
        Assert.Equal(PathResult.Full, result);
        Assert.True(path.Count(s => s.Narrow) > 30, "it does not go along the log: " + string.Join(" ", path));
        Assert.Single(path, s => s.Kind == StepKind.Up);
        Assert.Single(path, s => s.Kind == StepKind.Down);
    }

    [Fact]
    public void StandingOnTheLogAndUnderIt_AreDifferentPlaces()
    {
        var none = new float[N * N];
        var (_, on) = Search(Rim(true), OnBridge(0.5f), none, WalkerAbility.Full);
        Assert.True(on[^1].Raised);
        Assert.InRange(on[^1].Position.Y - OnBridge(0.5f).Y, -0.05f, 0.05f);
        var (_, under) = Search(Rim(true), Ground(new Vector2(88f, 80f)), none, WalkerAbility.Full);
        Assert.False(under[^1].Raised);
        var (_, back) = Search(OnBridge(0.5f), Rim(true), none, WalkerAbility.Full);
        Assert.True(back[0].Raised && !back[^1].Raised);
    }

    [Theory]
    [InlineData(0.4f, 0.6f, true)]  // cannot climb that high
    [InlineData(1f, 1.9f, false)]   // afraid of logs
    public void WhoCannotUseTheLog_WaitsOnTheRim_NotUnderIt(float jump, float climb, bool narrow)
    {
        float[] h = Pool();
        var weak = new WalkerAbility(jump, climb, 3f, narrow);
        var (result, path) = Search(Rim(true), OnBridge(0.5f), h, weak, new Leash(new Vector2(88f, 80f), 24f));
        Assert.Equal(PathResult.Partial, result);
        Assert.DoesNotContain(path, s => s.Raised);
        Assert.InRange(h[(int)path[^1].Position.Z * N + (int)path[^1].Position.X], 0f, MiasmaAversion.Careful.Tolerated);
        // Told to go to the other side, it goes round.
        (result, path) = Search(Rim(true), Rim(false), h, weak);
        Assert.Equal(PathResult.Full, result);
        Assert.InRange(Thickest([.. path.Select(s => s.Flat)], h), 0f, 0.15f);
        Assert.False(new CompanionPathfinder(Surfaces, weak).NearestReachable(Rim(true), OnBridge(0.5f), out Vector3 near) && near.Y > OnBridge(0.5f).Y - 0.5f);
    }

    [Fact]
    public void ALongDetourIsRefusedWhenItLeadsFarFromThePlayer()
    {
        // A wall of heart with its only gap 30 m from the player.
        var h = new float[N * N];
        for (int z = 0; z < N; z++) h[z * N + 28] = h[z * N + 29] = z is >= 66 and < 69 ? 0f : 3.5f;
        Vector3 from = Ground(new Vector2(25.5f, 97.5f)), to = Ground(new Vector2(32.5f, 97.5f));
        Assert.Equal(PathResult.Full, Search(from, to, h, WalkerAbility.Full).Result);
        var (result, path) = Search(from, to, h, WalkerAbility.Full, new Leash(new Vector2(32.5f, 97.5f), 15f));
        Assert.Equal(PathResult.Partial, result);
        Assert.InRange(path[^1].Position.X, 26f, 28f);
    }

    [Fact]
    public void NobodyEntersTheHeart_ButOneMayLeaveIt()
    {
        float[] h = Disc(new Vector2(28.5f, 96.5f), 4f, 3.5f);
        Vector3 heart = Ground(new Vector2(28.5f, 96.5f));
        var bold = new List<PathStep>();
        Assert.Equal(PathResult.Partial, new CompanionPathfinder(Surfaces, WalkerAbility.Full).Find(Ground(West), heart, h, MiasmaAversion.Bold, bold));
        Assert.Equal(0f, Thickest([.. bold.Select(s => s.Flat)], h));
        Assert.Equal(PathResult.Full, Search(heart, Ground(East), h, WalkerAbility.Full).Result);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.3f, 0.5f)]
    [InlineData(1f, 1.9f)]
    public void FromAnyTopThereIsAWayOff_WhateverOneCanClimb(float jump, float climb)
    {
        var finder = new CompanionPathfinder(Surfaces, new WalkerAbility(jump, climb));
        var path = new List<PathStep>();
        var trapped = new List<string>();
        foreach (RaisedPoint p in Surfaces.Points)
        {
            // Without miasma; the clearing is within reach of everything one can get onto.
            if (finder.Find(p.Position, Ground(West), new float[N * N], MiasmaAversion.Bold, path) == PathResult.Full
                && Vector2.Distance(path[^1].Flat, West) < 2f) continue;
            trapped.Add($"{TestWorld.World.Obstacles[p.Obstacle].Name} {p.Position}");
        }
        Assert.True(trapped.Count == 0, "no way off: " + string.Join("; ", trapped));
    }

    [Fact]
    public void EveryLogRockAndRampOfTheCourseThatThePlayerGetsOnto_IsReached()
    {
        var finder = new CompanionPathfinder(Surfaces, WalkerAbility.Full);
        string[] reached = ["ledge_0.4", "ledge_0.5", "ledge_1.2", "ledge_1.7", "rock_tilted_12", "log_0.6", "log_1.4", "log_leaning", "ramp_20", "ramp_35", "drop_platform", "log_bridge"];
        string[] not = ["ledge_2.2", "rock_tilted_50", "ramp_55"];
        foreach (string name in reached.Concat(not))
        {
            int index = TestWorld.World.Obstacles.ToList().FindIndex(o => o.Name == name);
            bool any = Surfaces.Points.Any(p => p.Obstacle == index
                && finder.NearestReachable(Ground(West), p.Position, out Vector3 at) && Vector3.Distance(at, p.Position) < 0.05f);
            Assert.True(any == reached.Contains(name), $"{name}: reached {any}");
        }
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
