using System;
using System.Diagnostics;
using Godot;

namespace MiasmaGame.Characters;

public enum MobilityState
{
    Grounded,
    Airborne,
    Climbing,
}

/// <summary>
/// Third-person character body: walking on slopes, jumping, stepping up low steps and climbing ledges.
/// The body's origin is at the feet; the collider is a capsule whose bottom touches the origin.
/// Input comes from <see cref="Command"/> (set by tests or AI every tick) or from the input map when
/// <see cref="ReadDeviceInput"/> is on. One tick: locomotion, step-up, move_and_slide, ledge check.
/// </summary>
public partial class MobilityCharacter : CharacterBody3D
{
    private static readonly StringName ActionMoveLeft = "move_left";
    private static readonly StringName ActionMoveRight = "move_right";
    private static readonly StringName ActionMoveForward = "move_forward";
    private static readonly StringName ActionMoveBack = "move_back";
    private static readonly StringName ActionJump = "jump";
    private static readonly StringName ActionSprint = "sprint";

    /// <summary>The capsule collider. Its radius is read on ready.</summary>
    [ExportGroup("Parts")]
    [Export] public CollisionShape3D? Collider;

    /// <summary>Visual node (mesh, camera pivot) that is offset and eased back after a step, so steps do not jolt the camera.</summary>
    [Export] public Node3D? SmoothedVisual;

    /// <summary>Layers that count as world geometry for the ledge and step rays.</summary>
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask = 1u;

    [ExportGroup("Locomotion")]
    [Export] public float MoveSpeed = 4.5f;
    /// <summary>Speed while <see cref="CharacterCommand.Sprint"/> is held.</summary>
    [Export] public float RunSpeed = 7f;
    [Export] public float GroundAcceleration = 30f;
    [Export] public float GroundDeceleration = 40f;
    [Export] public float AirAcceleration = 10f;
    [Export] public float Gravity = 15f;
    [Export] public float MaxFallSpeed = 30f;

    /// <summary>Apex height of a jump above the take-off point, in metres.</summary>
    [ExportGroup("Jump")]
    [Export] public float JumpHeight = 1.2f;
    /// <summary>Time after leaving a ledge during which a jump is still allowed.</summary>
    [Export] public float CoyoteTime = 0.1f;
    /// <summary>Time a jump press is remembered before landing.</summary>
    [Export] public float JumpBufferTime = 0.1f;

    [ExportGroup("Step Up")]
    [Export] public bool StepUpEnabled = true;
    [Export] public float MaxStepHeight = 0.42f;
    [Export] public float StepMinForward = 0.15f;
    /// <summary>Also snap down steps up to this height when walking down (sets floor_snap_length).</summary>
    [Export] public bool SnapDownSteps = true;
    /// <summary>
    /// Downward speed used to roll over a step edge when walking down. A capsule on a step corner touches it at a
    /// steep angle, so Godot stops calling it floor and floor snap gives up; while there is ground within a step
    /// height below the feet, the character stays grounded and is pushed down at this speed instead of falling.
    /// </summary>
    [Export] public float StepDownSpeed = 6f;
    /// <summary>How fast the visual offset after a step eases back (1/s). Higher is snappier.</summary>
    [Export] public float StepSmoothingRate = 14f;

    /// <summary>Ledges are only climbed after a jump (design decision 2026-12-20): walking into one never climbs.</summary>
    [ExportGroup("Ledge Climb")]
    [Export] public bool LedgeClimbEnabled = true;
    [Export] public float MinLedgeHeight = 0.6f;
    /// <summary>Highest ledge that can be grabbed, measured from the floor the jump started on.</summary>
    [Export] public float MaxLedgeHeight = 1.9f;
    /// <summary>Largest angle between the move direction and the wall's inward normal that still climbs.</summary>
    [Export] public float MaxClimbApproachDegrees = 50f;
    [Export] public float ClimbDuration = 0.5f;
    [Export] public float ClimbUpFraction = 0.6f;

    /// <summary>How fast the visual turns to face the movement direction (1/s). Higher is snappier.</summary>
    [ExportGroup("Facing")]
    [Export] public float TurnRate = 12f;

    [ExportGroup("Input")]
    [Export] public bool ReadDeviceInput;
    /// <summary>Movement is relative to this node's facing (usually the camera). World axes if null.</summary>
    [Export] public Node3D? MovementReference;

    /// <summary>Counts bytes allocated by the tick (costly; tests only).</summary>
    [ExportGroup("Diagnostics")]
    [Export] public bool MeasureAllocations;

