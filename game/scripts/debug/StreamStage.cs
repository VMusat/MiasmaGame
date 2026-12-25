using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MiasmaGame.Levels;
using MiasmaGame.World;
using MiasmaGame.WorldView;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Experiment (Milestone 8, step 0): can a region be built in pieces around who runs through it with no slow frame?
/// The whole land exists as data; the pieces (mesh, trees, colliders) are worked out in another thread and added a few at
/// a time, never more than STREAM_BUDGET ms a frame. Prints STREAM lines (scripts/stage.ps1; experiments/streaming/REPORT.md).
/// STREAM_WAY: "budget" (default), "atonce" (a whole piece in one frame) or "all" (everything at the start).
/// </summary>
public partial class StreamStage : Node3D
{
    private const int Size = 384, Side = 64;
    private const float Speed = 14f, Near = 110f, Far = 150f;

    private sealed class Piece
    {
        public Node3D? Root;
        public readonly Queue<Action> Left = new();
        public bool Asked;
    }

    private readonly Dictionary<(int X, int Z), Piece> _pieces = [];
    private readonly ConcurrentQueue<(Piece Piece, List<Action> Work)> _ready = new();
    private readonly List<double> _frames = [];
    private readonly List<double> _commits = [];
    private WorldData _world = null!;
    private Camera3D _camera = null!;
    private Mesh _trunk = null!, _branches = null!;
    private Material _bark = null!, _ground = null!, _leaves = null!;
    private ILookup<(int, int), TreeTrunk> _trees = null!;
    private string _way = "budget";
    private double _budget = 2.0, _elapsed, _seconds = 40;
    private ulong _last;
    private int _missing, _added, _slow;
    private readonly List<double> _work = [];
    private ulong _drawFrom, _drawTo;
    private double _logic;
    // Told at the end: printing takes some 14 ms, so telling of a slow frame makes the next one slow, and so on for ever.
    private readonly List<string> _said = [];

