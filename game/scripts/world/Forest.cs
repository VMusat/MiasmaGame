using System.Collections.Generic;
using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Levels;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Stalkers;
using MiasmaGame.Survival;
using MiasmaGame.World;

namespace MiasmaGame.WorldView;

/// <summary>
/// Root of Forest.tscn, where any level is played: takes its data (the test forest's, or a scene of scenes/levels/), builds
/// the world, starts the miasma on the same data and puts the player at the entrance with the camera and the companions.
/// </summary>
public partial class Forest : Node3D
{
    /// <summary>The level to play: the name of a scene in scenes/levels/, or empty for the test forest.</summary>
    [Export] public string LevelId = "";

    /// <summary>Overrides <see cref="LevelId"/> until the game closes (the level key; MIASMA_LEVEL for scripts).</summary>
    public static string? Chosen { get; set; } = OS.GetEnvironment("MIASMA_LEVEL") is { Length: > 0 } asked ? asked : null;

    public LevelData Level { get; private set; } = null!;

    /// <summary>What the player is told to do; empty in the test forest.</summary>
    public string Objective { get; private set; } = "";

    /// <summary>One of the companions waits at the errand.</summary>
    public bool SomebodyWaits { get; private set; }

    /// <summary>What stands at each determined place of the level.</summary>
    public Dictionary<string, DeterminedPiece.Mark> Marks { get; private set; } = [];

    public WorldData World => Level.World;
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
        Miasma = GetNode<MiasmaSystem>("Miasma");
        Level = Load(Chosen ?? LevelId);
        GetNode<WorldBuilder>("World").Build(World, dressed: Objective.Length > 0);
        Miasma.Start(Level);

        Player = GetNode<MobilityCharacter>("Player");
        CameraRig = GetNode<ThirdPersonCamera>("CameraRig");
        System.Numerics.Vector2 start = Level.Entrance;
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
        GetNodeOrNull<PlayerHealth>("Health")?.Start(Level);
        GetNodeOrNull<StalkerPack>("Stalkers")?.Start(Level);
        if (Objective.Length > 0)
        {
            // One comes in looking at what lies ahead.
            System.Numerics.Vector2 ahead = (Level.Errand ?? (Level.Entrance + Level.Exit) / 2f) - start;
            CameraRig.Yaw = Mathf.Atan2(-ahead.X, -ahead.Y);
            var dressing = GetNode<LevelDressing>("Dressing");
            dressing.Build(this);
            var signs = GetNode<WindSigns>("WindSigns");
            signs.Branches = dressing.Branches;
            signs.Start(Level);
        }
        GetNode<LevelRun>("LevelRun").Start(this);
    }

    private void SetHour(LevelScene scene)
    {
        var sun = GetNode<DirectionalLight3D>("Sun");
        sun.RotationDegrees = new Vector3(-scene.SunHeight, scene.SunFrom, 0f);
        (sun.LightColor, sun.LightEnergy) = (scene.SunColor, scene.SunEnergy);
        // A copy: the scene file stays loaded, and the next level starts from what it says.
        var place = GetNode<WorldEnvironment>("WorldEnvironment");
        var world = (Godot.Environment)place.Environment.Duplicate(true);
        place.Environment = world;
        var sky = (ProceduralSkyMaterial)world.Sky.SkyMaterial;
        (sky.SkyTopColor, sky.SkyHorizonColor, sky.GroundHorizonColor, sky.GroundBottomColor) = (scene.Sky, scene.Horizon, scene.Horizon, scene.Horizon.Darkened(0.4f));
        // The wood fades into the distance, so that its end is never seen.
        (world.FogEnabled, world.FogLightColor, world.FogDensity, world.FogSkyAffect) = (true, scene.Horizon, 0.012f, 0f);
        world.GlowEnabled = true;
        GetNode<MiasmaFogView>("MiasmaFog").SkyShare = 2.6f;
    }

    private LevelData Load(string id)
    {
        if (id.Length == 0) return LevelData.Forest(Miasma.StartSettings);
        var scene = GD.Load<PackedScene>($"res://scenes/levels/{id}.tscn").Instantiate<LevelScene>();
        try
        {
            (Objective, SomebodyWaits, Marks) = (scene.Objective, scene.SomebodyWaits, scene.Marks());
            SetHour(scene);
            return scene.ToData();
        }
        finally
        {
            scene.Free();
        }
    }
}
