using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>
/// The static fields the miasma reads, one value per cell, built from the world data. Cells are 1 m: cell (x, z)
/// covers world [x, x+1] × [z, z+1] metres and its index is z × Size + x.
/// </summary>
public sealed class MiasmaGrid
{
    private MiasmaGrid(int size)
    {
        Size = size;
        int count = size * size;
        Ground = new float[count];
        Forest = new float[count];
        Mobility = new float[count];
        Determination = new float[count];
        Top = new float[count];
        MobilityEast = new float[count];
        MobilitySouth = new float[count];
        ForestEast = new float[count];
        ForestSouth = new float[count];
    }

    /// <summary>Cells per side.</summary>
    public int Size { get; }

    public int Count => Size * Size;

    /// <summary>Height (m) of what the miasma lies on at the cell centre: the terrain, raised by rocks and ramps.</summary>
    public float[] Ground { get; }

    /// <summary>Forest density, 0 (open) to 1 (deep forest).</summary>
    public float[] Forest { get; }

    /// <summary>How freely it moves, 0 to 1: 1 on open ground, lower in forest, almost 0 inside a trunk.</summary>
    public float[] Mobility { get; }

    /// <summary>Determination, 1 at the centre of the clearing. It repels the miasma; below 0 it draws it in (walls).</summary>
    public float[] Determination { get; }

    /// <summary>Highest solid thing in the cell (world m): the ground, or a thick trunk on it. What stops the wind.</summary>
    public float[] Top { get; }

    /// <summary>Mobility of the edge between a cell and its east neighbour (harmonic mean; 0 at the border: closed).</summary>
    public float[] MobilityEast { get; }

    /// <summary>Mobility of the edge between a cell and its south neighbour (harmonic mean; 0 at the border: closed).</summary>
    public float[] MobilitySouth { get; }

    /// <summary>Forest density on the edge to the east neighbour (mean of the two cells; 0 at the border).</summary>
    public float[] ForestEast { get; }

    /// <summary>Forest density on the edge to the south neighbour (mean of the two cells; 0 at the border).</summary>
    public float[] ForestSouth { get; }

    public int Index(int x, int z) => z * Size + x;

    public bool Contains(int x, int z) => x >= 0 && z >= 0 && x < Size && z < Size;

    /// <summary>The cell that contains a world point (X, Z); may be outside the grid.</summary>
    public static (int X, int Z) CellOf(Vector2 world) => ((int)MathF.Floor(world.X), (int)MathF.Floor(world.Y));

    /// <summary>Builds the fields from the world: one cell per metre over the whole terrain.</summary>
    /// <param name="determination">The painted determination; without it, the clearing's own (the forest of Milestones 1 to 4).</param>
    public static MiasmaGrid FromWorld(WorldData world, MiasmaSettings settings, DeterminationMap? determination = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(settings);
        int size = world.Terrain.Resolution - 1;
        var grid = new MiasmaGrid(size);
        grid.BuildGround(world);
        bool[] trunkCore = grid.BuildForest(world, settings);
        grid.BuildMobility(world, settings, trunkCore);
        if (determination is null) grid.BuildDetermination(world.Layout);
        else grid.Paint(determination);
        grid.BuildTop(world);
        grid.BuildEdges();
        return grid;
    }

    /// <summary>Draws the miasma to a wall's line, deep enough for it to stand as tall as it should. Once, when the level is laid.</summary>
    public void Raise(MiasmaWall wall, MiasmaSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        for (int z = 0; z < Size; z++)
        {
            for (int x = 0; x < Size; x++)
                Determination[Index(x, z)] -= wall.Height * wall.Share(new Vector2(x + 0.5f, z + 0.5f)) / settings.DeterminationHeight;
        }
    }

