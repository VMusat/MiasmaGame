using MiasmaGame.Companions;
using MiasmaGame.Simulation;

namespace MiasmaGame.Tests.CompanionsTests;

/// <summary>Companions for tests.</summary>
public static class People
{
    /// <summary>Two with no character, as able as the player: for what is common to all.</summary>
    public static CompanionGroup Plain(this CompanionGroup group)
    {
        group.Cast(0, new CompanionSheet("Teal", CompanionTrade.None, CompanionStats.Plain, Seed: 1, Look: 0));
        group.Cast(1, new CompanionSheet("Violet", CompanionTrade.None, CompanionStats.Plain, Seed: 2, Look: 1));
        group.GatherAroundLeader();
        return group;
    }

    /// <summary>The usual one of a trade, with a quirk.</summary>
    public static CompanionSheet Typical(CompanionTrade trade, CompanionQuirk quirk = CompanionQuirk.None, bool hidden = false) =>
        new(trade.ToString(), trade, CompanionRoster.Typical(trade), quirk, hidden, 3);
}
