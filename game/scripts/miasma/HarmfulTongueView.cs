using System;
using System.Collections.Generic;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.Simulation;
using MiasmaGame.Simulation.Sound;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Miasma;

/// <summary>
/// The tongues that go for people (<see cref="TongueForces"/>), told apart at a glance from the ones that only decorate: the
/// miasma they are made of darkens, from the swelling on, with its colours burning along the folds, and threads run along it. Each warns with a
/// breath that rises. The harm is where the miasma is; this only shows it.
/// </summary>
public partial class HarmfulTongueView : MultiMeshInstance3D
{
    private const int Most = 2, Threads = 4;
    private static readonly StringName Lines = "claw", Glows = "claw_glow";
    private readonly Vector4[] _lines = new Vector4[Most];
    private readonly float[] _glow = new float[Most];
    private readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[Most];
    private readonly HashSet<int> _heard = [];
    private ShaderMaterial _own = null!;
    private ShaderMaterial _veils = null!;
    private bool _dark = true;

    /// <summary>How lit the brightest one is (0..1), for tests.</summary>
    public float Glow => MathF.Max(_glow[0], _glow[1]);

    public void Build(ShaderMaterial veils, Texture2D noise)
    {
        _veils = veils;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        CastShadow = ShadowCastingSetting.Off;
        _own = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/miasma_tongues.gdshader"), RenderPriority = 2 };
        _own.SetShaderParameter("flow_noise", noise);
        _own.SetShaderParameter("veil_shade", new Color(0.05f, 0.05f, 0.08f));
        _own.SetShaderParameter("veil_light", new Color(0.2f, 0.2f, 0.28f));
        _own.SetShaderParameter("veil_glow", 0.1f);
        _own.SetShaderParameter("veil_iridescence", 6f);
        _own.SetShaderParameter("tongue_opacity", 0.9f);
        var ribbon = new PlaneMesh { Size = Vector2.One, SubdivideWidth = 13, SubdivideDepth = 3, Material = _own };
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = ribbon, InstanceCount = Most * Threads };
        CustomAabb = new Aabb(new Vector3(-500f, -500f, -500f), new Vector3(1000f, 1000f, 1000f));
        for (int k = 0; k < Most * Threads; k++) Hide(k);
        AudioStreamWav breath = AbilityVoice.Stream(AbilitySounds.Reaching());
        for (int k = 0; k < Most; k++)
        {
            _voices[k] = new AudioStreamPlayer3D { Stream = breath, UnitSize = 14f, MaxDistance = 60f, VolumeDb = 2f, PanningStrength = 0.8f };
            AddChild(_voices[k]);
        }
        Send();
    }

    private void Hide(int k) => Multimesh.SetInstanceTransform(k, new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.001f), new Vector3(0f, -400f, 0f)));

    public void Advance(float delta, MiasmaSystem miasma)
    {
        ArgumentNullException.ThrowIfNull(miasma);
        IReadOnlyList<HarmfulTongue> tongues = miasma.Tongues.Tongues;
        MiasmaSimulation sim = miasma.Simulation!;
        for (int k = 0; k < Most; k++)
        {
            bool there = k < tongues.Count;
            float glow = 0f;
            if (there)
            {
                HarmfulTongue t = tongues[k];
                TongueSettings s = miasma.Tongues.Settings;
                glow = t.Phase switch
                {
                    TonguePhase.Warning => 0.25f + 0.75f * t.Time / s.Warn,
                    TonguePhase.Withdrawing => 1f - t.Time / s.Withdraw,
                    _ => 1f,
                };
                float reach = Reach(sim, t);
                NVector2 tip = t.Root + t.Way * reach;
                _lines[k] = new Vector4(t.Root.X, t.Root.Y, tip.X, tip.Y);
                Draw(k, t, sim, reach, glow);
                if (_heard.Add(t.Id))
                {
                    _voices[k].GlobalPosition = Point(sim, t.Root, 0.8f);
                    _voices[k].Play();
                }
            }
            else if (_glow[k] > 0f) for (int j = 0; j < Threads; j++) Hide(k * Threads + j);
            _glow[k] = there ? Mathf.MoveToward(_glow[k], glow, delta * 4f) : 0f;
        }
        if (tongues.Count == 0 && _dark) return;
        _dark = tongues.Count == 0;
        Send();
    }

    /// <summary>How far along it the miasma has really got.</summary>
    private static float Reach(MiasmaSimulation sim, in HarmfulTongue t)
    {
        float reach = 1.5f;
        while (reach < t.Head && sim.DensityAt(t.Root + t.Way * (reach + 0.5f)) > 0.15f) reach += 0.5f;
        return MathF.Min(reach + 0.8f, MathF.Max(t.Head, 1.5f));
    }

    private void Draw(int slot, in HarmfulTongue t, MiasmaSimulation sim, float reach, float glow)
    {
        var side = new NVector2(-t.Way.Y, t.Way.X);
        for (int j = 0; j < Threads; j++)
        {
            float off = (j - 1.5f) * 0.55f, longer = 1f + 0.12f * MathF.Sin(j * 2.4f + t.Id);
            Vector3 from = Point(sim, t.Root + side * off, 0.35f), to = Point(sim, t.Root + t.Way * (reach * longer) + side * off * 0.5f, 0.05f);
            Vector3 along = to - from;
            Vector3 across = new Vector3(side.X, 0f, side.Y) * (0.9f + 0.25f * (j % 2));
            Multimesh.SetInstanceTransform(slot * Threads + j, new Transform3D(new Basis(along, Vector3.Up * 0.5f, across), from + along * 0.5f));
            Multimesh.SetInstanceCustomData(slot * Threads + j, new Color(0.3f, (t.Id * 0.37f + j * 0.23f) % 1f, glow, 0.6f));
        }
    }

    /// <summary>A place on the surface of the miasma, or this much over the ground where there is none.</summary>
    private static Vector3 Point(MiasmaSimulation sim, NVector2 at, float least)
    {
        var (x, z) = MiasmaGrid.CellOf(at);
        if (!sim.Grid.Contains(x, z)) return new Vector3(at.X, 0f, at.Y);
        int i = sim.Grid.Index(x, z);
        return new Vector3(at.X, sim.Grid.Ground[i] + MathF.Max(least, sim.Density[i] * 0.9f), at.Y);
    }

    private void Send()
    {
        using Variant lines = _lines, glows = _glow;
        _veils.SetShaderParameter(Lines, lines);
        _veils.SetShaderParameter(Glows, glows);
    }
}
