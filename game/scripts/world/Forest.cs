using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.World;

namespace MiasmaGame.WorldView;

/// <summary>
/// Root of Forest.tscn, the Milestone 1 test forest: generates the world data, builds it, and puts the player
/// in the clearing with the shoulder camera.
/// </summary>
public partial class Forest : Node3D
{
    public WorldData World { get; private set; } = null!;
    public MobilityCharacter Player { get; private set; } = null!;
    public ThirdPersonCamera CameraRig { get; private set; } = null!;

    public override void _Ready()
    {
        World = WorldGenerator.Generate(new WorldLayout());
        GetNode<WorldBuilder>("World").Build(World);

        Player = GetNode<MobilityCharacter>("Player");
        CameraRig = GetNode<ThirdPersonCamera>("CameraRig");
        System.Numerics.Vector2 start = World.Layout.ClearingCenter;
        Player.Teleport(new Vector3(start.X, World.Terrain.SampleHeight(start.X, start.Y) + 0.05f, start.Y));
        Player.ReadDeviceInput = true;
        Player.MovementReference = CameraRig;
    }
}