    /// <summary>Command for the next tick. Its jump press is consumed by the tick.</summary>
    public CharacterCommand Command;

    public MobilityState State { get; private set; } = MobilityState.Airborne;
    public int StepUpCount { get; private set; }
    public int ClimbCount { get; private set; }
    public float LastFloorY { get; private set; }
    public float VisualOffset => _visualOffset;

    /// <summary>Yaw (radians) the visual is turning towards; 0 faces -Z (Godot's forward).</summary>
    public float TargetYaw => _targetYaw;

    /// <summary>Yaw (radians) the visual has now.</summary>
    public float ShownYaw => _yaw;

    /// <summary>The ledge being climbed (for the visible body).</summary>
    public LedgeClimber Ledge => _ledge;

    /// <summary>Horizontal direction the visual currently faces.</summary>
    public Vector3 FacingDirection => new(-Mathf.Sin(_yaw), 0f, -Mathf.Cos(_yaw));

    // Cost of the tick (includes move_and_slide), for profiling.
    public long TickCount { get; private set; }
    public double LastTickMicroseconds { get; private set; }
    public double MaxTickMicroseconds { get; private set; }
    public double TotalTickMicroseconds { get; private set; }
    public long AllocatedBytes { get; private set; }

    /// <summary>Raised after a step up (+rise) or a snapped step down (-drop), in metres.</summary>
    public event Action<float>? Stepped;

    private MotionProbe _probe = null!;
    private StepUpSolver _stepUp = null!;
    private LedgeClimber _ledge = null!;
    private float _radius = 0.35f;
    private float _coyote;
    private float _jumpBuffer;
    private bool _jumpedSinceGrounded;
    private float _visualOffset;
    private float _yaw;
    private float _targetYaw;
    private Vector3 _visualBase;
    private bool _grounded;

    public override void _Ready()
    {
        if (Collider?.Shape is CapsuleShape3D capsule) _radius = capsule.Radius;
        else if (Collider?.Shape is CylinderShape3D cylinder) _radius = cylinder.Radius;
        if (SmoothedVisual is not null)
        {
            _visualBase = SmoothedVisual.Position;
            // The visual's local transform changes every rendered frame in _Process (step smoothing, facing).
            // Godot's physics interpolation must not interpolate that local transform (left on, the visual advanced
            // in uneven steps: jitter, measured 2026-12-20). With "Off" the visual still inherits the body's
            // interpolated movement; only its own local transform is taken as is (Godot 4.8 docs).
            SmoothedVisual.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        }
        if (SnapDownSteps) FloorSnapLength = Mathf.Max(FloorSnapLength, MaxStepHeight + 0.05f);

        _probe = new MotionProbe(this, WorldMask);
        _stepUp = new StepUpSolver(_probe);
        _ledge = new LedgeClimber(_probe);
        ApplySettings();
        LastFloorY = GlobalPosition.Y;
    }

    /// <summary>Copies the exported values into the helpers. Call after changing them at runtime.</summary>
    public void ApplySettings()
    {
        _stepUp.MaxStepHeight = MaxStepHeight;
        _stepUp.FloorMaxAngle = FloorMaxAngle;
        // Move far enough onto the step that the capsule's round bottom rests on a walkable contact.
        _stepUp.MinForward = Mathf.Max(StepMinForward, _radius * (1f - Mathf.Sin(FloorMaxAngle)) + 0.03f);
        _ledge.MinLedgeHeight = MinLedgeHeight;
        _ledge.MaxLedgeHeight = MaxLedgeHeight;
        _ledge.FloorMaxAngle = FloorMaxAngle;
        _ledge.StandInset = _radius + 0.1f;
        _ledge.Duration = ClimbDuration;
        _ledge.UpFraction = ClimbUpFraction;
    }

    /// <summary>Places the body (tests, respawn) and clears motion state.</summary>
    public void Teleport(Vector3 feetPosition)
    {
        GlobalPosition = feetPosition;
        Velocity = Vector3.Zero;
        LastFloorY = feetPosition.Y;
        _visualOffset = 0f;
        _jumpedSinceGrounded = false;
        _grounded = false;
        State = MobilityState.Airborne;
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        long allocBefore = MeasureAllocations ? GC.GetAllocatedBytesForCurrentThread() : 0;
        long start = Stopwatch.GetTimestamp();

        if (ReadDeviceInput) ReadInput();
        Tick((float)delta);
        Command.JumpPressed = false;

        double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        LastTickMicroseconds = us;
        TotalTickMicroseconds += us;
        if (us > MaxTickMicroseconds) MaxTickMicroseconds = us;
        TickCount++;
        if (MeasureAllocations) AllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - allocBefore;
    }

