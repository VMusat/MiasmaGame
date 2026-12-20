using Godot;
using MiasmaGame.WorldView;

namespace MiasmaGame.CameraRig;

/// <summary>
/// Over-the-shoulder camera. How it reacts to trunks between it and the character is set by a
/// <see cref="CameraTuning"/> (lag, stay behind, swing, minimum distance; presets in <see cref="CameraTuning.All"/>,
/// cycled in game with the cycle_camera action). Always:
/// <list type="bullet">
/// <item>it follows the character's interpolated visual, with its height damped;</item>
/// <item>the mouse turns it and switch_shoulder moves it to the other shoulder smoothly;</item>
/// <item>it is placed with sphere casts in the same frame (SpringArm3D checks collision before the camera turns and let
/// it end inside trunks), and it is never left inside geometry.</item>
/// </list>
/// </summary>
public partial class ThirdPersonCamera : Node3D
{
    private static readonly StringName ActionSwitchShoulder = "switch_shoulder";
    private static readonly StringName ActionCycleCamera = "cycle_camera";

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
    /// <summary>Shortest arm length whatever the tuning (from the shoulder point).</summary>
    [Export] public float MinDistance = 0.6f;
    [Export] public float ShoulderOffset = 0.6f;
    /// <summary>How fast the camera moves to the other shoulder (1/s).</summary>
    [Export] public float ShoulderSwitchRate = 8f;
    /// <summary>Radius of the sphere used to keep the camera out of geometry.</summary>
    [Export] public float CameraRadius = 0.2f;
    /// <summary>Radius of the line of sight checked between camera and head (a margin around a thin ray).</summary>
    [Export] public float SightMargin = 0.12f;
    /// <summary>Step used when searching for a distance from which the head is visible.</summary>
    [Export] public float SearchStep = 0.2f;
    /// <summary>Index in <see cref="CameraTuning.Candidates"/> of the tuning used at start.</summary>
    [Export] public int TuningIndex;

    [ExportGroup("Mouse")]
    [Export] public float MouseSensitivity = 0.003f;
    [Export] public float MinPitchDegrees = -70f;
    [Export] public float MaxPitchDegrees = 35f;

    private const uint CameraMask = PhysicsLayers.World | PhysicsLayers.Trees;

    private float _yaw = Mathf.Pi;
    private float _pitch = -0.3f;
    private float _side = 1f;          // +1 right shoulder, -1 left
    private float _offset;             // smoothed signed shoulder offset
    private float _length;             // smoothed arm length
    private float _hiddenTime;
    private float _swing;              // current extra yaw (radians) from the swing strategy
    private float _swingTarget;
    private float _clearTime;          // how long the original (unswung) view has been clear
    private float _pivotY;
    private bool _initialized;
    private Godot.Collections.Array<Rid> _exclude = new();
    private readonly SphereShape3D _sphere = new();
    private readonly PhysicsShapeQueryParameters3D _cast = new();
    private readonly PhysicsRayQueryParameters3D _groundRay = new() { CollisionMask = PhysicsLayers.World };
    private readonly SphereShape3D _sightSphere = new();
    private readonly PhysicsShapeQueryParameters3D _sightCast = new();

    public Camera3D Camera { get; private set; } = null!;

    /// <summary>Current behaviour.</summary>
    public CameraTuning Tuning { get; set; } = CameraTuning.Mix;

    /// <summary>Horizontal yaw set by the player, in radians (0 looks towards -Z). The swing adds to it.</summary>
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

    /// <summary>Current distance from the camera to the head.</summary>
    public float HeadDistance { get; private set; }

    /// <summary>Current swing in degrees (0 when the camera is where the player put it).</summary>
    public float SwingDegrees => Mathf.RadToDeg(_swing);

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
        if (TuningIndex >= 0 && TuningIndex < CameraTuning.Candidates.Length) Tuning = CameraTuning.Candidates[TuningIndex];
        _length = Distance;
        _sphere.Radius = CameraRadius;
        _cast.Shape = _sphere;
        _cast.CollisionMask = CameraMask;
        _sightSphere.Radius = SightMargin;
        _sightCast.Shape = _sightSphere;
        _sightCast.CollisionMask = CameraMask;
        if (TargetBody is not null) _exclude = new Godot.Collections.Array<Rid> { TargetBody.GetRid() };
        _cast.Exclude = _exclude;
        _sightCast.Exclude = _exclude;
        Camera = new Camera3D { Name = "Camera", Current = true };
        AddChild(Camera);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    /// <summary>Moves the camera to the other shoulder.</summary>
    public void SwitchShoulder() => _side = -_side;

