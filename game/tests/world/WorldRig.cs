using System;
using System.Threading.Tasks;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.World;
using MiasmaGame.WorldView;

namespace MiasmaGame.Tests.WorldTests;

/// <summary>
/// Test fixture: the real Milestone 1 forest built by <see cref="WorldBuilder"/>, one player and a driver that
/// feeds it scripted commands every physics tick (runs under --fixed-fps 60, see godot.runsettings).
/// </summary>
public sealed class WorldRig : IDisposable
{
    private static readonly Lazy<WorldData> SharedWorld = new(() => WorldGenerator.Generate(new WorldLayout()));

    public static WorldData Data => SharedWorld.Value;

    public Node3D Root { get; }
    public WorldBuilder Builder { get; }
    public MobilityCharacter Character { get; }
    private readonly ScriptedDriver _driver;

    private WorldRig()
    {
        Root = new Node3D { Name = "WorldRig" };
        Builder = new WorldBuilder { Name = "World" };
        Root.AddChild(Builder);
        Builder.Build(Data);
        Character = ResourceLoader.Load<PackedScene>(MobilityRig.CharacterScene).Instantiate<MobilityCharacter>();
        Root.AddChild(Character);
        _driver = new ScriptedDriver { Name = "Driver", Target = Character, ProcessPhysicsPriority = -100 };
        Root.AddChild(_driver);
    }

    public static SceneTree Tree => (SceneTree)Engine.GetMainLoop();

    /// <summary>Builds the forest, adds it to the tree and places the character's feet at <paramref name="feet"/>.</summary>
    public static async Task<WorldRig> Create(Vector3 feet)
    {
        var rig = new WorldRig();
        Tree.Root.AddChild(rig.Root);
        rig.Character.ApplySettings();
        rig.Character.Teleport(feet);
        await rig.Ticks(3, _ => default);
        rig.Character.ResetStats();
        return rig;
    }

    public Task Ticks(int ticks, Func<int, CharacterCommand> script, Action<int>? observe = null)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _driver.Start(ticks, script, observe, done);
        return done.Task;
    }

    public Vector3 Feet => Character.GlobalPosition;

    /// <summary>Adds the game's shoulder camera following the character.</summary>
    public CameraRig.ThirdPersonCamera AddCamera()
    {
        var camera = new CameraRig.ThirdPersonCamera
        {
            Name = "CameraRig",
            Target = Character.GetNode<Node3D>("Visual"),
            TargetBody = Character,
        };
        Root.AddChild(camera);
        return camera;
    }

    /// <summary>World obstacle by name, with positions converted to Godot vectors.</summary>
    public static Obstacle Obstacle(string name) => Data.Obstacle(name);

    public static Vector3 V(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    public void Dispose()
    {
        Root.GetParent()?.RemoveChild(Root);
        Root.QueueFree();
        // Nothing of this forest left for the moment Godot closes (docs/tech/godot-4.8.md, C# resources).
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }
}
