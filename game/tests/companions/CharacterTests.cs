using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Tests.Mobility;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Tests.CompanionsTests;

/// <summary>Who the companions are, in the game: by hand, by chance, and what the player is told.</summary>
[TestSuite]
public class CharacterTests
{
    private const string ForestScene = "res://scenes/world/Forest.tscn";

    [TestCase, RequireGodotRuntime]
    public async Task TheLevelStartsWithTheTwoMadeByHand_AndTheKeyBringsOthers()
    {
        using var runner = ISceneRunner.Load(ForestScene, true);
        await runner.SimulateFrames(4);
        var group = runner.Scene().GetNode<CompanionGroup>("Companions");
        var hud = runner.Scene().GetNode<CompanionHud>("CompanionHud");
        CompanionBrain mara = group.Members[0], odo = group.Members[1];
        Check.Equal(CompanionTrade.Hunter, mara.Sheet.Trade);
        Check.Equal(CompanionTrade.Peddler, odo.Sheet.Trade);
        Check.True(mara.Body!.RunSpeed > odo.Body!.RunSpeed + 1f, "they run alike");
        Check.True(hud.PeopleText.Contains("Mara") && hud.PeopleText.Contains("Peddler") && hud.PeopleText.Contains("slow"), hud.PeopleText);
        Check.True(!hud.PeopleText.Contains("stubborn"), "a hidden quirk is told: " + hud.PeopleText);

        ulong next = group.Chance + 1;
        runner.SimulateKeyPressed(Key.F9);
        await runner.SimulateFrames(4);
        Check.Equal(next, group.Chance);
        var expected = CompanionRoster.Draw(next, 2);
        for (int k = 0; k < 2; k++) Check.Equal(expected[k].Name, group.Members[k].DisplayName);
        Check.True(hud.PeopleText.Contains(expected[0].Name), hud.PeopleText);
    }

    [TestCase, RequireGodotRuntime]
    public async Task AWatchfulOneWarnsWhenTheMiasmaComes_OthersDoNot()
    {
        using var runner = ISceneRunner.Load(ForestScene, true);
        await runner.SimulateFrames(4);
        var group = runner.Scene().GetNode<CompanionGroup>("Companions");
        var miasma = runner.Scene().GetNode<MiasmaSystem>("Miasma");
        int warned = 0;
        CompanionBrain? who = null;
        group.Warned += (m, _) => { warned++; who = m; };

        group.Cast(0, People.Typical(CompanionTrade.Peddler));
        group.Cast(1, People.Typical(CompanionTrade.Woodcutter));
        await runner.SimulateFrames(150);
        Check.Equal(0, warned);
        miasma.Simulation!.Release(group.LeaderPosition + new NVector2(7f, 0f), 1.5f, 1.2f);
        await runner.SimulateFrames(150);
        Check.Equal(0, warned);

        group.Cast(1, People.Typical(CompanionTrade.Hunter));
        miasma.Simulation!.Release(group.LeaderPosition - new NVector2(7f, 0f), 1.5f, 1.2f);
        await runner.SimulateFrames(150);
        Check.Equal(1, warned);
        Check.Equal(group.Members[1], who);
    }
}
