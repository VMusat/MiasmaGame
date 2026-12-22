using System.Numerics;

namespace MiasmaGame.Simulation;

/// <summary>
/// How much of the light the miasma stops, per metre, as the fog on screen draws it (shaders/miasma_fog.gdshader): the
/// same formula and the same values, so a stroke touches what the eye sees.
/// </summary>
public sealed record FogSight(float BaseDensity = 1.6f, float ThinShare = 0.35f, float SoftTop = 0.2f,
    float HighDensity = 0.17f, float HighFade = 0.6f, float HighGap = 1.2f)
{
    /// <summary>Extinction (1/m) at a height, given the ground, the harmful layer's thickness and the haze's top there.</summary>
    public float At(float y, float ground, float thickness, float high)
    {
        float top = ground + thickness;
        float present = Smooth(0.02f, 0.06f, thickness);
        float density = 0f;
        if (y >= ground - 0.3f && present > 0f)
            density = BaseDensity * float.Lerp(ThinShare, 1f, Smooth(0.1f, 1.5f, thickness)) * (1f - Smooth(top - SoftTop, top + SoftTop, y)) * present;
        if (y >= top)
        {
            float above = Math.Clamp((y - top) / MathF.Max(high - top, 0.01f), 0f, 1f);
            density += HighDensity * (1f - Smooth(HighFade, 1f, above)) * Smooth(0.3f, 1f, high - top)
                * float.Lerp(1f, Smooth(0f, HighGap, y - top), present);
        }
        return density;
    }

    internal static float Smooth(float from, float to, float v)
    {
        float t = Math.Clamp((v - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

/// <summary>What one point of a stroke touches.</summary>
/// <param name="At">World position.</param>
/// <param name="Miasma">It is miasma (either layer), not ground, rock or empty air at the end of the reach.</param>
public readonly record struct StrokeHit(Vector3 At, bool Miasma);

/// <summary>How a straight stroke is read, by its slant on the screen (Valentin, 2026-12-21).</summary>
public enum CutReading
{
    /// <summary>Upright: a way ahead, like tearing a curtain.</summary>
    Forward,
    /// <summary>Level: along what it touches.</summary>
    Across,
    /// <summary>In between.</summary>
    Slanted,
}

/// <summary>A Cut worked out from a stroke, before doing it: the same thing the preview shows.</summary>
/// <param name="From">Start on the map (X, Z).</param>
/// <param name="Share">How much of its line runs through harmful miasma (0..1); 0 = it cuts nothing.</param>
/// <param name="Thickness">Mean thickness (m) of the harmful miasma along it, where there is any.</param>
public readonly record struct CutPlan(Vector2 From, Vector2 To, CutReading Reading, float Share, float Thickness)
{
    public float Length => Vector2.Distance(From, To);
    public bool Empty => Share <= 0f;
}

/// <summary>Reach and size of a Cut.</summary>
/// <param name="Reach">Farthest from the player a stroke touches (m).</param>
/// <param name="Shortest">Shortest and longest way ahead: a short upright stroke and a long one.</param>
public sealed record CutShape(float Reach = 25f, float Shortest = 8f, float Longest = 18f)
{
    /// <summary>Slant (degrees from level) up to which a stroke is level, and from which it is upright.</summary>
    public float LevelUpTo { get; init; } = 30f;
    public float UprightFrom { get; init; } = 60f;
    /// <summary>Share of the screen's height of a short and of a long upright stroke.</summary>
    public float ShortStroke { get; init; } = 0.12f;
    public float LongStroke { get; init; } = 0.55f;
    /// <summary>How far (m) a stroke that nearly touches a mass of miasma is drawn to it.</summary>
    public float Snap { get; init; } = 2.5f;
}

/// <summary>
/// Where strokes land (Valentin, 2026-12-22; experiments/stroke-aim/REPORT.md): on the miasma one sees, the harmless haze
/// included, since most of a wall's middle is haze; what is cut is the harmful miasma under it. Pure and deterministic.
/// </summary>
public sealed class StrokeAim(MiasmaSimulation simulation, float[] hazeTop, FogSight sight, CutShape shape)
{
    /// <summary>Thickness (m) from which the harmful layer counts as something to cut.</summary>
    public const float Harmful = 0.15f;

    private const float Stride = 0.25f;
    // Half the light gone: that is where the eye puts the surface of a fog.
    private const float Surface = 0.7f;

    /// <summary>
    /// What the ray of a point of the screen touches: the miasma where half the light is lost, or before that the ground
    /// or something solid (<paramref name="solidAt"/>, metres along the ray); otherwise the end of the reach.
    /// </summary>
    public StrokeHit Touch(Vector3 eye, Vector3 direction, Vector3 player, float solidAt = float.MaxValue)
    {
        float light = 0f, firstFog = -1f;
        var from = new Vector2(player.X, player.Z);
        Vector3 at = eye;
        for (float s = 0f; s < 80f; s += Stride)
        {
            Vector3 p = eye + direction * s;
            var flat = new Vector2(p.X, p.Z);
            float ground = Sample(simulation.Grid.Ground, flat);
            if (Vector2.Distance(flat, from) > shape.Reach && s > 6f) break;
            at = p;
            // It lands on something: miasma in front of it still counts if it can be seen at all.
            if (p.Y <= ground || s >= solidAt) return firstFog >= 0f && light > 0.25f * Surface ? new(eye + direction * firstFog, true) : new(p with { Y = MathF.Max(p.Y, ground) }, false);
            // The haze round the camera is looked through, not at.
            if (s < 3f) continue;
            float density = sight.At(p.Y, ground, Sample(simulation.Density, flat), Sample(hazeTop, flat));
            if (density > 0.02f && firstFog < 0f) firstFog = s;
            light += density * Stride;
            if (light >= Surface) return new(p, true);
        }
        return firstFog >= 0f && light > 0.25f * Surface ? new(eye + direction * firstFog, true) : new(at, false);
    }

    /// <summary>
    /// The Cut of a straight stroke. <paramref name="stroke"/>: its first to last point on screen, in shares of the
    /// screen's height (X right, Y down); <paramref name="hits"/>: what its points touched, in order;
    /// <paramref name="ahead"/>: where the camera looks on the map; <paramref name="eye"/>: where it is.
    /// </summary>
    public CutPlan? Plan(IReadOnlyList<StrokeHit> hits, Vector2 stroke, Vector2 ahead, Vector2 eye, Vector2 player)
    {
        ArgumentNullException.ThrowIfNull(hits);
        if (hits.Count < 2 || ahead.LengthSquared() < 1e-6f) return null;
        ahead = Vector2.Normalize(ahead);
        float slant = MathF.Atan2(MathF.Abs(stroke.Y), MathF.Abs(stroke.X)) * 180f / MathF.PI;
        float forward = FogSight.Smooth(shape.LevelUpTo, shape.UprightFrom, slant);
        CutReading reading = forward <= 0f ? CutReading.Across : forward >= 1f ? CutReading.Forward : CutReading.Slanted;

        // Points that slipped through a gap to something far behind (or stopped on something near) do not count.
        float middle = Median(hits, player);
        Vector2 first = default, last = default, nearest = default;
        int kept = 0;
        float near = float.MaxValue;
        foreach (StrokeHit hit in hits)
        {
            var p = new Vector2(hit.At.X, hit.At.Z);
            float d = Vector2.Distance(p, player);
            if (reading == CutReading.Across && MathF.Abs(d - middle) > 6f) continue;
            if (kept++ == 0) first = p;
            last = p;
            if (d < near) (near, nearest) = (d, p);
        }
        Vector2 across = last - first;
        float spread = across.Length();
        // On the ground an upright stroke already runs ahead: as far as it was drawn.
        float size = float.Lerp(shape.Shortest, shape.Longest, Math.Clamp((stroke.Length() - shape.ShortStroke) / (shape.LongStroke - shape.ShortStroke), 0f, 1f));

        Vector2 from, to;
        if (reading == CutReading.Across)
        {
            if (spread < 1f) return null;
            // It bites into the mass, not just along its skin.
            Vector2 bite = ahead * 1.5f;
            (from, to) = (first + bite, last + bite);
        }
        else
        {
            // Into the screen where it was drawn: straight ahead in the middle, outwards at the sides.
            Vector2 way = Into(ahead, nearest - eye);
            Vector2 start = ToTheMass(Front(nearest, way, player), way, size);
            if (reading == CutReading.Slanted)
            {
                // Turned half way: from its low end, over to the side it was drawn to.
                var right = new Vector2(-ahead.Y, ahead.X);
                bool rises = stroke.Y < 0f;
                float side = MathF.Sign(rises ? stroke.X : -stroke.X);
                way = Vector2.Normalize(Vector2.Lerp(right * side, way, forward));
                size = float.Lerp(MathF.Max(spread, shape.Shortest), size, forward);
            }
            (from, to) = (start - way, start + way * size);
        }
        Vector2 line = to - from;
        if (line.Length() > shape.Longest) to = from + Vector2.Normalize(line) * shape.Longest;
        (float share, float thickness) = Along(from, to);
        if (share <= 0f && SnapTo(ref from, ref to)) (share, thickness) = Along(from, to);
        return new CutPlan(from, to, reading, share, thickness);
    }

    private static Vector2 Into(Vector2 ahead, Vector2 seen) =>
        seen.Length() > 1f && Vector2.Dot(Vector2.Normalize(seen), ahead) > 0.5f ? Vector2.Normalize(seen) : ahead;

    /// <summary>
    /// A wisp in front of a wall is not what one aims at: the way starts further on if it goes through clearly more
    /// miasma that way.
    /// </summary>
    private Vector2 ToTheMass(Vector2 start, Vector2 way, float length)
    {
        Vector2 best = start;
        float most = 1.3f * Amount(start, way, length);
        for (float s = 1f; s <= 8f; s += 1f)
        {
            float amount = Amount(start + way * s, way, length);
            if (simulation.DensityAt(start + way * s) >= Harmful && amount > most * 1.05f) (most, best) = (amount, start + way * s);
        }
        return best;
    }

    private float Amount(Vector2 from, Vector2 way, float length)
    {
        float sum = 0f;
        for (float s = 0f; s <= length; s += 0.5f) sum += MathF.Min(simulation.DensityAt(from + way * s), 1.5f);
        return sum;
    }

    /// <summary>
    /// The near edge of the harmful mass at a touched point: back towards the player while there is miasma, or on
    /// ahead if the haze was touched before it.
    /// </summary>
    private Vector2 Front(Vector2 touched, Vector2 way, Vector2 player)
    {
        Vector2 p = touched;
        if (simulation.DensityAt(p) >= Harmful)
        {
            for (float s = 0f; s < 6f && simulation.DensityAt(p - way * 0.5f) >= Harmful && Vector2.Dot(p - player, way) > 1f; s += 0.5f) p -= way * 0.5f;
            return p;
        }
        for (float s = 0f; s < 7f; s += 0.5f)
        {
            if (simulation.DensityAt(p + way * s) >= Harmful) return p + way * s;
        }
        return touched;
    }

    /// <summary>Moves a line that touches no miasma sideways onto a mass close by.</summary>
    private bool SnapTo(ref Vector2 from, ref Vector2 to)
    {
        Vector2 line = Vector2.Normalize(to - from), side = new(-line.Y, line.X);
        for (float s = 0.5f; s <= shape.Snap; s += 0.5f)
        {
            foreach (float sign in (ReadOnlySpan<float>)[1f, -1f])
            {
                Vector2 move = side * (s * sign);
                if (Along(from + move, to + move).Share < 0.1f) continue;
                (from, to) = (from + move, to + move);
                return true;
            }
        }
        return false;
    }

    private (float Share, float Thickness) Along(Vector2 from, Vector2 to)
    {
        int steps = Math.Max(1, (int)(Vector2.Distance(from, to) / 0.5f)), inside = 0;
        float sum = 0f;
        for (int k = 0; k <= steps; k++)
        {
            float t = simulation.DensityAt(Vector2.Lerp(from, to, (float)k / steps));
            if (t < Harmful) continue;
            inside++;
            sum += t;
        }
        return inside == 0 ? (0f, 0f) : ((float)inside / (steps + 1), sum / inside);
    }

    private static float Median(IReadOnlyList<StrokeHit> hits, Vector2 player)
    {
        var distances = new float[hits.Count];
        for (int k = 0; k < distances.Length; k++) distances[k] = Vector2.Distance(new Vector2(hits[k].At.X, hits[k].At.Z), player);
        Array.Sort(distances);
        return distances[distances.Length / 2];
    }

    /// <summary>Between cells, as the graphics card reads the textures.</summary>
    private float Sample(float[] values, Vector2 p)
    {
        int n = simulation.Grid.Size;
        float x = Math.Clamp(p.X - 0.5f, 0f, n - 1.001f), z = Math.Clamp(p.Y - 0.5f, 0f, n - 1.001f);
        int ix = (int)x, iz = (int)z, i = iz * n + ix;
        float fx = x - ix, fz = z - iz;
        return float.Lerp(float.Lerp(values[i], values[i + 1], fx), float.Lerp(values[i + n], values[i + n + 1], fx), fz);
    }
}
