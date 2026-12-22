namespace MiasmaGame.Simulation;

/// <summary>
/// A companion on a log over a drop (Valentin, 2026-12-22). Clumsy feet need time: being hurried (the player runs, or
/// goes off ahead) builds unease up, waiting for them calms it down. Half way they say so; at the top they fall. The
/// nimble never do. No chance in it: whoever waits never sees anybody fall.
/// </summary>
public sealed class CompanionUnease
{
    public const float NimbleUpTo = 0.35f, WarnsAt = 0.45f;

    /// <summary>0..1.</summary>
    public float Value { get; private set; }
    /// <summary>It has just got uneasy enough to say so.</summary>
    public bool Warns { get; private set; }
    public bool Falls => Value >= 1f;

    /// <summary>How long it takes to fall, hurried all along (s).</summary>
    public static float SecondsToFall(float clumsiness) => clumsiness < NimbleUpTo ? float.PositiveInfinity : 1f / Rate(clumsiness);

    private static float Rate(float clumsiness) => 0.14f + 0.4f * (clumsiness - NimbleUpTo);

    public void Update(float dt, float clumsiness, bool hurried)
    {
        float before = Value;
        if (clumsiness < NimbleUpTo) Value = 0f;
        else Value = Math.Clamp(Value + (hurried ? Rate(clumsiness) : -0.35f) * dt, 0f, 1f);
        Warns = before < WarnsAt && Value >= WarnsAt;
    }

    public void Reset()
    {
        Value = 0f;
        Warns = false;
    }
}
