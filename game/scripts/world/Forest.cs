using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Survival;
using MiasmaGame.World;

namespace MiasmaGame.WorldView;

/// <summary>
/// Root of Forest.tscn, the test forest: generates the world data, builds it, starts the miasma on the same data
/// and puts the player in the clearing with the shoulder camera and the companions around.
/// </summary>
public partial class Forest : Node3D
{
    public WorldData World { get; private set; } = null!;
    public MobilityCharacter Player { get; private set; } = null!;
    public ThirdPersonCamera CameraRig { get; private set; } = null!;
    public MiasmaSystem Miasma { get; private set; } = null!;

    /// <summary>
    /// The scene file stays loaded once used. Its settings are C# resources, and Godot 4.8 can crash when the garbage
    /// collector finalises one just as the scene is being freed ("gchandle.is_released()", docs/tech/godot-4.8.md);
    /// kept loaded they are never freed. Loading the level again is also quicker.
    /// </summary>
    private static PackedScene? _keptLoaded;

    public override void _Ready()
    {
        if (SceneFilePath.Length > 0) _keptLoaded ??= GD.Load<PackedScene>(SceneFilePath);
        World = WorldGenerator.Generate(new WorldLayout());
        GetNode<WorldBuilder>("World").Build(World);
        Miasma = GetNode<MiasmaSystem>("Miasma");
        Miasma.Start(World);

        Player = GetNode<MobilityCharacter>("Player");
        CameraRig = GetNode<ThirdPersonCamera>("CameraRig");
        System.Numerics.Vector2 start = World.Layout.ClearingCenter;
        var startPoint = new Vector3(start.X, World.Terrain.SampleHeight(start.X, start.Y) + 0.05f, start.Y);
        Player.Teleport(startPoint);
        Player.ReadDeviceInput = true;
        Player.MovementReference = CameraRig;
        var companions = GetNodeOrNull<CompanionGroup>("Companions");
        companions?.Start(World);
        if (GetNodeOrNull<DissolutionMeter>("Dissolution") is { } dissolution)
        {
            dissolution.RespawnPoint = startPoint;
            if (companions is not null) dissolution.CameBack += companions.ComeBackWithLeader;
        }
    }
}
