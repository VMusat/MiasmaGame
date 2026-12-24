using System.Numerics;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>
/// Whom it goes for (Valentin, 2026-12-23: the most isolated). Being near and making noise also count, and it keeps the
/// one it has unless another is clearly better. Whoever is up out of its reach comes last.
/// </summary>
public static class PreyChoice
{
    /// <summary>With nobody this near (m) one is as alone as can be.</summary>
    public const float Alone = 12f;

    /// <summary>The best of those it knows about, or -1.</summary>
    /// <param name="known">Who it could go for now.</param>
    /// <param name="raised">Who is up on something.</param>
    /// <param name="current">Whom it is after, or -1.</param>
    /// <param name="shared">Whom the other one of a pair is after, or -1.</param>
    public static int Pick(Vector2 from, IReadOnlyList<StalkerPrey> people, ReadOnlySpan<bool> known, ReadOnlySpan<bool> raised, int current, StalkerTuning tuning, int shared = -1)
    {
        ArgumentNullException.ThrowIfNull(people);
        ArgumentNullException.ThrowIfNull(tuning);
        (int best, float most) = (-1, float.MinValue);
        for (int k = 0; k < people.Count && k < known.Length; k++)
        {
            if (!known[k] || !people[k].There) continue;
            float score = Score(from, people, k, tuning) + (k == current ? tuning.Keeps : 0f) + (k == shared ? tuning.Keeps : 0f) - (raised[k] ? 2f : 0f);
            if (score > most) (best, most) = (k, score);
        }
        return best;
    }

    public static float Score(Vector2 from, IReadOnlyList<StalkerPrey> people, int who, StalkerTuning tuning)
    {
        ArgumentNullException.ThrowIfNull(people);
        ArgumentNullException.ThrowIfNull(tuning);
        float apart = Alone;
        for (int k = 0; k < people.Count; k++)
        {
            if (k != who && people[k].There) apart = MathF.Min(apart, Vector2.Distance(people[k].Flat, people[who].Flat));
        }
        float near = 1f - Math.Clamp(Vector2.Distance(from, people[who].Flat) / tuning.Sight, 0f, 1f);
        return tuning.ForAlone * apart / Alone + tuning.ForNear * near + tuning.ForNoise * Math.Clamp(people[who].Speed / 7f, 0f, 1f);
    }
}
