using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The static fields the miasma reads, built from the real forest.</summary>
public class GridTests
{
    private static MiasmaGrid Grid => TestWorld.Grid;
    private static WorldData World => TestWorld.World;

    [Fact]
    public void Grid_CoversTheTerrainWithOneMetreCells()
    {
        Assert.Equal(128, Grid.Size);
        Assert.Equal(128 * 128, Grid.Count);
    }

    [Fact]
    public void Ground_MatchesTheTerrainAwayFromObstacles()
    {
        int checkedCells = 0;
        for (int z = 2; z < Grid.Size; z += 9)
        {
            for (int x = 2; x < Grid.Size; x += 9)
            {
                var centre = new Vector2(x + 0.5f, z + 0.5f);
                if (World.Obstacles.Any(o => o.DistanceToFootprint(centre) < 1f)) continue;
                float terrain = World.Terrain.SampleHeight(centre.X, centre.Y);
                Assert.InRange(Grid.Ground[Grid.Index(x, z)], terrain - 0.1f, terrain + 0.1f);
                checkedCells++;
            }
        }
        Assert.True(checkedCells > 100, $"only {checkedCells} cells checked");
    }

    [Fact]
    public void Rocks_RaiseTheGround()
    {
        Obstacle rock = World.Obstacle("ledge_2.2");
        var (x, z) = MiasmaGrid.CellOf(new Vector2(rock.Center.X, rock.Center.Z));
        Assert.InRange(Grid.Ground[Grid.Index(x, z)], rock.GroundHeight + 2.1f, rock.GroundHeight + 2.3f);
    }

    [Fact]
    public void Ramps_RiseTowardsTheirHighEnd()
    {
        Obstacle ramp = World.Obstacle("ramp_20");
        var (x, low) = MiasmaGrid.CellOf(new Vector2(ramp.Center.X, ramp.Center.Z + ramp.Size.Z * 0.4f));
        var (_, high) = MiasmaGrid.CellOf(new Vector2(ramp.Center.X, ramp.Center.Z - ramp.Size.Z * 0.4f));
        float lowTop = Grid.Ground[Grid.Index(x, low)] - ramp.GroundHeight;
        float highTop = Grid.Ground[Grid.Index(x, high)] - ramp.GroundHeight;
        Assert.InRange(lowTop, 0f, 0.6f);
        Assert.InRange(highTop, 1.4f, 2.05f);
    }

    [Fact]
    public void Determination_IsOneInTheClearingAndZeroInDeepForest()
    {
        var (cx, cz) = MiasmaGrid.CellOf(World.Layout.ClearingCenter);
        Assert.True(Grid.Determination[Grid.Index(cx, cz)] > 0.99f);

        int deepest = Enumerable.Range(0, Grid.Count).MaxBy(i => Grid.Forest[i]);
        Assert.True(Grid.Forest[deepest] > 0.9f, $"densest forest {Grid.Forest[deepest]}");
        Assert.Equal(0f, Grid.Determination[deepest]);
    }

    [Fact]
    public void Mobility_IsLowInTrunksAndForestAndFullInTheOpen()
    {
        TreeTrunk thick = World.Trees.MaxBy(t => t.Radius);
        var (tx, tz) = MiasmaGrid.CellOf(new Vector2(thick.Base.X, thick.Base.Z));
        Assert.Equal(MiasmaSettings.Default.TrunkMobility, Grid.Mobility[Grid.Index(tx, tz)]);

        int deepest = Enumerable.Range(0, Grid.Count).MaxBy(i => Grid.Forest[i]);
        Assert.True(Grid.Mobility[deepest] < 0.3f, $"mobility in the densest forest {Grid.Mobility[deepest]}");

        var (cx, cz) = MiasmaGrid.CellOf(World.Layout.ClearingCenter);
        Assert.Equal(1f, Grid.Mobility[Grid.Index(cx, cz)]);
    }

    [Fact]
    public void Borders_AreClosed()
    {
        int last = Grid.Size - 1;
        for (int k = 0; k < Grid.Size; k++)
        {
            Assert.Equal(0f, Grid.MobilityEast[Grid.Index(last, k)]);
            Assert.Equal(0f, Grid.MobilitySouth[Grid.Index(k, last)]);
        }
    }

    [Fact]
    public void SameWorld_GivesIdenticalGrid()
    {
        MiasmaGrid again = MiasmaGrid.FromWorld(World, MiasmaSettings.Default);
        Assert.Equal(Grid.Ground, again.Ground);
        Assert.Equal(Grid.Mobility, again.Mobility);
        Assert.Equal(Grid.Determination, again.Determination);
    }

    [Fact]
    public void MirrorTiled_KeepsTheFieldsAndClosesTheNewBorders()
    {
        MiasmaGrid big = Grid.MirrorTiled(256);
        Assert.Equal(256, big.Size);
        Assert.Equal(Grid.Ground[Grid.Index(10, 20)], big.Ground[big.Index(10, 20)]);
        Assert.Equal(Grid.Ground[Grid.Index(127 - 10, 20)], big.Ground[big.Index(128 + 10, 20)]);
        Assert.Equal(0f, big.MobilityEast[big.Index(255, 0)]);
    }
}
