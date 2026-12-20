using GdUnit4;
using Godot;
using MiasmaGame.Simulation;
using static GdUnit4.Assertions;

namespace MiasmaGame.Tests;

/// <summary>
/// Integration tests for the placeholder main scene. They run inside a headless Godot.
/// </summary>
[TestSuite]
public class MainSceneTests
{
    private const string MainScenePath = "res://scenes/Main.tscn";

    [TestCase]
    [RequireGodotRuntime]
    public void MainScene_HasExpectedNodes()
    {
        var packed = ResourceLoader.Load<PackedScene>(MainScenePath);
        AssertThat(packed).IsNotNull();

        var root = packed.Instantiate<Node3D>();
        try
        {
            AssertThat(root.GetNodeOrNull<MeshInstance3D>("Ground")).IsNotNull();
            AssertThat(root.GetNodeOrNull<MeshInstance3D>("Player")).IsNotNull();
            AssertThat(root.GetNodeOrNull<Camera3D>("Camera")).IsNotNull();
            AssertThat(root.GetNodeOrNull<Label>("Hud/InfoLabel")).IsNotNull();
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase]
    [RequireGodotRuntime]
    public async Task MainScene_ShowsSimulationCoreVersion()
    {
        using var runner = ISceneRunner.Load(MainScenePath, true);
        await runner.SimulateFrames(1);

        var label = runner.Scene().GetNode<Label>("Hud/InfoLabel");
        AssertThat(label.Text).Contains(SimulationInfo.Describe());
    }
}
