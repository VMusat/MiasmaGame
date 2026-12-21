using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Miasma;
using MiasmaGame.Tests.Mobility;

namespace MiasmaGame.Tests.MiasmaTests;

/// <summary>The miasma drawn as volumetric fog in the forest (Milestone 3).</summary>
[TestSuite]
public class FogTests
{
    private const string Forest = "res://scenes/world/Forest.tscn";

    [TestCase, RequireGodotRuntime]
    public async Task Fog_CoversTheMapAndFollowsTheSimulation()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(8);
        var fog = runner.Scene().GetNode<MiasmaFogView>("MiasmaFog");
        var env = runner.Scene().GetNode<WorldEnvironment>("WorldEnvironment").Environment;
        var sim = runner.Scene().GetNode<MiasmaSystem>("Miasma").Simulation!;

        Check.True(fog.Visible, "the fog is hidden at start");
        Check.True(env.VolumetricFogEnabled, "volumetric fog is off");
        Check.True(fog.Volume is not null, "no fog volume after the first steps");
        Check.Equal(new Vector3(128, 30, 128), fog.Volume!.Size);
        Check.True(fog.Volume.Material is ShaderMaterial, "the fog volume has no fog shader");

        // The high layer follows the base: over a pocket it is above the base's top, and never below anywhere.
        await runner.SimulateFrames(120);
        var ambient = fog.Ambient!;
        int pocket = sim.Grid.Index(76, 52);
        float baseTop = sim.Grid.Ground[pocket] + sim.Density[pocket];
        CheckExtra.Above(baseTop + 0.2f, ambient.Top[pocket], "high layer over the forest pocket (m)");
        for (int i = 0; i < ambient.Top.Length; i++)
        {
            if (ambient.Top[i] < sim.Grid.Ground[i] + sim.Density[i] - 1e-4f)
            {
                Check.True(false, $"high layer under the base at cell {i}");
                break;
            }
        }
        CheckExtra.Below(5f, (float)fog.UploadMilliseconds, "fog update cost (ms, Debug)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task F8_SwapsTheFogAndTheProvisionalLayer()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(4);
        var fog = runner.Scene().GetNode<MiasmaFogView>("MiasmaFog");
        var layer = runner.Scene().GetNode<MiasmaLayerView>("MiasmaLayer");
        var env = runner.Scene().GetNode<WorldEnvironment>("WorldEnvironment").Environment;
        Check.True(fog.Visible && !layer.Visible, "at start: fog shown, provisional layer hidden");

        runner.SimulateKeyPressed(Key.F8);
        await runner.SimulateFrames(4);
        Check.True(!fog.Visible && layer.Visible, "F8 did not swap to the provisional layer");
        Check.True(!env.VolumetricFogEnabled, "volumetric fog still on with the provisional layer");
        Check.True(layer.Mesh is not null, "the provisional layer has no mesh");

        runner.SimulateKeyPressed(Key.F8);
        await runner.SimulateFrames(2);
        Check.True(fog.Visible && !layer.Visible && env.VolumetricFogEnabled, "F8 did not swap back to the fog");
    }
}
