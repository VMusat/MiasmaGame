using System;
using Godot;

namespace MiasmaGame.Characters;

/// <summary>
/// What there is around the feet: firm ground, an edge with a drop, or something narrow with a drop on both sides.
/// Only rays; decides nothing (see <see cref="Footing"/>).
/// </summary>
public sealed class EdgeSense(MotionProbe probe)
{
    private const int Directions = 16;
    private const float Ring = 0.6f, Above = 0.3f;
    private static readonly Vector3[] Around = MakeDirections();
    private readonly bool[] _void = new bool[Directions];

    /// <summary>No ground within this depth = a drop.</summary>
    public float Drop { get; set; } = 1.2f;

    /// <summary>Some drop within reach of a step.</summary>
    public bool Near { get; private set; }
    /// <summary>A drop on both sides and ground along it: a log, the top of a wall.</summary>
    public bool Narrow { get; private set; }
    /// <summary>On something narrow: across it, horizontal. Keeps its sign from one tick to the next.</summary>
    public Vector3 Side { get; private set; } = Vector3.Right;
    /// <summary>Beside an edge: horizontal, towards the drop.</summary>
    public Vector3 Outward { get; private set; }

    private static Vector3[] MakeDirections()
    {
        var all = new Vector3[Directions];
        for (int k = 0; k < Directions; k++) all[k] = new Vector3(Mathf.Cos(Mathf.Tau * k / Directions), 0f, Mathf.Sin(Mathf.Tau * k / Directions));
        return all;
    }

    /// <summary>Ground under a point beside the feet, no deeper than <paramref name="depth"/>?</summary>
    public bool Ground(Vector3 feet, Vector3 offset, float depth) => Ground(feet, offset, depth, out _);

    private bool Ground(Vector3 feet, Vector3 offset, float depth, out Vector3 point)
    {
        Vector3 at = feet + offset;
        // Further away the ground may be higher (a slope up): a ray that starts below it finds nothing.
        float above = Above + 1.1f * new Vector2(offset.X, offset.Z).Length();
        return probe.Ray(at + new Vector3(0f, above, 0f), at - new Vector3(0f, depth, 0f), out point, out _);
    }

    public void Look(Vector3 feet)
    {
        // Every other direction first: on open ground, that is all.
        Near = Narrow = false;
        for (int k = 0; k < Directions; k += 2) Near |= _void[k] = !Ground(feet, Around[k] * Ring, Drop);
        if (!Near) return;
        for (int k = 1; k < Directions; k += 2) _void[k] = !Ground(feet, Around[k] * Ring, Drop);

        const int half = Directions / 2;
        float s2 = 0f, c2 = 0f;
        Vector3 out_ = Vector3.Zero;
        bool along = false;
        for (int k = 0; k < Directions; k++)
        {
            if (_void[k]) out_ += Around[k];
            if (k >= half) continue;
            bool both = _void[k] && _void[k + half], neither = !_void[k] && !_void[k + half];
            along |= neither;
            if (!both) continue;
            float twice = 2f * Mathf.Tau * k / Directions;
            s2 += Mathf.Sin(twice);
            c2 += Mathf.Cos(twice);
        }
        Outward = out_.LengthSquared() > 1e-4f ? out_.Normalized() : Vector3.Zero;
        if (!along || s2 * s2 + c2 * c2 < 0.25f) return;
        Narrow = true;
        float angle = 0.5f * MathF.Atan2(s2, c2);
        var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        // An axis has no sign: the nearest to the last one.
        Side = side.Dot(Side) < 0f ? -side : side;
    }

    /// <summary>Metres to where the ground falls away more than <paramref name="depth"/> in that direction, up to <paramref name="max"/>.</summary>
    public float Distance(Vector3 feet, Vector3 direction, float max, float depth, out Vector3 last)
    {
        const float stride = 0.3f;
        float near = 0f, far = max;
        last = feet;
        bool found = false;
        for (float d = Mathf.Min(stride, max); ; d = Mathf.Min(d + stride, max))
        {
            if (Ground(feet, direction * d, depth, out Vector3 point))
            {
                near = d;
                last = point;
            }
            else
            {
                far = d;
                found = true;
                break;
            }
            if (d >= max) break;
        }
        if (!found) return max;
        for (int k = 0; k < 5; k++)
        {
            float middle = (near + far) * 0.5f;
            if (Ground(feet, direction * middle, depth, out Vector3 point))
            {
                near = middle;
                last = point;
            }
            else far = middle;
        }
        return near;
    }
}
