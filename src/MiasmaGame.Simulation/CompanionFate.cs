namespace MiasmaGame.Simulation;

public enum CompanionState
{
    /// <summary>On its feet: dissolution rises and falls as the player's does.</summary>
    Standing,
    /// <summary>Dissolved or out of life, and down: it can be rescued unharmed.</summary>
    Fallen,
    /// <summary>Too late to be unharmed: the scars spread. It can still be rescued, but they stay.</summary>
    Assimilating,
    /// <summary>Gone for good.</summary>
    Lost,
}

/// <summary>Tuning of <see cref="CompanionFate"/>.</summary>
/// <param name="RescueSeconds">Time to rescue it before the scars start.</param>
/// <param name="AssimilationSeconds">Time the scars take to cover it; then it is lost.</param>
/// <param name="HelpSeconds">How long somebody has to help it for it to get up.</param>
/// <param name="HelpThickness">Thickness (m) of miasma over it from which it cannot be helped: clear it first.</param>
/// <param name="RescuedAt">Dissolution (0..1) it gets up with, at most.</param>
/// <param name="RescuedHealth">Share of its life (0..1) it gets up with, at least.</param>
public sealed record CompanionFateSettings(
    float RescueSeconds = 20f,
    float AssimilationSeconds = 15f,
    float HelpSeconds = 2f,
    float HelpThickness = 0.3f,
    float RescuedAt = 0.6f,
    float RescuedHealth = 0.4f)
{
    public static readonly CompanionFateSettings Default = new();
}

/// <summary>
/// What the miasma does to a companion (Valentin, 2026-12-22): it dissolves like the player; at the top it falls and
/// there is a limited time to rescue it; then the scars of the miasma spread as it is assimilated, until it disappears
/// for good. Scars never go away. Deterministic, no engine dependency.
/// </summary>
/// <param name="scars">Scars it already comes with (0..1).</param>
public sealed class CompanionFate(CompanionFateSettings? settings = null, DissolutionSettings? dissolution = null, float scars = 0f)
{
    private readonly CompanionFateSettings _settings = settings ?? CompanionFateSettings.Default;
    private readonly float _scarsAtFirst = scars;
    private float _down, _scarsBefore;

    public Dissolution Dissolution { get; } = new(dissolution);

    /// <summary>Its life: with none left it falls too, and is rescued the same way (provisional, Milestone 7).</summary>
    public Health Health { get; } = new();

    public CompanionState State { get; private set; } = CompanionState.Standing;

    /// <summary>Share of the body (0..1) covered by scars.</summary>
    public float Scars { get; private set; } = scars;

    /// <summary>How far the rescue has got (0..1).</summary>
    public float Help { get; private set; }

    public bool IsDown => State is CompanionState.Fallen or CompanionState.Assimilating;

    /// <summary>Seconds left in the present stage: until the scars start, or until it is lost. 0 when not down.</summary>
    public float SecondsLeft => State switch
    {
        CompanionState.Fallen => _settings.RescueSeconds - _down,
        CompanionState.Assimilating => _settings.RescueSeconds + _settings.AssimilationSeconds - _down,
        _ => 0f,
    };

    /// <summary>Is the miasma over it thin enough to help it?</summary>
    public bool CanBeHelped(float thickness) => IsDown && thickness < _settings.HelpThickness;

    /// <summary>Advances <paramref name="dt"/> seconds in a layer this thick; <paramref name="helped"/>: somebody is helping it up.</summary>
    public void Update(float thickness, float feetAboveGround, float dt, bool helped = false)
    {
        if (!(dt > 0f) || float.IsInfinity(dt) || State == CompanionState.Lost) return;
        if (!float.IsFinite(thickness)) thickness = 0f;
        if (State == CompanionState.Standing)
        {
            Dissolution.Update(thickness, feetAboveGround, dt);
            if (!Dissolution.Assimilated && !Health.Empty) return;
            State = CompanionState.Fallen;
            _down = 0f;
            _scarsBefore = Scars;
            Help = 0f;
            return;
        }

        Help = helped && CanBeHelped(thickness) ? Help + dt / _settings.HelpSeconds : MathF.Max(0f, Help - dt / _settings.HelpSeconds);
        if (Help >= 1f)
        {
            Help = 0f;
            State = CompanionState.Standing;
            Dissolution.Set(MathF.Min(Dissolution.Value, _settings.RescuedAt));
            Health.RaiseTo(_settings.RescuedHealth);
            return;
        }
        _down += dt;
        if (_down < _settings.RescueSeconds) return;
        State = CompanionState.Assimilating;
        float share = Math.Clamp((_down - _settings.RescueSeconds) / _settings.AssimilationSeconds, 0f, 1f);
        Scars = _scarsBefore + (1f - _scarsBefore) * share;
        if (share >= 1f) State = CompanionState.Lost;
    }

    /// <summary>Back on its feet and as it came, scars too (level reset, debug).</summary>
    public void Reset()
    {
        State = CompanionState.Standing;
        Scars = _scarsAtFirst;
        Help = 0f;
        _down = 0f;
        Dissolution.Reset();
        Health.Reset();
    }
}
