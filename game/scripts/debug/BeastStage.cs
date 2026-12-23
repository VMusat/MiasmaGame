using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.Stalkers;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures, not used in play: the two-headed dog alone, before it has a mind, doing one thing after another
/// (<see cref="SceneSeconds"/> each). BEAST_SCENES="1,3" plays only those.
/// 0 standing beside a person, 1 walking, 2 trotting, 3 galloping, 4 galloping round, 5 crouch, leap and bite, 6 over
/// steps, 7 sniffing.
/// </summary>
public partial class BeastStage : Node3D
{
    public const double SceneSeconds = 3.0;
    private static readonly string[] Names = ["Two heads, two looks", "Walk", "Trot", "Gallop", "Gallop, turning", "Growl, leap, bite", "Over steps", "Sniffing"];

    private readonly Camera3D _camera = new() { Fov = 36f, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
    private readonly Label _label = new() { Position = new Vector2(30f, 24f) };
    private StalkerRig _rig = null!;
    private int[] _play = [0, 1, 2, 3, 4, 5, 6, 7];
    private double _time;
    private int _scene = -1;
    private float _in, _yaw;
    private Vector3 _at, _velocity;

    public override void _Ready()
    {
        _rig = GetNode<StalkerRig>("Dog");
        if (OS.GetEnvironment("BEAST_SCENES") is { Length: > 0 } only) _play = System.Array.ConvertAll(only.Split(','), int.Parse);
        AddChild(_camera);
        _camera.MakeCurrent();
        _label.AddThemeFontSizeOverride("font_size", 26);
        AddChild(_label);
        // Marks on the floor every metre: a paw that slides shows.
        var line = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 0.3f, 0.29f) };
        for (int k = -60; k <= 60; k++)
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.03f, 0.004f, 8f), Material = line }, Position = new Vector3(k, 0.002f, 0f) });
        for (int k = 0; k < 5; k++)
        {
            float high = 0.18f * (k < 3 ? k + 1 : 5 - k);
            var step = new StaticBody3D { Position = new Vector3(-3f + 1.4f * k, high * 0.5f, -20f) };
            step.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.4f, high, 4f) } });
            step.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.4f, high, 4f), Material = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.47f, 0.42f) } } });
            AddChild(step);
        }
        var person = new MeshInstance3D
        {
            Mesh = BodyMesh.Build(new BodyShape(), BodyExtras.Hood), Position = new Vector3(0f, 0f, -1.1f), Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.42f, 0.24f) }, Skeleton = "",
        };
        AddChild(person);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        int scene = _play[(int)(_time / SceneSeconds) % _play.Length];
        _time += delta;
        if (scene != _scene)
        {
            (_scene, _in) = (scene, 0f);
            _yaw = -Mathf.Pi / 2f; // towards +X
            _velocity = Vector3.Zero;
            _at = scene switch { 0 or 7 => Vector3.Zero, 5 => new Vector3(-2f, 0f, 6f), 6 => new Vector3(-5.5f, 0f, -20f), _ => new Vector3(-8f, 0f, 6f) };
            _rig.Animator.Reset();
            _label.Text = Names[scene];
        }
        _in += dt;
        var input = new BeastInput();
        float speed = scene switch { 1 => 1.4f, 2 => 3.5f, 3 or 4 => 8f, 6 => 2.6f, _ => 0f };
        if (scene == 4) _yaw += (_in % 2f < 1f ? 1f : -1f) * 1.7f * dt;
        Vector3 ahead = new(-Mathf.Sin(_yaw), 0f, -Mathf.Cos(_yaw));
        BeastHead left = default, right = default;
        if (scene == 0)
        {
            // One on the person beside it, the other after something that passes.
            left.Gaze = new System.Numerics.Vector3(0.1f, 1.6f, -1.1f);
            right.Gaze = new System.Numerics.Vector3(2.5f - 1.6f * _in, 0.9f, 3.5f);
            right.Growl = _in > 1.8f ? 1f : 0f;
        }
        if (scene == 5)
        {
            var prey = new System.Numerics.Vector3(4.6f, 1.1f, 6f);
            left.Gaze = right.Gaze = prey;
            const float ready = 0.7f, up = ready + 0.55f;
            if (_in is > 0.1f and < ready)
            {
                input.Crouch = 1f;
                left.Growl = right.Growl = 1f;
            }
            input.Airborne = _in is >= ready and < up;
            if (input.Airborne)
            {
                float t = _in - ready;
                _velocity = ahead * 6.2f + Vector3.Up * (3f - 2f * 3f * t / 0.55f);
                _at.Y = Mathf.Max(0f, 3f * t - 3f * t * t / 0.55f);
                left.Bite = Mathf.Clamp((_in - ready - 0.25f) / 0.6f, 0f, 1f);
            }
            else if (_in >= up)
            {
                _at.Y = 0f;
                _velocity = ahead * Mathf.Max(0f, 4f - 9f * (_in - up));
                left.Bite = Mathf.Clamp((_in - ready - 0.25f) / 0.6f, 0f, 1f) % 1f;
                right.Bite = Mathf.Clamp((_in - ready - 0.6f) / 0.6f, 0f, 1f) % 1f;
            }
            _at += (_velocity with { Y = 0f }) * dt;
        }
        else
        {
            _velocity = ahead * speed;
            _at += _velocity * dt;
        }
        if (scene == 7) (left.Sniff, right.Gaze) = (Mathf.SmoothStep(0.2f, 0.8f, _in), null);
        if (scene == 6)
        {
            float target = 0f;
            for (int k = 0; k < 5; k++) if (Mathf.Abs(_at.X - (-3f + 1.4f * k)) < 0.7f) target = 0.18f * (k < 3 ? k + 1 : 5 - k);
            _at.Y = Mathf.Lerp(_at.Y, target, 1f - Mathf.Exp(-9f * dt));
        }
        input.Root = _at.ToNumerics();
        input.Yaw = _yaw;
        input.Velocity = _velocity.ToNumerics();
        (input.Left, input.Right) = (left, right);
        _rig.Input = input;
        Vector3 look = _at with { Y = 0.65f }, from = scene switch
        {
            0 or 7 => new Vector3(4.6f, 1.2f, 2.6f), 4 => new Vector3(3.6f, 3f, 5.4f), 5 => new Vector3(3.2f, 0.8f, 4.8f), _ => new Vector3(3f, 1.1f, 4.2f),
        };
        _camera.LookAtFromPosition(look + from, look);
    }
}