    public override void _Process(double delta)
    {
        if (SmoothedVisual is null) return;
        if (_visualOffset != 0f)
        {
            _visualOffset *= Mathf.Exp(-StepSmoothingRate * (float)delta);
            if (Mathf.Abs(_visualOffset) < 0.001f) _visualOffset = 0f;
        }
        // Turn the visual (not the body) towards the target yaw along the shortest arc.
        float weight = 1f - Mathf.Exp(-TurnRate * (float)delta);
        _yaw = Mathf.Wrap(Mathf.LerpAngle(_yaw, _targetYaw, weight), -Mathf.Pi, Mathf.Pi);

        // Local transform only: the body's interpolated movement is inherited.
        SmoothedVisual.Transform = new Transform3D(new Basis(Vector3.Up, _yaw), _visualBase + new Vector3(0f, _visualOffset, 0f));
    }

    /// <summary>Makes the visual turn towards a horizontal direction.</summary>
    private void FaceTowards(Vector3 direction)
    {
        if (direction.X * direction.X + direction.Z * direction.Z < 1e-6f) return;
        _targetYaw = Mathf.Atan2(-direction.X, -direction.Z);
    }

    /// <summary>Resets the profiling counters.</summary>
    public void ResetStats()
    {
        TickCount = 0;
        TotalTickMicroseconds = 0;
        MaxTickMicroseconds = 0;
        AllocatedBytes = 0;
    }

    private void Tick(float dt)
    {
        if (State == MobilityState.Climbing)
        {
            TickClimb(dt);
            return;
        }

        bool onFloor = _grounded; // logical: on the floor, or rolling down over a step edge
        bool physicallyOnFloor = IsOnFloor();
        if (onFloor)
        {
            _coyote = CoyoteTime;
        }
        else
        {
            _coyote -= dt;
        }
        _jumpBuffer = Command.JumpPressed ? JumpBufferTime : _jumpBuffer - dt;

        Vector3 move = new(Command.Move.X, 0f, Command.Move.Z);
        float moveAmount = Mathf.Min(move.Length(), 1f);
        Vector3 moveDir = moveAmount > 1e-3f ? move.Normalized() : Vector3.Zero;
        Vector3 desired = moveDir * ((Command.Sprint ? RunSpeed : MoveSpeed) * moveAmount);
        FaceTowards(moveDir == Vector3.Zero ? Command.Look : moveDir);

        Vector3 velocity = Velocity;
        Vector3 horizontal = new(velocity.X, 0f, velocity.Z);
        float accel = onFloor ? (moveAmount > 1e-3f ? GroundAcceleration : GroundDeceleration) : AirAcceleration;
        horizontal = horizontal.MoveToward(desired, accel * dt);

        float vertical = velocity.Y;
        bool jumped = false;
        if (_jumpBuffer > 0f && _coyote > 0f)
        {
            // Half a tick of gravity up front makes the discrete apex match JumpHeight (instead of overshooting ~v*dt/2).
            vertical = Mathf.Sqrt(2f * Gravity * JumpHeight) - 0.5f * Gravity * dt;
            _jumpBuffer = 0f;
            _coyote = 0f;
            jumped = true;
            _jumpedSinceGrounded = true;
        }
        else if (!onFloor)
        {
            vertical = Mathf.Max(vertical - Gravity * dt, -MaxFallSpeed);
        }
        else if (!physicallyOnFloor)
        {
            vertical = -StepDownSpeed;
        }

        // Step up before moving, only from the ground and never while jumping or falling.
        float stepForward = 0f;
        if (StepUpEnabled && physicallyOnFloor && !jumped && moveAmount > 1e-3f)
        {
            float distance = Mathf.Max(horizontal.Length(), desired.Length()) * dt;
            if (_stepUp.TryStep(GlobalTransform, moveDir, distance))
            {
                GlobalPosition = _stepUp.ResultPosition;
                stepForward = _stepUp.ResultForward;
                NotifyStep(_stepUp.ResultRise);
                StepUpCount++;
            }
        }

        // The step already covered part of this tick's distance: move only the rest, keep the speed.
        float speed = horizontal.Length();
        float fraction = stepForward > 0f && speed > 1e-4f ? Mathf.Clamp(1f - stepForward / (speed * dt), 0f, 1f) : 1f;
        float yBefore = GlobalPosition.Y;
        Velocity = new Vector3(horizontal.X * fraction, vertical, horizontal.Z * fraction);
        MoveAndSlide();
        if (fraction < 1f)
        {
            Vector3 v = Velocity;
            Velocity = fraction > 1e-4f ? new Vector3(v.X / fraction, v.Y, v.Z / fraction) : new Vector3(horizontal.X, v.Y, horizontal.Z);
        }

        bool nowOnFloor = IsOnFloor();
        // A snapped step down: ease the visual too.
        float drop = yBefore - GlobalPosition.Y;
        if (onFloor && nowOnFloor && !jumped && drop > 0.06f + speed * dt * Mathf.Tan(FloorMaxAngle)) NotifyStep(-drop);

        _grounded = nowOnFloor || (onFloor && !jumped && Velocity.Y <= 0f && GroundWithinStepBelow());
        if (_grounded && !nowOnFloor)
        {
            // Rolling over a step edge: push down now (sliding along the corner) instead of hovering for a tick.
            Vector3 keep = Velocity;
            Velocity = new Vector3(0f, -StepDownSpeed, 0f);
            MoveAndSlide();
            Velocity = new Vector3(keep.X, IsOnFloor() ? 0f : -StepDownSpeed, keep.Z);
            nowOnFloor = IsOnFloor();
        }
        State = _grounded ? MobilityState.Grounded : MobilityState.Airborne;
        if (nowOnFloor) LastFloorY = GlobalPosition.Y;
        if (nowOnFloor && !jumped) _jumpedSinceGrounded = false;

        TryLedgeClimb(moveDir, nowOnFloor);
    }

