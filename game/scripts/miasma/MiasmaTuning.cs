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
