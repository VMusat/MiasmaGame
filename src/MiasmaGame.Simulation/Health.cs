namespace MiasmaGame.Simulation;

/// <summary>Tuning of <see cref="Health"/>.</summary>
/// <param name="Max">All of it.</param>
/// <param name="RestRate">Points per second it recovers at a refuge; nowhere else.</param>
/// <param name="RestDelay">Seconds without a wound before resting helps.</param>
public sealed record HealthSettings(float Max = 100f, float RestRate = 2f, float RestDelay = 5f)
{
    public static readonly HealthSettings Default = new();
}

/// <summary>
/// Life, apart from dissolution (Valentin, 2026-12-23): the miasma dissolves, wounds take life. The base of what survival
/// will bring (wounds, bleeding, poison, broken bones). It does not come back by itself, only slowly at a refuge.
/// Deterministic, no engine dependency.
/// </summary>
public sealed class Health(HealthSettings? settings = null)
{
    private readonly HealthSettings _settings = settings ?? HealthSettings.Default;

    public float Current { get; private set; } = (settings ?? HealthSettings.Default).Max;

    public float Max => _settings.Max;

    /// <summary>What is left, 0..1.</summary>
    public float Share => Current / _settings.Max;

    public bool Empty => Current <= 0f;

    /// <summary>Seconds since the last wound; infinity if there was none.</summary>
    public float SinceHurt { get; private set; } = float.PositiveInfinity;

    /// <summary>Wounds so far.</summary>
    public int Wounds { get; private set; }

    /// <summary>Takes life away. Returns how much it really took.</summary>
    public float Hurt(float amount)
    {
        if (!(amount > 0f) || Empty) return 0f;
        float taken = MathF.Min(amount, Current);
        Current -= taken;
        SinceHurt = 0f;
        Wounds++;
        return taken;
    }

    /// <param name="resting">At a refuge.</param>
    public void Update(float dt, bool resting)
    {
        if (!(dt > 0f) || float.IsInfinity(dt)) return;
        SinceHurt += dt;
        if (resting && !Empty && SinceHurt >= _settings.RestDelay) Current = MathF.Min(_settings.Max, Current + _settings.RestRate * dt);
    }

    /// <summary>Gives it this share of its life if it has less (helped up).</summary>
    public void RaiseTo(float share) => Current = MathF.Max(Current, _settings.Max * Math.Clamp(share, 0f, 1f));

    public void Reset()
    {
        Current = _settings.Max;
        SinceHurt = float.PositiveInfinity;
        Wounds = 0;
    }
}
