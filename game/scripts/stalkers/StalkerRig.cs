using System.Diagnostics;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation.Bodies;
using NVector3 = System.Numerics.Vector3;

namespace MiasmaGame.Stalkers;

/// <summary>
/// The visible dog. Whoever moves it fills <see cref="Input"/>; every frame it poses the body there. It places itself in
/// the world, so it can hang from anything.
/// </summary>
public partial class StalkerRig : Skeleton3D, IGroundProbe
{
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask = 1u;
    [Export] public float Size = 1f;

    private readonly RayCast3D _ray = new() { Name = "StepRay", TopLevel = true, Enabled = false, HitFromInside = false };
    private readonly MeshInstance3D _mesh = new() { Name = "Mesh" };
    private Vector3 _last;

    public BeastInput Input;
    public BeastAnimator Animator { get; private set; } = new(new BeastShape());

    /// <summary>CPU time (ms) of the last frame.</summary>
    public double Milliseconds { get; private set; }

    /// <summary>Between the eyes of a head (0 left, 1 right), in the world.</summary>
    public Vector3 Eyes(int head) => GlobalTransform * Animator.Eyes(head).ToGodot();

    /// <summary>It must not step on itself.</summary>
    public void Ignore(CollisionObject3D body) => _ray.AddException(body);

    public override void _Ready()
    {
        TopLevel = true;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _ray.CollisionMask = WorldMask;
        AddChild(_ray, false, InternalMode.Front);
        var shape = new BeastShape { Size = Size };
        Animator = new BeastAnimator(shape);
        for (int k = 0; k < BeastShape.Bones; k++)
        {
            AddBone(((BeastBone)k).ToString());
            SetBoneRest(k, new Transform3D(Basis.Identity, shape.Rest((BeastBone)k).ToGodot()));
        }
        ResetBonePoses();
        _mesh.Mesh = BeastMesh.Build(shape);
        _mesh.MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.95f };
        AddChild(_mesh);
        _mesh.Skin = CreateSkinFromRestTransforms();
        _mesh.Skeleton = _mesh.GetPathTo(this);
        _mesh.CustomAabb = new Aabb(new Vector3(-1.6f, -1f, -1.6f), new Vector3(3.2f, 3f, 3.2f));
    }

    public override void _Process(double delta)
    {
        if (delta <= 0) return;
        long start = Stopwatch.GetTimestamp();
        Vector3 root = Input.Root.ToGodot();
        if (root.DistanceSquaredTo(_last) > 4f) Animator.Reset(); // placed somewhere else
        _last = root;
        GlobalTransform = new Transform3D(new Basis(Vector3.Up, Input.Yaw), root);
        Animator.Update((float)delta, Input, this);
        for (int k = 0; k < BeastShape.Bones; k++)
        {
            System.Numerics.Quaternion q = Animator.Pose.Rotations[k];
            SetBonePosePosition(k, Animator.Pose.Joints[k].ToGodot());
            SetBonePoseRotation(k, new Quaternion(q.X, q.Y, q.Z, q.W));
        }
        Milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    bool IGroundProbe.Below(NVector3 from, float depth, out NVector3 point, out NVector3 normal)
    {
        _ray.GlobalPosition = from.ToGodot();
        _ray.TargetPosition = new Vector3(0f, -depth, 0f);
        _ray.ForceRaycastUpdate();
        bool hit = _ray.IsColliding();
        point = hit ? _ray.GetCollisionPoint().ToNumerics() : default;
        normal = hit ? _ray.GetCollisionNormal().ToNumerics() : default;
        return hit;
    }
}
