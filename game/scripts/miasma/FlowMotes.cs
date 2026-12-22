using System;
using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>
/// While concentrating, streaks of light run over the harmful miasma the way it moves, longer and faster the quicker it
/// goes: the first step of Read (Valentin, 2026-12-22: its direction is hinted). Only visual.
/// </summary>
public partial class FlowMotes : MultiMeshInstance3D
{
    private const int Count = 220;
    private const float Reach = 24f, Life = 1.3f, Thickness = 0.25f;
    // The miasma is slow: they run several times faster than it, so its direction is seen in a moment.
    private const float Hurry = 5f, Slowest = 0.12f, Fastest = 6f;

    private struct Mote
    {
        public Vector3 At, Way;
        public float Age, Speed;
    }

    [Export] public MiasmaSystem? Miasma;
    [Export] public Node3D? Reader;

    private readonly Mote[] _motes = new Mote[Count];
    private readonly RandomNumberGenerator _random = new() { Seed = 11 };
    private float _strength;

    /// <summary>Shown while true.</summary>
    public bool Showing { get; set; }

    public override void _Ready()
    {
        TopLevel = true;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off; // it moves them itself, every frame
        CastShadow = ShadowCastingSetting.Off;
        var material = new ShaderMaterial
        {
            RenderPriority = 4,
            Shader = new Shader
            {
                Code = @"shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;
void fragment() {
    float across = abs(UV.y * 2.0 - 1.0);
    float body = pow(UV.x, 1.6) * (1.0 - smoothstep(0.9, 1.0, UV.x)) * pow(1.0 - across, 2.0);
    ALBEDO = COLOR.rgb * body * COLOR.a;
}",
            },
        };
        var quad = new QuadMesh { Size = Vector2.One, Material = material };
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = quad, InstanceCount = Count };
        CustomAabb = new Aabb(new Vector3(-500f, -500f, -500f), new Vector3(1000f, 1000f, 1000f));
        for (int k = 0; k < Count; k++) _motes[k].Age = Life * k / Count;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        float real = (float)(delta / Mathf.Max(Engine.TimeScale, 0.01));
        _strength = Mathf.MoveToward(_strength, Showing ? 1f : 0f, real * 3f);
        Visible = _strength > 0f;
        if (!Visible || Miasma?.Simulation is not { } sim || Reader is null || GetViewport().GetCamera3D() is not { } camera) return;
        float clock = sim.Settings.Dt / MiasmaSystem.StepInterval;
        Vector3 eye = camera.GlobalPosition;
        for (int k = 0; k < Count; k++)
        {
            ref Mote m = ref _motes[k];
            m.Age += real;
            if (m.Age >= Life || m.Speed <= 0f) Place(ref m, sim, clock);
            if (m.Speed <= 0f)
            {
                Multimesh.SetInstanceColor(k, Colors.Transparent);
                continue;
            }
            m.At += m.Way * (m.Speed * real);
            m.At.Y = Top(sim, m.At);
            Vector3 along = m.Way * Mathf.Clamp(m.Speed * 0.45f, 0.35f, 2.2f);
            Vector3 side = along.Cross(eye - m.At).Normalized() * 0.09f;
            Multimesh.SetInstanceTransform(k, new Transform3D(new Basis(along, side, along.Cross(side).Normalized()), m.At));
            float fade = Mathf.Sin(Mathf.Pi * Mathf.Clamp(m.Age / Life, 0f, 1f)) * _strength;
            Multimesh.SetInstanceColor(k, new Color(0.75f, 0.92f, 1f, fade));
        }
    }

    // Somewhere on the harmful miasma near the reader; it tries a few times and otherwise waits for the next frame.
    private void Place(ref Mote m, MiasmaSimulation sim, float clock)
    {
        m.Speed = 0f;
        for (int k = 0; k < 4; k++)
        {
            float angle = _random.Randf() * Mathf.Tau, far = Reach * Mathf.Sqrt(_random.Randf());
            Vector3 at = Reader!.GlobalPosition + new Vector3(Mathf.Cos(angle) * far, 0f, Mathf.Sin(angle) * far);
            var flat = new System.Numerics.Vector2(at.X, at.Z);
            if (sim.DensityAt(flat) < Thickness) continue;
            System.Numerics.Vector2 v = sim.VelocityAt(flat) * clock;
            float speed = v.Length();
            if (speed < Slowest / Hurry) continue;
            m.Speed = Mathf.Min(speed * Hurry, Fastest);
            m.Way = new Vector3(v.X / speed, 0f, v.Y / speed);
            m.At = at;
            m.Age = 0f;
            return;
        }
    }

    private static float Top(MiasmaSimulation sim, Vector3 at)
    {
        var flat = new System.Numerics.Vector2(at.X, at.Z);
        var (x, z) = MiasmaGrid.CellOf(flat);
        if (!sim.Grid.Contains(x, z)) return at.Y;
        int i = sim.Grid.Index(x, z);
        float top = sim.Grid.Ground[i] + sim.Density[i] + 0.15f;
        return at.Y == 0f || MathF.Abs(at.Y - top) > 3f ? top : Mathf.Lerp(at.Y, top, 0.2f);
    }
}
