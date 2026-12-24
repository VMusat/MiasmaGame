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
    public float LosesAfter { get; init; } = 1.5f;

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

    // ---- Whom it goes for.
    /// <summary>What it counts for to be alone, to be near and to be running, and to be already after them.</summary>
    public float ForAlone { get; init; } = 1f;
    public float ForNear { get; init; } = 0.6f;
    public float ForNoise { get; init; } = 0.2f;
    public float Keeps { get; init; } = 0.3f;
    /// <summary>On the hunt it notices the others this much sooner, and this much suspicion is enough to go for one.</summary>
    public float Alert { get; init; } = 2f;
    public float Knows { get; init; } = 0.25f;
    /// <summary>Once it has chosen, it does not think again for this long.</summary>
    public float ChoosesEvery { get; init; } = 1.5f;

    // ---- The hunt.
    /// <summary>The player runs at 7: faster, but it turns badly.</summary>
    public float ChaseSpeed { get; init; } = 8f;
    /// <summary>It stands and growls this long when it finds somebody.</summary>
    public float Announces { get; init; } = 0.7f;
    /// <summary>The growl before every leap.</summary>
    public float Warns { get; init; } = 0.6f;
    /// <summary>After a leap that met nobody, and after one that did: it is busy with what it has in its teeth.</summary>
    public float Recovers { get; init; } = 1.5f;
    public float RecoversFed { get; init; } = 2.5f;
    /// <summary>It begins to gather itself from no further than this, and leaps from this near if it can choose.</summary>
    public float GathersFrom { get; init; } = 6.5f;
    public float LeapsFrom { get; init; } = 3.5f;
    public float LeapsUpTo { get; init; } = 6.2f;
    public float LeapSpeed { get; init; } = 8f;
    /// <summary>In the air for at least this long, however near: less, and nobody has time to step aside.</summary>
    public float LeapsFor { get; init; } = 0.6f;
    /// <summary>How near its mouth has to come, and how far above its feet it bites.</summary>
    public float BiteReach { get; init; } = 0.8f;
    public float BitesUp { get; init; } = 1f;
    public float BiteHarm { get; init; } = 25f;
    /// <summary>Getting away from it faster than this is running away: it attacks at once. Whoever does not, it goes round.</summary>
    public float FleesAt { get; init; } = 3f;
    /// <summary>It comes up to them like this, goes round this far off, this fast and for this long, and attacks sooner if they come this near.</summary>
    public float ApproachSpeed { get; init; } = 5f;
    public float CirclesAt { get; init; } = 6.5f;
    public float CircleSpeed { get; init; } = 3.2f;
    public float CirclesMin { get; init; } = 2f;
    public float CirclesMax { get; init; } = 4.5f;
    public float TooNear { get; init; } = 3.5f;
    /// <summary>The rush: how fast, from how many seconds off after somebody who runs, for how long at the end it cannot turn, and how long it runs on.</summary>
    public float RushSpeed { get; init; } = 9f;
    public float RushesWithin { get; init; } = 1f;
    public float StrikesFor { get; init; } = 0.6f;
    public float PassesFor { get; init; } = 0.7f;
    /// <summary>Going round to bite from the side: how fast, and how far round (radians).</summary>
    public float RoundSpeed { get; init; } = 6.5f;
    public float Rounds { get; init; } = 1.6f;
    /// <summary>In a pair, the one whose turn it is not runs to where they will be in this many seconds at most.</summary>
    public float CutsOffBy { get; init; } = 1.6f;
    /// <summary>Between one's attack and the other's.</summary>
    public float Between { get; init; } = 1.5f;
    /// <summary>The other comes from as far as this, and the one that called waits for it this long.</summary>
    public float CallsWithin { get; init; } = 45f;
    public float WaitsForOther { get; init; } = 8f;
    /// <summary>On their rounds they keep about this near each other.</summary>
    public float KeepsWithin { get; init; } = 9f;
    /// <summary>Under somebody it cannot get at, this long in all; then it minds them no more for a while.</summary>
    public float WaitsBelow { get; init; } = 12f;
    public float Ignores { get; init; } = 30f;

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
