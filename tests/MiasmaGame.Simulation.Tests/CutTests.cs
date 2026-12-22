using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>Walls stand, and a Cut opens them for as long as it should: about 8 s in the reference case (Valentin, 2026-12-22).</summary>
public class CutTests
{
    private const float Step = 0.05f;
    private static readonly MiasmaSettings Settings = MiasmaSettings.Default with { Dt = Step * 0.35f };
    private static readonly Vector2 Middle = new(64f, 64f);

    // A wall on flat ground with the forest as it is, after half a minute.
    private static MiasmaSimulation Wall(float height)
    {
        MiasmaGrid grid = TestWorld.Grid.WithFlatGround(4f);
        Array.Clear(grid.Determination);
        var wall = new MiasmaWall("test", Middle - Vector2.UnitY * 9f, Middle + Vector2.UnitY * 9f, height);
        grid.Raise(wall, Settings);
        var sim = new MiasmaSimulation(grid, Settings);
        sim.Lay(wall);
        for (int k = 0; k < 600; k++) sim.Step();
        return sim;
    }

    private static float Height(MiasmaSimulation sim)
    {
        float sum = 0f;
        for (int k = -6; k <= 6; k++) sum += sim.DensityAt(Middle + Vector2.UnitY * k);
        return sum / 13f;
    }

    private static bool Open(MiasmaSimulation sim)
    {
        for (float x = -4.5f; x <= 4.5f; x += 0.5f)
        {
            float best = float.MaxValue;
            for (float z = -1f; z <= 1f; z += 0.5f) best = MathF.Min(best, sim.DensityAt(Middle + new Vector2(x, z)));
            if (best > 0.3f) return false;
        }
        return true;
    }

    private static (float From, float Seconds) Cut(MiasmaSimulation wall, CutStrength strength)
    {
        MiasmaSimulation sim = wall.Clone();
        var cuts = new CutForces();
        cuts.Start(Middle - Vector2.UnitX * 7f, Middle + Vector2.UnitX * 7f, strength);
        float from = -1f, open = 0f;
        for (int k = 0; k < 600; k++)
        {
            cuts.Apply(sim, Step);
            sim.Step();
            if (!Open(sim)) continue;
            if (from < 0f) from = k * Step;
            open += Step;
        }
        return (from, open);
    }

    [Fact]
    public void AWallStands()
    {
        MiasmaSimulation sim = Wall(3.5f);
        float before = Height(sim);
        for (int k = 0; k < 2400; k++) sim.Step();
        Assert.InRange(before, 3f, 4.2f);
        Assert.InRange(Height(sim), 3f, 4.2f);
    }

    [Fact]
    public void TheReferenceWall_IsOpenForAboutEightSeconds_SoonAfterTheBlow()
    {
        (float from, float seconds) = Cut(Wall(3.5f), new CutStrength());
        Assert.InRange(from, 0f, 1.2f);
        Assert.InRange(seconds, 7f, 9f);
    }

    [Fact]
    public void TheWayIsAsWideAsItsFootprintSays()
    {
        MiasmaSimulation sim = Wall(3.5f).Clone();
        var cuts = new CutForces();
        var strength = new CutStrength();
        cuts.Start(Middle - Vector2.UnitX * 7f, Middle + Vector2.UnitX * 7f, strength);
        for (int k = 0; k < 40; k++)
        {
            cuts.Apply(sim, Step);
            sim.Step();
        }
        int clear = 0, all = 0;
        for (float x = -4f; x <= 4f; x += 0.5f)
        {
            for (float z = -strength.ClearHalf; z <= strength.ClearHalf; z += 0.35f)
            {
                all++;
                if (sim.DensityAt(Middle + new Vector2(x, z)) < 0.3f) clear++;
            }
        }
        Assert.True(clear >= 0.9f * all, $"{clear} of {all} points of the footprint are clear 2 s later");
    }

