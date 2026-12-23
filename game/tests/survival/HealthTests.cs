using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Survival;
using MiasmaGame.Tests.Mobility;

namespace MiasmaGame.Tests.SurvivalTests;

/// <summary>Life in the whole game (Milestone 7): the bar follows it, and with none left one comes back at the entrance.</summary>
[TestSuite]
public class HealthTests
{
    [TestCase, RequireGodotRuntime]
    public async Task WoundsAreSeen_AndTheLastOneEndsTheGo()
    {
        using var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(4);
        Node scene = runner.Scene();
        var health = scene.GetNode<PlayerHealth>("Health");
        var meter = scene.GetNode<DissolutionMeter>("Dissolution");
        var player = scene.GetNode<MobilityCharacter>("Player");
        var group = scene.GetNode<CompanionGroup>("Companions");
        CompanionCondition friend = group.Conditions[0];
        friend.Fate.Health.Hurt(30f);
        health.Hurt(75f, player.GlobalPosition + Vector3.Right);
        await runner.SimulateFrames(4);
        Check.True(!meter.Ending && health.State.Current == 25f, "a quarter of its life left, and going on");
        Check.True(scene.GetNode<Label>("HealthBar/Label").Text == "Health 25", "the bar says what is left");
        Check.True(scene.GetNode<HealthBar>("HealthBar").OthersText.Contains("70"), "the companion's life is shown");

        player.Teleport(player.GlobalPosition + new Vector3(6f, 0.5f, 0f));
        health.Hurt(25f, player.GlobalPosition + Vector3.Right);
        await runner.SimulateFrames(110);
        Check.True(meter.Ending && health.Deaths == 1 && meter.Assimilations == 0, "it ended, and not by the miasma");
        Check.Equal("You fell", scene.GetNode<Label>("DissolutionOverlay/End").Text);
        await runner.SimulateFrames(150);
        Check.True(!meter.Ending && health.State.Share == 1f && friend.Fate.Health.Share == 1f, "back with all their life");
        CheckExtra.Below(2f, player.GlobalPosition.DistanceTo(meter.RespawnPoint), "metres from the entrance");
    }
}
