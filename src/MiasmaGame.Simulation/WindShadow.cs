using System.Numerics;

namespace MiasmaGame.Simulation;

/// <summary>
/// The places a wind node does not reach because something stands in its way: rocks, thick trunks, rises of the ground
/// (design note "Refuges": where the player breathes and plans). Worked out once when the level is laid; each step only
/// reads it. A wind that turns has it for several headings and blends the two nearest.
/// </summary>
public sealed class WindShadow
{
    // A thing shelters for this many times its height, up to a limit (m); what it lets through right behind it.
    private const float LengthPerHeight = 4f, Longest = 14f, Leak = 0.08f;
    // Lower than this it stops nothing (m).
    private const float Lowest = 0.8f;
    private const int Headings = 24;

    private readonly float[][] _open;
    private readonly bool _turns;

    public WindShadow(MiasmaGrid grid, WindNode node)
    {
        ArgumentNullException.ThrowIfNull(grid);
        (Vector2 min, Vector2 max) = node.Bounds;
        X0 = Math.Max(0, (int)MathF.Floor(min.X));
        Z0 = Math.Max(0, (int)MathF.Floor(min.Y));
        X1 = Math.Min(grid.Size - 1, (int)MathF.Ceiling(max.X));
        Z1 = Math.Min(grid.Size - 1, (int)MathF.Ceiling(max.Y));
        _turns = node.Kind == WindKind.Gust;
        _open = new float[_turns ? Headings : 1][];
        for (int k = 0; k < _open.Length; k++) _open[k] = Build(grid, node, _turns ? MathF.Tau * k / Headings : node.Direction);
    }

    public int X0 { get; }
    public int X1 { get; }
    public int Z0 { get; }
    public int Z1 { get; }

    /// <summary>Share of the wind (0..1) that reaches a cell within the node's bounds, blowing with a heading (radians).</summary>
    public float Open(int x, int z, float heading)
    {
        int i = (z - Z0) * (X1 - X0 + 1) + x - X0;
        if (!_turns) return _open[0][i];
        float at = heading / MathF.Tau;
        at = (at - MathF.Floor(at)) * Headings;
        int k = Math.Min((int)at, Headings - 1);
        float share = at - k;
        return _open[k][i] * (1f - share) + _open[(k + 1) % Headings][i] * share;
    }

    private float[] Build(MiasmaGrid grid, WindNode node, float heading)
    {
        int width = X1 - X0 + 1, depth = Z1 - Z0 + 1;
        var raw = new float[width * depth];
        for (int z = Z0; z <= Z1; z++)
        {
            for (int x = X0; x <= X1; x++) raw[(z - Z0) * width + x - X0] = OpenAt(grid, node, x, z, heading);
        }
        // Soft edges: the wind closes in behind what stopped it.
        var soft = new float[raw.Length];
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                float sum = 0f, weight = 0f;
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (x + dx < 0 || z + dz < 0 || x + dx >= width || z + dz >= depth) continue;
                        float w = dx == 0 && dz == 0 ? 4f : dx == 0 || dz == 0 ? 1f : 0.5f;
                        sum += w * raw[(z + dz) * width + x + dx];
                        weight += w;
                    }
                }
                soft[z * width + x] = sum / weight;
            }
        }
        return soft;
    }

    private static float OpenAt(MiasmaGrid grid, WindNode node, int x, int z, float heading)
    {
        var at = new Vector2(x + 0.5f, z + 0.5f);
        float ground = grid.Ground[grid.Index(x, z)], open = 1f;
        Vector2 p = at;
        for (float far = 0.5f; far <= Longest; far += 0.5f)
        {
            Vector2 from = node.Upwind(p, heading);
            if (from == Vector2.Zero) break;
            Vector2 next = p + from * 0.5f;
            // Back at the centre of a wind that blows out of it: nothing was in the way.
            if (node.To is null && node.Kind is WindKind.Breath or WindKind.Burst && Vector2.Distance(next, node.Center) < 0.5f) break;
            p = next;
            var (cx, cz) = MiasmaGrid.CellOf(p);
            if (!grid.Contains(cx, cz)) break;
            float height = grid.Top[grid.Index(cx, cz)] - ground;
            if (height < Lowest) continue;
            float reach = MathF.Min(Longest, LengthPerHeight * height);
            if (far >= reach) continue;
            open = MathF.Min(open, Leak + (1f - Leak) * FogSight.Smooth(0.4f, 1f, far / reach));
        }
        return open;
    }
}
