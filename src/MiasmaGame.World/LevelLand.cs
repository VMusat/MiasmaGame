using System.Numerics;
using System.Text.Json.Serialization;

namespace MiasmaGame.World;

/// <summary>
/// A shape painted on a level's land: a disc, or a band along a line. Inside it the ground is at a height; it blends into
/// what was painted before over its slope. A narrow slope is a cliff (over 45° nobody walks it).
/// </summary>
/// <param name="From">Its centre, or where the band starts (X, Z).</param>
/// <param name="HalfWidth">Distance to its line that is at full height (m).</param>
/// <param name="Slope">Width of the slope around it (m).</param>
/// <param name="Height">Height over the level's base (m; under 0 it is a hollow or a bed).</param>
/// <param name="To">Where the band ends; none for a disc.</param>
[method: JsonConstructor]
public readonly record struct LandForm(string Name, Vector2 From, float HalfWidth, float Slope, float Height, Vector2? To = null)
{
    public float Share(Vector2 p) => Band.Share(p, From, To ?? From, HalfWidth, Slope);
}

/// <summary>A place with its own density of trees: a disc or a band, blended like <see cref="LandForm"/>.</summary>
/// <param name="Density">0 = none, 1 = the densest forest.</param>
[method: JsonConstructor]
public readonly record struct TreeStand(string Name, Vector2 From, float HalfWidth, float Fade, float Density, Vector2? To = null)
{
    public float Share(Vector2 p) => Band.Share(p, From, To ?? From, HalfWidth, Fade);
}

/// <summary>A block of rock standing on the land. It can be climbed if it is no taller than the character reaches.</summary>
[method: JsonConstructor]
public readonly record struct RockBlock(string Name, Vector2 At, Vector3 Size, float Yaw = 0f);

/// <summary>A fallen trunk from one place to another, resting on the land (or the rocks) at both ends.</summary>
/// <param name="Lift">Metres over the ground at its ends.</param>
[method: JsonConstructor]
public readonly record struct FallenLog(string Name, Vector2 From, Vector2 To, float Radius = 0.45f, float Lift = 0f);

/// <summary>
/// What is left of a wall: a row of masonry of uneven heights. It holds the miasma back, breaks the wind and closes the
/// view, so it splits a level into parts; its low bits can be climbed.
/// </summary>
/// <param name="Height">Height of what still stands whole (m).</param>
/// <param name="Decay">0 = as built, 1 = some of it down to the ground.</param>
[method: JsonConstructor]
public readonly record struct RuinWall(string Name, Vector2 From, Vector2 To, float Height = 3f, float Decay = 0.4f, float Thickness = 1.2f);

/// <summary>Old steps, walked up like a ramp: to the top of a tower, a rock or a wall.</summary>
[method: JsonConstructor]
public readonly record struct RuinSteps(string Name, Vector2 Foot, Vector2 Top, float Height, float Width = 2.4f);

/// <summary>Everything solid in a level, as level design writes it. <see cref="Build"/> turns it into the world's data.</summary>
public sealed record LevelLand
{
    public ulong Seed { get; init; } = 1;

    /// <summary>Metres per side.</summary>
    public int Size { get; init; } = 64;

    public float BaseHeight { get; init; } = 6f;

    /// <summary>Gentle relief over everything (m).</summary>
    public float Roughness { get; init; } = 0.25f;

    /// <summary>Density of trees where no stand says otherwise.</summary>
    public float Wood { get; init; } = 0.6f;

    /// <summary>Painted in order: each one over the ones before it.</summary>
    public IReadOnlyList<LandForm> Forms { get; init; } = [];

    public IReadOnlyList<TreeStand> Stands { get; init; } = [];
    public IReadOnlyList<RockBlock> Rocks { get; init; } = [];
    public IReadOnlyList<FallenLog> Logs { get; init; } = [];
    public IReadOnlyList<RuinWall> Walls { get; init; } = [];
    public IReadOnlyList<RuinSteps> Steps { get; init; } = [];

    /// <summary>Length of each piece of a ruined wall (m).</summary>
    private const float Course = 2.5f;

    /// <summary>The world of this level. Deterministic: the same land always gives the same data.</summary>
    /// <param name="start">Where the player starts: the ground there is drawn as grass, and no tree grows on it.</param>
    public WorldData Build(Vector2 start)
    {
        Heightfield terrain = BuildTerrain();
        List<Obstacle> obstacles = Solids(terrain);
        return new WorldData(Layout(start), terrain, Grow(terrain, obstacles, start), obstacles);
    }

    internal WorldLayout Layout(Vector2 start) => new()
    {
        Seed = Seed, Cells = Size, BaseHeight = BaseHeight, ClearingCenter = start, ClearingRadius = 5f,
        // Nothing of the test forest: its features are off the map.
        CourseMin = new(-100f), CourseMax = new(-99f), ScatteredLogs = 0,
    };

