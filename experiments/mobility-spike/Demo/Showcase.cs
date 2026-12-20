using System;
using System.Collections.Generic;
using Godot;
using MiasmaGame.Characters;
using MobilitySpike.Course;

namespace MobilitySpike.Demo;

/// <summary>
/// Scripted walk-throughs for visual review with Movie Maker. Pick one with "-- --route=NAME".
/// Each route builds a few lanes, spawns characters with scripted commands and a fixed camera, then quits.
/// </summary>
public partial class Showcase : Node3D
{
    private sealed record Actor(Lane Lane, Vector3 Start, Func<int, CharacterCommand> Script);
    private sealed record Route(Lane[] Lanes, Actor[] Actors, Vector3 CameraOffset, Vector3 LookOffset, int Ticks, float Fov = 60f);

    private static readonly Vector3 F = new(0, 0, 1);
    private static CharacterCommand Walk(Vector3 d) => new() { Move = d };
    private static CharacterCommand Jump(Vector3 d) => new() { Move = d, JumpPressed = true };

    // Camera offsets are relative to the first lane of the route.
    private static readonly Dictionary<string, Route> Routes = new()
    {
        ["step40"] = new([Lane.Step40], [new(Lane.Step40, Vector3.Zero, _ => Walk(F))],
            new Vector3(6f, 1.2f, 3f), new Vector3(0f, 0.6f, 3f), 120),
        ["step50"] = new([Lane.Step50], [new(Lane.Step50, Vector3.Zero, i => i < 100 ? Walk(F) : i == 100 ? Jump(F) : Walk(F))],
            new Vector3(6f, 1.2f, 3f), new Vector3(0f, 0.6f, 3f), 170),
        ["steps"] = new([Lane.Step20, Lane.Step30, Lane.Step40, Lane.Step50],
            [new(Lane.Step20, Vector3.Zero, _ => Walk(F)), new(Lane.Step30, Vector3.Zero, _ => Walk(F)),
             new(Lane.Step40, Vector3.Zero, _ => Walk(F)), new(Lane.Step50, Vector3.Zero, _ => Walk(F))],
            new Vector3(-6f, 5f, -4f), new Vector3(10.5f, 0f, 4f), 120),
        ["stairs-up"] = new([Lane.Stairs], [new(Lane.Stairs, Vector3.Zero, _ => Walk(F))],
            new Vector3(7f, 1.8f, 4f), new Vector3(0f, 1.0f, 4f), 120),
        ["stairs-down"] = new([Lane.Stairs], [new(Lane.Stairs, new Vector3(0f, TestCourse.StairsTopY, TestCourse.StairsTopZ + 1.5f), _ => Walk(-F))],
            new Vector3(7f, 1.8f, 4f), new Vector3(0f, 1.0f, 4f), 120),
        // Walks into the wall (no climb), then jumps while pushing: climbs.
        ["ledge130"] = new([Lane.Ledge130], [new(Lane.Ledge130, Vector3.Zero, i => i == 80 ? Jump(F) : Walk(F))],
            new Vector3(6f, 1.5f, 3f), new Vector3(0f, 1.0f, 3f), 150),
        ["ledge200"] = new([Lane.Ledge200], [new(Lane.Ledge200, Vector3.Zero, i => i % 50 == 20 ? Jump(F) : Walk(F))],
            new Vector3(6f, 1.6f, 3f), new Vector3(0f, 1.1f, 3f), 150),
        // Walks a square: the visor should always point where it walks.
        ["facing"] = new([Lane.Flat], [new(Lane.Flat, Vector3.Zero, i => Walk((i / 30 % 4) switch { 0 => Vector3.Right, 1 => Vector3.Back, 2 => Vector3.Left, _ => Vector3.Forward }))],
            new Vector3(5f, 4f, 5f), new Vector3(0f, 0.8f, 0f), 120),
        ["ledge150-jump"] = new([Lane.Ledge150], [new(Lane.Ledge150, Vector3.Zero, i => i == 20 ? Jump(F) : Walk(F))],
            new Vector3(6f, 1.5f, 3f), new Vector3(0f, 1.0f, 3f), 150),
        ["ledge180"] = new([Lane.Ledge180], [new(Lane.Ledge180, Vector3.Zero, i => i % 50 == 20 ? Jump(F) : Walk(F))],
            new Vector3(6f, 1.5f, 3f), new Vector3(0f, 1.0f, 3f), 150),
        ["lowceiling"] = new([Lane.LowCeiling], [new(Lane.LowCeiling, Vector3.Zero, i => i % 50 == 20 ? Jump(F) : Walk(F))],
            new Vector3(6f, 1.5f, 3f), new Vector3(0f, 1.2f, 3f), 150),
        ["slopes"] = new([Lane.Slope20, Lane.Slope35, Lane.Slope45, Lane.Slope55],
            [new(Lane.Slope20, Vector3.Zero, _ => Walk(F)), new(Lane.Slope35, Vector3.Zero, _ => Walk(F)),
             new(Lane.Slope45, Vector3.Zero, _ => Walk(F)), new(Lane.Slope55, Vector3.Zero, _ => Walk(F))],
            new Vector3(-7f, 5f, -5f), new Vector3(10.5f, 0.5f, 5f), 120),
        ["vcorner"] = new([Lane.VCorner], [new(Lane.VCorner, Vector3.Zero, i => i < 90 ? Walk(F) : Walk(-F))],
            new Vector3(0f, 9f, 1f), new Vector3(0f, 0f, 3.2f), 140),
    };

    private readonly List<(MobilityCharacter Body, Func<int, CharacterCommand> Script)> _actors = new();
    private Route _route = null!;
    private int _tick;

    public override void _Ready()
    {
        string name = "step40";
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--route=", StringComparison.Ordinal)) name = arg["--route=".Length..];
        if (!Routes.TryGetValue(name, out var route))
        {
            GD.PrintErr($"Unknown route '{name}'. Known: {string.Join(", ", Routes.Keys)}");
            GetTree().Quit(1);
            return;
        }
        _route = route;

        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.62f, 0.72f, 0.82f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.6f, 0.6f, 0.65f),
                AmbientLightEnergy = 0.6f,
            },
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-55f, 35f, 0f), ShadowEnabled = true });

        var course = new TestCourse { Name = "Course" };
        course.Build(route.Lanes);
        AddChild(course);

        var scene = ResourceLoader.Load<PackedScene>("res://Character/Character.tscn");
        foreach (var actor in route.Actors)
        {
            var body = scene.Instantiate<MobilityCharacter>();
            AddChild(body);
            body.Teleport(actor.Start + new Vector3(course.LaneX(actor.Lane), 0f, 0f));
            _actors.Add((body, actor.Script));
        }

        float x0 = course.LaneX(route.Lanes[0]);
        var camera = new Camera3D { Fov = route.Fov, Current = true };
        AddChild(camera);
        camera.Position = route.CameraOffset + new Vector3(x0, 0f, 0f);
        camera.LookAt(route.LookOffset + new Vector3(x0, 0f, 0f), Vector3.Up);

        var label = new Label { Text = $"route: {name}", Position = new Vector2(16, 12) };
        label.AddThemeFontSizeOverride("font_size", 26);
        var ui = new CanvasLayer();
        ui.AddChild(label);
        AddChild(ui);
        ProcessPhysicsPriority = -100; // set commands before the characters tick
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_route is null) return;
        if (_tick >= _route.Ticks)
        {
            GetTree().Quit();
            return;
        }
        foreach (var (body, script) in _actors) body.Command = script(_tick);
        _tick++;
    }
}
