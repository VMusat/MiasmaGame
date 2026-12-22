using System.Numerics;
using System.Text.Json.Serialization;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>A pocket of miasma placed by level design: a disc of a given thickness with a soft rim.</summary>
/// <param name="Name">For logs and debugging.</param>
/// <param name="Center">World position (X, Z).</param>
/// <param name="Radius">Radius (m).</param>
/// <param name="Thickness">Thickness at the centre (m): bruma ~0.3, niebla ~1, corazón 3+.</param>
/// <param name="Refill">
/// A source: while the zone holds less than it was laid with, it is topped up at this share of the missing amount per
/// second (0 = no source). Keeps a level's pockets alive however long the player stays, while the wind moves them.
/// </param>
[method: JsonConstructor]
public readonly record struct MiasmaZone(string Name, Vector2 Center, float Radius, float Thickness, float Refill = 0f)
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
            new("hollow", l.HollowCenter, 12f, 2f, 0.01f),
            new("deep forest 1", first, 10f, 2f, 0.01f),
            new("deep forest 2", second, 10f, 2f, 0.01f),
        ];
    }

    /// <summary>
    /// The prototype's wind nodes, on the pockets, cycling every ~12–16 s of miasma time (35–45 s of game at the
    /// prototype's pace): the hollow and the first forest pocket breathe (clear their middle, then fill it), and the
    /// second pocket's edge is a tide that reaches out west and withdraws (Valentin, 2026-12-21: the player learns the
    /// cycle and crosses while it is thin).
    /// </summary>
    public static IReadOnlyList<WindNode> WindForPrototype(IReadOnlyList<MiasmaZone> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (zones.Count < 3) return [];
        return
        [
            new("hollow breath", zones[0].Center, 16f, WindKind.Breath, 3f, 12f),
            new("forest breath", zones[1].Center, 14f, WindKind.Breath, 3.6f, 14f, 0.3f),
            new("forest tide", zones[2].Center, 18f, WindKind.Tide, 3.6f, 16f, 0.6f, MathF.PI),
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
