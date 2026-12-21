using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>A pocket of miasma placed by level design: a disc of a given thickness with a soft rim.</summary>
/// <param name="Name">For logs and debugging.</param>
/// <param name="Center">World position (X, Z).</param>
/// <param name="Radius">Radius (m).</param>
/// <param name="Thickness">Thickness at the centre (m): bruma ~0.3, niebla ~1, corazón 3+.</param>
public readonly record struct MiasmaZone(string Name, Vector2 Center, float Radius, float Thickness)
{
    /// <summary>
    /// The prototype's miasma: a pool in the hollow and a pocket in each of the two deepest parts of the forest, away
    /// from the clearing and from each other. Found from the forest density, so it follows the generated world.
    /// </summary>
    public static IReadOnlyList<MiasmaZone> ForPrototype(WorldData world, MiasmaGrid grid)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(grid);
        WorldLayout l = world.Layout;
        Vector2 first = DeepestForest(grid, c => FarFromLandmarks(c, l));
        Vector2 second = DeepestForest(grid, c => FarFromLandmarks(c, l) && Vector2.Distance(c, first) > 35f);
        return
        [
            new("hollow", l.HollowCenter, 12f, 2f),
            new("deep forest 1", first, 10f, 2f),
            new("deep forest 2", second, 10f, 2f),
        ];
    }

    /// <summary>
    /// The prototype's wind nodes, where there is a lot of miasma: a slow breath in the hollow (clears its middle and
    /// fills it again), a swirl over the first forest pocket and gusts across the second.
    /// </summary>
    public static IReadOnlyList<WindNode> WindForPrototype(IReadOnlyList<MiasmaZone> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (zones.Count < 3) return [];
        return
        [
            new("hollow breath", zones[0].Center, 16f, WindKind.Breath, 1.6f, 50f),
            new("forest swirl", zones[1].Center, 14f, WindKind.Swirl, 1.8f, 35f, 0.25f, 1f),
            new("forest gusts", zones[2].Center + new Vector2(-6f, 0f), 18f, WindKind.Gust, 2.2f, 28f, 0.5f, 0.4f),
        ];
    }

    private static bool FarFromLandmarks(Vector2 c, WorldLayout l) =>
        Vector2.Distance(c, l.ClearingCenter) > 30f && Vector2.Distance(c, l.HollowCenter) > 25f;

    /// <summary>The cell centre (on a 2 m lattice, 12 m from the borders) with the densest forest within 6 m.</summary>
    private static Vector2 DeepestForest(MiasmaGrid grid, Func<Vector2, bool> allowed)
    {
        Vector2 best = default;
        float bestSum = -1f;
        for (int z = 12; z < grid.Size - 12; z += 2)
        {
            for (int x = 12; x < grid.Size - 12; x += 2)
            {
                var centre = new Vector2(x + 0.5f, z + 0.5f);
                if (!allowed(centre)) continue;
                float sum = 0f;
                for (int dz = -6; dz <= 6; dz++)
                {
                    for (int dx = -6; dx <= 6; dx++) sum += grid.Forest[grid.Index(x + dx, z + dz)];
                }
                if (sum > bestSum)
                {
                    bestSum = sum;
                    best = centre;
                }
            }
        }
        return best;
    }
}
