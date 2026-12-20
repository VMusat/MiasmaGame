using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.DebugTools;
using MiasmaGame.Tests.Mobility;

namespace MiasmaGame.Tests.DebugTests;

/// <summary>The F1 debug overlay of the forest scene.</summary>
[TestSuite]
public class DebugHudTests
{
    [TestCase, RequireGodotRuntime]
    public async Task Hud_IsHiddenAtStartAndTogglesWithF1()
    {
        using var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(2);
        var hud = runner.Scene().GetNode<DebugHud>("DebugHud");
        Check.True(!hud.Visible, "the HUD is visible at start");

        runner.SimulateKeyPressed(Key.F1);
        await runner.SimulateFrames(2);
        Check.True(hud.Visible, "F1 (toggle_debug) did not show the HUD");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Hud_ShowsCharacterAndCameraData()
    {
        using var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(2);
        var hud = runner.Scene().GetNode<DebugHud>("DebugHud");
        hud.Visible = true;
        hud.Refresh(16.6);
        foreach (string field in new[] { "FPS", "Speed", "Step-ups", "climbs", "Position", "Camera", "shoulder" })
        {
            Check.True(hud.Text.Contains(field), $"HUD text has no '{field}': {hud.Text}");
        }
    }
}
