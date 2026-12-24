namespace MiasmaGame.Simulation;

/// <summary>What a companion does for a living: the readable start of what it is like.</summary>
public enum CompanionTrade
{
    None,
    Hunter,
    Peddler,
    Healer,
    Woodcutter,
    Pilgrim,
    Youngster,
}

/// <summary>What it does when a fight comes (so far, with a stalker about: who flees runs from it, the others come to the player).</summary>
public enum CombatAttitude
{
    Flees,
    Freezes,
    DefendsItself,
    Protects,
}

/// <summary>The one thing that sets it apart from others of its trade. Some are only found out on the way.</summary>
public enum CompanionQuirk
{
    None,
    /// <summary>Does not walk on logs.</summary>
    AfraidOfHeights,
    /// <summary>Never clumsy.</summary>
    SureFooted,
    /// <summary>Takes its time to do as told and wanders off.</summary>
    AbsentMinded,
    /// <summary>Always sees the miasma coming.</summary>
    KeenEyed,
    /// <summary>Does not leave the miasma until it is very bad.</summary>
    Stubborn,
    /// <summary>The miasma has had it once: scarred, and it dissolves more slowly.</summary>
    MiasmaTouched,
    /// <summary>Jumps and climbs less.</summary>
    BadKnee,
    /// <summary>Does as told, at once.</summary>
    Steady,
}

/// <summary>
/// How a companion is. Speeds in m/s, heights in metres, the rest from 0 to 1 with 0.5 as "nothing special".
/// </summary>
/// <param name="Walk">Walking speed. Walking, nobody is left behind: a slow one trots.</param>
/// <param name="Run">Running speed: here the slow ones do fall behind.</param>
/// <param name="Clumsiness">Slow and doubtful on logs and edges.</param>
/// <param name="Jump">How high it jumps.</param>
/// <param name="Climb">Highest ledge it climbs.</param>
/// <param name="Caution">How far round the miasma it goes and how soon it wants out.</param>
/// <param name="Tolerance">How slowly it dissolves.</param>
/// <param name="Discipline">How soon it obeys and how well it keeps its place.</param>
/// <param name="Curiosity">How far it strays when free.</param>
/// <param name="Awareness">Whether it warns of the miasma coming, and from how far.</param>
/// <param name="Combat">With a stalker about: runs, comes to the player, or freezes when it leaps (<see cref="CompanionDodge"/>).</param>
/// <param name="Noise">How far its steps are heard: it draws stalkers.</param>
/// <param name="Stamina">How long it can run and hang.</param>
public readonly record struct CompanionStats(
    float Walk = 4.5f,
    float Run = 7.6f,
    float Clumsiness = 0f,
    float Jump = 1.2f,
    float Climb = 1.9f,
    float Caution = 0.5f,
    float Tolerance = 0.5f,
    float Discipline = 0.5f,
    float Curiosity = 0.5f,
    float Awareness = 0f,
    CombatAttitude Combat = CombatAttitude.DefendsItself,
    float Noise = 0.5f,
    float Stamina = 0.5f)
{
    /// <summary>As the player: what the companions were before they had a character.</summary>
    public static readonly CompanionStats Plain = new(4.5f);

    /// <summary>Within what the game can stand: never so slow, reckless or fragile that leading it is a chore.</summary>
    public CompanionStats Clamped() => this with
    {
        Walk = Math.Clamp(Walk, 3.6f, 4.8f),
        Run = Math.Clamp(Run, 5.6f, 8f),
        Clumsiness = Math.Clamp(Clumsiness, 0f, 1f),
        Jump = Math.Clamp(Jump, 0.4f, 1.4f),
        Climb = Math.Clamp(Climb, 0f, 1.9f),
        Caution = Math.Clamp(Caution, 0f, 1f),
        Tolerance = Math.Clamp(Tolerance, 0f, 1f),
        Discipline = Math.Clamp(Discipline, 0f, 1f),
        Curiosity = Math.Clamp(Curiosity, 0f, 1f),
        Awareness = Math.Clamp(Awareness, 0f, 1f),
        Noise = Math.Clamp(Noise, 0f, 1f),
        Stamina = Math.Clamp(Stamina, 0f, 1f),
    };
}

