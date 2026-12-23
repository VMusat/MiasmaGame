using System;
using System.Linq;
using Godot;
using MiasmaGame.Simulation;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Miasma;

/// <summary>
/// Tongues of miasma (shaders/miasma_tongues.gdshader; Valentin, 2026-12-23): ribbons that lick out of its fronts, low,
/// the way it is moving, and that curl over its crests. They travel with it and fray away in a few seconds. Only visual:
/// at a front they stay under the knee and reach little further than the harmful miasma, so they hardly mislead.
/// </summary>
public partial class MiasmaTongues : MultiMeshInstance3D
{
    private const string ShaderPath = "res://shaders/miasma_tongues.gdshader";
    private const float Reach = 38f, Thin = 0.12f;

    private struct Tongue
    {
        public Vector3 At, Way;
        public float Age, Life, Long, Wide, Seed, Rise;
        public bool Front, Alive;
    }

    private Tongue[] _tongues = [];
    private readonly RandomNumberGenerator _random = new() { Seed = 23 };

    public ShaderMaterial Material { get; private set; } = null!;

    /// <summary>How many are out now (tests).</summary>
    public int Alive { get; private set; }

    /// <summary>Where the tongues that are out now come from (tests).</summary>
    public Vector3[] Roots() => [.. _tongues.Where(t => t.Alive).Select(t => t.At)];

    public void Build(MiasmaLook look, Texture2D noise)
    {
        ArgumentNullException.ThrowIfNull(look);
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off; // it moves them itself, every frame
        CastShadow = ShadowCastingSetting.Off;
        Material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath), RenderPriority = 1 };
        Material.SetShaderParameter("flow_noise", noise);
        _tongues = new Tongue[Math.Max(look.Tongues, 1)];
        var ribbon = new PlaneMesh { Size = Vector2.One, SubdivideWidth = 13, SubdivideDepth = 3, Material = Material };
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = ribbon, InstanceCount = _tongues.Length };
        CustomAabb = new Aabb(new Vector3(-500f, -500f, -500f), new Vector3(1000f, 1000f, 1000f));
        for (int k = 0; k < _tongues.Length; k++) Multimesh.SetInstanceTransform(k, Nowhere);
    }

    private static readonly Transform3D Nowhere = new(Basis.Identity.Scaled(Vector3.One * 0.001f), new Vector3(0f, -400f, 0f));

    public void Advance(float delta, MiasmaSimulation sim, Vector3 eye)
    {
        ArgumentNullException.ThrowIfNull(sim);
        float clock = sim.Settings.Dt / MiasmaSystem.StepInterval;
        Alive = 0;
        for (int k = 0; k < _tongues.Length; k++)
        {
            ref Tongue t = ref _tongues[k];
            t.Age += delta;
            if (!t.Alive || t.Age >= t.Life)
            {
                bool was = t.Alive;
                t.Alive = Start(ref t, sim, clock, eye);
                if (!t.Alive)
                {
                    if (was) Multimesh.SetInstanceTransform(k, Nowhere);
                    continue;
                }
            }
            Alive++;
            // It goes with the miasma it came from; its height follows the surface without jumps.
            var flat = new NVector2(t.At.X, t.At.Z);
            NVector2 v = sim.VelocityAt(flat) * clock;
            if (v.LengthSquared() > 0.01f)
            {
                var to = new Vector3(v.X, 0f, v.Y);
                t.At += to.LimitLength(3f) * delta;
                t.Way = t.Way.Lerp(to.Normalized(), Mathf.Min(1f, delta * 1.5f)).Normalized();
            }
            t.At.Y = Mathf.Lerp(t.At.Y, RootHeight(sim, t), Mathf.Min(1f, delta * 5f));
            float grown = Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0f, 0.6f, t.Age / t.Life)) * t.Long;
            Vector3 along = t.Way * grown;
            // A front's tongue lies on the ground it licks.
            if (t.Front) along.Y = Mathf.Clamp(Ground(sim, t.At + along) - Ground(sim, t.At), -0.5f * grown, 0.5f * grown);
            Vector3 side = Vector3.Up.Cross(t.Way) * t.Wide;
            Multimesh.SetInstanceTransform(k, new Transform3D(new Basis(along, Vector3.Up * t.Rise, side), t.At + along * 0.5f));
            Multimesh.SetInstanceCustomData(k, new Color(t.Age / t.Life, t.Seed, 1f, 1f));
        }
    }

    // Somewhere the miasma moves, in reach of the eye: a front (it thins out just ahead) or a crest.
    private bool Start(ref Tongue t, MiasmaSimulation sim, float clock, Vector3 eye)
    {
        for (int k = 0; k < 6; k++)
        {
            float angle = _random.Randf() * Mathf.Tau, far = Reach * Mathf.Sqrt(_random.Randf());
            var at = new NVector2(eye.X + Mathf.Cos(angle) * far, eye.Z + Mathf.Sin(angle) * far);
            float thick = sim.DensityAt(at);
            if (thick < 0.35f) continue;
            NVector2 v = sim.VelocityAt(at) * clock;
            float speed = v.Length();
            if (speed < 0.25f) continue;
            NVector2 way = v / speed;
            float ahead = sim.DensityAt(at + way * 2.5f);
            bool front = ahead < thick * 0.45f;
            if (!front && (thick < 0.9f || _random.Randf() < 0.35f)) continue;
            t.Front = front;
            t.Way = new Vector3(way.X, 0f, way.Y);
            t.Long = front ? _random.RandfRange(2.2f, 3.8f) : _random.RandfRange(4f, 8f);
            t.Wide = t.Long * _random.RandfRange(0.45f, 0.75f);
            t.Rise = front ? _random.RandfRange(0.15f, 0.35f) : _random.RandfRange(1.2f, 2.8f);
            t.Life = _random.RandfRange(1.8f, 3.4f);
            t.Age = 0f;
            t.Seed = _random.Randf();
            // The root of a front's tongue is inside the front.
            t.At = new Vector3(at.X, 0f, at.Y);
            t.At.Y = RootHeight(sim, t);
            return true;
        }
        return false;
    }

    private static float Ground(MiasmaSimulation sim, Vector3 at)
    {
        var (x, z) = MiasmaGrid.CellOf(new NVector2(at.X, at.Z));
        return sim.Grid.Contains(x, z) ? sim.Grid.Ground[sim.Grid.Index(x, z)] : at.Y;
    }

    private static float RootHeight(MiasmaSimulation sim, in Tongue t)
    {
        float thick = sim.DensityAt(new NVector2(t.At.X, t.At.Z));
        return Ground(sim, t.At) + (t.Front ? Mathf.Min(0.25f, thick * 0.6f) : Mathf.Max(thick + 0.1f, Thin));
    }
}
