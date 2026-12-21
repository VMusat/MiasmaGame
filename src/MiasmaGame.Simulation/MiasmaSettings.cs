namespace MiasmaGame.Simulation;

/// <summary>
/// Every tunable value of the miasma, with the starting values chosen in the model comparison
/// (experiments/miasma-models/REPORT.md). Density is the thickness of the miasma layer in metres: bruma ~0.3,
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

    // ---------------------------------------------------------------- Growth (the only rule that creates miasma)

    /// <summary>Logistic growth rate (1/s) in deep forest where determination is 0. 0 = no growth.</summary>
    public float GrowthRate { get; init; } = 0.01f;

    /// <summary>Thickness (m) at which growth stops.</summary>
    public float GrowthCap { get; init; } = 1.5f;

    // ---------------------------------------------------------------- Player forces

    /// <summary>Time constant (s) with which forces written into the wind field fade.</summary>
    public float WindFade { get; init; } = 0.35f;

    // ---------------------------------------------------------------- Start

    /// <summary>Thickness (m) of the mist laid at the start where the forest is deep and determination is 0.</summary>
    public float InitialThickness { get; init; } = 0.4f;

    /// <summary>Forest density above which a cell counts as deep forest for the initial mist.</summary>
    public float InitialForestThreshold { get; init; } = 0.5f;

    /// <summary>The values chosen in the model comparison.</summary>
    public static MiasmaSettings Default { get; } = new();
}
