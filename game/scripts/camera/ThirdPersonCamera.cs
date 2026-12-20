using Godot;
using MiasmaGame.WorldView;

namespace MiasmaGame.CameraRig;

/// <summary>
/// Over-the-shoulder camera: the mouse turns it, a SpringArm3D pulls it in so it never goes through terrain or
/// trunks. Milestone 1 step 3 version (from the mobility spike); shoulder switching and occlusion handling come in step 5.
/// </summary>
public partial class ThirdPersonCamera : Node3D
{
    /// <summary>The node to follow: the character's smoothed visual, not its physics body.</summary>
    [Export] public Node3D? Target;
    /// <summary>The body to exclude from the arm's collision.</summary>
    [Export] public CollisionObject3D? TargetBody;
    [Export] public float PivotHeight = 1.55f;
    [Export] public float Distance = 4f;
    [Export] public float ShoulderOffset = 0.6f;
    [Export] public float MouseSensitivity = 0.003f;
    [Export] public float MinPitchDegrees = -70f;
    [Export] public float MaxPitchDegrees = 35f;

    private SpringArm3D _arm = null!;
    private float _yaw = Mathf.Pi;
    private float _pitch = -0.3f;

    public Camera3D Camera { get; private set; } = null!;

    /// <summary>Horizontal yaw of the camera in radians (0 looks towards -Z).</summary>
    public float Yaw { get => _yaw; set => _yaw = value; }

    public override void _Ready()
    {
        TopLevel = true;
        _arm = new SpringArm3D
        {
            Name = "Arm",
            SpringLength = Distance,
            Shape = new SphereShape3D { Radius = 0.2f },
            CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees,
            Position = new Vector3(ShoulderOffset, 0f, 0f),
        };
        AddChild(_arm);
        if (TargetBody is not null) _arm.AddExcludedObject(TargetBody.GetRid());
        Camera = new Camera3D { Name = "Camera", Current = true };
        _arm.AddChild(Camera);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _yaw -= motion.Relative.X * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * MouseSensitivity,
                Mathf.DegToRad(MinPitchDegrees), Mathf.DegToRad(MaxPitchDegrees));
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

    public override void _Process(double delta)
    {
        if (Target is null) return;
        GlobalPosition = Target.GlobalPosition + new Vector3(0f, PivotHeight, 0f);
        Rotation = new Vector3(_pitch, _yaw, 0f);
    }
}
