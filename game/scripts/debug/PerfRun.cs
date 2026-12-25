using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Simulation;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Performance run (risk G5): a sibling <see cref="RouteDriver"/> takes the player along a real path through the
/// densest forest while the camera turns; with vsync off this records every frame time, prints percentiles and quits.
/// With PERF_SCENE=cut the player stands before a tall wall instead, reading and cutting over and over, so that the tear,
/// the highlight, the stroke and the future are on screen together (the worst case of Milestone 4).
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
    private bool _cutting, _drawing;
    private double _phase;
    private TimeSpan _gcBefore;
    private long _allocated;
    private ulong _logicFrom, _drawFrom, _drawTo;
    private int _cuts, _together, _hitches, _unfocused;
    private Concentration _concentration = null!;
    private MemoryWatch? _memory;
    private bool _collected;
    // Told at the end: printing takes some 14 ms and would make the next frame slow too.
    private readonly List<string> _said = [];

    public override void _Ready()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        _forest = GetParent().GetNode<Forest>("Forest");
        _route = GetParent().GetNode<RouteDriver>("Route");
        RenderingServer.FramePreDraw += BeforeDrawing;
        RenderingServer.FramePostDraw += AfterDrawing;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        if (float.TryParse(OS.GetEnvironment("PERF_SECONDS"), out float seconds)) MeasureSeconds = seconds;
        _cutting = OS.GetEnvironment("PERF_SCENE") == "cut";
        if (_cutting) StandBeforeWall();
        if (OS.GetEnvironment("PERF_MEMORY") == "1") _memory = new MemoryWatch();
        _lastTicks = Time.GetTicksUsec();
    }

    private void StandBeforeWall()
    {
        _route.ProcessMode = ProcessModeEnum.Disabled;
        MiasmaWall wall = MiasmaWall.ForPrototype(_forest.World)[1];
        NVector2 middle = (wall.From + wall.To) / 2f, line = NVector2.Normalize(wall.To - wall.From), across = new(line.Y, -line.X);
        if (across.X < 0f) across = -across;
        NVector2 at = middle - across * 9f;
        var player = _forest.GetNode<MobilityCharacter>("Player");
        player.ReadDeviceInput = false;
        player.Teleport(new Vector3(at.X, _forest.World.Terrain.SampleHeight(at.X, at.Y) + 0.05f, at.Y));
        var camera = _forest.GetNode<ThirdPersonCamera>("CameraRig");
        camera.Yaw = Mathf.Atan2(-across.X, -across.Y);
        camera.Pitch = Mathf.DegToRad(-6f);
        _concentration = _forest.GetNode<Concentration>("Concentration");
        _concentration.Cursor = GetViewport().GetVisibleRect().Size * 0.5f;
    }

    // Reads for 4 s, draws for 0.5 s, and again as soon as it can: the way is still open then.
    private void ReadAndCut(double real)
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        _phase += real;
        if (!_concentration.Active)
        {
            _drawing = false;
            _forest.GetNode<AspectPower>("AspectPower").Refill(100f);
            if (_concentration.CooldownLeft <= 0 && _concentration.Begin()) _phase = 0;
            return;
        }
        if (_cuts > 0 && _phase > 2.0) _together++;
        if (_phase < 4.0) return;
        float t = Mathf.Min(1f, (float)(_phase - 4.0) / 0.5f);
        var point = new Vector2(0.55f, 0.25f + 0.36f * t) * size;
        if (!_drawing) _concentration.StartStroke(point);
        else _concentration.DrawTo(point);
        _drawing = true;
        if (t < 1f) return;
        _concentration.FinishStroke();
        if (_concentration.LastStroke == StrokeKind.Line && !_concentration.LastPlan.Empty) _cuts++;
    }

    // Where a slow frame went: the scripts, handing the drawing over (it waits here for the screen) or the rest (physics).
    private void BeforeDrawing() => _drawFrom = Time.GetTicksUsec();
    private void AfterDrawing() => _drawTo = Time.GetTicksUsec();

    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= BeforeDrawing;
        RenderingServer.FramePostDraw -= AfterDrawing;
    }

    public override void _Process(double delta)
    {
        ulong now = Time.GetTicksUsec();
        double frameMs = (now - _lastTicks) / 1000.0;
        _lastTicks = now;
        ulong logicFrom = now;
        _elapsed += _cutting ? frameMs / 1000.0 : delta; // concentrating slows the game's own time
        if (_cutting) ReadAndCut(frameMs / 1000.0);
        if (_elapsed < WarmupSeconds)
        {
            _logicFrom = logicFrom;
            _gcBefore = GC.GetTotalPauseDuration();
            _allocated = GC.GetTotalAllocatedBytes();
            _memory?.Forget();
            return;
        }

        _frameMs.Add(frameMs);
        if (frameMs > 8.0 && _hitches++ < (_memory is null ? 5 : 40)) _said.Add($"PERF hitch {frameMs:0.0} ms at {_elapsed:0.00} s, after {_cuts} cuts, {(!_cutting ? "on the route" : _concentration.Active ? _drawing ? "drawing" : "reading" : "free")} {_phase:0.00} s, focused {DisplayServer.WindowIsFocused()}: logic {(_drawFrom - _logicFrom) / 1000.0:0.0}, draw {(_drawTo - _drawFrom) / 1000.0:0.0}, gpu {RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid()):0.0}, rest {(now - _drawTo) / 1000.0:0.0}, gc {(GC.GetTotalPauseDuration() - _gcBefore).TotalMilliseconds:0.0} ({GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)})");
        // Once .NET rarely collects on its own, the pause of a collection has to be asked for to be seen.
        if (_memory is not null && !_collected && _elapsed > WarmupSeconds + MeasureSeconds * 0.6f)
        {
            _collected = true;
            TimeSpan before = GC.GetTotalPauseDuration();
            GC.Collect(1, GCCollectionMode.Forced, blocking: true);
            GD.Print($"PERF memory collection asked for at {_elapsed:0.00} s: {(GC.GetTotalPauseDuration() - before).TotalMilliseconds:0.0} ms");
        }
        if (_memory is not null) foreach (string line in _memory.News()) GD.Print($"PERF memory {_elapsed:0.00} s: {line}");
        if (!DisplayServer.WindowIsFocused()) _unfocused++;
        _gcBefore = GC.GetTotalPauseDuration();
        _logicFrom = logicFrom;
        _maxDrawCalls = Math.Max(_maxDrawCalls, (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));
        if (_elapsed >= WarmupSeconds + MeasureSeconds || !_cutting && _route.Finished) Finish();
    }

    private void Finish()
    {
        _said.ForEach(line => GD.Print(line));
        var sorted = _frameMs.OrderBy(x => x).ToArray();
        double P(double q) => sorted[Math.Min(sorted.Length - 1, (int)(q * sorted.Length))];
        Vector2I size = DisplayServer.WindowGetSize();
        GD.Print($"PERF resolution={size.X}x{size.Y} frames={sorted.Length} avg_fps={1000.0 / sorted.Average():0} " +
                 $"p50_ms={P(0.50):0.00} p95_ms={P(0.95):0.00} p99_ms={P(0.99):0.00} max_ms={sorted[^1]:0.00} " +
                 (_cutting ? $"cuts={_cuts} frames_with_all={(double)_together / sorted.Length:P0} " : "") +
                 $"hitches={_hitches} gc_pause_ms={GC.GetTotalPauseDuration().TotalMilliseconds:0} collections={GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)} mb_per_s={(GC.GetTotalAllocatedBytes() - _allocated) / 1048576.0 / MeasureSeconds:0.0} unfocused={(double)_unfocused / sorted.Length:P0} max_draw_calls={_maxDrawCalls} trees={_forest.World.Trees.Count} route={_route.Progress:P0} " +
                 $"gpu={RenderingServer.GetVideoAdapterName()}");
        if (_memory is not null) GD.Print($"PERF memory by type (MB): {_memory.Top(25)}");
        _memory?.Dispose();
        GetTree().Quit();
    }
}
