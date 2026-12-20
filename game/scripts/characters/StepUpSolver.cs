using Godot;

namespace MiasmaGame.Characters;

/// <summary>
/// Lets a grounded character walk up low steps without jumping. Godot's move_and_slide treats a step as a
/// wall, so before each move we sweep the body's own collider: forward (does it hit something steep?),
/// up (is there headroom?), forward again (is the top free?) and down (is there floor to land on?).
/// A ray then measures the real height and slope of the step top, because a capsule resting on the
/// step's corner reports a misleading, tilted normal.
/// </summary>
public sealed class StepUpSolver
{
    private readonly MotionProbe _probe;

    public StepUpSolver(MotionProbe probe) => _probe = probe;

    /// <summary>Largest step that can be climbed, in metres.</summary>
    public float MaxStepHeight { get; set; } = 0.42f;

    /// <summary>Smallest height treated as a step (lower ones are left to move_and_slide).</summary>
    public float MinStepHeight { get; set; } = 0.02f;

    /// <summary>Minimum horizontal distance moved onto the step, so the body ends with support under it.</summary>
    public float MinForward { get; set; } = 0.15f;

    /// <summary>How far past the step edge the surface ray looks.</summary>
    public float SurfaceProbeInset { get; set; } = 0.05f;

    /// <summary>Steepest walkable surface, in radians (normally the body's floor_max_angle).</summary>
    public float FloorMaxAngle { get; set; } = Mathf.DegToRad(45f);

    /// <summary>Where the body should be placed after a successful step.</summary>
    public Vector3 ResultPosition { get; private set; }

    /// <summary>Height gained by the last successful step.</summary>
    public float ResultRise { get; private set; }

    /// <summary>Horizontal distance already covered by the last successful step.</summary>
    public float ResultForward { get; private set; }

    /// <summary>
    /// Tests a step up along <paramref name="direction"/> (unit, horizontal) for a move of
    /// <paramref name="distance"/> metres this tick. Does not move the body.
    /// </summary>
    public bool TryStep(Transform3D from, Vector3 direction, float distance)
    {
        if (distance <= 0f) return false;

        // 1. Forward: is there something in the way this tick?
        if (!_probe.Sweep(from, direction * distance)) return false;
        Vector3 wallNormal = _probe.HitNormal;
        if (wallNormal.AngleTo(Vector3.Up) <= FloorMaxAngle) return false; // a walkable slope: move_and_slide handles it
        Vector3 wallPoint = _probe.HitPoint;
        Vector3 atWall = from.Origin + _probe.Travel;
        float remaining = _probe.Remainder.Length();

        // 2. Up: as high as the largest step, or less if there is a ceiling.
        Transform3D t = new(from.Basis, atWall);
        _probe.Sweep(t, Vector3.Up * MaxStepHeight);
        float rise = _probe.Travel.Y;
        if (rise < MinStepHeight) return false;
        t.Origin += _probe.Travel;

        Vector3 inward = new Vector3(-wallNormal.X, 0f, -wallNormal.Z);
        if (inward.LengthSquared() < 1e-6f) return false;
        inward = inward.Normalized();

        // 3. Forward at the raised height. It must be completely free, otherwise the obstacle is taller than a step.
        // MinForward is measured *into* the step (along the wall's inward normal), not along the walk direction:
        // walking at a shallow angle to the face, 0.15 m along the walk only moves a few cm onto the step, which
        // leaves the capsule's round bottom on the corner and it drops back (bug seen 2026-12-20).
        Vector3 forwardMove = direction * remaining;
        float into = forwardMove.Dot(inward);
        if (into < MinForward) forwardMove += inward * (MinForward - into);
        float forwardLength = forwardMove.Length();
        if (_probe.Sweep(t, forwardMove) && _probe.Travel.Length() < forwardLength * 0.98f) return false;
        t.Origin += _probe.Travel;

        // 4. Down onto the step, no further than we went up.
        if (!_probe.Sweep(t, Vector3.Down * rise)) return false;
        Vector3 landing = t.Origin + _probe.Travel;
        float gained = landing.Y - from.Origin.Y;
        if (gained < MinStepHeight || gained > MaxStepHeight) return false;

        // 5. Ray just past the step edge: the true height and slope of the step top.
        Vector3 rayStart = new(wallPoint.X + inward.X * SurfaceProbeInset, from.Origin.Y + MaxStepHeight + 0.01f,
            wallPoint.Z + inward.Z * SurfaceProbeInset);
        Vector3 rayEnd = new(rayStart.X, from.Origin.Y + MinStepHeight * 0.5f, rayStart.Z);
        if (!_probe.Ray(rayStart, rayEnd, out Vector3 top, out Vector3 topNormal)) return false;
        if (topNormal.AngleTo(Vector3.Up) > FloorMaxAngle) return false;
        float stepHeight = top.Y - from.Origin.Y;
        if (stepHeight < MinStepHeight || stepHeight > MaxStepHeight) return false;

        ResultPosition = landing;
        ResultRise = gained;
        Vector3 moved = landing - from.Origin;
        ResultForward = new Vector2(moved.X, moved.Z).Length();
        return true;
    }
}
