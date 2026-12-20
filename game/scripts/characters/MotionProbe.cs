using Godot;

namespace MiasmaGame.Characters;

/// <summary>
/// Allocation-free physics queries for a <see cref="CharacterBody3D"/>: shape sweeps of the body's own
/// collider (<see cref="PhysicsServer3D.BodyTestMotion"/>) and a reusable ray.
/// All Godot query objects are created once and reused every tick.
/// </summary>
public sealed class MotionProbe
{
    private readonly Rid _bodyRid;
    private readonly PhysicsTestMotionParameters3D _parameters = new();
    private readonly PhysicsTestMotionResult3D _result = new();
    private readonly RayCast3D _ray;

    /// <param name="body">Body whose collider is swept.</param>
    /// <param name="rayCollisionMask">Layers the ray hits (normally the world layers).</param>
    public MotionProbe(CharacterBody3D body, uint rayCollisionMask)
    {
        _bodyRid = body.GetRid();
        _parameters.Margin = body.SafeMargin;

        // A child ray, top level so its global position can be set directly. It is disabled:
        // it only runs when we call ForceRaycastUpdate, and it ignores its parent (the body).
        _ray = new RayCast3D
        {
            Name = "MotionProbeRay",
            TopLevel = true,
            Enabled = false,
            ExcludeParent = true,
            HitFromInside = false,
            HitBackFaces = false,
            CollisionMask = rayCollisionMask,
        };
        body.AddChild(_ray, false, Node.InternalMode.Front);
    }

    /// <summary>Result of the last <see cref="Sweep"/>.</summary>
    public Vector3 Travel { get; private set; }
    public Vector3 Remainder { get; private set; }
    public Vector3 HitNormal { get; private set; }
    public Vector3 HitPoint { get; private set; }

    /// <summary>
    /// Sweeps the body's collider from <paramref name="from"/> along <paramref name="motion"/>.
    /// Returns true if it hits something; <see cref="Travel"/> is the free part of the motion.
    /// </summary>
    public bool Sweep(Transform3D from, Vector3 motion)
    {
        _parameters.From = from;
        _parameters.Motion = motion;
        bool hit = PhysicsServer3D.BodyTestMotion(_bodyRid, _parameters, _result);
        if (hit)
        {
            Travel = _result.GetTravel();
            Remainder = _result.GetRemainder();
            HitNormal = _result.GetCollisionNormal();
            HitPoint = _result.GetCollisionPoint();
        }
        else
        {
            Travel = motion;
            Remainder = Vector3.Zero;
            HitNormal = Vector3.Zero;
            HitPoint = Vector3.Zero;
        }
        return hit;
    }

    /// <summary>Casts a ray between two global points. A ray that starts inside a solid does not hit it.</summary>
    public bool Ray(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal)
    {
        _ray.GlobalPosition = from;
        _ray.TargetPosition = to - from; // top level with identity basis: local == global direction
        _ray.ForceRaycastUpdate();
        if (_ray.IsColliding())
        {
            point = _ray.GetCollisionPoint();
            normal = _ray.GetCollisionNormal();
            return true;
        }
        point = Vector3.Zero;
        normal = Vector3.Zero;
        return false;
    }
}