    /// <summary>Switches to the next candidate in <see cref="CameraTuning.Candidates"/>.</summary>
    public void CycleTuning()
    {
        int i = System.Array.IndexOf(CameraTuning.Candidates, Tuning);
        Tuning = CameraTuning.Candidates[(i + 1) % CameraTuning.Candidates.Length];
        _swingTarget = 0f;
    }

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
        else if (@event.IsActionPressed(ActionCycleCamera))
        {
            CycleTuning();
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

    /// <summary>Places the camera for this frame.</summary>
    public void UpdateCamera(float dt)
    {
        if (Target is null) return;
        CameraTuning t = Tuning;
        Vector3 target = TargetPosition();
        Vector3 head = target + new Vector3(0f, HeadHeight, 0f);
        PhysicsDirectSpaceState3D space = GetWorld3D().DirectSpaceState;

        // Pivot: X/Z follow exactly (the visual is already interpolated), height is damped.
        float wantedY = target.Y + PivotHeight;
        _pivotY = _initialized ? Mathf.Lerp(_pivotY, wantedY, 1f - Mathf.Exp(-HeightSmoothing * dt)) : wantedY;
        _initialized = true;
        var pivot = new Vector3(target.X, _pivotY, target.Z);
        _offset = Mathf.Lerp(_offset, _side * ShoulderOffset, 1f - Mathf.Exp(-ShoulderSwitchRate * dt));

        // Swing: ease towards the target swing; drop it once the player's own view has been clear for a while.
        if (t.Swing && _swingTarget != 0f)
        {
            Arm original = MakeArm(space, pivot, _yaw, head, t);
            _clearTime = original.Visible ? _clearTime + dt : 0f;
            if (_clearTime >= t.SwingReturnDelay) _swingTarget = 0f;
        }
        if (!t.Swing) _swingTarget = 0f;
        _swing = Mathf.Lerp(_swing, _swingTarget, t.SwingTime <= 0f ? 1f : 1f - Mathf.Exp(-dt / t.SwingTime));

        Arm arm = MakeArm(space, pivot, _yaw + _swing, head, t);
        float desired = arm.Desired;

        // Occlusion, after the grace time.
        _hiddenTime = arm.Visible ? 0f : _hiddenTime + dt;
        if (!arm.Visible && _hiddenTime >= t.OcclusionGrace)
        {
            bool swung = t.Swing && TrySwing(space, pivot, head, t);
            if (!swung)
            {
                float l = desired;
                while (l - SearchStep >= arm.MinLength && !CanSee(space, arm.Shoulder + arm.Back * l, head)) l -= SearchStep;
                if (CanSee(space, arm.Shoulder + arm.Back * l, head)) desired = l;
            }
        }

        // Smooth the length: pull in and push out with their own time constants.
        desired = Mathf.Max(desired, arm.MinLength);
        float tau = desired < _length ? t.PullInTime : t.PushOutTime;
        _length = tau <= 0f ? desired : Mathf.Lerp(_length, desired, 1f - Mathf.Exp(-dt / tau));

        // Hard rule: never inside geometry. If the smoothed point is inside something, go behind it when allowed and
        // free there, otherwise in front of the first obstacle.
        if (!IsFree(space, arm.Shoulder + arm.Back * _length))
        {
            // In front of the first obstacle, unless that is too close to the head (minimum distance) or the tuning
            // prefers staying behind: then the first free point behind it, if there is one.
            bool frontTooClose = arm.Sweep < arm.MinLength || (t.StayBehind && arm.Sweep < t.StayBehindGap);
            float behind = frontTooClose ? FirstFreeBeyond(space, arm, _length) : -1f;
            _length = behind > 0f ? behind : Mathf.Min(_length, arm.Sweep);
        }

        // Rig at the pivot with the view rotation, then the camera (its child) at the arm's end.
        GlobalPosition = pivot;
        Rotation = new Vector3(_pitch, _yaw + _swing, 0f);
        Vector3 cameraPosition = arm.Shoulder + arm.Back * _length;
        Camera.GlobalTransform = new Transform3D(GlobalBasis, cameraPosition);
        CurrentDistance = _length;
        HeadDistance = cameraPosition.DistanceTo(head);
        HeadOccluded = !CanSee(space, cameraPosition, head);
    }

    /// <summary>Geometry of the arm for a given yaw: shoulder point, direction, free length and preferred length.</summary>
    private readonly record struct Arm(Vector3 Shoulder, Vector3 Back, float Sweep, float Desired, float MinLength, bool Visible);

    private Arm MakeArm(PhysicsDirectSpaceState3D space, Vector3 pivot, float yaw, Vector3 head, CameraTuning t)
    {
        var basis = Basis.FromEuler(new Vector3(_pitch, yaw, 0f));
        Vector3 right = basis.X, back = basis.Z;

        // Shoulder point: towards the chosen side, shortened if a trunk is beside the character.
        float sign = _offset >= 0f ? 1f : -1f;
        float offset = Mathf.Abs(_offset);
        Vector3 shoulder = pivot + right * (sign * offset * SafeFraction(space, pivot, right * (sign * offset)));

        float minLength = Mathf.Max(MinDistance, MinLengthForHeadDistance(shoulder, back, head, t.MinHeadDistance));
        float sweep = Distance * SafeFraction(space, shoulder, back * Distance);
        float desired = sweep;
        // Stay behind: no room in front of the character, but the full-length point is free -> stay there.
        if (t.StayBehind && sweep < Distance - 0.01f && (sweep < t.StayBehindGap || sweep < minLength)
            && IsFree(space, shoulder + back * Distance))
        {
            desired = Distance;
        }
        desired = Mathf.Max(desired, minLength);
        bool visible = CanSee(space, shoulder + back * desired, head);
        return new Arm(shoulder, back, sweep, desired, minLength, visible);
    }

    /// <summary>Looks for the smallest extra yaw (either side) that gives a clear, free view. Sets the swing target.</summary>
    private bool TrySwing(PhysicsDirectSpaceState3D space, Vector3 pivot, Vector3 head, CameraTuning t)
    {
        float preferred = _swingTarget != 0f ? Mathf.Sign(_swingTarget) : 1f;
        for (float degrees = 10f; degrees <= t.SwingMaxDegrees + 0.1f; degrees += 10f)
        {
            for (int side = 0; side < 2; side++)
            {
                float swing = (side == 0 ? preferred : -preferred) * Mathf.DegToRad(degrees);
                Arm a = MakeArm(space, pivot, _yaw + swing, head, t);
                if (a.Visible && IsFree(space, a.Shoulder + a.Back * a.Desired))
                {
                    _swingTarget = swing;
                    _clearTime = 0f;
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Smallest arm length at which the camera is at least <paramref name="minHeadDistance"/> from the head.</summary>
    private static float MinLengthForHeadDistance(Vector3 shoulder, Vector3 back, Vector3 head, float minHeadDistance)
    {
        if (minHeadDistance <= 0f) return 0f;
        Vector3 d = shoulder - head;
        float b = back.Dot(d);
        float disc = b * b - d.LengthSquared() + minHeadDistance * minHeadDistance;
        return disc < 0f ? 0f : Mathf.Max(0f, -b + Mathf.Sqrt(disc));
    }

    /// <summary>First free length beyond <paramref name="from"/> up to the full distance, or -1 if none.</summary>
    private float FirstFreeBeyond(PhysicsDirectSpaceState3D space, Arm arm, float from)
    {
        for (float l = from + 0.1f; l <= Distance + 0.001f; l += 0.1f)
        {
            if (IsFree(space, arm.Shoulder + arm.Back * l)) return l;
        }
        return -1f;
    }

    /// <summary>
    /// Is a sphere of the camera's radius at this point free of geometry, and above the ground? A point under the
    /// terrain touches nothing (the terrain is a surface), so a ray from above must reach it without hitting the
    /// world layer first (found 2026-12-20: "stay behind" put the camera under the terrain).
    /// </summary>
    private bool IsFree(PhysicsDirectSpaceState3D space, Vector3 point)
    {
        _cast.Transform = new Transform3D(Basis.Identity, point);
        _cast.Motion = Vector3.Zero;
        if (space.IntersectShape(_cast, 1).Count > 0) return false;
        _groundRay.From = point + new Vector3(0f, 30f, 0f);
        _groundRay.To = point;
        var hit = space.IntersectRay(_groundRay);
        return hit.Count == 0 || ((Vector3)hit["position"]).Y < point.Y + CameraRadius;
    }

    /// <summary>Fraction (0..1) of a motion the camera sphere can travel from <paramref name="from"/> without touching geometry.</summary>
    private float SafeFraction(PhysicsDirectSpaceState3D space, Vector3 from, Vector3 motion)
    {
        if (motion.LengthSquared() < 1e-6f) return 1f;
        _cast.Transform = new Transform3D(Basis.Identity, from);
        _cast.Motion = motion;
        float[] result = space.CastMotion(_cast);
        _cast.Motion = Vector3.Zero;
        return result.Length == 0 ? 1f : result[0];
    }

    /// <summary>Is the line of sight clear with some margin (a thin swept sphere, not a ray)?</summary>
    private bool CanSee(PhysicsDirectSpaceState3D space, Vector3 from, Vector3 to)
    {
        _sightCast.Transform = new Transform3D(Basis.Identity, from);
        _sightCast.Motion = to - from;
        float[] result = space.CastMotion(_sightCast);
        return result.Length == 0 || result[0] >= 1f;
    }

    // Where the character is drawn this frame (interpolated between physics ticks). Must be read in _Process.
    private Vector3 TargetPosition() => Target!.GetGlobalTransformInterpolated().Origin;
}
