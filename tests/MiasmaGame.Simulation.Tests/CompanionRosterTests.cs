namespace MiasmaGame.Simulation.Tests;

/// <summary>Who the companions are (Milestone 6, second part): trades, quirks and chance.</summary>
public class CompanionRosterTests
{
    private static readonly CompanionTrade[] Trades = [.. Enum.GetValues<CompanionTrade>().Where(t => t != CompanionTrade.None)];

    private static CompanionSheet Sheet(CompanionTrade trade, CompanionQuirk quirk = CompanionQuirk.None) =>
        new("Somebody", trade, CompanionRoster.Typical(trade), quirk);

    [Fact]
    [Trait("Category", TestCategories.Determinism)]
    public void TheSameSeedGivesTheSamePeople_AnotherSeedOthers()
    {
        Assert.Equal(CompanionRoster.Draw(7, 6), CompanionRoster.Draw(7, 6));
        Assert.NotEqual(CompanionRoster.Draw(7, 6), CompanionRoster.Draw(8, 6));
    }

    [Fact]
    public void PeopleWhoTurnUpTogetherAreNotAlike()
    {
        for (ulong seed = 0; seed < 200; seed++)
        {
            List<CompanionSheet> people = CompanionRoster.Draw(seed, 6);
            Assert.Equal(6, people.Select(p => p.Name).Distinct().Count());
            Assert.Equal(6, people.Select(p => p.Trade).Distinct().Count());
            Assert.Equal(6, people.Select(p => p.Look).Distinct().Count());
            Assert.True(people.Select(p => p.Quirk).Distinct().Count() >= 5, $"seed {seed}: repeated quirks");
        }
        Assert.Equal(40, CompanionRoster.Draw(3, 40).Count); // more than there are names
    }

    [Fact]
    public void AllTradesAndQuirksTurnUp_SomeQuirksHidden_AndEverybodyIsWithinLimits()
    {
        List<CompanionSheet> many = [.. Enumerable.Range(0, 500).SelectMany(s => CompanionRoster.Draw((ulong)s, 2))];
        foreach (CompanionTrade trade in Trades) Assert.InRange(many.Count(p => p.Trade == trade), 100, 240);
        foreach (CompanionQuirk quirk in Enum.GetValues<CompanionQuirk>().Where(q => q != CompanionQuirk.None))
        {
            Assert.InRange(many.Count(p => p.Quirk == quirk), 50, 260);
        }
        Assert.InRange(many.Count(p => p.QuirkHidden) / 1000f, 0.2f, 0.4f);
        Assert.DoesNotContain(many, p => p.QuirkHidden && p.Quirk == CompanionQuirk.MiasmaTouched);
        Assert.All(many, p =>
        {
            Assert.Equal(p.Effective, p.Effective.Clamped());
            Assert.InRange(p.DissolvesAt, 0.5f, 1.5f);
            Assert.InRange(p.Words(true).Count, 1, 3);
        });
    }

    [Fact]
    public void TheWordsSayWhatStandsOut_AndKeepTheSecret()
    {
        Assert.Contains("slow", Sheet(CompanionTrade.Peddler).Words(true));
        Assert.Contains("curious", Sheet(CompanionTrade.Youngster).Words(true));
        Assert.Contains("withstands the miasma", Sheet(CompanionTrade.Pilgrim).Words(true));
        CompanionSheet afraid = Sheet(CompanionTrade.Peddler, CompanionQuirk.AfraidOfHeights);
        Assert.Equal("afraid of heights", afraid.Words(true)[0]);
        Assert.DoesNotContain("afraid of heights", afraid.Words(false));
        // A hidden bad knee must not show in the words either.
        Assert.Equal(Sheet(CompanionTrade.Hunter).Words(false), Sheet(CompanionTrade.Hunter, CompanionQuirk.BadKnee).Words(false));
    }

    [Fact]
    public void CharacterDecidesWhereItGoesAndHowMuchMiasmaItTakes()
    {
        // The log over the hollow is 0.9 m high at its ends.
        Assert.True(Sheet(CompanionTrade.Hunter).Ability is { Narrow: true, ClimbUp: > 1f });
        Assert.True(Sheet(CompanionTrade.Peddler).Ability is { Narrow: true, ClimbUp: > 1f });
        Assert.True(Sheet(CompanionTrade.Pilgrim).Ability is { ClimbUp: < 0.8f, JumpUp: < 0.8f });
        Assert.False(Sheet(CompanionTrade.Peddler, CompanionQuirk.AfraidOfHeights).Ability.Narrow);
        Assert.True(Sheet(CompanionTrade.Hunter, CompanionQuirk.BadKnee).Ability is { ClimbUp: < 0.8f, JumpUp: < 0.8f });

        MiasmaAversion healer = Sheet(CompanionTrade.Healer).Mind(MiasmaAversion.Careful), youngster = Sheet(CompanionTrade.Youngster).Mind(MiasmaAversion.Careful);
        Assert.True(healer.ExtraCost(0.5f) > 1.5f * youngster.ExtraCost(0.5f));
        Assert.True(Sheet(CompanionTrade.Healer).LeavesAt(0.4f) < Sheet(CompanionTrade.Youngster).LeavesAt(0.4f));
        Assert.True(Sheet(CompanionTrade.Pilgrim).DissolvesAt < Sheet(CompanionTrade.Youngster).DissolvesAt);
        Assert.Equal(1f, new CompanionSheet("Plain", CompanionTrade.None, CompanionStats.Plain).DissolvesAt);
        Assert.Equal(MiasmaAversion.Careful, new CompanionSheet("Plain", CompanionTrade.None, CompanionStats.Plain).Mind(MiasmaAversion.Careful));
    }
}
