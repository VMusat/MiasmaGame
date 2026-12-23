using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Tests.MiasmaTests;

/// <summary>The tongues in the whole game (Milestone 7): the miasma minds the player and the companions, and a refuge or a height is safe.</summary>
[TestSuite]
public class HarmfulTongueTests
{
    [TestCase, RequireGodotRuntime]
    public async Task ItReachesForThePlayerWhoLingers_AndIsSeenAndTold()
    {
        using var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(4);
        var forest = (Forest)runner.Scene();
        MiasmaSystem miasma = forest.Miasma;
        var group = forest.GetNode<CompanionGroup>("Companions");
        Check.Equal(1 + group.Members.Count, miasma.People.Count);
        forest.Player.ReadDeviceInput = false;
        miasma.Tongues.Eagerness = 1f;
        HarmfulTongue? started = null;
        miasma.TongueStarted += t => { if (t.Prey == 0) started ??= t; };

        NVector2 by = ByAStillEdge(miasma.Simulation!);
        forest.Player.Teleport(new Vector3(by.X, forest.World.Terrain.SampleHeight(by.X, by.Y) + 0.05f, by.Y));
        await runner.SimulateFrames(150);
        Check.True(started is null, "not at once");
        for (int k = 0; k < 20 && started is null; k++) await runner.SimulateFrames(10);
        Check.True(started is not null, "it goes for the player who stays");
        await runner.SimulateFrames(20);
        Check.True(miasma.Tongues.Lunges == 0, "it warns before it lunges");
        var fog = forest.GetNode<MiasmaFogView>("MiasmaFog");
        Check.True(fog.Claws is { Glow: > 0.1f }, "it is seen while it warns");
    }

    private static NVector2 ByAStillEdge(MiasmaSimulation sim)
    {
        MiasmaGrid grid = sim.Grid;
        (float least, NVector2 by) = (float.MaxValue, default);
        for (int z = 8; z < grid.Size - 8; z++)
        {
            for (int x = 8; x < grid.Size - 8; x++)
            {
                var at = new NVector2(x + 0.5f, z + 0.5f);
                float moving = sim.VelocityAt(at).Length();
                if (sim.Density[grid.Index(x, z)] is < 0.8f or > 2.5f || moving >= least) continue;
                for (int k = 0; k < 8; k++)
                {
                    var way = new NVector2(Mathf.Cos(k * Mathf.Tau / 8f), Mathf.Sin(k * Mathf.Tau / 8f));
                    bool clear = sim.DensityAt(at - way * 2f) > 1f;
                    for (float d = 2f; d <= 6f && clear; d += 1f)
                    {
                        NVector2 p = at + way * d;
                        int i = grid.Index((int)p.X, (int)p.Y);
                        clear = sim.Density[i] < 0.08f && grid.Determination[i] < 0.05f && grid.MobilityEast[i] > 0.6f;
                    }
                    if (clear) (least, by) = (moving, at + way * 2.3f);
                }
            }
        }
        return by;
    }
}
