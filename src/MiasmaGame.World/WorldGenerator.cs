using System.Numerics;

namespace MiasmaGame.World;

/// <summary>
/// Builds the Milestone 1 test forest from a <see cref="WorldLayout"/>. Deterministic: the same layout (and seed)
/// always gives exactly the same data.
/// </summary>
public static class WorldGenerator
{
    public static WorldData Generate(WorldLayout layout)
    {
        Heightfield terrain = BuildTerrain(layout);
        var random = new DeterministicRandom(layout.Seed);
        var obstacles = new List<Obstacle>();
        obstacles.AddRange(ObstacleCourse.Build(layout));
        obstacles.Add(BridgeLog(layout, terrain));
        obstacles.AddRange(ScatterLogs(layout, terrain, random, obstacles));
        List<TreeTrunk> trees = PlaceTrees(layout, terrain, random, obstacles, p => TreeDensity(layout, p), layout.TreeAttempts);
        return new WorldData(layout, terrain, trees, obstacles);
    }

    // ---------------------------------------------------------------- Terrain

    private static Heightfield BuildTerrain(WorldLayout l)
    {
        var field = new Heightfield(l.Cells + 1, 1f);
        for (int iz = 0; iz < field.Resolution; iz++)
        {
            for (int ix = 0; ix < field.Resolution; ix++)
            {
                Vector2 p = new(ix, iz);
                float h = l.BaseHeight + l.NoiseAmplitude * (ValueNoise(l.Seed, p / 18f) * 2f - 1f);

                // Hill: walkable slopes.
                h += l.HillHeight * Bump(Vector2.Distance(p, l.HillCenter), l.HillRadius);

                // Escarpment: plateau to the east behind a steep face, tapering in towards its north end.
                float face = SmoothStep(l.EscarpmentFaceStartX, l.EscarpmentFaceStartX + l.EscarpmentFaceWidth, p.X);
                float taper = SmoothStep(l.EscarpmentStartZ, l.EscarpmentStartZ + 10f, p.Y);
                h += l.EscarpmentHeight * face * taper;

                // Hollow: a bowl.
                h -= l.HollowDepth * Bump(Vector2.Distance(p, l.HollowCenter), l.HollowRadius);

                // Flat areas: clearing and obstacle course, blended into the surroundings.
                float clearing = 1f - SmoothStep(l.ClearingRadius, l.ClearingRadius + 5f, Vector2.Distance(p, l.ClearingCenter));
                float course = 1f - SmoothStep(0f, 4f, DistanceOutsideRect(p, l.CourseMin, l.CourseMax));
                float flat = MathF.Max(clearing, course);
                h += (l.BaseHeight - h) * flat;

                field[ix, iz] = h;
            }
        }
        return field;
    }