/// <summary>One companion: who it is and how it is. Its quirk is already counted in <see cref="Effective"/> only.</summary>
/// <param name="QuirkHidden">Nobody knows about the quirk until it matters for the first time.</param>
/// <param name="Look">Index in the game's palette of companion colours.</param>
public sealed record CompanionSheet(
    string Name,
    CompanionTrade Trade,
    CompanionStats Stats,
    CompanionQuirk Quirk = CompanionQuirk.None,
    bool QuirkHidden = false,
    ulong Seed = 1,
    int Look = 0)
{
    /// <summary>What it really is like, quirk and limits included.</summary>
    public CompanionStats Effective
    {
        get
        {
            CompanionStats s = Stats;
            s = Quirk switch
            {
                CompanionQuirk.SureFooted => s with { Clumsiness = 0f },
                CompanionQuirk.AbsentMinded => s with { Discipline = s.Discipline - 0.4f, Curiosity = s.Curiosity + 0.2f },
                CompanionQuirk.KeenEyed => s with { Awareness = 1f },
                CompanionQuirk.Stubborn => s with { Discipline = s.Discipline - 0.1f },
                CompanionQuirk.MiasmaTouched => s with { Tolerance = s.Tolerance + 0.35f },
                CompanionQuirk.BadKnee => s with { Jump = s.Jump * 0.55f, Climb = MathF.Min(s.Climb, 0.7f) },
                CompanionQuirk.Steady => s with { Discipline = s.Discipline + 0.35f },
                _ => s,
            };
            return s.Clamped();
        }
    }

    /// <summary>What it can get over.</summary>
    public WalkerAbility Ability
    {
        get
        {
            CompanionStats s = Effective;
            // A jump lands safely on a ledge a little lower than its top.
            return new WalkerAbility(s.Jump - 0.2f, s.Climb, 3f, Quirk != CompanionQuirk.AfraidOfHeights, 0.1f + 1.4f * s.Clumsiness);
        }
    }

    /// <summary>How fast it dissolves, against the player (1).</summary>
    public float DissolvesAt => 1.5f - Effective.Tolerance;

    /// <summary>
    /// How much it minds the miasma, from half as much as usual to twice, and how much of it it does not mind at all.
    /// Whatever this says, nobody goes into the heart (<see cref="CompanionPathfinder"/>).
    /// </summary>
    public MiasmaAversion Mind(MiasmaAversion usual)
    {
        float scale = MathF.Pow(2f, 2f * (Effective.Caution - 0.5f));
        return usual with { Tolerated = usual.Tolerated / scale, PerMetre = usual.PerMetre * scale };
    }

    /// <summary>Dissolution (0..1) at which it leaves the miasma by itself, from the usual one.</summary>
    public float LeavesAt(float usual) =>
        Quirk == CompanionQuirk.Stubborn ? 0.75f : Math.Clamp(usual + 0.3f * (0.5f - Effective.Caution), 0.1f, 0.75f);

    /// <summary>
    /// The two or three words the player gets: the quirk if it is known, then whatever stands out most.
    /// </summary>
    public IReadOnlyList<string> Words(bool quirkKnown)
    {
        CompanionStats s = Stats.Clamped();
        // How far each thing is from the ordinary, and the word for it.
        (float Weight, string Word)[] all =
        [
            Pole((s.Run - 6.9f) / 1.3f, "fast", "slow"),
            Pole(s.Clumsiness - 0.4f, "clumsy", ""),
            Pole((s.Climb - 1.2f) / 1.4f, "good climber", "poor climber"),
            Pole(s.Caution - 0.5f, "wary of the miasma", "reckless"),
            Pole(s.Tolerance - 0.5f, "withstands the miasma", "fragile"),
            Pole(s.Discipline - 0.5f, "disciplined", "slow to obey"),
            Pole(s.Curiosity - 0.5f, "curious", ""),
            Pole(s.Awareness - 0.45f, "watchful", ""),
            Pole(s.Noise - 0.5f, "noisy", ""),
            s.Combat switch
            {
                CombatAttitude.Protects => (0.33f, "brave"),
                CombatAttitude.Flees => (0.3f, "timid"),
                _ => (0f, ""),
            },
        ];
        var words = new List<string>();
        if (quirkKnown && Quirk != CompanionQuirk.None) words.Add(Describe(Quirk));
        words.AddRange(all.Where(w => w.Word.Length > 0 && w.Weight > 0.15f).OrderByDescending(w => w.Weight).Select(w => w.Word).Take(3 - words.Count));
        return words;

        static (float, string) Pole(float from, string high, string low) => (MathF.Abs(from), from > 0f ? high : low);
    }

    public static string Describe(CompanionQuirk quirk) => quirk switch
    {
        CompanionQuirk.AfraidOfHeights => "afraid of heights",
        CompanionQuirk.SureFooted => "sure-footed",
        CompanionQuirk.AbsentMinded => "absent-minded",
        CompanionQuirk.KeenEyed => "keen-eyed",
        CompanionQuirk.Stubborn => "stubborn",
        CompanionQuirk.MiasmaTouched => "miasma-touched",
        CompanionQuirk.BadKnee => "bad knee",
        CompanionQuirk.Steady => "steady",
        _ => "",
    };
}
