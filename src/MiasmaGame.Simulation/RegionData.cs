using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>A level set in a region.</summary>
/// <param name="Level">Its file in levels/, without the extension.</param>
/// <param name="At">Its north-west corner, in whole metres.</param>
[method: JsonConstructor]
public readonly record struct RegionPass(string Name, string Level, Vector2 At);

public enum RegionPlaceKind
{
    /// <summary>Where everything starts and one comes back to.</summary>
    Camp,
    Crossroads,
    /// <summary>A height before a pass, to read it from.</summary>
    Height,
    /// <summary>Where the people escorted are left.</summary>
    Outpost,
}

/// <summary>A place of a region that means something.</summary>
[method: JsonConstructor]
public readonly record struct RegionPlace(string Name, RegionPlaceKind Kind, Vector2 At, float Radius = 6f);

/// <summary>A region as data (Milestone 8): the wood, the passes set in it and its places. Written from its Godot scene.</summary>
public sealed record RegionData
{
    public string Name { get; init; } = "";

    public LevelLand Wood { get; init; } = new();
    public IReadOnlyList<LandForm> Cliffs { get; init; } = [];
    public IReadOnlyList<RegionPass> Passes { get; init; } = [];
    public IReadOnlyList<RegionPlace> Places { get; init; } = [];

    /// <summary>The first place of a kind (throws if there is none).</summary>
    public RegionPlace Place(RegionPlaceKind kind) =>
        Places.FirstOrDefault(p => p.Kind == kind) is { Name: not null } place ? place : throw new InvalidOperationException($"{Name} has no {kind}.");

    /// <param name="load">Brings a level by the name of its file.</param>
    public Region Build(Func<string, LevelData> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        List<PassInRegion> passes = [.. Passes.Select(p =>
        {
            LevelData level = load(p.Level);
            return new PassInRegion(level, new PlacedLand(p.Name, level.World, (int)MathF.Round(p.At.X), (int)MathF.Round(p.At.Y)));
        })];
        var land = new RegionLand { Wood = Wood, Cliffs = Cliffs, Passes = [.. passes.Select(p => p.Land)] };
        return new Region(this, passes, land.Build(Place(RegionPlaceKind.Camp).At));
    }

    public string ToJson() => JsonSerializer.Serialize(this, LevelData.Options);

    public static RegionData FromJson(string json) =>
        JsonSerializer.Deserialize<RegionData>(json, LevelData.Options) ?? throw new JsonException("Empty region.");
}

/// <summary>A level where it is in a region.</summary>
public sealed record PassInRegion(LevelData Level, PlacedLand Land)
{
    /// <summary>From the level's own coordinates to the region's.</summary>
    public Vector2 ToRegion(Vector2 inLevel) => inLevel + Land.Corner;

    public Vector2 Entrance => ToRegion(Level.Entrance);
    public Vector2 Exit => ToRegion(Level.Exit);
}

/// <summary>A region once built: one world for the whole of it, and its passes with their own levels.</summary>
public sealed record Region(RegionData Data, IReadOnlyList<PassInRegion> Passes, WorldData World);