    /// <summary>Its rocks, walls, steps and logs, seated on a terrain.</summary>
    internal List<Obstacle> Solids(Heightfield terrain)
    {
        var obstacles = new List<Obstacle>();
        foreach (RockBlock rock in Rocks.Concat(Walls.SelectMany(Pieces)))
        {
            // Seated on the lowest ground under it, so that no corner floats.
            float ground = LowestUnder(terrain, rock);
            obstacles.Add(Obstacle.Rock(rock.Name, new Vector3(rock.At.X, ground, rock.At.Y), rock.Size, rock.Yaw));
        }
        foreach (RuinSteps steps in Steps)
        {
            Vector2 way = steps.Top - steps.Foot, middle = (steps.Foot + steps.Top) / 2f;
            // A ramp rises towards its local -Z.
            float yaw = MathF.Atan2(-way.X, -way.Y) * (180f / MathF.PI), ground = terrain.SampleHeight(steps.Foot.X, steps.Foot.Y);
            obstacles.Add(Obstacle.Ramp(steps.Name, new Vector3(middle.X, ground, middle.Y), steps.Width, steps.Height, way.Length(), yaw));
        }
        foreach (FallenLog log in Logs)
        {
            float a = terrain.SampleHeight(log.From.X, log.From.Y), b = terrain.SampleHeight(log.To.X, log.To.Y), over = log.Radius + log.Lift;
            Vector2 middle = (log.From + log.To) / 2f;
            obstacles.Add(Obstacle.Log(log.Name, new Vector3(log.From.X, a + over, log.From.Y), new Vector3(log.To.X, b + over, log.To.Y),
                log.Radius, terrain.SampleHeight(middle.X, middle.Y)));
        }
        return obstacles;
    }

    /// <summary>Its trees.</summary>
    /// <param name="bare">Places where none may grow, whatever the stands say.</param>
    internal List<TreeTrunk> Grow(Heightfield terrain, List<Obstacle> obstacles, Vector2 start, Func<Vector2, bool>? bare = null) =>
        WorldGenerator.PlaceTrees(Layout(start), terrain, new DeterministicRandom(Seed), obstacles,
            p => bare?.Invoke(p) == true ? 0f : DensityAt(terrain, p, start),
            attempts: (int)(20000L * Size * Size / (128 * 128))); // long: at 384 m an int overflows and no tree grows

    /// <summary>The blocks a ruined wall is made of. The same wall always falls the same way.</summary>
    public static IEnumerable<RockBlock> Pieces(RuinWall wall)
    {
        Vector2 way = wall.To - wall.From;
        float length = way.Length();
        int count = Math.Max(1, (int)MathF.Round(length / Course));
        ulong seed = 14695981039346656037;
        foreach (char c in wall.Name) seed = (seed ^ c) * 1099511628211;
        var random = new DeterministicRandom(seed);
        float yaw = -MathF.Atan2(way.Y, way.X) * (180f / MathF.PI);
        for (int k = 0; k < count; k++)
        {
            float height = wall.Height * (1f - wall.Decay * random.NextFloat());
            if (height < 0.3f) continue; // fallen: a gap
            yield return new RockBlock($"{wall.Name} {k + 1}", wall.From + way * ((k + 0.5f) / count), new Vector3(length / count, height, wall.Thickness), yaw);
        }
    }

    internal Heightfield BuildTerrain()
    {
        var field = new Heightfield(Size + 1, 1f);
        for (int z = 0; z <= Size; z++)
        {
            for (int x = 0; x <= Size; x++)
            {
                Vector2 p = new(x, z);
                float height = 0f;
                foreach (LandForm form in Forms) height += (form.Height - height) * form.Share(p);
                field[x, z] = BaseHeight + height + Roughness * (WorldGenerator.ValueNoise(Seed, p / 11f) * 2f - 1f);
            }
        }
        return field;
    }

    private float DensityAt(Heightfield terrain, Vector2 p, Vector2 start)
    {
        float density = Wood;
        foreach (TreeStand stand in Stands) density += (stand.Density - density) * stand.Share(p);
        density *= Band.Smooth(5f, 9f, Vector2.Distance(p, start));
        int x = Math.Clamp((int)p.X, 0, Size - 1), z = Math.Clamp((int)p.Y, 0, Size - 1);
        return terrain.CellSlopeDegrees(x, z) > 42f ? 0f : density;
    }

    private static float LowestUnder(Heightfield terrain, RockBlock rock)
    {
        float yaw = rock.Yaw * (MathF.PI / 180f), cos = MathF.Cos(yaw), sin = MathF.Sin(yaw), lowest = float.MaxValue;
        for (int k = 0; k < 9; k++)
        {
            float x = (k % 3 - 1) * rock.Size.X * 0.5f, z = (k / 3 - 1) * rock.Size.Z * 0.5f;
            lowest = MathF.Min(lowest, terrain.SampleHeight(rock.At.X + x * cos + z * sin, rock.At.Y - x * sin + z * cos));
        }
        return lowest;
    }
}

/// <summary>How much of a disc or band a point is.</summary>
internal static class Band
{
    public static float Share(Vector2 p, Vector2 from, Vector2 to, float halfWidth, float slope)
    {
        Vector2 line = to - from;
        float along = line.LengthSquared() > 1e-6f ? Math.Clamp(Vector2.Dot(p - from, line) / line.LengthSquared(), 0f, 1f) : 0f;
        return 1f - Smooth(halfWidth, halfWidth + MathF.Max(slope, 0.01f), Vector2.Distance(p, from + line * along));
    }

    public static float Smooth(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