    /// <summary>1 at the centre, 0 at <paramref name="radius"/> and beyond, smooth in between.</summary>
    private static float Bump(float distance, float radius) => 1f - SmoothStep(0f, radius, distance);

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float DistanceOutsideRect(Vector2 p, Vector2 min, Vector2 max)
    {
        float dx = MathF.Max(MathF.Max(min.X - p.X, 0f), p.X - max.X);
        float dz = MathF.Max(MathF.Max(min.Y - p.Y, 0f), p.Y - max.Y);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Smooth value noise in [0, 1].</summary>
    internal static float ValueNoise(ulong seed, Vector2 p)
    {
        int x0 = (int)MathF.Floor(p.X), z0 = (int)MathF.Floor(p.Y);
        float tx = p.X - x0, tz = p.Y - z0;
        tx = tx * tx * (3f - 2f * tx);
        tz = tz * tz * (3f - 2f * tz);
        float a = DeterministicRandom.Hash(seed, x0, z0), b = DeterministicRandom.Hash(seed, x0 + 1, z0);
        float c = DeterministicRandom.Hash(seed, x0, z0 + 1), d = DeterministicRandom.Hash(seed, x0 + 1, z0 + 1);
        return (a + (b - a) * tx) * (1f - tz) + (c + (d - c) * tx) * tz;
    }

    // ---------------------------------------------------------------- Logs

    /// <summary>A log lying across the hollow, from rim to rim, as a bridge.</summary>
    private static Obstacle BridgeLog(WorldLayout l, Heightfield terrain)
    {
        const float radius = 0.45f;
        float z = l.HollowCenter.Y;
        float x0 = l.HollowCenter.X - l.HollowRadius - 3f, x1 = l.HollowCenter.X + l.HollowRadius + 3f;
        Vector3 start = new(x0, terrain.SampleHeight(x0, z) + radius, z);
        Vector3 end = new(x1, terrain.SampleHeight(x1, z) + radius, z);
        return Obstacle.Log("log_bridge", start, end, radius, l.BaseHeight - l.HollowDepth);
    }

    private static List<Obstacle> ScatterLogs(WorldLayout l, Heightfield terrain, DeterministicRandom random, List<Obstacle> existing)
    {
        var placed = new List<Obstacle>();
        int attempts = 0;
        while (placed.Count < l.ScatteredLogs && attempts++ < 500)
        {
            Vector2 c = new(random.Range(8f, l.Size - 8f), random.Range(8f, l.Size - 8f));
            float radius = random.Range(0.2f, 0.45f);
            float length = random.Range(4f, 9f);
            float angle = random.Range(0f, MathF.PI);
            Vector2 half = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (length * 0.5f);
            Vector2 a = c - half, b = c + half;
            if (!IsForest(l, a, 6f) || !IsForest(l, b, 6f) || !IsForest(l, c, 6f)) continue;
            if (terrain.CellSlopeDegrees((int)c.X, (int)c.Y) > 20f) continue;

            Vector3 start = new(a.X, terrain.SampleHeight(a.X, a.Y) + radius, a.Y);
            Vector3 end = new(b.X, terrain.SampleHeight(b.X, b.Y) + radius, b.Y);
            var log = Obstacle.Log($"log_forest_{placed.Count}", start, end, radius, MathF.Min(start.Y, end.Y) - radius);
            if (existing.Concat(placed).Any(o => o.DistanceToFootprint(c) < length + 3f)) continue;
            placed.Add(log);
        }
        return placed;
    }

    /// <summary>Forest ground: not in the clearing, the course, the hollow's centre or on the escarpment face.</summary>
    private static bool IsForest(WorldLayout l, Vector2 p, float margin)
    {
        if (p.X < margin || p.Y < margin || p.X > l.Size - margin || p.Y > l.Size - margin) return false;
        if (Vector2.Distance(p, l.ClearingCenter) < l.ClearingRadius + 5f + margin) return false;
        if (l.InCourse(p, 4f + margin)) return false;
        if (Vector2.Distance(p, l.HollowCenter) < l.HollowRadius * 0.6f) return false;
        if (p.X > l.EscarpmentFaceStartX - 2f - margin && p.X < l.EscarpmentFaceStartX + l.EscarpmentFaceWidth + 2f) return false;
        return true;
    }

    // ---------------------------------------------------------------- Trees

    /// <param name="densityAt">0 = no trees, 1 = the densest forest.</param>
    internal static List<TreeTrunk> PlaceTrees(WorldLayout l, Heightfield terrain, DeterministicRandom random, List<Obstacle> obstacles,
        Func<Vector2, float> densityAt, int attempts)
    {
        var trees = new List<TreeTrunk>();
        const float cell = 4f;
        int gridSide = (int)MathF.Ceiling(l.Size / cell);
        var grid = new List<int>[gridSide * gridSide];

        for (int attempt = 0; attempt < attempts; attempt++)
        {
            Vector2 p = new(random.Range(0.5f, l.Size - 0.5f), random.Range(0.5f, l.Size - 0.5f));
            float u = random.NextFloat();
            float r = l.TreeMinRadius + (l.TreeMaxRadius - l.TreeMinRadius) * u * u; // mostly thin trunks
            float height = random.Range(l.TreeMinHeight, l.TreeMaxHeight);
            float accept = random.NextFloat();

            float density = densityAt(p);
            if (accept >= density) continue;
            if (obstacles.Any(o => o.DistanceToFootprint(p) < r + 1.5f)) continue;

            // Gap to neighbours: the minimum in dense forest, wider where the forest thins out.
            float gap = l.TreeMinGap + (1f - density) * 3f;
            int gx = (int)(p.X / cell), gz = (int)(p.Y / cell);
            bool free = true;
            for (int z = Math.Max(0, gz - 1); z <= Math.Min(gridSide - 1, gz + 1) && free; z++)
            {
                for (int x = Math.Max(0, gx - 1); x <= Math.Min(gridSide - 1, gx + 1) && free; x++)
                {
                    var bucket = grid[z * gridSide + x];
                    if (bucket is null) continue;
                    foreach (int i in bucket)
                    {
                        var t = trees[i];
                        if (Vector2.Distance(p, new Vector2(t.Base.X, t.Base.Z)) < r + t.Radius + gap) { free = false; break; }
                    }
                }
            }
            if (!free) continue;

            // Sink the trunk below the lowest ground under it, so it never floats on a slope.
            float ground = MathF.Min(MathF.Min(terrain.SampleHeight(p.X - r, p.Y), terrain.SampleHeight(p.X + r, p.Y)),
                                     MathF.Min(terrain.SampleHeight(p.X, p.Y - r), terrain.SampleHeight(p.X, p.Y + r)));
            trees.Add(new TreeTrunk(new Vector3(p.X, ground - 0.3f, p.Y), r, height));
            (grid[gz * gridSide + gx] ??= new List<int>()).Add(trees.Count - 1);
        }
        return trees;
    }

    /// <summary>0 = no trees, 1 = densest forest.</summary>
    private static float TreeDensity(WorldLayout l, Vector2 p)
    {
        float toClearing = Vector2.Distance(p, l.ClearingCenter) - l.ClearingRadius;
        if (toClearing < 4f) return 0f;
        if (l.InCourse(p, 2f)) return 0f;
        if (p.X > l.EscarpmentFaceStartX - 1f && p.X < l.EscarpmentFaceStartX + l.EscarpmentFaceWidth + 1f) return 0f;
        // Keep the bridge readable: no trunks right under the log.
        if (MathF.Abs(p.Y - l.HollowCenter.Y) < 2.5f && MathF.Abs(p.X - l.HollowCenter.X) < l.HollowRadius + 4f) return 0f;

        float edge = SmoothStep(4f, 16f, toClearing);           // forest edge (linde) thins towards the clearing
        float east = p.X > 70f && p.Y > 45f ? 1f : 0.75f;        // deepest forest to the south-east
        return 0.25f + 0.75f * edge * east;
    }
}
