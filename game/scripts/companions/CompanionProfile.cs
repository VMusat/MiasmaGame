using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Companions;

/// <summary>
/// Who fills a companion's place, editable in the inspector: somebody made by hand (a trade, a quirk and, with
/// <see cref="OwnStats"/>, every number), or whoever turns up by chance. See <see cref="CompanionStats"/>.
/// </summary>
[GlobalClass]
public partial class CompanionProfile : Resource
{
    /// <summary>Somebody by chance: everything below is ignored.</summary>
    [Export] public bool Random;
    [Export] public string DisplayName = "Somebody";
    [Export] public CompanionTrade Trade = CompanionTrade.Hunter;
    [Export] public CompanionQuirk Quirk = CompanionQuirk.None;
    /// <summary>The player finds out about the quirk on the way.</summary>
    [Export] public bool QuirkHidden;
    /// <summary>Its colour (see <see cref="CompanionPalette"/>).</summary>
    [Export(PropertyHint.Range, "0,7")] public int Look;
    /// <summary>Fixes its way of walking.</summary>
    [Export] public ulong Seed = 1;

    /// <summary>Off: the usual numbers of its trade. On: the ones below.</summary>
    [ExportGroup("Own stats")]
    [Export] public bool OwnStats;
    [Export(PropertyHint.Range, "3.6,4.8")] public float Walk = 4.5f;
    [Export(PropertyHint.Range, "5.6,8")] public float Run = 7.6f;
    [Export(PropertyHint.Range, "0,1")] public float Clumsiness;
    [Export(PropertyHint.Range, "0.4,1.4")] public float Jump = 1.2f;
    [Export(PropertyHint.Range, "0,1.9")] public float Climb = 1.9f;
    [Export(PropertyHint.Range, "0,1")] public float Caution = 0.5f;
    [Export(PropertyHint.Range, "0,1")] public float Tolerance = 0.5f;
    [Export(PropertyHint.Range, "0,1")] public float Discipline = 0.5f;
    [Export(PropertyHint.Range, "0,1")] public float Curiosity = 0.5f;
    [Export(PropertyHint.Range, "0,1")] public float Awareness = 0.5f;
    /// <summary>From here down: written down, not used yet (stalkers and survival).</summary>
    [Export] public CombatAttitude Combat = CombatAttitude.DefendsItself;
    [Export(PropertyHint.Range, "0,1")] public float Noise = 0.5f;
    [Export(PropertyHint.Range, "0,1")] public float Stamina = 0.5f;

    public CompanionSheet ToSheet() => new(DisplayName, Trade, OwnStats
        ? new CompanionStats(Walk, Run, Clumsiness, Jump, Climb, Caution, Tolerance, Discipline, Curiosity, Awareness, Combat, Noise, Stamina)
        : CompanionRoster.Typical(Trade), Quirk, QuirkHidden, Seed, Look);
}

/// <summary>The companions' colours: far from the player's orange, the miasma's grey and each other.</summary>
public static class CompanionPalette
{
    private static readonly Color[] Colors =
    [
        new(0.2f, 0.65f, 0.6f), new(0.55f, 0.32f, 0.8f), new(0.2f, 0.4f, 0.85f), new(0.75f, 0.2f, 0.45f),
        new(0.45f, 0.7f, 0.2f), new(0.9f, 0.75f, 0.2f), new(0.95f, 0.55f, 0.7f), new(0.4f, 0.24f, 0.14f),
    ];

    public static Color Of(int look) => Colors[Mathf.PosMod(look, Colors.Length)];
}
