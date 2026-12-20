using System.Numerics;
using MiasmaGame.World;

namespace MiasmaModels;

/// <summary>
/// Static per-cell fields the miasma reads, built from the real <see cref="WorldData"/>.
/// Cell (x, z) covers [x, x+1] × [z, z+1] metres; index = z * N + x.
/// Bigger grids (256, 512) mirror-tile the 128 m forest so the content stays realistic for benchmarks.
/// </summary>
public sealed class Grid
{
    public int N { get; }
    public int Count => N * N;
    /// <summary>Terrain height at the cell centre (m).</summary>
    public float[] H { get; }
    /// <summary>Forest density 0 (open) .. 1 (deep forest).</summary>
    public float[] Forest { get; }
    /// <summary>Relative mobility 0..1 (1 = open ground; deep forest ~0.15; inside a trunk ~0.05).</summary>
    public float[] K { get; }
    /// <summary>Determination 0..1 (clearing = 1).</summary>
    public float[] D { get; }
    /// <summary>Harmonic-mean mobility of the edge to the east (x+1) and to the south (z+1) neighbour.</summary>
    public float[] KEast { get; }
    public float[] KSouth { get; }

    private Grid(int n)
    {
        N = n;
        H = new float[n * n]; Forest = new float[n * n]; K = new float[n * n]; D = new float[n * n];
        KEast = new float[n * n]; KSouth = new float[n * n];
    }

    public static Grid FromWorld(WorldData world, int n, bool flatTerrain = false)
    {
        const int b = 128;
        var baseGrid = BuildBase(world);
        var g = new Grid(n);
        for (int z = 0; z < n; z++)
        {
            int sz = Mirror(z, b);
            for (int x = 0; x < n; x++)
            {
                int sx = Mirror(x, b), si = sz * b + sx, i = z * n + x;
                g.H[i] = flatTerrain ? world.Layout.BaseHeight : baseGrid.H[si];
                g.Forest[i] = baseGrid.Forest[si];
                g.K[i] = baseGrid.K[si];
                g.D[i] = baseGrid.D[si];
            }
        }
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                g.KEast[i] = x < n - 1 ? Harmonic(g.K[i], g.K[i + 1]) : 0f;   // closed boundary
                g.KSouth[i] = z < n - 1 ? Harmonic(g.K[i], g.K[i + n]) : 0f;
            }
        }
        return g;
    }

    private static float Harmonic(float a, float b) => 2f * a * b / (a + b);

    private static int Mirror(int i, int b)
    {
        int m = i % (2 * b);
        return m < b ? m : 2 * b - 1 - m;
    }

    private sealed record Base(float[] H, float[] Forest, float[] K, float[] D);

    private static Base BuildBase(WorldData world)
    {
        const int b = 128;
        var t = world.Terrain;
        var h = new float[b * b];
        var forest = new float[b * b];
        var k = new float[b * b];
        var d = new float[b * b];
        var trunkCore = new bool[b * b];

        for (int z = 0; z < b; z++)
            for (int x = 0; x < b; x++)
                h[z * b + x] = 0.25f * (t[x, z] + t[x + 1, z] + t[x, z + 1] + t[x + 1, z + 1]);

        // Forest density: trunks splatted with a cone of radius R, normalised so the densest forest is ~1.
        const float r = 3f, norm = 2.5f;
        foreach (var tree in world.Trees)
        {
            Vector2 p = new(tree.Base.X, tree.Base.Z);
            for (int z = Math.Max(0, (int)(p.Y - r)); z <= Math.Min(b - 1, (int)(p.Y + r)); z++)
            {
                for (int x = Math.Max(0, (int)(p.X - r)); x <= Math.Min(b - 1, (int)(p.X + r)); x++)
                {
                    float dist = Vector2.Distance(p, new Vector2(x + 0.5f, z + 0.5f));
                    if (dist < r) forest[z * b + x] += (1f - dist / r) / norm;
                    if (dist < tree.Radius) trunkCore[z * b + x] = true;
                }
            }
        }

        var l = world.Layout;
        for (int z = 0; z < b; z++)
        {
            for (int x = 0; x < b; x++)
            {
                int i = z * b + x;
                forest[i] = Math.Min(1f, forest[i]);
                k[i] = 1f - 0.85f * forest[i];
                if (trunkCore[i]) k[i] = 0.05f;

                // Determination: a dome over the clearing (1 near the centre, ~0.25 at its edge, 0 six metres into the
                // forest). A dome, not a plateau: a flat top would hold a thin film of miasma that never drains.
                float dist = Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), l.ClearingCenter);
                d[i] = 1f - SmoothStep(0.3f * l.ClearingRadius, l.ClearingRadius + 6f, dist);
            }
        }
        return new Base(h, forest, k, d);
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float u = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return u * u * (3f - 2f * u);
    }
}
