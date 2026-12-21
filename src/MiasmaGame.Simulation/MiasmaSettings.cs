namespace MiasmaGame.Simulation;

/// <summary>
/// Every tunable value of the miasma, with the starting values chosen in the model comparison
/// (experiments/miasma-models/REPORT.md) and in Milestone 2 (forest hold, thin films fading, no growth). Density is the thickness of the miasma layer in metres: bruma ~0.3,
/// niebla ~1, corazón 3+.
/// </summary>
public sealed record MiasmaSettings
{
    // ---------------------------------------------------------------- Time and flow

    /// <summary>Fixed time step (s). 0.05 = 20 Hz. Stable up to ~0.1 s with layers of a few metres.</summary>
    public float Dt { get; init; } = 0.05f;

    /// <summary>Acceleration per unit slope of the miasma's surface (m/s²): how heavy it is, how fast it runs downhill.</summary>
    public float Gravity { get; init; } = 4f;

    /// <summary>Drag on open ground (1/s). Higher = slower and less "liquid" (fewer rings after a whirl).</summary>
    public float Drag { get; init; } = 1.2f;

    /// <summary>Weight of the layer's own thickness in its surface (1 = spreads like a liquid; lower = piles up more).</summary>
    public float Pressure { get; init; } = 1f;

    /// <summary>Determination acts as an invisible hill of this height (m) where it is 1.</summary>
    public float DeterminationHeight { get; init; } = 3f;

    // ---------------------------------------------------------------- Forest (how trees hold it back)

    /// <summary>How much the densest forest slows it: mobility = 1 − this × forest density.</summary>
    public float ForestSlowdown { get; init; } = 0.85f;

    /// <summary>Radius (m) over which each trunk adds to the forest density.</summary>
    public float ForestSplatRadius { get; init; } = 3f;

    /// <summary>Mobility inside a trunk (almost a wall).</summary>
    public float TrunkMobility { get; init; } = 0.05f;

    /// <summary>Mobility under a fallen log lying on the ground.</summary>
    public float LogMobility { get; init; } = 0.3f;

    /// <summary>
    /// How strongly the forest holds it in place, as a yield stress (m²/s²) in the densest forest: the push needed to
    /// start moving it is this divided by the thickness, so thin miasma clings to the trees and thick miasma still runs
    /// downhill. Pockets placed in the forest settle into gentle mounds instead of draining away. 0 = no hold.
    /// </summary>
    public float ForestYield { get; init; } = 0.2f;

    /// <summary>
    /// The forest draws the miasma in: an invisible hollow this deep (m) where the forest is densest, the opposite of
    /// determination's hill. Pockets gather among the trees; open ground has none. 0 = no pull (Valentin, 2026-12-21).
    /// </summary>
    public float ForestAttraction { get; init; } = 1f;

    /// <summary>
    /// How much thicker it piles up in the densest forest before spreading (0 = like open ground, 0.5 = its own
    /// thickness counts half). Makes forest pockets dense and open ground thin (Valentin, 2026-12-21).
    /// </summary>
    public float ForestThickening { get; init; } = 0.5f;

    // ---------------------------------------------------------------- Thin films fade (Valentin, 2026-12-21)

    /// <summary>Miasma thinner than this (m) slowly fades away, so pockets stay pockets. 0 = never.</summary>
    public float ThinThreshold { get; init; } = 0.05f;

    /// <summary>Time constant (s) of the fading of thin films.</summary>
    public float ThinFadeTime { get; init; } = 20f;

    // ---------------------------------------------------------------- Growth (the only rule that creates miasma)

    /// <summary>
    /// Logistic growth rate (1/s) in deep forest where determination is 0. 0 = no growth: in the prototype the miasma
    /// does not grow by itself; level design places it (Valentin, 2026-12-21). Kept for events later.
    /// </summary>
    public float GrowthRate { get; init; }

    /// <summary>Thickness (m) at which growth stops.</summary>
    public float GrowthCap { get; init; } = 1.5f;

    // ---------------------------------------------------------------- Ambient wind (it is never still)

    /// <summary>Strength (m/s) of the passive wind that slowly swirls the miasma, at the peak of a gust. 0 = still.</summary>
    public float AmbientWind { get; init; } = 0.3f;

    /// <summary>Seconds between gusts.</summary>
    public float AmbientGustPeriod { get; init; } = 40f;

    /// <summary>Share of the wind that blows between gusts (0..1).</summary>
    public float AmbientCalm { get; init; } = 0.3f;

    // ---------------------------------------------------------------- Player forces

    /// <summary>Time constant (s) with which forces written into the wind field fade.</summary>
    public float WindFade { get; init; } = 0.35f;

    /// <summary>The values chosen in the model comparison.</summary>
    public static MiasmaSettings Default { get; } = new();
}
