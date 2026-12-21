namespace MiasmaGame.Simulation;

/// <summary>Tuning of <see cref="Dissolution"/>. Rates are per second of game time at full immersion.</summary>
/// <param name="BodyHeight">Height (m) of the body the miasma can cover.</param>
/// <param name="MistRate">Rise per second in mist (≤ 0.3 m thick): slow.</param>
/// <param name="FogRate">Rise per second in fog (~1 m): fast.</param>
/// <param name="HeartRate">Rise per second in the heart (≥ 3 m): near deadly in a few seconds.</param>
/// <param name="RecoveryRate">Fall per second outside the miasma.</param>
/// <param name="InsideFrom">Share of the body (0..1) covered from which the player counts as inside.</param>
/// <param name="AnkleShare">Share of the rate already felt with the miasma at the ankles (the rest grows with how much of the body it covers).</param>
public sealed record DissolutionSettings(
    float BodyHeight = 1.8f,
    float MistRate = 1f / 90f,
    float FogRate = 1f / 25f,
    float HeartRate = 1f / 5f,
    float RecoveryRate = 1f / 40f,
    float InsideFrom = 0.03f,
    float AnkleShare = 0.4f)
{
    public static readonly DissolutionSettings Default = new();
}

/// <summary>
/// Dissolution (vault, "Qué le hace al jugador"): instead of health, a value from 0 to 1 that rises inside the miasma,
/// faster the thicker it is and the more of the body it covers, and falls outside. Five levels of 0.2 (1 echoes,
/// 2 losing track of time, 3 hallucinations, 4 sequel, 5 assimilation); at 1 the player is assimilated.
/// Deterministic, no engine dependency.
/// </summary>
public sealed class Dissolution(DissolutionSettings? settings = null)
{
    private readonly DissolutionSettings _settings = settings ?? DissolutionSettings.Default;

    /// <summary>0 (untouched) to 1 (assimilated).</summary>
    public float Value { get; private set; }

    /// <summary>0 to 5: one level per 0.2; 5 = assimilated.</summary>
    public int Level => Math.Min(5, (int)(Value * 5f + 1e-6f));

    /// <summary>Share of the body (0..1) the miasma covered at the last update.</summary>
    public float Immersion { get; private set; }

    /// <summary>True when the miasma covered the body at the last update.</summary>
    public bool Inside => Immersion >= _settings.InsideFrom;

    public bool Assimilated => Value >= 1f;

    /// <summary>
    /// Advances <paramref name="dt"/> seconds with the base layer <paramref name="thickness"/> (m) where the player
    /// stands and its feet <paramref name="feetAboveGround"/> (m) over the ground there (a jump or a log lifts them out).
    /// </summary>
    public void Update(float thickness, float feetAboveGround, float dt)
    {
        if (!(dt > 0f) || float.IsInfinity(dt)) return; // a zero, negative or broken time step changes nothing
        if (!float.IsFinite(thickness)) thickness = 0f;
        if (!float.IsFinite(feetAboveGround)) feetAboveGround = 0f;
        DissolutionSettings s = _settings;
        float covered = Math.Clamp(thickness - Math.Max(feetAboveGround, 0f), 0f, s.BodyHeight);
        Immersion = covered / s.BodyHeight;
        if (Inside)
        {
            float rate = RateIn(thickness) * (s.AnkleShare + (1f - s.AnkleShare) * Immersion);
            Value = Math.Min(1f, Value + rate * dt);
        }
        else
        {
            Value = Math.Max(0f, Value - s.RecoveryRate * dt);
        }
    }

    /// <summary>Rise per second at full immersion in a layer this thick: mist, fog and heart, blended in between.</summary>
    public float RateIn(float thickness)
    {
        DissolutionSettings s = _settings;
        if (thickness <= 0.3f) return s.MistRate;
        if (thickness <= 1f) return s.MistRate + (s.FogRate - s.MistRate) * (thickness - 0.3f) / 0.7f;
        if (thickness <= 3f) return s.FogRate + (s.HeartRate - s.FogRate) * (thickness - 1f) / 2f;
        return s.HeartRate;
    }

    /// <summary>Back to untouched (after a respawn).</summary>
    public void Reset()
    {
        Value = 0f;
        Immersion = 0f;
    }

    /// <summary>Sets the value directly (tests and debug).</summary>
    public void Set(float value) => Value = Math.Clamp(value, 0f, 1f);
}
