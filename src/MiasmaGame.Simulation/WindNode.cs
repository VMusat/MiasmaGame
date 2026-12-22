using System.Numerics;
using System.Text.Json.Serialization;

namespace MiasmaGame.Simulation;

/// <summary>What a wind node does to the miasma around it.</summary>
public enum WindKind
{
    /// <summary>Turns it around the centre; its strength rises and falls with the period.</summary>
    Swirl,
    /// <summary>Breathes: pushes it out (clears the place) and pulls it back in (piles it up), in turns.</summary>
    Breath,
    /// <summary>Blows across in one direction that turns slowly, in gusts.</summary>
    Gust,
    /// <summary>
    /// A tide: pushes it out one way (a tongue of miasma advancing), then pulls it back, in turns. For edges where
    /// the miasma should reach for a path and withdraw again.
    /// </summary>
    Tide,
    /// <summary>A current: carries it along the line from <see cref="WindNode.Center"/> to <see cref="WindNode.To"/>, with a slight pulse.</summary>
    Current,
    /// <summary>A burst: still for most of the cycle, then one short hard push (along the line if it has one, or outward).</summary>
    Burst,
    /// <summary>A chimney: draws it in all the time. With a rising <see cref="MiasmaSink"/> at its centre it goes up from there.</summary>
    Chimney,
}

/// <summary>
/// A place where the miasma's own wind blows harder (Valentin, 2026-12-21): level design puts them where there is a
/// lot of miasma, so it keeps moving in cycles that clear and fill places. Every value is a pure function of the
/// simulated time: deterministic, and Read can show it coming.
/// </summary>
/// <param name="Name">For logs and debugging.</param>
/// <param name="Center">World position (X, Z).</param>
/// <param name="Radius">Reach (m); the wind fades to zero at the rim. Current and Burst with a line: reach to each side of it.</param>
/// <param name="Kind">What it does.</param>
/// <param name="Strength">Peak wind speed (m/s).</param>
/// <param name="Period">Length of one cycle (s of miasma time).</param>
/// <param name="Phase">Where in its cycle it starts (0..1).</param>
/// <param name="Direction">Gust and Tide: direction in radians (0 = +X; Gust's turns slowly). Swirl: +1 counter-clockwise,
/// −1 clockwise.</param>
/// <param name="To">Current and Burst: where the line ends.</param>
/// <param name="Sheltered">Rocks, thick trunks and rises of the ground stop it: behind them there is a wind shadow.</param>
[method: JsonConstructor]
public readonly record struct WindNode(string Name, Vector2 Center, float Radius, WindKind Kind, float Strength, float Period,
    float Phase = 0f, float Direction = 1f, Vector2? To = null, bool Sheltered = false)
{
    /// <summary>Share of a burst's cycle in which it blows.</summary>
    public const float BurstShare = 0.14f;

    /// <summary>Radians a gust's direction turns per cycle.</summary>
    public const float GustTurn = 0.15f * MathF.Tau;

    private bool HasLine => To is not null && (Kind is WindKind.Current or WindKind.Burst);

    /// <summary>The corners of what it reaches.</summary>
    public (Vector2 Min, Vector2 Max) Bounds
    {
        get
        {
            Vector2 end = To ?? Center, reach = new(Radius);
            return (Vector2.Min(Center, end) - reach, Vector2.Max(Center, end) + reach);
        }
    }

    /// <summary>
    /// How hard it blows at a time, as a share of its strength: −1..1 where it goes back and forth, 0..1 otherwise.
    /// </summary>
    public float Pulse(float time)
    {
        float turns = time / Period + Phase, cycle = MathF.Tau * turns;
        switch (Kind)
        {
            case WindKind.Swirl: return 0.55f + 0.45f * MathF.Sin(cycle);
            case WindKind.Breath or WindKind.Tide: return MathF.Sin(cycle);
            case WindKind.Current: return 0.7f + 0.3f * MathF.Sin(cycle);
            case WindKind.Chimney: return 1f;
            case WindKind.Burst:
            {
                float at = turns - MathF.Floor(turns);
                return at < BurstShare ? MathF.Sin(MathF.PI * at / BurstShare) : 0f;
            }
            default:
            {
                float gust = MathF.Max(0f, MathF.Sin(cycle));
                return gust * gust;
            }
        }
    }

    /// <summary>Where a gust or a tide blows at a time (radians).</summary>
    public float Heading(float time) =>
        Kind == WindKind.Gust ? Direction + 0.15f * (MathF.Tau * (time / Period + Phase)) : Direction;

    /// <summary>Wind (m/s) this node blows at a point at a time, with nothing in the way.</summary>
    public Vector2 WindAt(Vector2 point, float time)
    {
        if (HasLine) return Along(point, To!.Value, time);
        Vector2 offset = point - Center;
        float distance = offset.Length();
        if (distance >= Radius || distance < 1e-3f) return Vector2.Zero;
        // Zero at the centre and the rim, strongest at about a third of the radius.
        float falloff = MathF.Min(1f, distance / (0.3f * Radius)) * (1f - distance / Radius);
        float cycle = MathF.Tau * (time / Period + Phase);
        Vector2 outward = offset / distance;
        switch (Kind)
        {
            case WindKind.Swirl:
            {
                float pulse = 0.55f + 0.45f * MathF.Sin(cycle);
                return new Vector2(-outward.Y, outward.X) * (MathF.Sign(Direction) * Strength * pulse * falloff);
            }
            case WindKind.Breath:
                return outward * (Strength * MathF.Sin(cycle) * falloff);
            case WindKind.Tide:
            {
                (float sin, float cos) = MathF.SinCos(Direction);
                return new Vector2(cos, sin) * (Strength * MathF.Sin(cycle) * falloff);
            }
            case WindKind.Burst:
                return outward * (Strength * Pulse(time) * falloff);
            case WindKind.Chimney:
                return outward * (-Strength * falloff);
            default:
            {
                float gust = MathF.Max(0f, MathF.Sin(cycle));
                (float sin, float cos) = MathF.SinCos(Direction + 0.15f * cycle);
                return new Vector2(cos, sin) * (Strength * gust * gust * (1f - distance / Radius));
            }
        }
    }

    // Along the line, strongest on it; it dies out past the ends.
    private Vector2 Along(Vector2 point, Vector2 to, float time)
    {
        Vector2 line = to - Center;
        float length = line.Length();
        if (length < 1e-3f) return Vector2.Zero;
        Vector2 way = line / length;
        float along = Math.Clamp(Vector2.Dot(point - Center, way), 0f, length);
        float across = Vector2.Distance(point, Center + way * along) / Radius;
        return across >= 1f ? Vector2.Zero : way * (Strength * Pulse(time) * (1f - across * across));
    }

    /// <summary>
    /// Where the wind comes from at a point (unit vector), or zero if it does not blow there. For what goes back and
    /// forth, where it comes from on its way out.
    /// </summary>
    public Vector2 Upwind(Vector2 point, float heading)
    {
        Vector2 offset = point - Center;
        float distance = offset.Length();
        Vector2 outward = distance > 1e-3f ? offset / distance : Vector2.Zero;
        if (HasLine) return Vector2.Normalize(Center - To!.Value);
        return Kind switch
        {
            WindKind.Swirl => new Vector2(outward.Y, -outward.X) * MathF.Sign(Direction),
            WindKind.Breath or WindKind.Burst => -outward,
            WindKind.Chimney => outward,
            _ => -new Vector2(MathF.Cos(heading), MathF.Sin(heading)),
        };
    }
}
