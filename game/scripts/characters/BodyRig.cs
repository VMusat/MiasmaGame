using System;
using System.Diagnostics;
using Godot;
using MiasmaGame.Simulation.Bodies;
using NVector3 = System.Numerics.Vector3;

namespace MiasmaGame.Characters;

/// <summary>
/// The visible body: every frame it tells the animator what the character is doing and puts the pieces where it says.
/// The skeleton is only what holds the mesh together (no clips): all bones hang straight from the body.
/// </summary>
public partial class BodyRig : Skeleton3D, IGroundProbe
{
    [Export] public MobilityCharacter? Character;
    /// <summary>The skinned mesh.</summary>
    [Export] public MeshInstance3D? Mesh;
    /// <summary>Set on the mesh once it is built (an override on a node without a mesh is lost).</summary>
    [Export] public Material? Material;
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask = 1u;
    [Export] public float Height = 1.8f;
    [Export] public float Build = 1f;
    [Export(PropertyHint.Flags)] public BodyExtras Extras = BodyExtras.Hood;

    private readonly RayCast3D _ray = new() { Name = "StepRay", TopLevel = true, Enabled = false, HitFromInside = false };
    private Vector3 _lastRoot, _aim;

    public BodyAnimator Animator { get; private set; } = new(new BodyShape());

    /// <summary>Point it reaches out towards (drawing a stroke). Set by whoever makes the character do it.</summary>
    public Vector3? Reaching { get; set; }
    /// <summary>Somebody on the ground being helped.</summary>
    public Vector3? Helping { get; set; }
    /// <summary>0..1.</summary>
    public float Nod { get; set; }
    /// <summary>It has fallen: the limbs go loose.</summary>
    public bool Limp { get; set; }

    /// <summary>CPU time (ms) of the last frame.</summary>
    public double Milliseconds { get; private set; }

    public override void _Ready()
    {
        _ray.CollisionMask = WorldMask;
        if (Character is not null) _ray.AddException(Character);
        AddChild(_ray, false, InternalMode.Front);
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        Shape(Height, Build, Extras);
        Mesh?.SetSurfaceOverrideMaterial(0, Material);
    }

    /// <summary>Another build, another load: a new mesh over the same bones.</summary>
    public void Shape(float height, float build, BodyExtras extras)
    {
        Height = height;
        Build = build;
        Extras = extras;
        var shape = new BodyShape { Height = height, Build = build };
        Animator = new BodyAnimator(shape);
        ClearBones();
        for (int k = 0; k < BodyShape.Bones; k++)
        {
            AddBone(((Bone)k).ToString());
            SetBoneRest(k, new Transform3D(Basis.Identity, shape.Rest((Bone)k).ToGodot()));
        }
        ResetBonePoses();
        if (Mesh is null) return;
        Material? own = Mesh.Mesh is null ? null : Mesh.GetSurfaceOverrideMaterial(0);
        Mesh.Mesh = BodyMesh.Build(shape, extras);
        if (own is not null) Mesh.SetSurfaceOverrideMaterial(0, own);
        Mesh.Skin = CreateSkinFromRestTransforms();
        Mesh.Skeleton = Mesh.GetPathTo(this);
        // Arms and legs reach further than the standing body.
        Mesh.CustomAabb = new Aabb(new Vector3(-1f, -0.7f, -1f), new Vector3(2f, 3.3f, 2f));
    }

    public override void _Process(double delta)
    {
        if (Character is null || delta <= 0) return;
        long start = Stopwatch.GetTimestamp();
        Vector3 root = Character.GetGlobalTransformInterpolated().Origin + (Character.SmoothedVisual?.Position ?? Vector3.Zero);
        if (root.DistanceSquaredTo(_lastRoot) > 4f) Animator.Reset(); // placed somewhere else
        _lastRoot = root;
        LedgeClimber ledge = Character.Ledge;
        bool hanging = Character.State == MobilityState.Hanging;
        _aim = Helping ?? Reaching ?? _aim; // letting go, the last one
        var input = new BodyInput
        {
            Root = root.ToNumerics(),
            Yaw = Character.ShownYaw,
            Velocity = Character.State is MobilityState.Climbing or MobilityState.Hanging ? NVector3.Zero : Character.Velocity.ToNumerics(),
            Action = Limp ? BodyAction.Limp : Character.State switch
            {
                MobilityState.Airborne => BodyAction.Air,
                MobilityState.Climbing or MobilityState.Hanging => BodyAction.Climb,
                _ => BodyAction.Ground,
            },
            Gesture = Helping is not null ? BodyGesture.Help : Reaching is not null ? BodyGesture.Reach : BodyGesture.None,
            Aim = _aim.ToNumerics(),
            Nod = Nod,
            Lean = Character.Footing.Lean.ToNumerics(),
            Careful = Character.State == MobilityState.Grounded && (Character.Command.Steady || Character.Footing.Narrow),
            GestureRate = 1f / Mathf.Max((float)Engine.TimeScale, 0.05f),
            Edge = (hanging ? Character.Hold.Edge : ledge.Edge).ToNumerics(),
            Inward = (hanging ? Character.Hold.Inward : ledge.Inward).ToNumerics(),
        };
        Animator.Update((float)delta, input, this);
        BodyPose pose = Animator.Pose;
        for (int k = 0; k < BodyShape.Bones; k++)
        {
            System.Numerics.Quaternion q = pose.Rotations[k];
            SetBonePosePosition(k, pose.Joints[k].ToGodot());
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
