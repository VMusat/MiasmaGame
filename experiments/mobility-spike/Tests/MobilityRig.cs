using System;
using System.Threading.Tasks;
using Godot;
using MiasmaGame.Characters;
using MobilitySpike.Course;

namespace MobilitySpike.Tests;

/// <summary>
/// Test fixture: an obstacle course, one character from Character.tscn and a driver that feeds it
/// scripted commands on every physics tick (no keyboard). Runs under --fixed-fps 60 so ticks are fixed.
/// </summary>
public sealed class MobilityRig : IDisposable
{
    public const string CharacterScene = "res://Character/Character.tscn";

    public Node3D Root { get; }
    public TestCourse Course { get; }
    public MobilityCharacter Character { get; }
    private readonly ScriptedDriver _driver;
    private readonly SceneTree _tree;

    private MobilityRig(SceneTree tree, Lane lane)
    {
        _tree = tree;
        Root = new Node3D { Name = "MobilityRig" };
        Course = new TestCourse { Name = "Course" };
        Course.Build(lane);
        Root.AddChild(Course);
        Character = ResourceLoader.Load<PackedScene>(CharacterScene).Instantiate<MobilityCharacter>();
        Root.AddChild(Character);
        _driver = new ScriptedDriver { Name = "Driver", Target = Character, ProcessPhysicsPriority = -100 };
        Root.AddChild(_driver);
    }

    /// <summary>Builds one lane at X = 0, adds it to the tree and places the character at <paramref name="feet"/>.</summary>
    public static async Task<MobilityRig> Create(SceneTree tree, Lane lane, Vector3 feet, Action<MobilityCharacter>? configure = null)
    {
        var rig = new MobilityRig(tree, lane);
        tree.Root.AddChild(rig.Root);
        configure?.Invoke(rig.Character);
        rig.Character.ApplySettings();
        rig.Character.Teleport(feet);
        await rig.Ticks(2, _ => default); // let the world register and the body settle
        rig.Character.ResetStats();
        return rig;
    }

    /// <summary>Runs <paramref name="ticks"/> physics ticks. <paramref name="script"/> gives the command for tick i;
    /// <paramref name="observe"/> is called after each tick with its index.</summary>
    public Task Ticks(int ticks, Func<int, CharacterCommand> script, Action<int>? observe = null)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _driver.Start(ticks, script, observe, done);
        return done.Task;
    }

    public static CharacterCommand Walk(Vector3 direction) => new() { Move = direction };
    public static CharacterCommand WalkJump(Vector3 direction) => new() { Move = direction, JumpPressed = true };
    public static readonly Vector3 Forward = new(0f, 0f, 1f);
    public static readonly Vector3 Back = new(0f, 0f, -1f);

    public Vector3 Feet => Character.GlobalPosition;

    public void Dispose()
    {
        Root.GetParent()?.RemoveChild(Root);
        Root.QueueFree();
    }
}

/// <summary>Runs before the character each physics tick (lower priority value) and sets its command.</summary>
public partial class ScriptedDriver : Node
{
    public MobilityCharacter? Target;
    private Func<int, CharacterCommand>? _script;
    private Action<int>? _observe;
    private TaskCompletionSource? _done;
    private int _tick;
    private int _ticks;
    private bool _running;

    public void Start(int ticks, Func<int, CharacterCommand> script, Action<int>? observe, TaskCompletionSource done)
    {
        _script = script;
        _observe = observe;
        _done = done;
        _tick = 0;
        _ticks = ticks;
        _running = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_running || Target is null) return;
        // Observe the result of the previous tick before issuing the next command.
        if (_tick > 0) _observe?.Invoke(_tick - 1);
        if (_tick >= _ticks)
        {
            _running = false;
            Target.Command = default;
            _done?.TrySetResult();
            return;
        }
        Target.Command = _script!(_tick);
        _tick++;
    }
}