    /// <summary>Walkable ground under the body's centre no deeper than a step?</summary>
    private bool GroundWithinStepBelow()
    {
        Vector3 feet = GlobalPosition;
        return _probe.Ray(feet + new Vector3(0f, 0.1f, 0f), feet - new Vector3(0f, MaxStepHeight + 0.05f, 0f), out _, out Vector3 normal)
            && normal.AngleTo(Vector3.Up) <= FloorMaxAngle;
    }

    /// <summary>Grabs a ledge only while in the air after a jump, moving into the wall.</summary>
    private void TryLedgeClimb(Vector3 moveDir, bool onFloor)
    {
        if (!LedgeClimbEnabled || onFloor || !_jumpedSinceGrounded || moveDir == Vector3.Zero || !IsOnWall()) return;

        Vector3 wallNormal = GetWallNormal();
        Vector3 inward = new(-wallNormal.X, 0f, -wallNormal.Z);
        if (inward.LengthSquared() < 0.25f || moveDir.Dot(inward.Normalized()) < Mathf.Cos(Mathf.DegToRad(MaxClimbApproachDegrees))) return;
        if (!_ledge.TryFind(GlobalTransform, wallNormal, _radius, LastFloorY)) return;

        _ledge.Begin();
        State = MobilityState.Climbing;
        Velocity = Vector3.Zero;
        FaceTowards(inward);
        ClimbCount++;
    }

    private void TickClimb(float dt)
    {
        GlobalPosition = _ledge.Advance(dt);
        if (_ledge.IsClimbing) return;

        // Finished: settle on the ledge top so the floor state is fresh on the next tick.
        Velocity = new Vector3(0f, -1f, 0f);
        MoveAndSlide();
        Velocity = Vector3.Zero;
        _grounded = IsOnFloor();
        State = _grounded ? MobilityState.Grounded : MobilityState.Airborne;
        LastFloorY = GlobalPosition.Y;
        _coyote = CoyoteTime;
        _jumpedSinceGrounded = false;
    }

    private void NotifyStep(float rise)
    {
        _visualOffset = Mathf.Clamp(_visualOffset - rise, -0.6f, 0.6f);
        Stepped?.Invoke(rise);
    }

    private void ReadInput()
    {
        Vector2 input = Input.GetVector(ActionMoveLeft, ActionMoveRight, ActionMoveForward, ActionMoveBack);
        Vector3 forward = Vector3.Forward;
        Vector3 right = Vector3.Right;
        if (MovementReference is not null)
        {
            Basis basis = MovementReference.GlobalBasis;
            forward = new Vector3(-basis.Z.X, 0f, -basis.Z.Z).Normalized();
            right = new Vector3(basis.X.X, 0f, basis.X.Z).Normalized();
        }
        Command.Move = right * input.X - forward * input.Y;
        if (Input.IsActionJustPressed(ActionJump)) Command.JumpPressed = true;
        Command.Sprint = Input.IsActionPressed(ActionSprint);
    }
}
