using System;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Simulation;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Tests.CompanionsTests;

/// <summary>Hurrying the clumsy on a log, and a hand for whoever hangs, cannot climb or does not dare.</summary>
[TestSuite]
public class HelpTests
{
    private sealed record Stage(ISceneRunner Runner, Forest Forest, CompanionGroup Group, MobilityCharacter Player, CompanionHud Hud)
    {
        public CompanionBrain Who => Group.Members[0];

        public Vector3 OnLog(float share)
        {
            Obstacle log = Forest.World.Obstacle("log_bridge");
            System.Numerics.Vector3 p = System.Numerics.Vector3.Lerp(log.Start, log.End, share);
            return new Vector3(p.X, p.Y + log.Radius + 0.03f, p.Z);
        }

        /// <summary>Plays until something happens; false if it never does.</summary>
        public async Task<bool> Until(Func<bool> happens, float seconds, Func<CharacterCommand> play)
        {
            for (int k = 0; k < (int)(seconds * 12f); k++)
            {
                if (happens()) return true;
                Player.Command = play();
                await Runner.SimulateFrames(5);
            }
            return happens();
        }

        public string Where => $"player {Player.GlobalPosition} {Player.State}; {Who.DisplayName} {Who.Body!.GlobalPosition} {Who.Body.State} no way {Who.NoWay} led {Who.Led} unease {Who.Unease.Value:0.00}; help {Group.Help.Kind} coming {Group.Help.Coming}; hud '{Hud.HelpText}' '{Hud.NewsText}'";
    }

    /// <summary>One companion of a kind; the other out of the way.</summary>
    private static async Task<Stage> With(CompanionSheet sheet)
    {
        ISceneRunner runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(4);
        var forest = (Forest)runner.Scene();
        var group = forest.GetNode<CompanionGroup>("Companions");
        var s = new Stage(runner, forest, group, forest.GetNode<MobilityCharacter>("Player"), forest.GetNode<CompanionHud>("CompanionHud"));
        forest.GetNode("Dissolution").ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (CompanionCondition condition in group.Conditions) condition.ProcessMode = Node.ProcessModeEnum.Disabled;
        s.Player.ReadDeviceInput = false;
        group.Cast(0, sheet);
        group.Members[1].Active = false;
        group.Members[1].PlaceAt(group.OnGround(new NVector2(30f, 20f)));
        return s;
    }

    private static async Task<Stage> OnTheLog(CompanionSheet sheet)
    {
        Stage s = await With(sheet);
        s.Player.Teleport(s.OnLog(0.2f));
        s.Who.PlaceAt(s.OnLog(0.15f));
        s.Group.Give(CompanionOrder.Close);
        return s;
    }

    [TestCase, RequireGodotRuntime]
    public async Task HurryingAClumsyOne_ItWarns_Falls_HangsOn_AndIsPulledUp()
    {
        Stage s = await OnTheLog(People.Typical(CompanionTrade.Peddler));
        using ISceneRunner runner = s.Runner;
        bool warned = false;
        s.Player.BalanceEnabled = false; // only the companion matters here
        bool fell = await s.Until(() =>
        {
            warned |= s.Hud.NewsText.Contains("wait, slowly");
            return s.Who.Body!.State == MobilityState.Hanging;
        }, 14f, () => new CharacterCommand { Move = s.Player.GlobalPosition.X < s.OnLog(0.85f).X ? Vector3.Right : Vector3.Zero });
        Check.True(fell && warned, $"warned {warned}; {s.Where}");

        // Back for it, with care, and a hand down.
        bool offered = await s.Until(() => s.Group.Help.Kind == HelpKind.PullUp, 16f, () => new CharacterCommand { Move = Vector3.Left });
        await runner.SimulateFrames(2);
        Check.True(offered && s.Hud.HelpText.StartsWith("Hold E to pull"), "no hand offered: " + s.Where);
        runner.SimulateKeyPress(Key.E);
        bool up = await s.Until(() => s.Who.Body!.State == MobilityState.Grounded, 6f, () => default);
        runner.SimulateKeyRelease(Key.E);
        await runner.SimulateFrames(4);
        Check.True(up, "it did not get up: " + s.Where);
        CheckExtra.Near(s.OnLog(0.5f).Y, s.Who.Body!.GlobalPosition.Y, 0.4f, "its height, back on the log");
    }

    [TestCase, RequireGodotRuntime]
    public async Task HangingWithNobodyToHelp_ItSlipsInTheEnd_AndCarriesOnBelow()
    {
        Stage s = await OnTheLog(People.Typical(CompanionTrade.Peddler));
        using ISceneRunner runner = s.Runner;
        s.Player.Teleport(s.OnLog(0.5f));
        s.Who.PlaceAt(s.OnLog(0.45f));
        await runner.SimulateFrames(10);
        Check.True(s.Who.Body!.LoseBalance(Vector3.Back), "it did not catch the log: " + s.Where);
        s.Player.Teleport(s.OnLog(0.03f) + Vector3.Left * 2f);
        await runner.SimulateFrames(240);
        Check.Equal(MobilityState.Hanging, s.Who.Body.State);
        bool below = await s.Until(() => s.Who.Body.State == MobilityState.Grounded, 26f, () => default);
        Check.True(below && s.Who.Body.GlobalPosition.Y < s.OnLog(0.5f).Y - 2f, s.Where);
    }

