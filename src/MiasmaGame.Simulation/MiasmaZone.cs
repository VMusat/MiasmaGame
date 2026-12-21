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
            new("hollow", l.HollowCenter, 12f, 1.2f),
            new("deep forest 1", first, 10f, 1.2f),
            new("deep forest 2", second, 10f, 1.2f),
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
