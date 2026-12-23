namespace MiasmaGame.Simulation.Stalkers;

/// <summary>
/// The two-headed dog's numbers (Milestone 7). Metres, seconds, m/s and degrees. Starting values: Valentin judges them playing.
/// </summary>
public sealed record StalkerTuning
{
    // ---- Sight: a cone per head.
    /// <summary>As far as it makes anything out.</summary>
    public float Sight { get; init; } = 22f;
    /// <summary>Half of each cone, and the part of it where it sees best.</summary>
    public float HalfCone { get; init; } = 32f;
    public float HalfSharp { get; init; } = 14f;
    /// <summary>To make sure of somebody in the open, walking: right in front, and at the end of its sight.</summary>
    public float NoticesNear { get; init; } = 0.4f;
    public float NoticesFar { get; init; } = 5f;
    /// <summary>So near it notices you whichever way it looks, unless something solid is between.</summary>
    public float Feels { get; init; } = 2.5f;
    /// <summary>Metres of fog that hide a little over half of what is behind.</summary>
    public float FogDepth { get; init; } = 1.3f;
    /// <summary>Under this share of the body in sight it sees nobody.</summary>
    public float LeastSeen { get; init; } = 0.15f;
    /// <summary>How much harder it is to see who keeps still, and easier who runs.</summary>
    public float StillShare { get; init; } = 0.6f;
    public float RunningShare { get; init; } = 1.35f;

    // ---- Suspicion, 0 to 1 for each person.
    /// <summary>It keeps this long before it starts to fade, and fades this much a second.</summary>
    public float Holds { get; init; } = 1.5f;
    public float Fades { get; init; } = 0.12f;
    /// <summary>One head turns; then the other and the body.</summary>
    public float OneHead { get; init; } = 0.15f;
    public float BothHeads { get; init; } = 0.55f;
    /// <summary>Sure of somebody, it takes this long out of sight to have lost them.</summary>
    public float LosesAfter { get; init; } = 2f;

    // ---- Hearing: a direction, not a place.
    /// <summary>Degrees it may be wrong by with the faintest sound.</summary>
    public float EarError { get; init; } = 25f;
    /// <summary>What is left of a sound's reach with something solid in between.</summary>
    public float Muffled { get; init; } = 0.7f;
    /// <summary>What a sound right by it adds to its alarm (0 to 1), and what a second of silence takes away.</summary>
    public float Alarms { get; init; } = 0.45f;
    public float Calms { get; init; } = 0.08f;
    /// <summary>Alarmed this much it goes to see.</summary>
    public float GoesToSee { get; init; } = 0.5f;

    // ---- Moving.
    public float PatrolSpeed { get; init; } = 2.6f;
    public float SearchSpeed { get; init; } = 4f;
    public float Acceleration { get; init; } = 9f;
    /// <summary>Radians a second it turns standing, and the sideways pull (m/s²) that limits it when it runs: it turns badly.</summary>
    public float TurnStanding { get; init; } = 3.2f;
    public float Grip { get; init; } = 11f;
    /// <summary>Highest step up and drop down it takes.</summary>
    public float StepUp { get; init; } = 0.8f;
    public float DropDown { get; init; } = 2.2f;

    // ---- What it does with nobody about.
    /// <summary>It stays by a place this long, sniffing.</summary>
    public float StaysMin { get; init; } = 2.5f;
    public float StaysMax { get; init; } = 5f;
    /// <summary>How much more a determined place draws it than any other.</summary>
    public float Drawn { get; init; } = 4f;
    /// <summary>It looks for whom it lost for this long, this far round.</summary>
    public float Searches { get; init; } = 10f;
    public float SearchRadius { get; init; } = 6f;
}
