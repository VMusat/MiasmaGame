using Godot;

namespace MiasmaGame.Characters;

/// <summary>Trunks and rocks within an arm's reach. One ray, reused.</summary>
public sealed class Handhold
{
    private readonly RayCast3D _ray;

    public Handhold(Node owner, CollisionObject3D? except, uint mask)
    {
        _ray = new RayCast3D { Name = "HandRay", TopLevel = true, Enabled = false, HitFromInside = false, CollisionMask = mask };
        if (except is not null) _ray.AddException(except);
        owner.AddChild(_ray, false, Node.InternalMode.Front);
    }

    /// <summary>Something upright to lay a hand on, from <paramref name="from"/> towards <paramref name="direction"/>.</summary>
    public bool Reach(Vector3 from, Vector3 direction, float length, out Vector3 point)
    {
        _ray.GlobalPosition = from;
        _ray.TargetPosition = direction * length;
        _ray.ForceRaycastUpdate();
        bool hit = _ray.IsColliding() && Mathf.Abs(_ray.GetCollisionNormal().Y) < 0.5f;
        point = hit ? _ray.GetCollisionPoint() : default;
        return hit;
    }

    /// <summary>All round.</summary>
    public bool Any(Vector3 from, float length)
    {
        for (int k = 0; k < 8; k++)
        {
            float a = Mathf.Tau * k / 8f;
            if (Reach(from, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), length, out _)) return true;
        }
        return false;
    }
}
