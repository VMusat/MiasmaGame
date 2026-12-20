using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MiasmaGame.WorldView;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Performance run (risk G5): a sibling <see cref="RouteDriver"/> takes the player along a real path through the
/// densest forest while the camera turns; with vsync off this records every frame time, prints percentiles and quits.
/// Run it in a window (rendering is the point): .\scripts\perf.ps1
/// </summary>
public partial class PerfRun : Node
{
    [Export] public float WarmupSeconds = 2f;
    [Export] public float MeasureSeconds = 30f;

    private Forest _forest = null!;
    private RouteDriver _route = null!;
    private readonly List<double> _frameMs = new(8192);
    private double _elapsed;
    private ulong _lastTicks;
    private long _maxDrawCalls;

    public override void _Ready()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        _forest = GetParent().GetNode<Forest>("Forest");
        _route = GetParent().GetNode<RouteDriver>("Route");
        _lastTicks = Time.GetTicksUsec();
    }

    public override void _Process(double delta)
    {
        ulong now = Time.GetTicksUsec();
        double frameMs = (now - _lastTicks) / 1000.0;
        _lastTicks = now;
        _elapsed += delta;
        if (_elapsed < WarmupSeconds) return;

        _frameMs.Add(frameMs);
        _maxDrawCalls = Math.Max(_maxDrawCalls, (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));
        if (_elapsed >= WarmupSeconds + MeasureSeconds || _route.Finished) Finish();
    }

    private void Finish()
    {
        var sorted = _frameMs.OrderBy(x => x).ToArray();
        double P(double q) => sorted[Math.Min(sorted.Length - 1, (int)(q * sorted.Length))];
        Vector2I size = DisplayServer.WindowGetSize();
        GD.Print($"PERF resolution={size.X}x{size.Y} frames={sorted.Length} avg_fps={1000.0 / sorted.Average():0} " +
                 $"p50_ms={P(0.50):0.00} p95_ms={P(0.95):0.00} p99_ms={P(0.99):0.00} max_ms={sorted[^1]:0.00} " +
                 $"max_draw_calls={_maxDrawCalls} trees={_forest.World.Trees.Count} route={_route.Progress:P0} " +
                 $"gpu={RenderingServer.GetVideoAdapterName()}");
        GetTree().Quit();
    }
}
