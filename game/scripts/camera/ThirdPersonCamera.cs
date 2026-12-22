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

    [ExportGroup("Zoom")]
    /// <summary>Closest arm length the mouse wheel can zoom in to (m).</summary>
    [Export] public float ZoomMinDistance = 1.4f;
    /// <summary>Farthest zoom out, as a multiple of <see cref="Distance"/> (Valentin: at most 30 % more).</summary>
    [Export] public float ZoomOutFactor = 1.3f;
    /// <summary>Change of the arm length per wheel notch, as a fraction.</summary>
    [Export] public float ZoomStep = 0.1f;
    /// <summary>Time constant (s) of the zoom easing.</summary>
    [Export] public float ZoomTime = 0.12f;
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
    private float _zoom = -1f;         // wanted arm length set by the wheel (eased), -1 until ready
    private float _zoomTarget;
    private float _hiddenTime;
    private float _swing;              // current extra yaw (radians) from the swing strategy
    private float _swingTarget;
    private float _clearTime;          // how long the original (unswung) view has been clear
    private float _lookIdle = 1000f;   // seconds since the player last turned the camera
    private float _outTime;            // how long the wanted length has been longer than the current one
    private Vector3 _lastNominal;      // last frame's wanted camera point
    private Vector3 _camera;           // last frame's camera position
    private bool _hasCamera;
    private float _stuckTime;          // how long the camera has been falling behind the wanted point
    private float _lastHeld;           // last frame's distance between the camera and the wanted point
    private float _pivotY;
    private bool _initialized;
    private Godot.Collections.Array<Rid> _exclude = new();
    private readonly SphereShape3D _sphere = new();
    private readonly PhysicsShapeQueryParameters3D _cast = new();
    // Nodes and not queries of the space: a query answers with a new dictionary or array every time, and at several per
    // frame .NET's collector had to stop the game to go through them (risk G19).
    private ShapeCast3D _touch = null!;
    private RayCast3D _groundRay = null!;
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

    /// <summary>How the camera was placed last frame: free, slide (held by something it slides along), jump (out of
    /// geometry along the arm).</summary>
    public string Placement { get; private set; } = "free";

    /// <summary>How far the camera is from where it wants to be (m): held back by something it slides along.</summary>
    public float Slide { get; private set; }

    /// <summary>True while the player is turning the camera (or did so less than the tuning's LookRespectTime ago).</summary>
    public bool PlayerLooking => _lookIdle < Tuning.LookRespectTime;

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
        _zoom = _zoomTarget = Distance;
        _sphere.Radius = CameraRadius;
        _cast.Shape = _sphere;
        _cast.CollisionMask = CameraMask;
        _sightSphere.Radius = SightMargin;
        _sightCast.Shape = _sightSphere;
        _sightCast.CollisionMask = CameraMask;
        if (TargetBody is not null) _exclude = new Godot.Collections.Array<Rid> { TargetBody.GetRid() };
        _cast.Exclude = _exclude;
        _sightCast.Exclude = _exclude;
        _touch = new ShapeCast3D
        {
            Name = "Touch", Shape = _sphere, CollisionMask = CameraMask, MaxResults = 1, TargetPosition = Vector3.Zero,
            TopLevel = true, Enabled = false, ExcludeParent = false, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
        };
        if (TargetBody is not null) _touch.AddException(TargetBody);
        AddChild(_touch, false, InternalMode.Front);
        _groundRay = new RayCast3D
        {
            Name = "GroundRay", CollisionMask = PhysicsLayers.World, TargetPosition = new Vector3(0f, -GroundRayHeight, 0f),
            TopLevel = true, Enabled = false, ExcludeParent = false, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
        };
        AddChild(_groundRay, false, InternalMode.Front);

        Camera = new Camera3D { Name = "Camera", Current = true };
        AddChild(Camera);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    /// <summary>
    /// The player turns the camera (radians). With a tuning that respects the mouse, any swing the camera added is
    /// given to the player's yaw first, so the view does not move back: the camera never fights the mouse.
    /// </summary>
    public void Look(float yawDelta, float pitchDelta)
    {
        if (Tuning.LookRespectTime > 0f)
        {
            _yaw += _swing;
            _swing = 0f;
            _swingTarget = 0f;
        }
        _yaw += yawDelta;
        Pitch = _pitch + pitchDelta;
        _lookIdle = 0f;
    }

    /// <summary>Arm length the camera wants without obstacles: <see cref="Distance"/> changed by the wheel zoom.</summary>
    public float ZoomDistance => _zoom < 0f ? Distance : _zoom;

    /// <summary>Zooms by wheel notches: positive zooms in, negative out, between <see cref="ZoomMinDistance"/> and
    /// <see cref="Distance"/> × <see cref="ZoomOutFactor"/>. Obstacles are handled as for any arm length.</summary>
    public void ZoomBy(float notches)
    {
        if (_zoom < 0f) _zoom = _zoomTarget = Distance;
        _zoomTarget = Mathf.Clamp(_zoomTarget * Mathf.Pow(1f - ZoomStep, notches), ZoomMinDistance, Distance * ZoomOutFactor);
    }

    /// <summary>
    /// Turns the camera a little without counting as the player's mouse (concentration drifts it towards the stroke
    /// being drawn): no swing hand-over, and the look-respect timer is not reset.
    /// </summary>
    public void Drift(float yawDelta, float pitchDelta)
    {
        _yaw += yawDelta;
        Pitch = _pitch + pitchDelta;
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
            Look(-motion.Relative.X * MouseSensitivity, -motion.Relative.Y * MouseSensitivity);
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
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            float notches = wheel.Factor > 0f ? wheel.Factor : 1f;
            ZoomBy(wheel.ButtonIndex == MouseButton.WheelUp ? notches : -notches);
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
        var pivot = new Vector3(target.X, _pivotY, target.Z);
        if (!_initialized) _lastNominal = pivot;
        _initialized = true;
        _offset = Mathf.Lerp(_offset, _side * ShoulderOffset, 1f - Mathf.Exp(-ShoulderSwitchRate * dt));

        _lookIdle += dt;
        bool looking = PlayerLooking;

        // Zoom: ease towards the wheel's length and scale the current length with it, so zooming responds at once
        // (the occlusion smoothing and its push-out delay do not apply to it).
        if (_zoom < 0f) _zoom = _zoomTarget = Distance;
        float previousZoom = _zoom;
        _zoom = Mathf.Lerp(_zoom, _zoomTarget, ZoomTime <= 0f ? 1f : 1f - Mathf.Exp(-dt / ZoomTime));
        _length *= _zoom / previousZoom;

        // Swing: ease towards the target swing; drop it once the player's own view has been clear for a while.
        if (t.Swing && _swingTarget != 0f && !looking)
        {
            Arm original = MakeArm(space, pivot, _yaw, head, t);
            _clearTime = original.Visible ? _clearTime + dt : 0f;
            if (_clearTime >= t.SwingReturnDelay) _swingTarget = 0f;
        }
        if (!t.Swing || looking) _swingTarget = 0f;
        _swing = Mathf.Lerp(_swing, _swingTarget, t.SwingTime <= 0f ? 1f : 1f - Mathf.Exp(-dt / t.SwingTime));

        Arm arm = MakeArm(space, pivot, _yaw + _swing, head, t);
        float desired = arm.Desired;

        // Occlusion, after the grace time. Not while the player turns the camera: being hidden for a moment is fine then
        // (the silhouette shows the character), pulling in or swinging would fight the mouse.
        // Hidden time only counts when the player is not turning the camera, or it builds up and the camera lunges in
        // as soon as the mouse stops (Valentin's video, 2026-12-20).
        _hiddenTime = arm.Visible || (looking && t.LookRespectTime > 0f) ? 0f : _hiddenTime + dt;
        if (!arm.Visible && _hiddenTime >= t.OcclusionGrace && !looking)
        {
            bool swung = t.Swing && TrySwing(space, pivot, head, t);
            if (!swung)
            {
                float l = desired;
                while (l - SearchStep >= arm.MinLength && !CanSee(space, arm.Shoulder + arm.Back * l, head)) l -= SearchStep;
                if (CanSee(space, arm.Shoulder + arm.Back * l, head)) desired = l;
            }
        }

        // Smooth the length: pull in and push out with their own time constants; moving out waits a little, so trunks
        // passing quickly leave the camera at an intermediate distance; and the speed is limited.
        desired = Mathf.Max(desired, arm.MinLength);
        // Behind a trunk (it is between the shoulder and the camera): hold there rather than creep into it and jump,
        // unless the character has been hidden too long.
        if (t.BehindPreference > 0f && arm.Sweep < arm.Full - 0.01f && arm.Sweep < _length - 0.05f && desired < _length && !HiddenTooLong(t)) desired = _length;
        _outTime = desired > _length + 0.01f ? _outTime + dt : 0f;
        if (desired > _length && _outTime < t.PushOutDelay) desired = _length;
        float tau = desired < _length ? t.PullInTime : t.PushOutTime;
        float smoothed = tau <= 0f ? desired : Mathf.Lerp(_length, desired, 1f - Mathf.Exp(-dt / tau));
        if (t.MaxSpeed > 0f) smoothed = Mathf.Clamp(smoothed, _length - t.MaxSpeed * dt, _length + t.MaxSpeed * dt);
        _length = smoothed;

        // Hard rule: never inside geometry.
        Vector3 nominal = arm.Shoulder + arm.Back * _length;
        Vector3 cameraPosition;
        if (t.SlideFollow)
        {
            cameraPosition = SlideFollow(space, nominal, arm, head, t, dt);
        }
        else if (IsFree(nominal))
        {
            cameraPosition = nominal;
            Placement = "free";
        }
        else
        {
            _length = OutOfGeometry(space, arm, t);
            nominal = cameraPosition = arm.Shoulder + arm.Back * _length;
            Placement = "jump";
        }
        Slide = cameraPosition.DistanceTo(nominal);
        _lastNominal = nominal;
        _camera = cameraPosition;
        _hasCamera = true;

        // Rig at the pivot with the view rotation, then the camera (its child) at the arm's end.
        GlobalPosition = pivot;
        Rotation = new Vector3(_pitch, _yaw + _swing, 0f);
        Camera.GlobalTransform = new Transform3D(GlobalBasis, cameraPosition);
        CurrentDistance = _length;
        HeadDistance = cameraPosition.DistanceTo(head);
        HeadOccluded = !CanSee(space, cameraPosition, head);
    }

    /// <summary>Geometry of the arm for a given yaw: shoulder point, direction, free length and preferred length.</summary>
    private readonly record struct Arm(Vector3 Shoulder, Vector3 Back, float Full, float Sweep, float Desired, float MinLength, bool Visible);

    private Arm MakeArm(PhysicsDirectSpaceState3D space, Vector3 pivot, float yaw, Vector3 head, CameraTuning t)
    {
        var basis = Basis.FromEuler(new Vector3(_pitch, yaw, 0f));
        Vector3 right = basis.X, back = basis.Z;

        Vector3 shoulder;
        float full;
        if (t.ArmFromPivot)
        {
            // One straight arm from the pivot to the over-the-shoulder point: the side offset shrinks with the length
            // by itself, and nothing beside the character changes it (the separate sideways check jumped by up to the
            // whole offset when passing a trunk: Valentin's video, 2026-12-20).
            Vector3 end = right * _offset + back * ZoomDistance;
            full = end.Length();
            back = end / full;
            shoulder = pivot;
        }
        else
        {
            // Shoulder point: towards the chosen side, shortened if a trunk is beside the character.
            float sign = _offset >= 0f ? 1f : -1f;
            float offset = Mathf.Abs(_offset);
            shoulder = pivot + right * (sign * offset * SafeFraction(space, pivot, right * (sign * offset)));
            full = ZoomDistance;
        }

        float minLength = Mathf.Max(MinDistance, MinLengthForHeadDistance(shoulder, back, head, t.MinHeadDistance));
        float sweep = full * SafeFraction(space, shoulder, back * full);
        float desired = sweep;
        // Stay behind: no room in front of the character, but the full-length point is free -> stay there.
        if (t.StayBehind && sweep < full - 0.01f && (sweep < t.StayBehindGap || sweep < minLength)
            && IsFree(shoulder + back * full))
        {
            desired = full;
        }
        desired = Mathf.Max(desired, minLength);
        bool visible = CanSee(space, shoulder + back * desired, head);
        return new Arm(shoulder, back, full, sweep, desired, minLength, visible);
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
                if (a.Visible && IsFree(a.Shoulder + a.Back * a.Desired))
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

    /// <summary>
    /// Arm length for a camera point that is inside geometry: in front of the first obstacle, or the first free point
    /// behind it. Which one depends on the tuning (see <see cref="CameraTuning.BehindPreference"/>).
    /// </summary>
    private float OutOfGeometry(PhysicsDirectSpaceState3D space, Arm arm, CameraTuning t)
    {
        float front = Mathf.Min(_length, arm.Sweep);
        bool frontTooClose = arm.Sweep < arm.MinLength || (t.StayBehind && arm.Sweep < t.StayBehindGap);
        if (t.BehindPreference <= 0f)
        {
            // First rule: behind only when there is no room in front.
            float onlyBehind = frontTooClose ? FirstFreeBeyond(space, arm, _length, arm.Full) : -1f;
            return onlyBehind > 0f ? onlyBehind : front;
        }
        // Prefer the smaller jump, weighted towards behind (a far camera changes the view less than a near one), but
        // do not stay hidden behind a trunk for long.
        if (HiddenTooLong(t) && !frontTooClose) return front;
        float behind = t.StayBehind ? FirstFreeBeyond(space, arm, _length, arm.Full + t.BehindExtra) : -1f;
        if (behind > 0f && (frontTooClose || behind - _length <= t.BehindPreference * (_length - front))) return behind;
        return front;
    }

    private bool HiddenTooLong(CameraTuning t) => _hiddenTime > t.OcclusionGrace + t.BehindHoldTime && !PlayerLooking;

    /// <summary>
    /// Moves the camera from where it was towards the wanted point, sliding along whatever it touches (trunks, logs,
    /// rocks, the ground), like a character controller. It never teleports, so it cannot jerk: in one frame it moves
    /// at most as far as the wanted point moved plus <see cref="CameraTuning.CatchUpSpeed"/>. Going round a trunk is
    /// the slide along its surface. If it falls behind (see below) it cuts in front of the obstacle; if it starts
    /// inside something it jumps along the arm as before.
    /// </summary>
    private Vector3 SlideFollow(PhysicsDirectSpaceState3D space, Vector3 nominal, Arm arm, Vector3 head, CameraTuning t, float dt)
    {
        if (!_hasCamera || !IsFree(_camera)) return Jump(space, arm, t, ref nominal);

        float targetMoved = _lastNominal.DistanceTo(nominal);
        Vector3 step = nominal - _camera;
        float maxStep = targetMoved + t.CatchUpSpeed * dt;
        if (step.Length() > maxStep) step = step.Normalized() * maxStep;
        Vector3 position = SlideMove(space, _camera, step);

        // Falling behind: held back more and more, with the character hidden (a flat wall met head-on gives nothing to
        // slide along; a round trunk does, so there the hold stops growing). Then cut to the free point of the arm,
        // in front of the obstacle, at once rather than after seconds (Valentin's video, 2026-12-20). Counts also while
        // the mouse moves.
        float held = position.DistanceTo(nominal);
        // A wall stops it nearly dead; going round a trunk it keeps moving (sliding), and must not be cut.
        bool blocked = position.DistanceTo(_camera) < 0.3f * targetMoved;
        bool fallingBehind = held > t.StuckDistance && held > _lastHeld + 0.001f && blocked && !CanSee(space, position, head);
        _stuckTime = fallingBehind ? _stuckTime + dt : Mathf.Max(0f, _stuckTime - dt);
        _lastHeld = held;
        if (_stuckTime > t.StuckTime || (t.MinHeadDistance > 0f && position.DistanceTo(head) < 0.5f * t.MinHeadDistance))
        {
            _stuckTime = 0f;
            _lastHeld = 0f;
            return CutInFront(space, arm, t, ref nominal);
        }
        Placement = position.DistanceSquaredTo(nominal) < 1e-4f ? "free" : "slide";
        return position;
    }

    /// <summary>Cut to the free point of the arm in front of whatever is between the camera and the character.</summary>
    private Vector3 CutInFront(PhysicsDirectSpaceState3D space, Arm arm, CameraTuning t, ref Vector3 nominal)
    {
        float l = Mathf.Min(_length, arm.Sweep);
        if (l < arm.MinLength) return Jump(space, arm, t, ref nominal);
        _length = l;
        nominal = arm.Shoulder + arm.Back * l;
        Placement = "cut";
        return nominal;
    }

    private Vector3 Jump(PhysicsDirectSpaceState3D space, Arm arm, CameraTuning t, ref Vector3 nominal)
    {
        if (IsFree(nominal))
        {
            Placement = "jump";
            return nominal;
        }
        _length = OutOfGeometry(space, arm, t);
        nominal = arm.Shoulder + arm.Back * _length;
        Placement = "jump";
        return nominal;
    }

    /// <summary>Moves the camera sphere by <paramref name="motion"/>, sliding along surfaces it hits (up to 4 times).</summary>
    private Vector3 SlideMove(PhysicsDirectSpaceState3D space, Vector3 from, Vector3 motion)
    {
        Vector3 position = from;
        for (int i = 0; i < 4 && motion.LengthSquared() > 1e-8f; i++)
        {
            _cast.Transform = new Transform3D(Basis.Identity, position);
            _cast.Motion = motion;
            float[] result = space.CastMotion(_cast);
            _cast.Motion = Vector3.Zero;
            if (result.Length == 0 || result[0] >= 1f)
            {
                position += motion;
                break;
            }
            position += motion * result[0];
            // The surface touched: its normal at the first unsafe point.
            if (!Touches(position + motion * (result[1] - result[0]))) break;
            Vector3 normal = _touch.GetCollisionNormal(0);
            Vector3 remaining = motion * (1f - result[0]);
            float into = remaining.Dot(normal);
            motion = into < 0f ? remaining - normal * into : remaining;
        }
        return position;
    }

    /// <summary>First free length beyond <paramref name="from"/> up to <paramref name="max"/>, or -1 if none.</summary>
    private float FirstFreeBeyond(PhysicsDirectSpaceState3D space, Arm arm, float from, float max)
    {
        for (float l = from + 0.1f; l <= max + 0.001f; l += 0.1f)
        {
            if (IsFree(arm.Shoulder + arm.Back * l)) return l;
        }
        return -1f;
    }

    /// <summary>
    /// Is a sphere of the camera's radius at this point free of geometry, and above the ground? A point under the
    /// terrain touches nothing (the terrain is a surface), so a ray from above must reach it without hitting the
    /// world layer first (found 2026-12-20: "stay behind" put the camera under the terrain).
    /// </summary>
    private bool IsFree(Vector3 point)
    {
        if (Touches(point)) return false;
        _groundRay.GlobalPosition = point + new Vector3(0f, GroundRayHeight, 0f);
        _groundRay.ForceRaycastUpdate();
        return !_groundRay.IsColliding() || _groundRay.GetCollisionPoint().Y < point.Y + CameraRadius;
    }

    private const float GroundRayHeight = 30f;

    /// <summary>Does the camera's sphere touch geometry at this point?</summary>
    private bool Touches(Vector3 point)
    {
        _touch.GlobalPosition = point;
        _touch.ForceShapecastUpdate();
        return _touch.IsColliding();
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
