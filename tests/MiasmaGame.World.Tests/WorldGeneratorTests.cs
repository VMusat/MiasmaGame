using System.Numerics;

namespace MiasmaGame.World.Tests;

/// <summary>Checks that the generated test forest has the features Milestone 1 asks for and is playable.</summary>
public class WorldGeneratorTests
{
    private static readonly WorldLayout Layout = new();
    private static readonly Lazy<WorldData> Lazy = new(() => WorldGenerator.Generate(Layout));
    private static WorldData World => Lazy.Value;

    [Fact]
    public void SameLayout_GivesIdenticalWorld()
    {
        WorldData again = WorldGenerator.Generate(Layout);
        Assert.Equal(World.Fingerprint(), again.Fingerprint());
    }

    [Fact]
    public void DifferentSeed_GivesDifferentWorld()
    {
        WorldData other = WorldGenerator.Generate(Layout with { Seed = Layout.Seed + 1 });
        Assert.NotEqual(World.Fingerprint(), other.Fingerprint());
    }

    [Fact]
    public void Terrain_Is128MetresWithOneMetreCells()
    {
        Assert.Equal(129, World.Terrain.Resolution);
        Assert.Equal(128f, World.Terrain.Size);
    }

    [Fact]
    public void Hollow_IsTheLowestPlaceAndAboutThreeMetresDeep()
    {
        Heightfield t = World.Terrain;
        int lowest = Array.IndexOf(t.Heights, t.Heights.Min());
        var lowestPoint = new Vector2(lowest % t.Resolution, lowest / t.Resolution);
        Assert.True(Vector2.Distance(lowestPoint, Layout.HollowCenter) < Layout.HollowRadius * 0.5f,
            $"lowest point {lowestPoint} is not in the hollow");
        float depth = Layout.BaseHeight - t.Heights.Min();
        Assert.InRange(depth, 2.4f, 3.8f);
    }

    [Fact]
    public void Clearing_IsFlatAndHasNoTrees()
    {
        Heightfield t = World.Terrain;
        for (int iz = 0; iz < t.Resolution - 1; iz++)
        {
            for (int ix = 0; ix < t.Resolution - 1; ix++)
            {
                if (Vector2.Distance(new Vector2(ix + 0.5f, iz + 0.5f), Layout.ClearingCenter) < Layout.ClearingRadius)
                {
                    Assert.True(t.CellSlopeDegrees(ix, iz) < 3f, $"clearing cell ({ix},{iz}) slopes");
                }
            }
        }
        Assert.DoesNotContain(World.Trees, tree =>
            Vector2.Distance(new Vector2(tree.Base.X, tree.Base.Z), Layout.ClearingCenter) < Layout.ClearingRadius + tree.Radius);
    }

    [Fact]
    public void Slopes_IncludeWalkableHillsidesAndAnUnwalkableFace()
    {
        Heightfield t = World.Terrain;
        int hillside = 0, unwalkable = 0;
        for (int iz = 0; iz < t.Resolution - 1; iz++)
        {
            for (int ix = 0; ix < t.Resolution - 1; ix++)
            {
                float s = t.CellSlopeDegrees(ix, iz);
                if (s >= 10f && s <= 40f) hillside++;
                if (s > 45f) unwalkable++;
            }
        }
        Assert.True(hillside > 400, $"only {hillside} cells with 10-40 deg slopes");
        Assert.True(unwalkable > 50, $"only {unwalkable} cells steeper than 45 deg");
    }

    [Fact]
    public void Trees_AreManyAndLeaveRoomToPass()
    {
        Assert.InRange(World.Trees.Count, 400, 3000);
        var trees = World.Trees;
        for (int i = 0; i < trees.Count; i++)
        {
            for (int j = i + 1; j < trees.Count; j++)
            {
                float d = Vector2.Distance(new(trees[i].Base.X, trees[i].Base.Z), new(trees[j].Base.X, trees[j].Base.Z));
                float gap = d - trees[i].Radius - trees[j].Radius;
                Assert.True(gap >= Layout.TreeMinGap - 1e-3f, $"trees {i} and {j} are only {gap:0.00} m apart");
            }
        }
    }

    [Fact]
    public void Trees_StandOnTheGroundAndHaveSensibleSizes()
    {
        foreach (var tree in World.Trees)
        {
            Assert.InRange(tree.Radius, Layout.TreeMinRadius, Layout.TreeMaxRadius);
            Assert.InRange(tree.Height, Layout.TreeMinHeight, Layout.TreeMaxHeight);
            float ground = World.Terrain.SampleHeight(tree.Base.X, tree.Base.Z);
            Assert.True(tree.Base.Y <= ground, $"trunk at {tree.Base} floats above the ground ({ground:0.00})");
        }
    }

