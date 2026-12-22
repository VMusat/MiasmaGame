using System;
using Godot;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Simulation.Sound;
using MiasmaGame.Abilities;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Levels;

/// <summary>
/// What tells a wind before it comes (Milestone 5): the leaves it lifts, the branches it moves (shaders/branches.gdshader)
/// and its whistle, all of them as the wind will be <see cref="Lead"/> seconds from now. The miasma feels it then.
/// </summary>
public partial class WindSigns : MultiMeshInstance3D
{
    private const int Leaves = 180, Winds = 8;
    private const float Reach = 24f, Life = 2.6f, Weakest = 0.7f, Full = 4f;
    private static readonly StringName WindList = "winds";

    private struct Leaf
    {
        public Vector3 At, Spin;
        public float Age, Turn, Rise;
        public bool Flying;
    }

    [Export] public MiasmaSystem? Miasma;
    [Export] public Node3D? Around;
    /// <summary>Seconds of game it goes ahead of the wind.</summary>
    [Export] public float Lead = 2f;
    /// <summary>Loudness of the whistles (dB).</summary>
    [Export] public float Volume = -9f;

    private readonly Leaf[] _leaves = new Leaf[Leaves];
    private readonly RandomNumberGenerator _random = new() { Seed = 5 };
    private readonly Vector4[] _winds = new Vector4[Winds];
    private AudioStreamPlayer3D[] _whistles = [];
    private double _sinceSent = 1.0;
    private int _flying;

    /// <summary>The branches' material, if the level has any.</summary>
    public ShaderMaterial? Branches { get; set; }

    /// <summary>Leaves in the air (tests).</summary>
    public int Flying => _flying;

    /// <summary>The moment of miasma time it shows.</summary>
    public float Ahead => Miasma?.Simulation is { } sim ? (float)sim.Time + Lead * sim.Settings.Dt / MiasmaSystem.StepInterval : 0f;

    /// <summary>How loud a wind's whistle is now (0..1).</summary>
    public float Loudness(int wind) => Mathf.Clamp(Mathf.Abs(Miasma!.Simulation!.WindNodes[wind].Pulse(Ahead)) * Miasma.Simulation.WindNodes[wind].Strength / Full, 0f, 1f);

