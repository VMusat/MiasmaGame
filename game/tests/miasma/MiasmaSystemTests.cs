using System;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.DebugTools;
using MiasmaGame.Miasma;
using MiasmaGame.Tests.Mobility;

namespace MiasmaGame.Tests.MiasmaTests;

/// <summary>The miasma running in the forest scene (Milestone 2): clock, debug keys, conservation, cost.</summary>
[TestSuite]
public class MiasmaSystemTests
{
    private const string Forest = "res://scenes/world/Forest.tscn";

    private static async Task<(ISceneRunner Runner, MiasmaSystem Miasma)> Load()
    {
        var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(2);
        return (runner, runner.Scene().GetNode<MiasmaSystem>("Miasma"));
    }

    [TestCase, RequireGodotRuntime]
    public async Task Forest_StartsTheMiasmaWithTheLevelZones()
    {
        var (runner, miasma) = await Load();
        using var _ = runner;
        Check.True(miasma.Simulation is not null, "the forest did not start the miasma");
        Check.Equal(128, miasma.Simulation!.Grid.Size);
        CheckExtra.Above(100f, (float)miasma.Simulation.Mass(), "miasma laid by the zones (m³)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Clock_StepsTwentyTimesPerSecond()
    {
        var (runner, miasma) = await Load();
        using var _ = runner;
        long before = miasma.Simulation!.StepCount;
        await runner.SimulateFrames(60);
        long steps = miasma.Simulation.StepCount - before;
        Check.True(steps >= 19 && steps <= 21, $"{steps} steps in one second of game (expected 20)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task F4_SpeedsUpTime()
    {
        var (runner, miasma) = await Load();
        using var _ = runner;
        runner.SimulateKeyPressed(Key.F4);
        await runner.SimulateFrames(2);
        Check.Equal(4f, miasma.TimeScale);
        long before = miasma.Simulation!.StepCount;
        await runner.SimulateFrames(60);
        long steps = miasma.Simulation.StepCount - before;
        Check.True(steps >= 78 && steps <= 82, $"{steps} steps in one second at ×4 (expected 80)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task F6_ReleasesMiasmaAtThePlayer_AndF7_ResetsIt()
    {
        var (runner, miasma) = await Load();
        using var _ = runner;
        var sim = miasma.Simulation!;
        double initial = sim.Mass();
        await runner.SimulateFrames(10);

        runner.SimulateKeyPressed(Key.F6);
        await runner.SimulateFrames(2);
        CheckExtra.Above(10f, (float)sim.Released, "miasma released by F6 (m³)");
        var player = runner.Scene().GetNode<Node3D>("Player");
        CheckExtra.Above(0.5f, miasma.DensityAt(player.GlobalPosition), "thickness under the player after F6 (m)");

        runner.SimulateKeyPressed(Key.F7);
        await runner.SimulateFrames(1);
        Check.Equal(0.0, sim.Released);
        CheckExtra.Near((float)initial, (float)sim.Mass(), 1e-3f, "mass right after F7 (the level's zones)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task InGodot_MovingItKeepsTheAmount()
    {
        var (runner, miasma) = await Load();
        using var _ = runner;
        // Transport only: no fading of thin films, no growth (applied from the tuning resource, as when editing it).
        miasma.Tuning!.ThinThreshold = 0f;
        miasma.Tuning.GrowthRate = 0f;
        await runner.SimulateFrames(70);
        var sim = miasma.Simulation!;
        Check.Equal(0f, sim.Settings.ThinThreshold);
        // The zones' sources may still replace what faded before the tuning applied: check the books, not the total.
        double before = sim.Mass() - sim.NetChange;
        sim.Cut(new System.Numerics.Vector2(20f, 30f), new System.Numerics.Vector2(40f, 30f), 3f, 4f);
        await runner.SimulateFrames(240);
        double error = Math.Abs(sim.Mass() - sim.NetChange - before) / before;
        Check.True(error < 1e-6, $"relative mass change {error:E2} over 4 s of game");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Step_CostsLittleEvenInDebug()
    {
        var (runner, miasma) = await Load();
        using var _ = runner;
        await runner.SimulateFrames(60);
        GD.Print($"    MIASMA step in Godot: {miasma.StepMilliseconds:0.000} ms");
        CheckExtra.Below(5f, (float)miasma.StepMilliseconds, "ms per miasma step in Godot");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Hud_ShowsTheMiasma()
    {
        var (runner, _) = await Load();
        using var r = runner;
        var hud = runner.Scene().GetNode<DebugHud>("DebugHud");
        hud.Visible = true;
        hud.Refresh(16.6);
        Check.True(hud.Text.Contains("Miasma"), $"HUD text has no miasma line: {hud.Text}");
    }

    [TestCase, RequireGodotRuntime]
    public async Task F3_CyclesTheMapThroughItsModes()
    {
        var (runner, _) = await Load();
        using var r = runner;
        var map = runner.Scene().GetNode<MiasmaMapView>("MiasmaMap");
        Check.True(!map.Visible, "the map is visible at start");
        foreach (var expected in new[] { MiasmaMapView.Mode.Thickness, MiasmaMapView.Mode.Flow, MiasmaMapView.Mode.Determination, MiasmaMapView.Mode.Off })
        {
            runner.SimulateKeyPressed(Key.F3);
            await runner.SimulateFrames(4);
            Check.Equal(expected, map.Current);
            Check.Equal(expected != MiasmaMapView.Mode.Off, map.Visible);
        }
        Check.True(map.Texture is not null, "the map has no texture");
        Check.Equal(128, map.Texture!.GetWidth());
    }

    [TestCase, RequireGodotRuntime]
    public async Task F8_TogglesThe3DLayer()
    {
        var (runner, _) = await Load();
        using var r = runner;
        var layer = runner.Scene().GetNode<MiasmaLayerView>("MiasmaLayer");
        await runner.SimulateFrames(4);
        Check.True(layer.Visible, "the 3D layer is hidden at start");
        Check.True(layer.Mesh is not null, "the 3D layer has no mesh after a step");
        runner.SimulateKeyPressed(Key.F8);
        await runner.SimulateFrames(2);
        Check.True(!layer.Visible, "F8 did not hide the 3D layer");
    }
}
