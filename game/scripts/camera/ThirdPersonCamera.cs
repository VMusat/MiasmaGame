using Godot;
using MiasmaGame.WorldView;

namespace MiasmaGame.CameraRig;

/// <summary>
/// Over-the-shoulder camera (risk G1: never go through terrain or trunks, never lose the character).
/// <list type="bullet">
/// <item>Follows the character's smoothed visual, with its height damped (steps and stairs do not shake it).</item>
/// <item>Mouse turns it; the switch_shoulder action moves it to the other shoulder smoothly.</item>
/// <item>The camera position is collision-checked with sphere casts in the same frame it is placed (not with
/// SpringArm3D, which checks in the physics step, before the camera turns: the camera could end inside a trunk).</item>
/// <item>The shoulder offset is shortened if a trunk is beside the character.</item>
/// <item>If something hides the character's head, the camera snaps in to the farthest distance from which it is
/// visible, and moves back out slowly once the longer distance is clear.</item>
/// </list>
/// </summary>
public partial class ThirdPersonCamera : Node3D
{
    private static readonly StringName ActionSwitchShoulder = "switch_shoulder";

    /// <summary>The node to follow: the character's smoothed visual, not its physics body.</summary>
    [ExportGroup("Target")]
    [Export] public Node3D? Target;
    /// <summary>The body excluded from the camera's collision checks.</summary>
    [Export] public CollisionObject3D? TargetBody;
    [Export] public float PivotHeight = 1.55f;
    /// <summary>Height above the target of the point that must stay visible (the head).</summary>
    [Export] public float HeadHeight = 1.5f;
    /// <summary>How fast the pivot height follows the target (1/s). Lower is smoother.</summary>
    [Export] public float HeightSmoothing = 10f;

    [ExportGroup("Arm")]
    [Export] public float Distance = 4f;
    [Export] public float MinDistance = 0.6f;
    [Export] public float ShoulderOffset = 0.6f;
    /// <summary>How fast the camera moves to the other shoulder (1/s).</summary>
    [Export] public float ShoulderSwitchRate = 8f;
    /// <summary>Radius of the sphere used to keep the camera out of geometry.</summary>
    [Export] public float CameraRadius = 0.2f;

    [ExportGroup("Occlusion")]
    /// <summary>Seconds the head may be hidden before the camera snaps in. 0 reacts in the same frame: the camera
    /// snaps in and eases out slowly, so a delay does not prevent jitter, it only leaves the character hidden longer
    /// (measured 2026-12-20: 0.03 s gave 98.7 % visibility on the forest route, 0 gives more).</summary>
    [Export] public float OcclusionDelay = 0f;
    /// <summary>Speed when moving back out towards <see cref="Distance"/> (m/s).</summary>
    [Export] public float PushOutSpeed = 3f;
    /// <summary>Step used when searching for a distance from which the head is visible.</summary>
    [Export] public float SearchStep = 0.2f;
    /// <summary>Radius of the line of sight checked between camera and head (a margin around a thin ray).</summary>
    [Export] public float SightMargin = 0.12f;

    [ExportGroup("Mouse")]
    [Export] public float MouseSensitivity = 0.003f;
    [Export] public float MinPitchDegrees = -70f;
    [Export] public float MaxPitchDegrees = 35f;

    private const uint CameraMask = PhysicsLayers.World | PhysicsLayers.Trees;

    private float _yaw = Mathf.Pi;
    private float _pitch = -0.3f;
    private float _side = 1f;          // +1 right shoulder, -1 left
    private float _offset;             // smoothed signed shoulder offset
    private float _length;             // arm length allowed by occlusion handling
    private float _occludedTime;
    private float _pivotY;
    private bool _initialized;
    private Godot.Collections.Array<Rid> _exclude = new();
    private readonly SphereShape3D _sphere = new();
    private readonly PhysicsShapeQueryParameters3D _cast = new();
    private readonly SphereShape3D _sightSphere = new();
    private readonly PhysicsShapeQueryParameters3D _sightCast = new();

    public Camera3D Camera { get; private set; } = null!;

    /// <summary>Horizontal yaw in radians (0 looks towards -Z).</summary>
    public float Yaw { get => _yaw; set => _yaw = value; }

    /// <summary>Pitch in radians (negative looks down).</summary>
    public float Pitch
    {
        get => _pitch;
        set => _pitch = Mathf.Clamp(value, Mathf.DegToRad(MinPitchDegrees), Mathf.DegToRad(MaxPitchDegrees));
    }

    /// <summary>+1 when on the right shoulder, -1 on the left.</summary>
    public float Side => _side;

    /// <summary>Current signed shoulder offset in metres (before shortening for nearby trunks).</summary>
    public float CurrentOffset => _offset;

    /// <summary>Current distance from the shoulder point to the camera.</summary>
    public float CurrentDistance { get; private set; }

    /// <summary>True if the head was hidden when the camera was last placed.</summary>
    public bool HeadOccluded { get; private set; }

    /// <summary>The point that must stay visible.</summary>
    public Vector3 HeadPosition => Target is null ? GlobalPosition : TargetPosition() + new Vector3(0f, HeadHeight, 0f);