    public override void _Ready()
    {
        TopLevel = true;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        CastShadow = ShadowCastingSetting.Off;
        var material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 1f };
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = new QuadMesh { Size = new Vector2(0.13f, 0.09f), Material = material }, InstanceCount = Leaves,
        };
        CustomAabb = new Aabb(new Vector3(-500f, -500f, -500f), new Vector3(1000f, 1000f, 1000f));
        for (int k = 0; k < Leaves; k++)
        {
            _leaves[k].Age = Life * k / Leaves;
            Multimesh.SetInstanceTransform(k, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero));
            Multimesh.SetInstanceColor(k, Color.FromHsv(0.05f + 0.07f * _random.Randf(), 0.55f, 0.35f + 0.35f * _random.Randf()));
        }
    }

    /// <summary>Called by the level: a whistle in the heart of each of its winds. The test forest is left as it was.</summary>
    public void Start(LevelData level)
    {
        ArgumentNullException.ThrowIfNull(level);
        int count = Math.Min(level.Winds.Count, Winds);
        _whistles = new AudioStreamPlayer3D[count];
        for (int k = 0; k < count; k++)
        {
            WindNode wind = level.Winds[k];
            NVector2 at = wind.To is { } to ? (wind.Center + to) / 2f : wind.Center;
            _whistles[k] = new AudioStreamPlayer3D
            {
                Stream = AbilityVoice.Stream(AbilitySounds.Whistle(Note(wind.Kind)), loop: true), UnitSize = 16f, MaxDistance = 90f, PanningStrength = 0.6f,
                Position = new Vector3(at.X, level.World.Terrain.SampleHeight(at.X, at.Y) + 4f, at.Y), VolumeDb = -60f, Autoplay = true,
            };
            AddChild(_whistles[k]);
        }
    }

    private static float Note(WindKind kind) => kind switch
    {
        WindKind.Swirl => 520f,
        WindKind.Breath => 260f,
        WindKind.Gust => 780f,
        WindKind.Tide => 390f,
        WindKind.Current => 330f,
        WindKind.Burst => 980f,
        _ => 1180f,
    };

    public override void _Process(double delta)
    {
        if (Miasma?.Simulation is not { } sim || Around is null || _whistles.Length == 0) return;
        float dt = (float)delta, time = Ahead;
        for (int k = 0; k < _whistles.Length; k++) _whistles[k].VolumeDb = Volume + Mathf.LinearToDb(Mathf.Max(0.001f, Loudness(k)));
        MoveBranches(sim, time, delta);
        _flying = 0;
        for (int k = 0; k < Leaves; k++)
        {
            ref Leaf leaf = ref _leaves[k];
            leaf.Age += dt;
            if (leaf.Age >= Life) Lift(ref leaf, sim, time);
            if (!leaf.Flying)
            {
                Multimesh.SetInstanceTransform(k, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), leaf.At));
                continue;
            }
            _flying++;
            NVector2 wind = sim.NodeWindAt(new NVector2(leaf.At.X, leaf.At.Z), time);
            float share = leaf.Age / Life;
            leaf.At += new Vector3(wind.X, leaf.Rise * (1f - 1.6f * share), wind.Y) * (0.8f * dt);
            leaf.Turn += dt * (3f + wind.Length());
            float size = Mathf.Sin(Mathf.Pi * Mathf.Clamp(share, 0f, 1f));
            Multimesh.SetInstanceTransform(k, new Transform3D(new Basis(leaf.Spin, leaf.Turn).Scaled(Vector3.One * Mathf.Min(1f, 2f * size)), leaf.At));
        }
    }

    // From the ground, somewhere near, the more likely the harder it is about to blow there.
    private void Lift(ref Leaf leaf, MiasmaSimulation sim, float time)
    {
        leaf.Flying = false;
        leaf.Age = Life - 0.15f; // nothing there: it tries again soon
        float angle = _random.Randf() * Mathf.Tau, far = Reach * Mathf.Sqrt(_random.Randf());
        var at = new NVector2(Around!.GlobalPosition.X + Mathf.Cos(angle) * far, Around.GlobalPosition.Z + Mathf.Sin(angle) * far);
        float speed = sim.NodeWindAt(at, time).Length();
        if (speed < Weakest || _random.Randf() > speed / Full) return;
        var (x, z) = MiasmaGrid.CellOf(at);
        int i = sim.Grid.Index(x, z);
        // Over the miasma where there is any: under it nobody would see them.
        leaf.At = new Vector3(at.X, sim.Grid.Ground[i] + sim.Density[i] + 0.1f, at.Y);
        leaf.Spin = new Vector3(_random.Randf() - 0.5f, _random.Randf() - 0.5f, _random.Randf() + 0.2f).Normalized();
        leaf.Rise = 0.6f + 0.35f * speed;
        leaf.Age = 0f;
        leaf.Flying = true;
    }

    private void MoveBranches(MiasmaSimulation sim, float time, double delta)
    {
        _sinceSent += delta;
        if (Branches is null || _sinceSent < 1.0 / 30.0) return;
        _sinceSent = 0;
        for (int k = 0; k < Winds; k++)
        {
            if (k >= sim.WindNodes.Count)
            {
                _winds[k] = Vector4.Zero;
                continue;
            }
            WindNode node = sim.WindNodes[k];
            NVector2 middle = node.To is { } to ? (node.Center + to) / 2f : node.Center;
            float radius = node.Radius + (node.To is { } end ? NVector2.Distance(node.Center, end) / 2f : 0f);
            _winds[k] = new Vector4(middle.X, middle.Y, radius + 8f, node.Strength * Mathf.Abs(node.Pulse(time)));
        }
        using Variant list = _winds;
        Branches.SetShaderParameter(WindList, list);
    }
}
