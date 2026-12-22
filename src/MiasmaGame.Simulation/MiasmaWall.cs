using System.Numerics;
using System.Text.Json.Serialization;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>
/// A tall wall of miasma placed by level design (Valentin, 2026-12-22): a line where something could have been otherwise,
/// so determination is below zero there and the miasma is drawn to it and stands (experiments/stroke-aim/REPORT.md).
/// </summary>
/// <param name="HalfWidth">Half its thickness across, where it is full (m); it slopes down over 2.5 m more.</param>
/// <param name="Height">How tall it stands (m).</param>
/// <param name="Closing">How fast it closes after a Cut, against the usual (1).</param>
[method: JsonConstructor]
public readonly record struct MiasmaWall(string Name, Vector2 From, Vector2 To, float Height = 3.5f, float HalfWidth = 1.5f, float Closing = 1f)
{
    private const float Slope = 2.5f;

    /// <summary>How much of the wall a place is (0..1).</summary>
    public float Share(Vector2 p)
    {
        Vector2 line = To - From;
        float along = Math.Clamp(Vector2.Dot(p - From, line) / MathF.Max(line.LengthSquared(), 1e-4f), 0f, 1f);
        return 1f - FogSight.Smooth(HalfWidth, HalfWidth + Slope, Vector2.Distance(p, From + line * along));
    }

    /// <summary>The prototype's walls: one on the way from the clearing to the hollow, one before the deep forest. Both can be walked round.</summary>
    public static IReadOnlyList<MiasmaWall> ForPrototype(WorldData world)
    {
        ArgumentNullException.ThrowIfNull(world);
        WorldLayout l = world.Layout;
        Vector2 way = Vector2.Normalize(l.HollowCenter - l.ClearingCenter), side = new(-way.Y, way.X);
        Vector2 first = l.ClearingCenter + way * 29f;
        return
        [
            new("way to the hollow", first - side * 9f, first + side * 9f),
            new("before the deep forest", new Vector2(52f, 56f), new Vector2(56f, 72f), 4f, Closing: 1.3f),
        ];
    }

    /// <summary>How fast the miasma closes along a line, against the usual: the fastest of the walls it crosses.</summary>
    public static float ClosingAlong(IReadOnlyList<MiasmaWall> walls, Vector2 from, Vector2 to)
    {
        ArgumentNullException.ThrowIfNull(walls);
        float closing = 1f;
        foreach (MiasmaWall wall in walls)
        {
            for (int k = 0; k <= 16; k++)
            {
                if (wall.Share(Vector2.Lerp(from, to, k / 16f)) < 0.5f) continue;
                closing = MathF.Max(closing, wall.Closing);
                break;
            }
        }
        return closing;
    }
}