    public override void _Ready()
    {
        TopLevel = true;
        // Placed every rendered frame in _Process: Godot's physics interpolation must not touch it (it caused jitter).
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        // Run after the character has placed its visual for this frame.
        ProcessPriority = 100;
        _length = Distance;
        _sphere.Radius = CameraRadius;
        _cast.Shape = _sphere;
        _cast.CollisionMask = CameraMask;
        if (TargetBody is not null) _exclude = new Godot.Collections.Array<Rid> { TargetBody.GetRid() };
        _cast.Exclude = _exclude;
        Camera = new Camera3D { Name = "Camera", Current = true };
        AddChild(Camera);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    /// <summary>Moves the camera to the other shoulder.</summary>
    public void SwitchShoulder() => _side = -_side;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _yaw -= motion.Relative.X * MouseSensitivity;
            Pitch = _pitch - motion.Relative.Y * MouseSensitivity;
        }
        else if (@event.IsActionPressed(ActionSwitchShoulder))
        {
            SwitchShoulder();
        }
        else if (@event is InputEventKey { Pressed: true, PhysicalKeycode: Key.Escape })
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else if (@event is InputEventMouseButton { Pressed: true })
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _Process(double delta) => UpdateCamera((float)delta);

    /// <summary>Places the camera for this frame. Public so tests can place it right after changing yaw or pitch.</summary>
    public void UpdateCamera(float dt)
    {
        if (Target is null) return;
        Vector3 target = TargetPosition();
        PhysicsDirectSpaceState3D space = GetWorld3D().DirectSpaceState;

        // Pivot: X/Z follow exactly (the visual is already interpolated), height is damped.
        float wantedY = target.Y + PivotHeight;
        _pivotY = _initialized ? Mathf.Lerp(_pivotY, wantedY, 1f - Mathf.Exp(-HeightSmoothing * dt)) : wantedY;
        _initialized = true;
        GlobalPosition = new Vector3(target.X, _pivotY, target.Z);
        Rotation = new Vector3(_pitch, _yaw, 0f);
        Vector3 pivot = GlobalPosition;
        Vector3 right = GlobalBasis.X;
        Vector3 back = GlobalBasis.Z;

        // Shoulder point: towards the chosen side, shortened if a trunk is beside the character.
        _offset = Mathf.Lerp(_offset, _side * ShoulderOffset, 1f - Mathf.Exp(-ShoulderSwitchRate * dt));
        float sign = _offset >= 0f ? 1f : -1f;
        Vector3 shoulder = pivot + right * (sign * Mathf.Abs(_offset) * SafeFraction(space, pivot, right * (sign * Mathf.Abs(_offset))));

        // Arm: as long as allowed, but never into geometry.
        float length = PlaceArm(space, shoulder, back, _length);

        // Occlusion: snap in when the head is hidden, ease back out when the longer arm can see it.
        Vector3 head = target + new Vector3(0f, HeadHeight, 0f);
        HeadOccluded = !CanSee(space, shoulder + back * length, head);
        _occludedTime = HeadOccluded ? _occludedTime + dt : 0f;
        if (HeadOccluded && _occludedTime >= OcclusionDelay)
        {
            float l = length;
            while (l > MinDistance && !CanSee(space, shoulder + back * l, head)) l -= SearchStep;
            _length = Mathf.Max(MinDistance, l);
            length = PlaceArm(space, shoulder, back, _length);
            HeadOccluded = !CanSee(space, shoulder + back * length, head);
        }
        else if (!HeadOccluded && _length < Distance)
        {
            float candidate = Mathf.Min(Distance, _length + PushOutSpeed * dt);
            if (CanSee(space, shoulder + back * candidate, head)) _length = candidate;
        }

        CurrentDistance = length;
        Camera.GlobalTransform = new Transform3D(GlobalBasis, shoulder + back * length);
    }

    /// <summary>Distance along the arm the camera sphere can reach without touching geometry.</summary>
    private float PlaceArm(PhysicsDirectSpaceState3D space, Vector3 shoulder, Vector3 back, float wanted) =>
        wanted * SafeFraction(space, shoulder, back * wanted);

    /// <summary>Fraction (0..1) of a motion the camera sphere can travel from <paramref name="from"/> without touching geometry.</summary>
    private float SafeFraction(PhysicsDirectSpaceState3D space, Vector3 from, Vector3 motion)
    {
        if (motion.LengthSquared() < 1e-6f) return 1f;
        _cast.Transform = new Transform3D(Basis.Identity, from);
        _cast.Motion = motion;
        float[] result = space.CastMotion(_cast);
        return result.Length == 0 ? 1f : result[0];
    }

    /// <summary>
    /// Is the line of sight clear with some margin? A thin sphere (<see cref="SightMargin"/>) is swept instead of a
    /// ray: with a plain ray the camera moved back out as soon as a trunk merely grazed the line, and a few cm of
    /// character movement later the trunk hid the head again (98.9 % visibility on the level-pitch route).
    /// </summary>
    private bool CanSee(PhysicsDirectSpaceState3D space, Vector3 from, Vector3 to)
    {
        _sightSphere.Radius = SightMargin;
        _sightCast.Shape = _sightSphere;
        _sightCast.CollisionMask = CameraMask;
        _sightCast.Exclude = _exclude;
        _sightCast.Transform = new Transform3D(Basis.Identity, from);
        _sightCast.Motion = to - from;
        float[] result = space.CastMotion(_sightCast);
        return result.Length == 0 || result[0] >= 1f;
    }

    // Where the character is drawn this frame (interpolated between physics ticks). Must be read in _Process.
    private Vector3 TargetPosition() => Target!.GetGlobalTransformInterpolated().Origin;
}
