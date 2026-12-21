using System.Numerics;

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
}

/// <summary>
/// A place where the miasma's own wind blows harder (Valentin, 2026-12-21): level design puts them where there is a
/// lot of miasma, so it keeps moving in cycles that clear and fill places. Every value is a pure function of the
/// simulated time: deterministic, and Read can show it coming.
/// </summary>
/// <param name="Name">For logs and debugging.</param>
/// <param name="Center">World position (X, Z).</param>
/// <param name="Radius">Reach (m); the wind fades to zero at the rim.</param>
/// <param name="Kind">What it does.</param>
/// <param name="Strength">Peak wind speed (m/s).</param>
/// <param name="Period">Length of one cycle (s of miasma time).</param>
/// <param name="Phase">Where in its cycle it starts (0..1).</param>
/// <param name="Direction">Gust and Tide: direction in radians (0 = +X; Gust's turns slowly). Swirl: +1 counter-clockwise,
/// −1 clockwise.</param>
public readonly record struct WindNode(string Name, Vector2 Center, float Radius, WindKind Kind, float Strength, float Period,
    float Phase = 0f, float Direction = 1f)
{
    /// <summary>Wind (m/s) this node blows at a point at a time.</summary>
    public Vector2 WindAt(Vector2 point, float time)
    {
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
            default:
            {
                float gust = MathF.Max(0f, MathF.Sin(cycle));
                (float sin, float cos) = MathF.SinCos(Direction + 0.15f * cycle);
                return new Vector2(cos, sin) * (Strength * gust * gust * (1f - distance / Radius));
            }
        }
    }
}