    /// <summary>
    /// A bigger grid made by mirroring this one (for cost measurements of the larger windows planned for later).
    /// </summary>
    public MiasmaGrid MirrorTiled(int size)
    {
        var grid = new MiasmaGrid(size);
        for (int z = 0; z < size; z++)
        {
            int sz = Mirror(z, Size);
            for (int x = 0; x < size; x++)
            {
                int source = Index(Mirror(x, Size), sz), target = z * size + x;
                grid.Ground[target] = Ground[source];
                grid.Forest[target] = Forest[source];
                grid.Mobility[target] = Mobility[source];
                grid.Determination[target] = Determination[source];
            }
        }
        grid.BuildEdges();
        return grid;
    }

    /// <summary>A copy with the ground flat at one height (to compare forest and open ground without slopes).</summary>
    public MiasmaGrid WithFlatGround(float height)
    {
        var grid = new MiasmaGrid(Size);
        Array.Fill(grid.Ground, height);
        Array.Copy(Forest, grid.Forest, Count);
        Array.Copy(Mobility, grid.Mobility, Count);
        Array.Copy(Determination, grid.Determination, Count);
        grid.BuildEdges();
        return grid;
    }

    private static int Mirror(int i, int size)
    {
        int m = i % (2 * size);
        return m < size ? m : 2 * size - 1 - m;
    }

    private void BuildGround(WorldData world)
    {
        Heightfield terrain = world.Terrain;
        for (int z = 0; z < Size; z++)
        {
            for (int x = 0; x < Size; x++)
            {
                Ground[Index(x, z)] = 0.25f * (terrain[x, z] + terrain[x + 1, z] + terrain[x, z + 1] + terrain[x + 1, z + 1]);
            }
        }

        // Rocks and ramps are solid: the miasma goes round them or over their top.
        foreach (Obstacle o in world.Obstacles)
        {
            if (o.Kind == ObstacleKind.Log) continue;
            ForEachCellInFootprint(o, (i, centre) =>
            {
                float top = o.GroundHeight + (o.Kind == ObstacleKind.Ramp ? RampHeightAt(o, centre) : o.HeightAboveGround);
                Ground[i] = MathF.Max(Ground[i], top);
            });
        }
    }

    /// <summary>Height above its ground of a ramp's sloped top at a point (it rises towards its local −Z).</summary>
    private static float RampHeightAt(Obstacle ramp, Vector2 point)
    {
        float yaw = ramp.YawDegrees * (MathF.PI / 180f);
        Vector2 d = point - new Vector2(ramp.Center.X, ramp.Center.Z);
        float localZ = d.X * MathF.Sin(yaw) + d.Y * MathF.Cos(yaw);
        float along = Math.Clamp(0.5f - localZ / ramp.Size.Z, 0f, 1f);
        return ramp.Size.Y * along;
    }

    private bool[] BuildForest(WorldData world, MiasmaSettings settings)
    {
        // Trunks splatted with a cone of the given radius, normalised so the densest forest is about 1.
        const float Normalisation = 2.5f;
        float r = settings.ForestSplatRadius;
        var trunkCore = new bool[Count];
        foreach (TreeTrunk tree in world.Trees)
        {
            var p = new Vector2(tree.Base.X, tree.Base.Z);
            for (int z = Math.Max(0, (int)(p.Y - r)); z <= Math.Min(Size - 1, (int)(p.Y + r)); z++)
            {
                for (int x = Math.Max(0, (int)(p.X - r)); x <= Math.Min(Size - 1, (int)(p.X + r)); x++)
                {
                    float distance = Vector2.Distance(p, new Vector2(x + 0.5f, z + 0.5f));
                    int i = Index(x, z);
                    if (distance < r) Forest[i] += (1f - distance / r) / Normalisation;
                    if (distance < tree.Radius) trunkCore[i] = true;
                }
            }
        }
        for (int i = 0; i < Count; i++) Forest[i] = MathF.Min(1f, Forest[i]);
        return trunkCore;
    }

