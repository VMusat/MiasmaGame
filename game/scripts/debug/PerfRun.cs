using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.WorldView;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Performance run (risk G5): drives the player through the densest forest while the camera turns, with vsync
/// off, records every frame time and prints percentiles, then quits. Run it in a window (rendering is the point):
///   & $env:GODOT --path game res://scenes/debug/PerfRun.tscn --resolution 1920x1080
/// </summary>
public partial class PerfRun : Node
{
    [Export] public float WarmupSeconds = 2f;
    [Export] public float MeasureSeconds = 20f;
    /// <summary>Camera turn speed in radians per second, so every direction of the forest is rendered.</summary>
    [Export] public float CameraTurnSpeed = 0.6f;

    private static readonly Vector2[] Route = [new(28, 96), new(55, 82), new(80, 98), new(100, 100), new(100, 60), new(70, 55), new(40, 70)];

    private Forest _forest = null!;
    private readonly List<double> _frameMs = new(4096);
    private double _elapsed;
    private int _waypoint = 1;
    private ulong _lastTicks;
    private long _maxDrawCalls;

    public override void _Ready()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        _forest = GetParent().GetNode<Forest>("Forest");
        _lastTicks = Time.GetTicksUsec();
    }

    public override void _Process(double delta)
    {
        ulong now = Time.GetTicksUsec();
        double frameMs = (now - _lastTicks) / 1000.0;
        _lastTicks = now;
        _elapsed += delta;

        MobilityCharacter player = _forest.Player;
        player.ReadDeviceInput = false;
        _forest.CameraRig.Yaw += CameraTurnSpeed * (float)delta;

        // Walk towards the next waypoint; sprint so the run covers more forest.
        Vector2 target = Route[_waypoint];
        var here = new Vector2(player.GlobalPosition.X, player.GlobalPosition.Z);
        if (here.DistanceTo(target) < 3f) _waypoint = (_waypoint + 1) % Route.Length;
        Vector2 dir = (target - here).Normalized();
        player.Command = new CharacterCommand { Move = new Vector3(dir.X, 0f, dir.Y), Sprint = true };

        if (_elapsed < WarmupSeconds) return;
        _frameMs.Add(frameMs);
        _maxDrawCalls = Math.Max(_maxDrawCalls, (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));

        if (_elapsed >= WarmupSeconds + MeasureSeconds) Finish();
    }

    private void Finish()
    {
        var sorted = _frameMs.OrderBy(x => x).ToArray();
        double P(double q) => sorted[Math.Min(sorted.Length - 1, (int)(q * sorted.Length))];
        Vector2I size = DisplayServer.WindowGetSize();
        GD.Print($"PERF resolution={size.X}x{size.Y} frames={sorted.Length} avg_fps={1000.0 / sorted.Average():0} " +
                 $"p50_ms={P(0.50):0.00} p95_ms={P(0.95):0.00} p99_ms={P(0.99):0.00} max_ms={sorted[^1]:0.00} " +
                 $"max_draw_calls={_maxDrawCalls} trees={_forest.World.Trees.Count} gpu={RenderingServer.GetVideoAdapterName()}");
        GetTree().Quit();
    }
}
