using System;
using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>
/// The tears that Cuts leave in the high haze, only visual (Valentin, 2026-12-22: the haze opens entirely where the
/// stroke passes and closes slowly, top before bottom). The harmful layer is never hidden by them: that one moves only
/// as the simulation says, so what looks clear is clear.
/// </summary>
public sealed class MiasmaTears
{
    public const int Max = 4;
    // How high an open tear reaches (m over the start of the Cut): over any haze.
    private const float Sky = 30f;

    private struct Tear
    {
        public Vector4 Line;
        public float Ground, Half, Run, Hold, Close, Age;
        public bool Alive;
    }

    private readonly Tear[] _tears = new Tear[Max];
    private int _next;

    /// <summary>For the shader: start and end on the map (x, z, x, z).</summary>
    public Vector4[] Lines { get; } = new Vector4[Max];

    /// <summary>For the shader: how far along it has run (0..1), half width (m), height up to which it is open (world m), age (s).</summary>
    public Vector4[] States { get; } = new Vector4[Max];

    public void Start(Vector3 from, Vector3 to, CutStrength strength, float closeSeconds)
    {
        ArgumentNullException.ThrowIfNull(strength);
        _tears[_next] = new Tear
        {
            Line = new Vector4(from.X, from.Z, to.X, to.Z),
            Ground = Mathf.Min(from.Y, to.Y),
            Half = strength.HalfWidth,
            Run = Mathf.Max(strength.Run, 0.01f),
            Hold = strength.Hold,
            Close = Mathf.Max(closeSeconds, 0.1f),
            Alive = true,
        };
        _next = (_next + 1) % Max;
    }

    public void Clear() => Array.Clear(_tears);

    public void Advance(float delta)
    {
        for (int k = 0; k < Max; k++)
        {
            ref Tear t = ref _tears[k];
            if (t.Alive) t.Age += delta;
            float closing = Mathf.Clamp((t.Age - t.Run - t.Hold) / Mathf.Max(t.Close, 0.1f), 0f, 1f);
            if (closing >= 1f) t.Alive = false;
            if (!t.Alive)
            {
                States[k] = Vector4.Zero;
                continue;
            }
            // It bursts open a little too wide and settles; at the end its top comes down and only then its sides.
            float since = t.Age - t.Run * 0.5f;
            float open = since <= 0f ? 0.35f : 1f - 0.65f * Mathf.Exp(-since / 0.12f) + 0.25f * Mathf.Exp(-since / 0.35f) * (1f - Mathf.Exp(-since / 0.08f));
            float height = Sky * Mathf.Pow(1f - closing, 2.2f);
            float half = t.Half * open * (1f - Mathf.SmoothStep(0.6f, 1f, closing));
            Lines[k] = t.Line;
            States[k] = new Vector4(Mathf.Clamp(t.Age / t.Run, 0.02f, 1f), half, t.Ground + height, t.Age);
        }
    }
}
