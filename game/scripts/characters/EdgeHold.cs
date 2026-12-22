using Godot;

namespace MiasmaGame.Characters;

public enum HoldPhase
{
    /// <summary>Getting to the hanging position.</summary>
    Catching,
    Holding,
    /// <summary>Slowly up and over.</summary>
    Pulling,
    /// <summary>From standing on top down to hanging.</summary>
    Lowering,
}

/// <summary>
/// Hanging from an edge by the hands: gets there from below (a high ledge) or from the top (climbing down, or caught
/// after losing balance), holds, and pulls up. Sweeps with the body's own collider check every path before using it.
/// Moves nothing by itself: gives the position the body should have.
/// </summary>
public sealed class EdgeHold(MotionProbe probe)
{
    private Vector3 _from, _hang, _over, _top;
    private float _time;

    /// <summary>From the feet to the edge while hanging (m).</summary>
    public float Reach { get; set; } = 1.75f;
    public float CatchSeconds { get; set; } = 0.18f;
    /// <summary>Hauled up by somebody: from the ground to their hands.</summary>
    public float LiftSeconds { get; set; } = 0.55f;
    public float PullSeconds { get; set; } = 2.3f;
    public float LowerSeconds { get; set; } = 1.2f;

    public HoldPhase Phase { get; private set; }
    /// <summary>Middle of the edge held, and the horizontal direction over it (towards the top).</summary>
    public Vector3 Edge { get; private set; }
    public Vector3 Inward { get; private set; }
    /// <summary>Seconds in this phase.</summary>
    public float Time => _time;
    /// <summary>Where it ends up standing after pulling up.</summary>
    public Vector3 Top => _top;

    /// <summary>The feet touch the ground before the arms are straight: nothing to hang from.</summary>
    public bool ToGround { get; private set; }

    /// <summary>Hangs from the ledge the climber has just found.</summary>
    public void TakeFrom(LedgeClimber ledge, Vector3 feet)
    {
        ToGround = false;
        Edge = ledge.Edge;
        Inward = ledge.Inward;
        _from = feet;
        _over = ledge.Raised;
        _top = ledge.End;
        _hang = _over with { Y = Mathf.Max(Edge.Y - Reach, Mathf.Min(feet.Y, Edge.Y - 1.2f)) };
        Begin(HoldPhase.Catching);
    }

    /// <summary>
    /// From standing at <paramref name="stand"/> on top, over the edge at <paramref name="edge"/>, to hanging below it.
    /// False if there is no room. <paramref name="now"/> is where the body is (it may already be falling).
    /// </summary>
    public bool TryFromTop(Transform3D body, Vector3 stand, Vector3 edge, Vector3 outward, float radius, bool falling)
    {
        const float clearance = 0.06f;
        Vector3 flat = (edge - stand) with { Y = 0f };
        float down = stand.Y + clearance - (edge.Y - Reach);
        Vector3 over = default;
        bool room = false;
        // A round log is wider under its top: a little further out until there is room.
        for (int k = 0; k < 3 && !room; k++)
        {
            float out_ = Mathf.Max(0f, flat.Dot(outward)) + radius + 0.05f + 0.14f * k;
            var at = new Transform3D(body.Basis, stand + Vector3.Up * clearance);
            if (probe.Sweep(at, outward * out_) && probe.Travel.Length() < out_ - 0.02f) return false;
            over = at.Origin + outward * out_;
            at.Origin = over;
            float free = probe.Sweep(at, Vector3.Down * down) ? probe.Travel.Length() : down;
            // The ground nearer than that: down to it (it was a low edge).
            ToGround = free < down - 0.02f;
            if (free < 0.8f) continue;
            room = true;
            down = free;
        }
        if (!room) return false;
        Edge = edge;
        Inward = -outward;
        _from = body.Origin;
        _over = over;
        _top = stand;
        _hang = over + Vector3.Down * down;
        Begin(falling ? HoldPhase.Catching : HoldPhase.Lowering);
        return true;
    }

    /// <summary>It is being lifted from where it stood, not catching itself.</summary>
    public bool Lifted { get; set; }

    public void StartPulling() => Begin(HoldPhase.Pulling);

    private void Begin(HoldPhase phase)
    {
        Phase = phase;
        if (phase != HoldPhase.Catching) Lifted = false;
        _time = 0f;
        if (phase == HoldPhase.Pulling) _from = _hang;
    }

    /// <summary>Where the body should be now. <paramref name="done"/>: standing on top.</summary>
    public Vector3 Advance(float dt, out bool done)
    {
        _time += dt;
        done = false;
        switch (Phase)
        {
            case HoldPhase.Catching:
            {
                float t = Mathf.Min(1f, _time / (Lifted ? LiftSeconds : CatchSeconds));
                if (t >= 1f) Begin(HoldPhase.Holding);
                return _from.Lerp(_hang, Mathf.SmoothStep(0f, 1f, t));
            }
            case HoldPhase.Lowering:
            {
                float t = Mathf.Min(1f, _time / LowerSeconds);
                if (t >= 1f) Begin(HoldPhase.Holding);
                return t < 0.35f
                    ? _from.Lerp(_over, Mathf.SmoothStep(0f, 1f, t / 0.35f))
                    : _over.Lerp(_hang, Mathf.SmoothStep(0f, 1f, (t - 0.35f) / 0.65f));
            }
            case HoldPhase.Pulling:
            {
                float t = Mathf.Min(1f, _time / PullSeconds);
                done = t >= 1f;
                // Up in two pulls, a pause with the chest over the edge, then over it.
                if (t >= 0.72f) return _over.Lerp(_top, Mathf.SmoothStep(0f, 1f, (t - 0.72f) / 0.28f));
                float u = t / 0.72f;
                float up = u < 0.5f ? 0.55f * Mathf.SmoothStep(0f, 1f, u / 0.45f) : 0.55f + 0.45f * Mathf.SmoothStep(0f, 1f, (u - 0.5f) / 0.5f);
                return _from.Lerp(_over, Mathf.Min(up, 1f));
            }
            default: return _hang;
        }
    }
}
