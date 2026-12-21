using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>
/// The miasma's tunable values as a Godot resource, so they can be changed in the editor's inspector, also while the
/// game runs (the system re-reads them every second). Mirrors <see cref="MiasmaSettings"/>; the defaults are the same.
/// </summary>
[GlobalClass]
public partial class MiasmaTuning : Resource
{
    private static readonly MiasmaSettings D = MiasmaSettings.Default;

    [ExportGroup("Pace")]
    /// <summary>
    /// How fast the miasma's time runs compared with the game's (1 = as simulated; 0.35 = about three times slower).
    /// Valentin (2026-12-21): its movements must leave time to react.
    /// </summary>
    [Export] public float TimeRate = 0.35f;
    /// <summary>Strength (m/s) of the passive wind that keeps it slowly swirling, at the peak of a gust.</summary>
    [Export] public float AmbientWind = D.AmbientWind;
    /// <summary>Seconds (of miasma time) between gusts.</summary>
    [Export] public float AmbientGustPeriod = D.AmbientGustPeriod;
    /// <summary>Share of the wind that blows between gusts (0..1).</summary>
    [Export] public float AmbientCalm = D.AmbientCalm;

    [ExportGroup("Flow")]
    /// <summary>How heavy it is: how fast it runs downhill.</summary>
    [Export] public float Gravity = D.Gravity;
    /// <summary>Higher = slower, thicker, less like water.</summary>
    [Export] public float Drag = D.Drag;
    /// <summary>How much its own thickness makes it spread (1 = like a liquid).</summary>
    [Export] public float Pressure = D.Pressure;
    /// <summary>Height (m) of the invisible hill where determination is 1 (the clearing).</summary>
    [Export] public float DeterminationHeight = D.DeterminationHeight;

    [ExportGroup("Forest")]
    /// <summary>How much the densest forest slows it (0..1).</summary>
    [Export] public float ForestSlowdown = D.ForestSlowdown;
    /// <summary>How strongly the forest holds it in place (thin miasma clings to the trees).</summary>
    [Export] public float ForestYield = D.ForestYield;
    /// <summary>How deep (m) the invisible hollow is where the forest is densest: the forest draws it in.</summary>
    [Export] public float ForestAttraction = D.ForestAttraction;
    /// <summary>How much thicker it piles up in the forest (0..1).</summary>
    [Export] public float ForestThickening = D.ForestThickening;

    [ExportGroup("Amount")]
    /// <summary>Films thinner than this (m) fade away.</summary>
    [Export] public float ThinThreshold = D.ThinThreshold;
    /// <summary>Time constant (s) of that fading.</summary>
    [Export] public float ThinFadeTime = D.ThinFadeTime;
    /// <summary>Growth per second in deep forest (0 = off: level design places it).</summary>
    [Export] public float GrowthRate = D.GrowthRate;
    [Export] public float GrowthCap = D.GrowthCap;

    [ExportGroup("Forces")]
    /// <summary>Time constant (s) with which pushes fade.</summary>
    [Export] public float WindFade = D.WindFade;

    /// <summary>The simulation's settings with these values (grid-building values keep their defaults).</summary>
    public MiasmaSettings ToSettings() => D with
    {
        // The simulation still steps 20 times per second of game; each step advances less miasma time.
        Dt = MiasmaSystem.StepInterval * Mathf.Clamp(TimeRate, 0.05f, 2f),
        AmbientWind = AmbientWind,
        AmbientGustPeriod = AmbientGustPeriod,
        AmbientCalm = AmbientCalm,
        Gravity = Gravity,
        Drag = Drag,
        Pressure = Pressure,
        DeterminationHeight = DeterminationHeight,
        ForestSlowdown = ForestSlowdown,
        ForestYield = ForestYield,
        ForestAttraction = ForestAttraction,
        ForestThickening = ForestThickening,
        ThinThreshold = ThinThreshold,
        ThinFadeTime = ThinFadeTime,
        GrowthRate = GrowthRate,
        GrowthCap = GrowthCap,
        WindFade = WindFade,
    };
}
