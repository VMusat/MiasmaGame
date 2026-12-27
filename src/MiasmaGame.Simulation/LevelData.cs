using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>A place where people wait, breathe and plan: the miasma should leave it alone.</summary>
/// <param name="Lookout">Not a stop on everybody's way but a high place aside, to see the miasma move and choose.</param>
[method: JsonConstructor]
public readonly record struct Refuge(string Name, Vector2 At, float Radius = 2.5f, bool Lookout = false);

/// <summary>A stalker is here when the level starts.</summary>
/// <param name="Yaw">Degrees it faces: 0 towards -Z, 90 towards -X.</param>
[method: JsonConstructor]
public readonly record struct StalkerStart(string Name, Vector2 At, float Yaw = 0f);

/// <summary>
/// A level as data: its land, its miasma and winds, and where it starts and ends. Written by level design (levels/*.json,
/// or exported from its Godot scene), simulated without the engine and built by the game from the same data.
/// </summary>
public sealed record LevelData
{
    public string Name { get; init; } = "";

    public LevelLand Land
    {
        get => _land;
        init => (_land, _world) = (value, null); // a copy with another land is another world
    }

    private readonly LevelLand _land = new();

    /// <summary>Miasma laid at the start.</summary>
    public IReadOnlyList<MiasmaZone> Zones { get; init; } = [];
    public IReadOnlyList<MiasmaWall> Walls { get; init; } = [];
    public IReadOnlyList<MiasmaSpring> Springs { get; init; } = [];
    public IReadOnlyList<MiasmaSink> Sinks { get; init; } = [];
    public IReadOnlyList<WindNode> Winds { get; init; } = [];
    public IReadOnlyList<DeterminedPlace> Determined { get; init; } = [];

    public Vector2 Entrance
    {
        get => _entrance;
        init => (_entrance, _world) = (value, null);
    }

    private readonly Vector2 _entrance;
    public Vector2 Exit { get; init; }

    /// <summary>How close to the exit counts as having arrived (m).</summary>
    public float ExitRadius { get; init; } = 4f;
    public IReadOnlyList<Refuge> Refuges { get; init; } = [];

    /// <summary>A place to reach before the exit (a lantern, somebody to fetch), if there is one.</summary>
    public Vector2? Errand { get; init; }

    /// <summary>
    /// How many times faster than in the test forest its miasma lives: it flows, blows, springs up and closes a Cut that
    /// much sooner (Valentin, 2026-12-22: the levels felt still).
    /// </summary>
    public float Pace { get; init; } = 1f;

    /// <summary>
    /// How eager the miasma is to go for who lingers by its edge (<see cref="TongueForces"/>): 0 = it does not, 1 = it notices
    /// somebody still in about 3 s, 2 = in half that.
    /// </summary>
    public float Tongues { get; init; }

    public IReadOnlyList<StalkerStart> Stalkers { get; init; } = [];

    /// <summary>The settings it runs with.</summary>
    public MiasmaSettings At(MiasmaSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Pace == 1f ? settings : settings with { Dt = settings.Dt * Pace };
    }

    /// <summary>Seconds of miasma time it runs before the player comes in, so that its cycle is already going.</summary>
    public float Settle { get; init; } = 40f;

    /// <summary>The world, once built. The test forest brings its own; the rest build it from their land.</summary>
    [JsonIgnore]
    public WorldData World => _world ??= Land.Build(Entrance);

    private WorldData? _world;

    /// <summary>Its grid, painted and with its walls raised.</summary>
    public MiasmaGrid NewGrid(MiasmaSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var grid = MiasmaGrid.FromWorld(World, settings, _isForest ? null : new DeterminationMap(World.Layout.Cells, Determined));
        foreach (MiasmaWall wall in Walls) grid.Raise(wall, settings);
        return grid;
    }

    /// <summary>The simulation as the player finds it.</summary>
    public MiasmaSimulation NewSimulation(MiasmaSettings settings, MiasmaGrid? grid = null)
    {
        var sim = new MiasmaSimulation(grid ?? NewGrid(settings), At(settings));
        Lay(sim);
        return sim;
    }

    /// <summary>Puts a simulation of this level back to the start.</summary>
    public void Lay(MiasmaSimulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        sim.Reset(Zones);
        foreach (MiasmaWall wall in Walls) sim.Lay(wall);
        sim.WindNodes = Winds;
        sim.Springs = Springs;
        sim.Sinks = Sinks;
        if (!_isForest) sim.Step((int)MathF.Round(Settle / sim.Settings.Dt));
    }

    // ------------------------------------------------------------------------------------------- The test forest

    private bool _isForest;

    /// <summary>The forest of Milestones 1 to 4. Its miasma is placed from the forest's density, so it needs the settings.</summary>
    public static LevelData Forest(MiasmaSettings settings)
    {
        WorldData world = WorldGenerator.Generate(new WorldLayout());
        IReadOnlyList<MiasmaZone> zones = MiasmaZone.ForPrototype(world, MiasmaGrid.FromWorld(world, settings));
        return new LevelData
        {
            Name = "Forest",
            Zones = zones,
            Walls = MiasmaWall.ForPrototype(world),
            Winds = MiasmaZone.WindForPrototype(zones),
            Entrance = world.Layout.ClearingCenter,
            Exit = world.Layout.HollowCenter + new Vector2(world.Layout.HollowRadius + 5f, 0f),
            _world = world,
            _isForest = true,
        };
    }

    // ------------------------------------------------------------------------------------------- Files

    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        IgnoreReadOnlyProperties = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new Vector2Json(), new Vector3Json(), new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static LevelData FromJson(string json) =>
        JsonSerializer.Deserialize<LevelData>(json, Options) ?? throw new JsonException("Empty level.");

    // Vectors as [x, z] and [x, y, z]: a level has hundreds and they are written by hand.
    private sealed class Vector2Json : JsonConverter<Vector2>
    {
        public override Vector2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            float[] v = JsonSerializer.Deserialize<float[]>(ref reader)!;
            return v.Length == 2 ? new Vector2(v[0], v[1]) : throw new JsonException("A place is [x, z].");
        }

        public override void Write(Utf8JsonWriter writer, Vector2 value, JsonSerializerOptions options) =>
            writer.WriteRawValue(FormattableString.Invariant($"[{value.X}, {value.Y}]"));
    }

    private sealed class Vector3Json : JsonConverter<Vector3>
    {
        public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            float[] v = JsonSerializer.Deserialize<float[]>(ref reader)!;
            return v.Length == 3 ? new Vector3(v[0], v[1], v[2]) : throw new JsonException("A size is [x, y, z].");
        }

        public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options) =>
            writer.WriteRawValue(FormattableString.Invariant($"[{value.X}, {value.Y}, {value.Z}]"));
    }
}