    [Fact]
    public void ThickerOrFasterMiasmaClosesSooner_AndMorePowerLater()
    {
        MiasmaSimulation wall = Wall(3.5f);
        float usual = Cut(wall, new CutStrength()).Seconds;
        float thicker = Cut(Wall(4.8f), new CutStrength()).Seconds, faster = Cut(wall, new CutStrength().With(1f, 1.6f)).Seconds;
        float stronger = Cut(wall, new CutStrength().With(1.6f, 1f)).Seconds;
        Assert.True(thicker < usual - 0.4f, $"thicker {thicker:0.0} s, usual {usual:0.0} s");
        Assert.True(faster < usual - 0.8f, $"faster {faster:0.0} s, usual {usual:0.0} s");
        Assert.True(stronger > usual + 1.5f, $"stronger {stronger:0.0} s, usual {usual:0.0} s");
    }

    [Fact]
    public void ACut_OnlyMovesMiasma_AndTheWallComesBack()
    {
        MiasmaSimulation wall = Wall(3.5f), a = wall.Clone(), b = wall.Clone();
        double before = wall.Mass() + wall.Dissipated;
        foreach (MiasmaSimulation sim in new[] { a, b })
        {
            var cuts = new CutForces();
            cuts.Start(Middle - Vector2.UnitX * 7f, Middle + Vector2.UnitX * 7f, new CutStrength());
            for (int k = 0; k < 1200; k++)
            {
                cuts.Apply(sim, Step);
                sim.Step();
            }
        }
        Assert.Equal(before, a.Mass() + a.Dissipated, before * 1e-4);
        Assert.Equal(a.Hash(), b.Hash());
        Assert.True(Height(a) > 2.8f, $"a minute later it is {Height(a):0.0} m tall");
    }

    [Fact]
    public void ThePrototypesWallsStandInTheLevel_AndCanBeWalkedRound()
    {
        WorldData world = TestWorld.World;
        MiasmaGrid grid = MiasmaGrid.FromWorld(world, Settings);
        IReadOnlyList<MiasmaZone> zones = MiasmaZone.ForPrototype(world, grid);
        IReadOnlyList<MiasmaWall> walls = MiasmaWall.ForPrototype(world);
        foreach (MiasmaWall wall in walls) grid.Raise(wall, Settings);
        var sim = new MiasmaSimulation(grid, Settings);
        sim.Reset(zones);
        foreach (MiasmaWall wall in walls) sim.Lay(wall);
        sim.WindNodes = MiasmaZone.WindForPrototype(zones);
        for (int k = 0; k < 1200; k++) sim.Step();
        var finder = new CompanionPathfinder(new WalkSurfaces(world, new WalkabilityMap(world, characterRadius: 0.6f)), WalkerAbility.Full);
        foreach (MiasmaWall wall in walls)
        {
            Vector2 middle = (wall.From + wall.To) / 2f, line = Vector2.Normalize(wall.To - wall.From), across = new(-line.Y, line.X);
            float height = 0f;
            for (int k = -6; k <= 6; k++) height += sim.DensityAt(middle + line * k) / 13f;
            Assert.True(height > 0.8f * wall.Height, $"{wall.Name}: {height:0.0} m tall after a minute");
            Vector3 a = Reachable(finder, world, middle - across * 9f), b = Reachable(finder, world, middle + across * 9f);
            var path = new List<PathStep>();
            Assert.Equal(PathResult.Full, finder.Find(a, b, sim.Density, MiasmaAversion.Careful, path));
            float length = 0f, worst = 0f;
            for (int k = 1; k < path.Count; k++)
            {
                length += Vector2.Distance(path[k - 1].Flat, path[k].Flat);
                for (float t = 0f; t <= 1f; t += 0.1f) worst = MathF.Max(worst, sim.DensityAt(Vector2.Lerp(path[k - 1].Flat, path[k].Flat, t)));
            }
            Assert.True(length is > 22f and < 80f && worst < 0.5f, $"{wall.Name}: the way round is {length:0} m, through at most {worst:0.00} m of miasma");
        }
    }

    private static Vector3 Reachable(CompanionPathfinder finder, WorldData world, Vector2 p)
    {
        var at = new Vector3(p.X, world.Terrain.SampleHeight(p.X, p.Y), p.Y);
        return finder.NearestReachable(at, at, out Vector3 near) ? near : at;
    }
}
