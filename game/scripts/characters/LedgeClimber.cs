using Godot;

namespace MiasmaGame.Characters;

/// <summary>
/// Finds a ledge in front of the character and checks that the body can climb onto it: a ray from above
/// finds a walkable top within reach, then three sweeps of the body's collider check the whole path
/// (up beside the wall, forward over the edge, down onto the top). If any sweep is blocked, for example
/// by a low ceiling, there is no climb. Also plays the climb as a scripted two-phase interpolation.
/// </summary>
public sealed class LedgeClimber
{
    private readonly MotionProbe _probe;

    private Vector3 _start;
    private Vector3 _raised;
    private Vector3 _end;
    private float _elapsed;

    public LedgeClimber(MotionProbe probe) => _probe = probe;

    /// <summary>Lowest ledge (above the floor the character last stood on) that is climbed.</summary>
    public float MinLedgeHeight { get; set; } = 0.6f;

    /// <summary>Highest ledge (above the floor the character last stood on) that is climbed.</summary>
    public float MaxLedgeHeight { get; set; } = 1.55f;

    /// <summary>How far past the wall face the ledge ray looks.</summary>
    public float ProbeDepth { get; set; } = 0.15f;

    /// <summary>Extra height above the ledge top while moving over the edge.</summary>
    public float Clearance { get; set; } = 0.05f;

    /// <summary>Distance the body's centre ends up past the wall face (normally its radius plus a little).</summary>
    public float StandInset { get; set; } = 0.45f;

    /// <summary>Steepest walkable surface, in radians.</summary>
    public float FloorMaxAngle { get; set; } = Mathf.DegToRad(45f);

    /// <summary>Total climb time in seconds.</summary>
    public float Duration { get; set; } = 0.5f;

    /// <summary>Fraction of <see cref="Duration"/> spent going up; the rest moves over the edge.</summary>
    public float UpFraction { get; set; } = 0.6f;

    /// <summary>Height of the ledge top found by the last successful <see cref="TryFind"/>.</summary>
    public float LedgeTopY { get; private set; }

    public bool IsClimbing { get; private set; }

    /// <summary>Middle of the edge being climbed, and the horizontal direction over it.</summary>
    public Vector3 Edge { get; private set; }
    public Vector3 Inward { get; private set; }
    /// <summary>Beside the wall with the feet over the edge, and standing on top.</summary>
    public Vector3 Raised => _raised;
    public Vector3 End => _end;

    /// <summary>
    /// Looks for a climbable ledge on the wall whose normal is <paramref name="wallNormal"/>.
    /// <paramref name="referenceFloorY"/> is the height the ledge is measured from (the floor last stood on).
    /// On success the climb path is stored; call <see cref="Begin"/> to start it.
    /// </summary>
    public bool TryFind(Transform3D from, Vector3 wallNormal, float radius, float referenceFloorY, float? highest = null)
    {
        Vector3 inward = new(-wallNormal.X, 0f, -wallNormal.Z);
        if (inward.LengthSquared() < 0.25f) return false; // not a wall
        inward = inward.Normalized();
        Vector3 feet = from.Origin;

        // 1. Ray down just past the wall face, within the climbable height band.
        float probeDistance = radius + ProbeDepth;
        float top = referenceFloorY + (highest ?? MaxLedgeHeight) + 0.01f;
        float bottom = Mathf.Max(referenceFloorY + MinLedgeHeight - 0.01f, feet.Y + 0.05f);
        if (top <= bottom) return false;
        Vector3 probeXZ = feet + inward * probeDistance;
        Vector3 rayFrom = new(probeXZ.X, top, probeXZ.Z);
        Vector3 rayTo = new(probeXZ.X, bottom, probeXZ.Z);
        if (!_probe.Ray(rayFrom, rayTo, out Vector3 ledge, out Vector3 ledgeNormal)) return false;
        if (ledgeNormal.AngleTo(Vector3.Up) > FloorMaxAngle) return false;

        // 2. Up beside the wall until the feet clear the ledge top.
        float rise = ledge.Y + Clearance - feet.Y;
        if (rise <= 0f) return false;
        if (_probe.Sweep(from, Vector3.Up * rise) && _probe.Travel.Y < rise - 0.005f) return false;
        Transform3D t = new(from.Basis, feet + Vector3.Up * rise);
        Vector3 raised = t.Origin;

        // 3. Forward over the edge: the full standing capsule must fit (catches low ceilings).
        float forward = radius + StandInset;
        if (_probe.Sweep(t, inward * forward) && _probe.Travel.Length() < forward - 0.005f) return false;
        t.Origin += inward * forward;

        // 4. Down onto the top: there must be walkable floor right there.
        if (!_probe.Sweep(t, Vector3.Down * (Clearance + 0.1f))) return false;
        if (_probe.HitNormal.AngleTo(Vector3.Up) > FloorMaxAngle) return false;

        _start = feet;
        _raised = raised;
        _end = t.Origin + _probe.Travel;
        LedgeTopY = ledge.Y;
        Edge = (feet + inward * radius) with { Y = ledge.Y };
        Inward = inward;
        return true;
    }

    /// <summary>Starts the climb found by the last successful <see cref="TryFind"/>.</summary>
    public void Begin()
    {
        _elapsed = 0f;
        IsClimbing = true;
    }

    /// <summary>Advances the climb and returns where the body should be. Sets IsClimbing false at the end.</summary>
    public Vector3 Advance(float delta)
    {
        _elapsed += delta;
        float t = Duration > 0f ? Mathf.Min(_elapsed / Duration, 1f) : 1f;
        if (t >= 1f) IsClimbing = false;
        float up = Mathf.Clamp(UpFraction, 0.05f, 0.95f);
        return t < up
            ? _start.Lerp(_raised, Mathf.SmoothStep(0f, 1f, t / up))
            : _raised.Lerp(_end, Mathf.SmoothStep(0f, 1f, (t - up) / (1f - up)));
    }
}