    public override void _Ready()
    {
        if (OS.GetEnvironment("STREAM_WAY") is { Length: > 0 } way) _way = way;
        if (OS.GetEnvironment("STREAM_BUDGET") is { Length: > 0 } b) _budget = double.Parse(b, System.Globalization.CultureInfo.InvariantCulture);
        if (OS.GetEnvironment("STREAM_SECONDS") is { Length: > 0 } s) _seconds = double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        RenderingServer.FramePreDraw += BeforeDrawing;
        RenderingServer.FramePostDraw += AfterDrawing;
        var watch = Stopwatch.StartNew();
        _world = new LevelLand { Size = Size, Roughness = 0.6f }.Build(new(20f, Size / 2f));
        _trees = _world.Trees.ToLookup(t => ((int)t.Base.X / Side, (int)t.Base.Z / Side));
        double data = watch.Elapsed.TotalMilliseconds;
        (_trunk, _branches) = (LevelMeshes.Trunk(3f, 1), LevelMeshes.Branches(3f, 26f, 2));
        _bark = WorldBuilder.Bark();
        _leaves = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/branches.gdshader") };
        _ground = new StandardMaterial3D { AlbedoColor = WorldBuilder.ForestFloor, Roughness = 1f };

        // The ground to stand on is one shape for the whole region: no seams to trip over and nothing to wait for.
        watch.Restart();
        Heightfield t = _world.Terrain;
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = new HeightMapShape3D { MapWidth = t.Resolution, MapDepth = t.Resolution, MapData = t.Heights }, Position = new Vector3(Size / 2f, 0f, Size / 2f) });
        AddChild(body);
        double ground = watch.Elapsed.TotalMilliseconds;

        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30f, 60f, 0f), ShadowEnabled = true, DirectionalShadowMaxDistance = 80f });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.6f, 0.62f, 0.64f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.5f, FogEnabled = true, FogLightColor = new Color(0.6f, 0.62f, 0.64f), FogDensity = 0.012f, VolumetricFogEnabled = true } });
        _camera = new Camera3D { Current = true, Far = 400f };
        AddChild(_camera);
        for (int z = 0; z < Size / Side; z++) for (int x = 0; x < Size / Side; x++) _pieces[(x, z)] = new Piece();
        watch.Restart();
        Move(0);
        foreach (((int x, int z), Piece piece) in _pieces)
        {
            if (_way != "all" && Away(x, z) > Near) continue;
            piece.Asked = true;
            Prepare(piece, x, z).ForEach(a => a());
        }
        GD.Print($"STREAM way={_way} trees={_world.Trees.Count} data_ms={data:0} ground_shape_ms={ground:0.0} first_pieces_ms={watch.Elapsed.TotalMilliseconds:0} ({_pieces.Values.Count(p => p.Root is not null)})");
        _last = Time.GetTicksUsec();
    }

    private void BeforeDrawing() => _drawFrom = Time.GetTicksUsec();
    private void AfterDrawing() => _drawTo = Time.GetTicksUsec();

    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= BeforeDrawing;
        RenderingServer.FramePostDraw -= AfterDrawing;
    }

    private void Move(double at)
    {
        // Along the middle and back a little to one side.
        float gone = (float)at * Speed % (2f * (Size - 40f)), x = gone < Size - 40f ? 20f + gone : 2f * Size - 60f - gone;
        float z = Size / 2f + 40f * Mathf.Sin((float)at * 0.21f);
        _camera.Position = new Vector3(x, _world.Terrain.SampleHeight(x, z) + 2f, z);
        _camera.Rotation = new Vector3(-0.05f, (gone < Size - 40f ? -1f : 1f) * Mathf.Pi / 2f + 0.5f * Mathf.Sin((float)at * 0.7f), 0f);
    }

    private float Away(int x, int z)
    {
        float dx = Mathf.Max(Mathf.Abs(_camera.Position.X - (x + 0.5f) * Side) - Side / 2f, 0f), dz = Mathf.Max(Mathf.Abs(_camera.Position.Z - (z + 0.5f) * Side) - Side / 2f, 0f);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>The slow part, in any thread; what comes back has to run in the main one, in order.</summary>
    private List<Action> Prepare(Piece piece, int px, int pz)
    {
        Heightfield t = _world.Terrain;
        const int n = Side + 1;
        var points = new Vector3[n * n];
        var normals = new Vector3[n * n];
        for (int iz = 0; iz < n; iz++)
        {
            for (int ix = 0; ix < n; ix++)
            {
                int gx = px * Side + ix, gz = pz * Side + iz;
                points[iz * n + ix] = new Vector3(ix, t[gx, gz], iz);
                normals[iz * n + ix] = new Vector3(t[Math.Max(gx - 1, 0), gz] - t[Math.Min(gx + 1, Size), gz], 2f, t[gx, Math.Max(gz - 1, 0)] - t[gx, Math.Min(gz + 1, Size)]).Normalized();
            }
        }
        var indices = new int[Side * Side * 6];
        for (int iz = 0, k = 0; iz < Side; iz++)
        {
            for (int ix = 0; ix < Side; ix++)
            {
                int i = iz * n + ix;
                (indices[k], indices[k + 1], indices[k + 2], indices[k + 3], indices[k + 4], indices[k + 5]) = (i, i + 1, i + n, i + 1, i + n + 1, i + n);
                k += 6;
            }
        }
        TreeTrunk[] trees = [.. _trees[(px, pz)]];
        var places = new float[trees.Length * 12];
        for (int k = 0; k < trees.Length; k++)
        {
            TreeTrunk tree = trees[k];
            float[] m = [tree.Radius, 0f, 0f, tree.Base.X - px * Side, 0f, tree.Height, 0f, tree.Base.Y, 0f, 0f, tree.Radius, tree.Base.Z - pz * Side];
            m.CopyTo(places, k * 12);
        }
        var root = new Node3D { Position = new Vector3(px * Side, 0f, pz * Side) };
        var work = new List<Action>
        {
            () =>
            {
                var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = points;
                arrays[(int)Mesh.ArrayType.Normal] = normals;
                arrays[(int)Mesh.ArrayType.Index] = indices;
                var mesh = new ArrayMesh();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                root.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = _ground });
                AddChild(root);
                piece.Root = root;
            },
            () => root.AddChild(Many(_trunk, _bark, places, trees.Length)),
            () => root.AddChild(Many(_branches, _leaves, places, trees.Length)),
        };
        // Trunks to bump into: a few at a time, each lot a body of its own.
        const int lot = 24;
        for (int from = 0; from < trees.Length; from += lot)
        {
            TreeTrunk[] some = trees[from..Math.Min(from + lot, trees.Length)];
            work.Add(() =>
            {
                var body = new StaticBody3D { CollisionLayer = PhysicsLayers.Trees, CollisionMask = 0 };
                foreach (TreeTrunk tree in some)
                {
                    using var shape = new CylinderShape3D { Radius = tree.Radius, Height = tree.Height };
                    body.AddChild(new CollisionShape3D { Shape = shape, Position = new Vector3(tree.Base.X - px * Side, tree.Base.Y + tree.Height / 2f, tree.Base.Z - pz * Side) });
                }
                root.AddChild(body);
            });
        }
        return work;
    }

    private static MultiMeshInstance3D Many(Mesh mesh, Material material, float[] places, int count)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = count };
        if (count > 0) many.Buffer = places;
        return new MultiMeshInstance3D { Multimesh = many, MaterialOverride = material };
    }

    public override void _Process(double delta)
    {
        ulong now = Time.GetTicksUsec();
        double ms = (now - _last) / 1000.0;
        _last = now;
        _elapsed += ms / 1000.0;
        if (_elapsed > 2.0)
        {
            _frames.Add(ms);
            // What it costs, without waiting for the screen: our scripts, Godot's drawing in the processor, or the card.
            Rid view = GetViewport().GetViewportRid();
            double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(view), cpu = _logic + RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu();
            _work.Add(Math.Max(gpu, cpu));
            if (Math.Max(gpu, cpu) > 8.0 && _slow++ < 8 || ms > 12.0) _said.Add($"STREAM slow frame {ms:0.0} ms at {_elapsed:0.0} s: scripts {_logic:0.0}, cpu {cpu:0.0}, gpu {gpu:0.0}, draw call {(_drawTo - _drawFrom) / 1000.0:0.0}, {_added} works, focused {DisplayServer.WindowIsFocused()}, gc {GC.CollectionCount(0)}");
        }
        Move(_elapsed);
        _added = 0;
        if (_way != "all")
        {
            foreach (((int x, int z), Piece piece) in _pieces)
            {
                float away = Away(x, z);
                if (away < Near && !piece.Asked)
                {
                    piece.Asked = true;
                    Task.Run(() => _ready.Enqueue((piece, Prepare(piece, x, z))));
                }
                else if (away > Far && piece.Root is { } root && piece.Left.Count == 0)
                {
                    root.QueueFree();
                    (piece.Root, piece.Asked) = (null, false);
                }
                // Would anybody notice? What is nearer than the fog hides has to be there.
                if (away < 70f && (piece.Root is null || piece.Left.Count > 0)) _missing++;
            }
            while (_ready.TryDequeue(out (Piece Piece, List<Action> Work) done)) done.Work.ForEach(done.Piece.Left.Enqueue);
            var watch = Stopwatch.StartNew();
            foreach (Piece piece in _pieces.Values)
            {
                while (piece.Left.Count > 0 && (_way == "atonce" || watch.Elapsed.TotalMilliseconds < _budget))
                {
                    double before = watch.Elapsed.TotalMilliseconds;
                    piece.Left.Dequeue()();
                    _commits.Add(watch.Elapsed.TotalMilliseconds - before);
                    _added++;
                }
            }
        }
        _logic = (Time.GetTicksUsec() - now) / 1000.0;
        if (_elapsed < _seconds) return;
        double[] sorted = [.. _frames.Order()];
        double P(double q) => sorted[Math.Min(sorted.Length - 1, (int)(q * sorted.Length))];
        foreach (string line in _said.Take(12)) GD.Print(line);
        double[] works = [.. _work.Order()];
        double W(double q) => works[Math.Min(works.Length - 1, (int)(q * works.Length))];
        GD.Print($"STREAM cost of a frame, no waiting: p50={W(0.5):0.00} p95={W(0.95):0.00} p99={W(0.99):0.00} max={works[^1]:0.0} over_8ms={works.Count(f => f > 8)} over_16ms={works.Count(f => f > 16.7)}");
        GD.Print($"STREAM way={_way} budget={_budget} frames={sorted.Length} p50={P(0.5):0.00} p95={P(0.95):0.00} p99={P(0.99):0.00} max={sorted[^1]:0.0} over_8ms={sorted.Count(f => f > 8)} over_16ms={sorted.Count(f => f > 16.7)} " +
                 $"work={_commits.Count} dearest_ms={_commits.DefaultIfEmpty().Max():0.0} near_missing_frames={_missing} memory_mb={OS.GetStaticMemoryUsage() / 1048576} objects={Performance.GetMonitor(Performance.Monitor.ObjectCount)}");
        GetTree().Quit();
    }
}