    [Fact]
    public void Trees_DoNotOverlapObstacles()
    {
        foreach (var tree in World.Trees)
        {
            var p = new Vector2(tree.Base.X, tree.Base.Z);
            foreach (var o in World.Obstacles)
            {
                Assert.True(o.DistanceToFootprint(p) >= tree.Radius + 1f, $"tree at {p} touches {o.Name}");
            }
        }
    }

    [Theory]
    [InlineData("ledge_0.4", 0.4f)]
    [InlineData("ledge_0.5", 0.5f)]
    [InlineData("ledge_1.2", 1.2f)]
    [InlineData("ledge_1.7", 1.7f)]
    [InlineData("ledge_2.2", 2.2f)]
    [InlineData("ledge_3.0", 3f)]
    [InlineData("log_0.3", 0.3f)]
    [InlineData("log_0.6", 0.6f)]
    [InlineData("log_1.4", 1.4f)]
    [InlineData("drop_platform", 3f)]
    [InlineData("drop_0.5", 2.5f)]
    [InlineData("drop_1.0", 2f)]
    [InlineData("drop_2.0", 1f)]
    public void CourseObstacles_HaveTheirIntendedHeight(string name, float height)
    {
        Assert.Equal(height, World.Obstacle(name).HeightAboveGround, 3);
    }

    [Theory]
    [InlineData("ramp_20", 20f)]
    [InlineData("ramp_35", 35f)]
    [InlineData("ramp_45", 45f)]
    [InlineData("ramp_55", 55f)]
    [InlineData("drop_ramp", 20f)]
    public void Ramps_HaveTheirIntendedAngle(string name, float degrees)
    {
        Assert.Equal(degrees, World.Obstacle(name).RampDegrees, 2);
    }

    [Fact]
    public void CourseObstacles_HaveRoomToApproachFromTheSouth()
    {
        foreach (var o in World.Obstacles.Where(o => Layout.InCourse(new Vector2(o.Center.X, o.Center.Z))))
        {
            // 3 m in front (south) of the obstacle must be free of other obstacles.
            float frontZ = o.Kind == ObstacleKind.Log ? MathF.Max(o.Start.Z, o.End.Z) + o.Radius : o.Center.Z + o.Size.Z * 0.5f;
            var front = new Vector2(o.Center.X, frontZ + 1.5f);
            foreach (var other in World.Obstacles.Where(x => x.Name != o.Name && !IsPartOfSameFeature(o, x)))
            {
                Assert.True(other.DistanceToFootprint(front) > 1f, $"{other.Name} blocks the approach to {o.Name}");
            }
        }
    }

    // The leaning log rests on its support rock, and the drop tower is one feature made of several blocks.
    private static bool IsPartOfSameFeature(Obstacle a, Obstacle b) =>
        (a.Name.StartsWith("log_leaning") || a.Name.StartsWith("log_support")) && (b.Name.StartsWith("log_leaning") || b.Name.StartsWith("log_support"))
        || (a.Name.StartsWith("drop_") && b.Name.StartsWith("drop_"));

    [Fact]
    public void Forest_HasScatteredFallenLogsAndABridgeOverTheHollow()
    {
        Assert.Equal(Layout.ScatteredLogs, World.Obstacles.Count(o => o.Name.StartsWith("log_forest_")));
        Obstacle bridge = World.Obstacle("log_bridge");
        Assert.True(MathF.Abs(bridge.Start.X - bridge.End.X) > Layout.HollowRadius * 2f, "the bridge does not span the hollow");
    }

    [Fact]
    public void FindPath_ReturnsAChainOfWalkableNeighbouringCells()
    {
        var map = new WalkabilityMap(World);
        List<Vector2> path = map.FindPath(Layout.ClearingCenter, Layout.HollowCenter);
        Assert.NotEmpty(path);
        Assert.Equal(map.PathLength(Layout.ClearingCenter, Layout.HollowCenter) + 1, path.Count);
        for (int i = 0; i < path.Count; i++)
        {
            Assert.True(map.IsWalkable((int)path[i].X, (int)path[i].Y), $"path cell {path[i]} is not walkable");
            if (i > 0) Assert.True(Vector2.Distance(path[i], path[i - 1]) < 1.5f, "path cells are not neighbours");
        }
    }

    [Fact]
    public void World_IsTraversable_FromTheClearingToTheHollowTheCourseAndTheHill()
    {
        var map = new WalkabilityMap(World);
        Vector2 start = Layout.ClearingCenter;
        Assert.True(map.IsConnected(start, Layout.HollowCenter), "no walkable path from the clearing to the hollow");
        Assert.True(map.IsConnected(start, new Vector2(40f, 38f)), "no walkable path from the clearing to the course");
        Assert.True(map.IsConnected(start, Layout.HillCenter), "no walkable path from the clearing to the hilltop");
    }
}
