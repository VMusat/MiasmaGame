using Godot;

namespace MobilitySpike.Demo;

/// <summary>Minimal over-the-shoulder camera for trying the spike by hand: mouse to look, Esc frees the mouse.</summary>
public partial class FollowCamera : Node3D
{
    [Export] public Node3D? Target;
    [Export] public float Height = 1.5f;
    [Export] public float Distance = 4f;
    [Export] public float MouseSensitivity = 0.003f;

    private SpringArm3D _arm = null!;
    private float _yaw = Mathf.Pi;
    private float _pitch = -0.3f;

    public Camera3D Camera { get; private set; } = null!;

    public override void _Ready()
    {
        TopLevel = true;
        _arm = new SpringArm3D { SpringLength = Distance, Shape = new SphereShape3D { Radius = 0.2f }, CollisionMask = 1u };
        AddChild(_arm);
        Camera = new Camera3D { Current = true, Position = new Vector3(0.5f, 0f, 0f) };
        _arm.AddChild(Camera);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _yaw -= motion.Relative.X * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * MouseSensitivity, -1.3f, 0.6f);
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
        GlobalPosition = Target.GlobalPosition + new Vector3(0f, Height, 0f);
        Rotation = new Vector3(_pitch, _yaw, 0f);
    }
}
