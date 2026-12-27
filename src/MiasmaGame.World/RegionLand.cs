using System.Numerics;

namespace MiasmaGame.World;

/// <summary>A pass (a level) set in a region: its own world, and where its corner is. Whole metres, so that cells match.</summary>
public sealed record PlacedLand(string Name, WorldData World, int X, int Z)
{
    public int Size => World.Terrain.Resolution - 1;

    public Vector2 Corner => new(X, Z);

    /// <summary>Metres from a point to its square; 0 inside.</summary>
    public float Distance(Vector2 p)
    {
        Vector2 inside = Vector2.Clamp(p, Corner, Corner + new Vector2(Size));
        return Vector2.Distance(p, inside);
    }
}

/// <summary>
/// The land of a region (Milestone 8): one terrain with several levels in it, each exactly as it is on its own, and the
/// wood between them. Outside their squares the ground meets their edges, and cliffs close what is not a way.
/// </summary>
public sealed record RegionLand
{
    /// <summary>Metres over which the wood's ground comes to meet the edge of a pass.</summary>
    public const float Blend = 12f;

    /// <summary>Trees of the wood keep this far from a pass (m), so as not to grow into its own.</summary>
    private const float TreeGap = 1.5f;

    /// <summary>The wood: everything that is not a pass.</summary>
    public LevelLand Wood { get; init; } = new();

    /// <summary>Painted last and at full height right up to the passes, never inside: nobody gets up them.</summary>
    public IReadOnlyList<LandForm> Cliffs { get; init; } = [];

    public IReadOnlyList<PlacedLand> Passes { get; init; } = [];

    /// <summary>The whole region as one world. Deterministic.</summary>
    /// <param name="start">Where the player starts.</param>
    public WorldData Build(Vector2 start)
    {
        foreach (PlacedLand pass in Passes)
        {
            if (pass.X < 0 || pass.Z < 0 || pass.X + pass.Size > Wood.Size || pass.Z + pass.Size > Wood.Size)
                throw new InvalidOperationException($"{pass.Name} does not fit in the region.");
            foreach (PlacedLand other in Passes)
            {
                if (pass != other && Math.Max(Math.Abs(pass.X + pass.Size / 2f - other.X - other.Size / 2f), Math.Abs(pass.Z + pass.Size / 2f - other.Z - other.Size / 2f)) < (pass.Size + other.Size) / 2f + Blend)
                    throw new InvalidOperationException($"{pass.Name} and {other.Name} are less than {Blend} m apart.");
            }
        }

        Heightfield terrain = Wood.BuildTerrain();
        for (int z = 0; z <= Wood.Size; z++)
        {
            for (int x = 0; x <= Wood.Size; x++) terrain[x, z] = HeightAt(terrain[x, z], x, z);
        }
        List<Obstacle> obstacles = Wood.Solids(terrain);
        List<TreeTrunk> trees = Wood.Grow(terrain, obstacles, start, p => Passes.Any(pass => pass.Distance(p) < TreeGap));
        foreach (PlacedLand pass in Passes)
        {
            var by = new Vector3(pass.X, 0f, pass.Z);
            // Two levels may call things the same.
            obstacles.AddRange(pass.World.Obstacles.Select(o => Moved(o, by) with { Name = $"{pass.Name}: {o.Name}" }));
            trees.AddRange(pass.World.Trees.Select(t => t with { Base = t.Base + by }));
        }
        return new WorldData(Wood.Layout(start), terrain, trees, obstacles);
    }

    private float HeightAt(float height, int x, int z)
    {
        var p = new Vector2(x, z);
        foreach (PlacedLand pass in Passes)
        {
            float distance = pass.Distance(p);
            if (distance >= Blend) continue;
            float edge = pass.World.Terrain[Math.Clamp(x - pass.X, 0, pass.Size), Math.Clamp(z - pass.Z, 0, pass.Size)];
            if (distance <= 0f) return edge;
            height += (edge - height) * (1f - Band.Smooth(0f, Blend, distance));
        }
        foreach (LandForm cliff in Cliffs) height += (Wood.BaseHeight + cliff.Height - height) * cliff.Share(p);
        return height;
    }

    /// <summary>What a region has in a pass's square, back in the pass's own coordinates.</summary>
    public static WorldData Crop(WorldData region, PlacedLand pass)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(pass);
        var terrain = new Heightfield(pass.Size + 1, 1f);
        for (int z = 0; z <= pass.Size; z++)
        {
            for (int x = 0; x <= pass.Size; x++) terrain[x, z] = region.Terrain[pass.X + x, pass.Z + z];
        }
        var by = new Vector3(-pass.X, 0f, -pass.Z);
        return new WorldData(pass.World.Layout, terrain,
            [.. region.Trees.Where(t => pass.Distance(new(t.Base.X, t.Base.Z)) <= 0f).Select(t => t with { Base = t.Base + by })],
            [.. region.Obstacles.Where(o => pass.Distance(new(o.Center.X, o.Center.Z)) <= 0f).Select(o => Moved(o, by))]);
    }

    private static Obstacle Moved(Obstacle o, Vector3 by) =>
        o.Kind == ObstacleKind.Log ? o with { Center = o.Center + by, Start = o.Start + by, End = o.End + by } : o with { Center = o.Center + by };
}
