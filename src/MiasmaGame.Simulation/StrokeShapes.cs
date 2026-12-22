using System.Numerics;

namespace MiasmaGame.Simulation;

/// <summary>What a stroke drawn while concentrating means.</summary>
public enum StrokeKind
{
    /// <summary>Not a known shape.</summary>
    None,
    /// <summary>A straight line: Cut.</summary>
    Line,
    /// <summary>A closed ring (Whirl; it does nothing yet).</summary>
    Circle,
    /// <summary>Back and forth, at least twice (Turn; it does nothing yet).</summary>
    Zigzag,
    /// <summary>Pressed and held without moving (Anchor; it does nothing yet).</summary>
    Point,
}

/// <summary>
/// Recognises the shape of a stroke whatever its size, speed and the tremble of the hand (Valentin, 2026-12-21: the
/// shape chooses the ability). Points are in shares of the screen's height, so it is the same at any resolution.
/// When in doubt it is <see cref="StrokeKind.None"/>: a Cut nobody asked for is worse than drawing again.
/// </summary>
public static class StrokeShapes
{
    /// <summary>Smallest line, and smallest ring or zigzag (its larger side), in shares of the screen's height.</summary>
    public const float ShortestLine = 0.08f, SmallestShape = 0.08f;
    /// <summary>A held point stays within this and lasts at least this long (real seconds).</summary>
    public const float PointRadius = 0.025f, PointSeconds = 0.4f;

    private const int Samples = 48;

    public static StrokeKind Recognize(IReadOnlyList<Vector2> points, float seconds = 0f)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0) return StrokeKind.None;
        Vector2 low = points[0], high = points[0];
        foreach (Vector2 p in points) (low, high) = (Vector2.Min(low, p), Vector2.Max(high, p));
        float size = Vector2.Distance(low, high);
        if (size <= 2f * PointRadius) return seconds >= PointSeconds ? StrokeKind.Point : StrokeKind.None;
        if (points.Count < 2) return StrokeKind.None;

        Vector2[] path = Smooth(Resample(points));
        if (IsLine(path)) return StrokeKind.Line;
        if (MathF.Max(high.X - low.X, high.Y - low.Y) < SmallestShape) return StrokeKind.None;
        if (IsCircle(path)) return StrokeKind.Circle;
        return IsZigzag(path, size) ? StrokeKind.Zigzag : StrokeKind.None;
    }

    private static bool IsLine(Vector2[] path)
    {
        Vector2 a = path[0], way = path[^1] - a;
        float chord = way.Length();
        if (chord < ShortestLine) return false;
        way /= chord;
        float left = 0f, right = 0f, back = 0f, furthest = 0f;
        foreach (Vector2 p in path)
        {
            Vector2 o = p - a;
            float off = o.X * way.Y - o.Y * way.X, along = Vector2.Dot(o, way);
            (left, right) = (MathF.Min(left, off), MathF.Max(right, off));
            furthest = MathF.Max(furthest, along);
            back = MathF.Max(back, furthest - along);
        }
        // A hand bows a line; what bends more than this, or turns back, is something else.
        return right - left <= 0.13f * chord && back <= 0.08f * chord && furthest <= 1.08f * chord;
    }

    private static bool IsCircle(Vector2[] path)
    {
        Vector2 centre = Vector2.Zero;
        foreach (Vector2 p in path) centre += p / path.Length;
        float mean = 0f;
        foreach (Vector2 p in path) mean += Vector2.Distance(p, centre) / path.Length;
        float spread = 0f, swept = 0f;
        for (int k = 0; k < path.Length; k++)
        {
            float d = Vector2.Distance(path[k], centre) - mean;
            spread += d * d / path.Length;
            if (k > 0) swept += Angle(path[k - 1] - centre, path[k] - centre);
        }
        // Nearly all the way round, or a bit more; ends that nearly meet; about as round as a hand makes it.
        return MathF.Abs(swept) is > 290f and < 500f && MathF.Sqrt(spread) < 0.24f * mean && Vector2.Distance(path[0], path[^1]) < 1.1f * mean;
    }

    private static bool IsZigzag(Vector2[] path, float size)
    {
        // Its corners: what is left when everything smaller than a tenth of it is straightened.
        var corners = new List<int> { 0 };
        Split(path, 0, path.Length - 1, 0.1f * size, corners);
        corners.Add(path.Length - 1);
        int turns = 0;
        float last = 0f;
        for (int k = 1; k + 1 < corners.Count; k++)
        {
            Vector2 into = path[corners[k]] - path[corners[k - 1]], onto = path[corners[k + 1]] - path[corners[k]];
            float angle = Angle(into, onto);
            // Sharp turns, one to each side.
            if (MathF.Abs(angle) < 60f || MathF.Min(into.Length(), onto.Length()) < 0.15f * size) return false;
            if (turns > 0 && MathF.Sign(angle) == MathF.Sign(last)) return false;
            last = angle;
            turns++;
        }
        return turns >= 2;
    }

    private static void Split(Vector2[] path, int a, int b, float tolerance, List<int> corners)
    {
        Vector2 way = path[b] - path[a];
        float length = way.Length(), worst = 0f;
        int at = -1;
        for (int k = a + 1; k < b; k++)
        {
            Vector2 o = path[k] - path[a];
            float d = length < 1e-5f ? o.Length() : MathF.Abs(o.X * way.Y - o.Y * way.X) / length;
            if (d > worst) (worst, at) = (d, k);
        }
        if (at < 0 || worst <= tolerance) return;
        Split(path, a, at, tolerance, corners);
        corners.Add(at);
        Split(path, at, b, tolerance, corners);
    }

    private static float Angle(Vector2 a, Vector2 b) => MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b)) * 180f / MathF.PI;

    /// <summary>The same number of points at equal distances, however fast each part was drawn.</summary>
    private static Vector2[] Resample(IReadOnlyList<Vector2> points)
    {
        float total = 0f;
        for (int k = 1; k < points.Count; k++) total += Vector2.Distance(points[k - 1], points[k]);
        var path = new Vector2[Samples];
        path[0] = points[0];
        float step = total / (Samples - 1), walked = 0f;
        int next = 1;
        for (int k = 1; k < points.Count && next < Samples; k++)
        {
            float length = Vector2.Distance(points[k - 1], points[k]);
            while (next < Samples && walked + length >= next * step && length > 0f)
            {
                path[next] = Vector2.Lerp(points[k - 1], points[k], (next * step - walked) / length);
                next++;
            }
            walked += length;
        }
        for (; next < Samples; next++) path[next] = points[^1];
        return path;
    }

    // The hand's tremble, averaged out.
    private static Vector2[] Smooth(Vector2[] path)
    {
        var smooth = new Vector2[path.Length];
        for (int k = 0; k < path.Length; k++)
        {
            int reach = Math.Min(2, Math.Min(k, path.Length - 1 - k));
            Vector2 sum = Vector2.Zero;
            for (int j = -reach; j <= reach; j++) sum += path[k + j];
            smooth[k] = sum / (2 * reach + 1);
        }
        return smooth;
    }
}