    [TestCase, RequireGodotRuntime]
    public async Task WhoCannotClimb_IsHauledUpFromAbove()
    {
        Stage s = await With(People.Typical(CompanionTrade.Pilgrim));
        using ISceneRunner runner = s.Runner;
        Obstacle ledge = s.Forest.World.Obstacle("ledge_1.7");
        float south = ledge.Center.Z + ledge.Size.Z * 0.5f;
        var top = new Vector3(ledge.Center.X, 4f + 1.7f + 0.03f, south - 0.5f);
        s.Player.Teleport(top);
        s.Who.PlaceAt(s.Group.OnGround(new NVector2(ledge.Center.X + 1f, south + 3f)));
        s.Group.Give(CompanionOrder.Close);
        await runner.SimulateFrames(90);
        Check.True(s.Hud.HelpText.StartsWith("Hold E to haul"), "nothing offered: " + s.Where);
        runner.SimulateKeyPress(Key.E);
        bool up = await s.Until(() => s.Who.Body!.State == MobilityState.Grounded && s.Who.Body.GlobalPosition.Y > top.Y - 0.2f, 9f, () => default);
        runner.SimulateKeyRelease(Key.E);
        await runner.SimulateFrames(4);
        Check.True(up, "it is not up: " + s.Where);
    }

    [TestCase, RequireGodotRuntime]
    public async Task WhoNeitherClimbsNorDares_IsHauledOntoTheLogAndTakenAcross()
    {
        Stage s = await With(People.Typical(CompanionTrade.Pilgrim, CompanionQuirk.AfraidOfHeights));
        using ISceneRunner runner = s.Runner;
        s.Player.BalanceEnabled = false;
        s.Player.Teleport(s.OnLog(0.25f));
        Vector3 beside = s.OnLog(0.25f);
        s.Who.PlaceAt(s.Group.OnGround(new NVector2(beside.X, beside.Z - 1.6f)));
        s.Group.Give(CompanionOrder.Close);
        bool offered = await s.Until(() => s.Group.Help.Kind == HelpKind.Haul, 3f, () => default);
        Check.True(offered, "nothing offered: " + s.Where);
        runner.SimulateKeyPress(Key.E);
        bool up = await s.Until(() => s.Who.Raised && s.Who.Body!.State == MobilityState.Grounded, 9f, () => default);
        runner.SimulateKeyRelease(Key.E);
        Check.True(up && s.Who.Led, "not up on the log and led: " + s.Where);
        float end = s.OnLog(1f).X;
        bool across = await s.Until(() => s.Who.Position2D.X > end - 2f, 40f, () => new CharacterCommand
        {
            Move = s.Player.GlobalPosition.X < end + 3f && s.Player.GlobalPosition.X - s.Who.Position2D.X < 3f ? Vector3.Right : Vector3.Zero,
        });
        Check.True(across && s.Who.Body!.FallCount == 0, "not across: " + s.Where);
    }

    [TestCase(false), TestCase(true), RequireGodotRuntime]
    public async Task WhoDoesNotDare_IsLedAcrossTheLog_IfThePlayerDoesNotRun(bool running)
    {
        Stage s = await With(People.Typical(CompanionTrade.Woodcutter, CompanionQuirk.AfraidOfHeights));
        using ISceneRunner runner = s.Runner;
        s.Player.BalanceEnabled = false;
        s.Player.Teleport(s.OnLog(0.12f));
        s.Who.PlaceAt(s.Group.OnGround(new NVector2(s.OnLog(0f).X - 2f, s.OnLog(0f).Z)));
        s.Group.Give(CompanionOrder.Close);
        bool stays = await s.Until(() => s.Who.NoWay, 8f, () => new CharacterCommand { Move = s.Player.GlobalPosition.X < s.OnLog(0.4f).X ? Vector3.Right : Vector3.Zero });
        Check.True(stays, "it follows by itself: " + s.Where);
        s.Player.Teleport(s.Who.Body!.GlobalPosition + new Vector3(0f, 0.1f, 1.3f));
        bool offered = await s.Until(() => s.Group.Help.Kind == HelpKind.Lead, 3f, () => default);
        Check.True(offered, "nothing offered: " + s.Where);
        runner.SimulateKeyPress(Key.E);
        await s.Until(() => s.Who.Led, 2f, () => default);
        runner.SimulateKeyRelease(Key.E);
        Check.True(s.Who.Led, "it will not be led: " + s.Where);

        s.Player.Teleport(s.OnLog(0.03f));
        float end = s.OnLog(1f).X;
        bool fell = false, led = false;
        bool across = await s.Until(() =>
        {
            fell |= s.Who.Body.State == MobilityState.Hanging;
            led |= s.Who.Led && s.Who.Position2D.X > end - 2f;
            return fell || s.Who.Position2D.X > end - 2f;
        }, 40f, () =>
        {
            bool waits = !running && s.Player.GlobalPosition.X - s.Who.Position2D.X > 3f;
            return new CharacterCommand { Move = s.Player.GlobalPosition.X < end + 3f && !waits ? Vector3.Right : Vector3.Zero, Sprint = running };
        });
        // Running, it falls or is left behind; it may still come round by the ground.
        Check.True(running ? !led : across && led && !fell, $"across {across} led {led} fell {fell}: {s.Where}");
    }
}
