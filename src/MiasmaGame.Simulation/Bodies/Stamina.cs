namespace MiasmaGame.Simulation.Bodies;

/// <summary>
/// Breath for efforts: running, climbing, hanging (Valentin, 2026-12-21: it comes back by itself, soon, when making none).
/// Once empty there is no running until part of it is back, so it does not flicker on and off.
/// </summary>
public sealed class Stamina(float max = 100f)
{
    /// <summary>Seconds after an effort before it starts coming back.</summary>
    public float RestDelay { get; set; } = 0.7f;
    /// <summary>Per second, walking; standing still it is <see cref="StillFactor"/> times as fast.</summary>
    public float Recovery { get; set; } = 13f;
    public float StillFactor { get; set; } = 2f;
    /// <summary>Share that has to be back after running out before it can run again.</summary>
    public float BackAt { get; set; } = 0.3f;

    private float _rest;

    public float Max { get; private set; } = max;
    public float Current { get; private set; } = max;
    public float Share => Current / Max;
    /// <summary>Out of breath: it ran out and is not back yet.</summary>
    public bool Winded { get; private set; }
    /// <summary>Making an effort in the last moment.</summary>
    public bool Working => _rest > 0f;

    /// <summary>More or less of it, keeping the share.</summary>
    public void Resize(float max)
    {
        Current = Share * max;
        Max = max;
    }

    public void Refill()
    {
        Current = Max;
        Winded = false;
        _rest = 0f;
    }

    public bool Has(float amount) => Current >= amount;

    /// <summary>Takes what there is; false if it was not enough.</summary>
    public bool Spend(float amount)
    {
        if (amount <= 0f) return true;
        bool enough = Current >= amount;
        Current = MathF.Max(0f, Current - amount);
        if (Current <= 0f) Winded = true;
        _rest = RestDelay;
        return enough;
    }

    /// <summary>One step of time, after the efforts of that step.</summary>
    public void Update(float dt, bool still)
    {
        if (_rest > 0f)
        {
            _rest -= dt;
            return;
        }
        Current = MathF.Min(Max, Current + Recovery * (still ? StillFactor : 1f) * dt);
        if (Winded && Share >= BackAt) Winded = false;
    }
}
