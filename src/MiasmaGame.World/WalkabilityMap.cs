using System.Numerics;

namespace MiasmaGame.World;

/// <summary>
/// A coarse, conservative map of where a character can walk, one entry per terrain cell: the cell's slope is walkable
/// and no trunk or obstacle is closer than the character's radius. Used to check that the world is traversable
/// (and later for companions' paths).
/// </summary>
public sealed class WalkabilityMap
{
    private readonly bool[] _walkable;

    public WalkabilityMap(WorldData world, float characterRadius = 0.35f, float maxSlopeDegrees = 45f)
    {
        Heightfield t = world.Terrain;
        Cells = t.Resolution - 1;
        _walkable = new bool[Cells * Cells];

        for (int iz = 0; iz < Cells; iz++)
        {
            for (int ix = 0; ix < Cells; ix++)
            {
                _walkable[iz * Cells + ix] = t.CellSlopeDegrees(ix, iz) <= maxSlopeDegrees;
            }
        }

        foreach (var tree in world.Trees)
        {
            Block(new Vector2(tree.Base.X, tree.Base.Z), tree.Radius + characterRadius);
        }
        foreach (var o in world.Obstacles)
        {
            if (o.Kind == ObstacleKind.Log && o.HeightAboveGround <= 0.45f) continue; // stepped over
            for (int iz = 0; iz < Cells; iz++)
            {
                for (int ix = 0; ix < Cells; ix++)
                {
                    var cell = new Vector2(ix + 0.5f, iz + 0.5f);
                    if (o.DistanceToFootprint(cell) >= characterRadius) continue;
                    // A log high enough overhead (like the bridge over the hollow) can be walked under.
                    if (o.Kind == ObstacleKind.Log && LogBottomAt(o, cell) - t.SampleHeight(cell.X, cell.Y) > CharacterHeight + 0.1f) continue;
                    _walkable[iz * Cells + ix] = false;
                }
            }
        }
    }

    public int Cells { get; }

    /// <summary>Height of the character, for walking under logs.</summary>
    public const float CharacterHeight = 1.8f;

    /// <summary>Height of the underside of a log above the point of its axis closest to <paramref name="p"/>.</summary>
    private static float LogBottomAt(Obstacle log, Vector2 p)
    {
        Vector2 a = new(log.Start.X, log.Start.Z), b = new(log.End.X, log.End.Z);
        Vector2 ab = b - a;
        float u = ab.LengthSquared() > 1e-9f ? Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return log.Start.Y + (log.End.Y - log.Start.Y) * u - log.Radius;
    }

    /// <summary>Marks unwalkable every cell whose centre is within <paramref name="radius"/> of a point.</summary>
    private void Block(Vector2 center, float radius)
    {
        int x0 = Math.Max(0, (int)(center.X - radius - 1)), x1 = Math.Min(Cells - 1, (int)(center.X + radius + 1));
        int z0 = Math.Max(0, (int)(center.Y - radius - 1)), z1 = Math.Min(Cells - 1, (int)(center.Y + radius + 1));
        for (int iz = z0; iz <= z1; iz++)
        {
            for (int ix = x0; ix <= x1; ix++)
            {
                if (Vector2.Distance(new Vector2(ix + 0.5f, iz + 0.5f), center) < radius) _walkable[iz * Cells + ix] = false;
            }
        }
    }

    public bool IsWalkable(int ix, int iz) => ix >= 0 && iz >= 0 && ix < Cells && iz < Cells && _walkable[iz * Cells + ix];

    /// <summary>Is there a walkable path (8-neighbour) between the cells containing two points?</summary>
    public bool IsConnected(Vector2 from, Vector2 to) => PathLength(from, to) >= 0;

    /// <summary>Length in cells of the shortest 8-neighbour path, or -1 if there is none.</summary>
    public int PathLength(Vector2 from, Vector2 to) => Search(from, to, out _);

    /// <summary>
    /// Shortest walkable path between two points as cell centres (from start to goal), or an empty list if there is none.
    /// </summary>
    public List<Vector2> FindPath(Vector2 from, Vector2 to)
    {
        var path = new List<Vector2>();
        if (Search(from, to, out int[] parent) < 0) return path;
        for (int i = (int)to.Y * Cells + (int)to.X; i >= 0; i = parent[i])
        {
            path.Add(new Vector2(i % Cells + 0.5f, i / Cells + 0.5f));
        }
        path.Reverse();
        return path;
    }

    private int Search(Vector2 from, Vector2 to, out int[] parent)
    {
        parent = new int[Cells * Cells];
        int sx = (int)from.X, sz = (int)from.Y, tx = (int)to.X, tz = (int)to.Y;
        if (!IsWalkable(sx, sz) || !IsWalkable(tx, tz)) return -1;
        var distance = new int[Cells * Cells];
        Array.Fill(distance, -1);
        Array.Fill(parent, -1);
        var queue = new Queue<int>();
        distance[sz * Cells + sx] = 0;
        queue.Enqueue(sz * Cells + sx);
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int x = i % Cells, z = i / Cells;
            if (x == tx && z == tz) return distance[i];
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, nz = z + dz;
                    if ((dx == 0 && dz == 0) || !IsWalkable(nx, nz)) continue;
                    // No cutting corners between two blocked cells.
                    if (dx != 0 && dz != 0 && (!IsWalkable(x + dx, z) || !IsWalkable(x, z + dz))) continue;
                    int n = nz * Cells + nx;
                    if (distance[n] >= 0) continue;
                    distance[n] = distance[i] + 1;
                    parent[n] = i;
                    queue.Enqueue(n);
                }
            }
        }
        return -1;
    }
}
