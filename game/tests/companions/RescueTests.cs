using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Survival;
using MiasmaGame.Tests.Mobility;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Tests.CompanionsTests;

/// <summary>The miasma on the companions (Milestone 6): they fall, can be rescued, scar and are lost.</summary>
[TestSuite]
public class RescueTests
{
    private static readonly NVector2 Pocket = new(76f, 51.5f);

    private sealed record Rig(ISceneRunner Runner, CompanionGroup Group, CompanionHud Hud, MobilityCharacter Player, MiasmaSystem Miasma)
    {
        public CompanionCondition First => Group.Conditions[0];

        /// <summary>Drops the first one, nearly dissolved, in the middle of a pocket and waits for it to fall.</summary>
        public async Task FallInThePocket()
        {
            Group.Give(CompanionOrder.Close); // so it does not walk out by itself
            Group.Members[0].PlaceAt(Group.OnGround(Pocket));
            First.Fate.Dissolution.Set(0.99f);
            await Runner.SimulateFrames(40);
            Check.Equal(CompanionState.Fallen, First.Fate.State);
        }
    }

    private static async Task<Rig> Load()
    {
        var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(4);
        Node s = runner.Scene();
        return new Rig(runner, s.GetNode<CompanionGroup>("Companions").Plain(), s.GetNode<CompanionHud>("CompanionHud"),
            s.GetNode<MobilityCharacter>("Player"), s.GetNode<MiasmaSystem>("Miasma"));
    }

    [TestCase, RequireGodotRuntime]
    public async Task Fallen_UnderTheMiasmaItCannotBeHelped_ClearedItCan()
    {
        Rig rig = await Load();
        using var _ = rig.Runner;
        await rig.FallInThePocket();
        Check.Equal("Teal has fallen", rig.Hud.NewsText);
        rig.Player.Teleport(rig.Group.OnGround(Pocket + new NVector2(1f, 0f)));
        rig.Runner.SimulateKeyPress(Key.E);
        await rig.Runner.SimulateFrames(150);
        Check.Equal(CompanionState.Fallen, rig.First.Fate.State);
        Check.Equal("Clear the miasma to help Teal", rig.Hud.HelpText);

        // Cut through it, the way the stroke does (Concentration): wide, along the fallen one.
        Vector3 at = rig.Group.OnGround(Pocket);
        float before = rig.First.Thickness;
        rig.Miasma.StartCut(at - new Vector3(5f, 0f, 0f), at + new Vector3(5f, 0f, 0f), new MiasmaGame.Simulation.CutStrength(1.75f, 20f, Hold: 1.2f));
        bool up = false;
        for (int k = 0; k < 60 && !up; k++)
        {
            await rig.Runner.SimulateFrames(10);
            up = rig.First.Fate.State == CompanionState.Standing;
        }
        rig.Runner.SimulateKeyRelease(Key.E);
        Check.True(up, $"not up 10 s after the Cut (miasma {before:0.00} -> {rig.First.Thickness:0.00} m)");
        Check.Equal(0f, rig.First.Fate.Scars);
        Check.True(rig.Group.Members[0].Active, "up but its mind is still off");
    }

    [TestCase, RequireGodotRuntime]
    public async Task WithoutHelpItScarsAndDisappears()
    {
        Rig rig = await Load();
        using var _ = rig.Runner;
        // The whole wait (35 s) with short times: the times themselves are tested in the core.
        // A resource of our own: the scene's is shared by every load.
        rig.Group.Tuning = new CompanionTuning { RescueSeconds = 1f, AssimilationSeconds = 1f };
        foreach (CompanionCondition c in rig.Group.Conditions) c.Join(rig.Group);
        await rig.FallInThePocket();
        var look = rig.Group.Members[0].GetParent().GetNode<CompanionLook>("Look");
        await rig.Runner.SimulateFrames(60);
        Check.Equal(CompanionState.Assimilating, rig.First.Fate.State);
        CheckExtra.Above(0.1f, rig.First.Fate.Scars, "scars half way");
        CheckExtra.Above(0.99f, look.Fallen, "lying down");
        await rig.Runner.SimulateFrames(60);
        Check.Equal(CompanionState.Lost, rig.First.Fate.State);
        Check.Equal("Teal: lost to the miasma", rig.Hud.NewsText);
        await rig.Runner.SimulateFrames(180);
        Check.True(!look.Body!.Visible, "still visible after being lost");
        // The other goes on, and orders still work.
        Check.Equal(CompanionState.Standing, rig.Group.Conditions[1].Fate.State);
        rig.Group.Give(CompanionOrder.Close);
        await rig.Runner.SimulateFrames(200);
        CheckExtra.Below(3f, NVector2.Distance(rig.Group.Members[1].Position2D, rig.Group.LeaderPosition), "the other one, close (m)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task DissolvingItWalksOutByItself()
    {
        Rig rig = await Load();
        using var _ = rig.Runner;
        rig.Player.Teleport(rig.Group.OnGround(Pocket));
        rig.Group.Give(CompanionOrder.KeepDistance);
        rig.Group.Members[0].PlaceAt(rig.Group.OnGround(Pocket));
        rig.First.Fate.Dissolution.Set(0.16f); // it has just had enough
        await rig.Runner.SimulateFrames(240);
        Check.Equal(CompanionState.Standing, rig.First.Fate.State);
        CheckExtra.Below(0.1f, rig.First.Thickness, "miasma where it went (m)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task WhenThePlayerIsAssimilated_ThoseOnTheirFeetComeBackToo()
    {
        Rig rig = await Load();
        using var _ = rig.Runner;
        await rig.FallInThePocket();
        var meter = rig.Runner.Scene().GetNode<DissolutionMeter>("Dissolution");
        rig.Player.Teleport(rig.Group.OnGround(new NVector2(70f, 60f)));
        rig.Group.Members[1].PlaceAt(rig.Group.OnGround(new NVector2(70f, 62f)));
        meter.State.Set(1f);
        await rig.Runner.SimulateFrames(180);
        CheckExtra.Below(4f, NVector2.Distance(rig.Group.Members[1].Position2D, rig.Group.LeaderPosition), "the one standing, from the player (m)");
        CheckExtra.Below(1.5f, NVector2.Distance(rig.Group.Members[0].Position2D, Pocket), "the fallen one, from where it fell (m)");
        Check.True(rig.First.Fate.IsDown, "the fallen one is not down any more");
    }
}
