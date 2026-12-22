using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>
/// The companions that turn up by chance in camps and safe places (Valentin, 2026-12-22): a trade everybody
/// understands, numbers that vary a little, and one quirk. The same seed always gives the same people.
/// </summary>
public static class CompanionRoster
{
    /// <summary>How many looks (colours) there are.</summary>
    public const int Looks = 8;

    /// <summary>Share of the quirks that nobody tells the player about.</summary>
    public const float HiddenShare = 1f / 3f;

    private static readonly string[] Names =
    [
        "Mara", "Odo", "Ilse", "Bran", "Teodor", "Wren", "Sorin", "Petra", "Anselm", "Livia", "Corvin", "Hedda",
        "Tamsin", "Radek", "Yara", "Osric", "Nell", "Varga", "Edda", "Lubin", "Runa", "Matis", "Greta", "Iven",
    ];

    /// <summary>The ordinary one of each trade.</summary>
    public static CompanionStats Typical(CompanionTrade trade) => trade switch
    {
        CompanionTrade.Hunter => new CompanionStats(4.7f, 7.8f, 0.1f, 1.25f, 1.9f, 0.5f, 0.5f, 0.45f, 0.65f, 0.85f, CombatAttitude.DefendsItself, 0.15f, 0.8f),
        CompanionTrade.Peddler => new CompanionStats(3.8f, 5.9f, 0.7f, 1f, 1.2f, 0.45f, 0.5f, 0.55f, 0.4f, 0.3f, CombatAttitude.Protects, 0.9f, 0.45f),
        CompanionTrade.Healer => new CompanionStats(4.3f, 6.8f, 0.3f, 1.05f, 1f, 0.85f, 0.45f, 0.85f, 0.3f, 0.6f, CombatAttitude.Freezes, 0.3f, 0.5f),
        CompanionTrade.Woodcutter => new CompanionStats(4.3f, 6.7f, 0.45f, 1.1f, 1.9f, 0.4f, 0.6f, 0.6f, 0.35f, 0.4f, CombatAttitude.Protects, 0.6f, 0.75f),
        CompanionTrade.Pilgrim => new CompanionStats(3.7f, 5.7f, 0.5f, 0.5f, 0.5f, 0.55f, 0.85f, 0.7f, 0.45f, 0.5f, CombatAttitude.Freezes, 0.35f, 0.3f),
        CompanionTrade.Youngster => new CompanionStats(4.6f, 7.9f, 0.3f, 1.35f, 1.6f, 0.2f, 0.4f, 0.2f, 0.95f, 0.45f, CombatAttitude.Flees, 0.65f, 0.7f),
        _ => CompanionStats.Plain,
    };

    /// <summary>Quirks that would contradict a trade, or change nothing in it.</summary>
    private static bool Fits(CompanionTrade trade, CompanionQuirk quirk) => (trade, quirk) switch
    {
        (CompanionTrade.Hunter, CompanionQuirk.SureFooted or CompanionQuirk.KeenEyed or CompanionQuirk.AfraidOfHeights) => false,
        (CompanionTrade.Healer, CompanionQuirk.Stubborn or CompanionQuirk.Steady) => false,
        (CompanionTrade.Woodcutter, CompanionQuirk.BadKnee) => false,
        (CompanionTrade.Pilgrim, CompanionQuirk.BadKnee or CompanionQuirk.AfraidOfHeights or CompanionQuirk.SureFooted) => false,
        (CompanionTrade.Youngster, CompanionQuirk.Steady or CompanionQuirk.AbsentMinded) => false,
        _ => true,
    };

    /// <summary>
    /// <paramref name="count"/> people who turn up together. No two share a name, a look or a quirk, nor a trade while
    /// there are trades left.
    /// </summary>
    public static List<CompanionSheet> Draw(ulong seed, int count)
    {
        var random = new DeterministicRandom(seed);
        var names = new List<string>();
        var trades = new List<CompanionTrade>();
        var quirks = new List<CompanionQuirk>();
        var looks = new List<int>();
        var people = new List<CompanionSheet>(count);
        for (int k = 0; k < count; k++)
        {
            if (names.Count == 0) names.AddRange(Names);
            if (trades.Count == 0) trades.AddRange(Enum.GetValues<CompanionTrade>().Where(t => t != CompanionTrade.None));
            if (looks.Count == 0) looks.AddRange(Enumerable.Range(0, Looks));
            CompanionTrade trade = Take(trades, random);
            if (!quirks.Exists(q => Fits(trade, q))) quirks.AddRange(Enum.GetValues<CompanionQuirk>().Where(q => q != CompanionQuirk.None));
            CompanionQuirk quirk;
            do quirk = quirks[Pick(quirks.Count, random)];
            while (!Fits(trade, quirk));
            quirks.Remove(quirk);
            // One can see the scars.
            bool hidden = random.NextFloat() < HiddenShare && quirk != CompanionQuirk.MiasmaTouched;
            people.Add(new CompanionSheet(Take(names, random), trade, Vary(Typical(trade), random), quirk, hidden, random.NextULong(), Take(looks, random)));
        }
        return people;
    }

    private static CompanionStats Vary(CompanionStats s, DeterministicRandom random)
    {
        float Scale(float v) => v * random.Range(0.94f, 1.06f);
        float Shift(float v) => v + random.Range(-0.1f, 0.1f);
        return new CompanionStats(Scale(s.Walk), Scale(s.Run), Shift(s.Clumsiness), Scale(s.Jump), Scale(s.Climb), Shift(s.Caution),
            Shift(s.Tolerance), Shift(s.Discipline), Shift(s.Curiosity), Shift(s.Awareness), s.Combat, Shift(s.Noise), Shift(s.Stamina)).Clamped();
    }

    private static int Pick(int count, DeterministicRandom random) => Math.Min(count - 1, (int)(random.NextFloat() * count));

    private static T Take<T>(List<T> from, DeterministicRandom random)
    {
        int k = Pick(from.Count, random);
        T taken = from[k];
        from.RemoveAt(k);
        return taken;
    }
}