    private void BuildMobility(WorldData world, MiasmaSettings settings, bool[] trunkCore)
    {
        for (int i = 0; i < Count; i++)
        {
            Mobility[i] = trunkCore[i] ? settings.TrunkMobility : 1f - settings.ForestSlowdown * Forest[i];
        }

        // Fallen logs lying on the ground hold it back; logs high above the ground (the bridge) do not.
        foreach (Obstacle log in world.Obstacles)
        {
            if (log.Kind != ObstacleKind.Log) continue;
            float lowestAboveGround = MathF.Min(log.Start.Y, log.End.Y) - log.Radius - log.GroundHeight;
            if (lowestAboveGround > 0.5f) continue;
            ForEachCellInFootprint(log, (i, _) => Mobility[i] = MathF.Min(Mobility[i], settings.LogMobility));
        }
    }

    private void BuildDetermination(WorldLayout layout)
    {
        // A dome over the clearing (1 near the centre, ~0.25 at its edge, 0 six metres into the forest). A dome, not a
        // plateau: a flat top holds a thin film of miasma that never drains.
        for (int z = 0; z < Size; z++)
        {
            for (int x = 0; x < Size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), layout.ClearingCenter);
                Determination[Index(x, z)] = 1f - SmoothStep(0.3f * layout.ClearingRadius, layout.ClearingRadius + 6f, distance);
            }
        }
    }

    private void Paint(DeterminationMap map)
    {
        for (int z = 0; z < Size; z++)
        {
            for (int x = 0; x < Size; x++) Determination[Index(x, z)] = map.At(new Vector2(x + 0.5f, z + 0.5f));
        }
    }

    // Thinner trunks let the wind by.
    private const float ThickTrunk = 0.5f;

    private void BuildTop(WorldData world)
    {
        Array.Copy(Ground, Top, Count);
        foreach (TreeTrunk tree in world.Trees)
        {
            var (x, z) = CellOf(new Vector2(tree.Base.X, tree.Base.Z));
            if (tree.Radius >= ThickTrunk && Contains(x, z)) Top[Index(x, z)] = MathF.Max(Top[Index(x, z)], tree.Base.Y + tree.Height);
        }
    }

    private void BuildEdges()
    {
        for (int z = 0; z < Size; z++)
        {
            for (int x = 0; x < Size; x++)
            {
                int i = Index(x, z);
                MobilityEast[i] = x < Size - 1 ? Harmonic(Mobility[i], Mobility[i + 1]) : 0f;
                MobilitySouth[i] = z < Size - 1 ? Harmonic(Mobility[i], Mobility[i + Size]) : 0f;
                ForestEast[i] = x < Size - 1 ? 0.5f * (Forest[i] + Forest[i + 1]) : 0f;
                ForestSouth[i] = z < Size - 1 ? 0.5f * (Forest[i] + Forest[i + Size]) : 0f;
            }
        }
    }

    private void ForEachCellInFootprint(Obstacle o, Action<int, Vector2> action)
    {
        // Generous bounds: the footprint is tested per cell centre.
        float reach = o.Kind == ObstacleKind.Log
            ? Vector3.Distance(o.Start, o.End) * 0.5f + o.Radius
            : 0.5f * MathF.Sqrt(o.Size.X * o.Size.X + o.Size.Z * o.Size.Z);
        int x0 = Math.Max(0, (int)MathF.Floor(o.Center.X - reach)), x1 = Math.Min(Size - 1, (int)MathF.Ceiling(o.Center.X + reach));
        int z0 = Math.Max(0, (int)MathF.Floor(o.Center.Z - reach)), z1 = Math.Min(Size - 1, (int)MathF.Ceiling(o.Center.Z + reach));
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                var centre = new Vector2(x + 0.5f, z + 0.5f);
                if (o.DistanceToFootprint(centre) <= 0f) action(Index(x, z), centre);
            }
        }
    }

    private static float Harmonic(float a, float b) => a + b > 0f ? 2f * a * b / (a + b) : 0f;

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float u = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return u * u * (3f - 2f * u);
    }
}
