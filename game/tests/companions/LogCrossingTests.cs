using System.Linq;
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

/// <summary>
/// The log over the hollow (Valentin's play test, 2026-12-22): the companions went underneath it, and "go there" put
/// its mark on the ground below.
/// </summary>
[TestSuite]
public class LogCrossingTests
{
    private const string ForestScene = "res://scenes/world/Forest.tscn";

    private sealed record Stage(ISceneRunner Runner, Forest Forest, CompanionGroup Group, MobilityCharacter Player, Obstacle Bridge)
    {
        public Vector3 OnBridge(float share)
        {
            System.Numerics.Vector3 p = System.Numerics.Vector3.Lerp(Bridge.Start, Bridge.End, share);
            return new Vector3(p.X, p.Y + Bridge.Radius + 0.03f, p.Z);
        }

        /// <summary>Everybody on the western rim, the player already up on the log.</summary>
        public void Begin()
        {
            // Only how they move.
            Forest.GetNode("Dissolution").ProcessMode = Node.ProcessModeEnum.Disabled;
            foreach (CompanionCondition condition in Group.Conditions) condition.ProcessMode = Node.ProcessModeEnum.Disabled;
            Player.ReadDeviceInput = false;
            for (int m = 0; m < 2; m++) Group.Members[m].PlaceAt(Group.OnGround(new NVector2(Bridge.Start.X - 3f - m, Bridge.Start.Z + m * 2f - 1f)));
            Player.Teleport(OnBridge(0.03f));
        }

        /// <summary>Lowest a companion has been under the log's top, over the middle of the hollow.</summary>
        public float Deepest()
        {
            float deepest = 0f;
            foreach (CompanionBrain m in Group.Members)
            {
                Vector3 at = m.Body!.GlobalPosition;
                if (at.X < Bridge.Start.X + 2f || at.X > Bridge.End.X - 2f) continue;
                deepest = Mathf.Max(deepest, OnBridge(0.5f).Y - at.Y);
            }
            return deepest;
        }
    }

    private static async Task<Stage> Load()
    {
        ISceneRunner runner = ISceneRunner.Load(ForestScene, true);
        await runner.SimulateFrames(4);
        var forest = (Forest)runner.Scene();
        var stage = new Stage(runner, forest, forest.GetNode<CompanionGroup>("Companions"), forest.GetNode<MobilityCharacter>("Player"),
            forest.World.Obstacle("log_bridge"));
        stage.Begin();
        return stage;
    }

    private static string Where(Stage s) => string.Join("; ", s.Group.Members.Select(m =>
        $"{m.DisplayName} {m.Body!.GlobalPosition} raised {m.Raised} stuck {m.StuckCount} no way {m.NoWay}"));

    [TestCase(CompanionOrder.Free), TestCase(CompanionOrder.KeepDistance), TestCase(CompanionOrder.Close), RequireGodotRuntime]
    public async Task TheyFollowThePlayerAlongTheLog(CompanionOrder order)
    {
        Stage s = await Load();
        using ISceneRunner runner = s.Runner;
        s.Group.Give(order);
        float deepest = 0f;
        for (int k = 0; k < 130; k++)
        {
            float x = s.Player.GlobalPosition.X;
            // Over the log, and on for a few metres past its end.
            s.Player.Command = new CharacterCommand { Move = x < s.Bridge.End.X + 5f ? Vector3.Right : Vector3.Zero };
            await runner.SimulateFrames(6);
            deepest = Mathf.Max(deepest, s.Deepest());
        }
        // Stepping off sideways at the far rim is fine (about 1 m); the bottom is almost 4 m down.
        CheckExtra.Below(1.4f, deepest, "how far under the log's top a companion went (m): it fell or took the low road");
        foreach (CompanionBrain m in s.Group.Members)
        {
            CheckExtra.Above(s.Bridge.End.X - 2f, m.Position2D.X, $"{m.DisplayName} did not get across: {Where(s)}; x");
            Check.True(m.StuckCount <= 1, Where(s));
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task SentOntoTheLog_TheyWaitOnTopOfIt_AndSoDoesTheMark()
    {
        Stage s = await Load();
        using ISceneRunner runner = s.Runner;
        s.Player.Teleport(s.Group.OnGround(new NVector2(s.Bridge.Start.X - 6f, s.Bridge.Start.Z)));
        Vector3 target = s.OnBridge(0.3f);
        Check.True(s.Group.SendTo(target), "it cannot be reached");
        CheckExtra.Near(target.Y, s.Group.OrderPoint.Y, 0.15f, "height of the mark (m)");
        await runner.SimulateFrames(480);
        foreach (CompanionBrain m in s.Group.Members)
        {
            Check.True(m.Arrived && m.Raised, "not on the log: " + Where(s));
            CheckExtra.Below(1.8f, m.Body!.GlobalPosition.DistanceTo(target), $"{m.DisplayName}'s distance to the point (m)");
        }
        CheckExtra.Above(0.8f, NVector2.Distance(s.Group.Members[0].Position2D, s.Group.Members[1].Position2D), "between the two on the log (m)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task AimingAtTheLog_TheKeySendsThemOntoIt()
    {
        Stage s = await Load();
        using ISceneRunner runner = s.Runner;
        Vector3 stand = s.Group.OnGround(new NVector2(s.Bridge.Start.X - 2f, s.Bridge.Start.Z + 7f));
        s.Player.Teleport(stand);
        var camera = new Camera3D();
        s.Forest.AddChild(camera);
        s.Group.CameraRig = null; // aims with the view's camera
        // A little off the log: from afar nobody aims to the centimetre.
        Vector3 target = s.OnBridge(0.25f);
        camera.LookAtFromPosition(stand + Vector3.Up * 2f, target + Vector3.Up * 0.35f);
        camera.MakeCurrent();
        await runner.SimulateFrames(2);
        runner.SimulateKeyPressed(Key.Key3);
        await runner.SimulateFrames(4);
        Check.Equal(CompanionOrder.GoThere, s.Group.Order);
        CheckExtra.Below(1.2f, s.Group.OrderPoint.DistanceTo(target), $"the mark is at {s.Group.OrderPoint}, not at {target}: distance (m)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task WhoCannotGetUp_WaitsOnTheRim_AndSaysSo()
    {
        Stage s = await Load();
        using ISceneRunner runner = s.Runner;
        var hud = s.Forest.GetNode<CompanionHud>("CompanionHud");
        CompanionBrain weak = s.Group.Members[1];
        weak.SetAbility(new WalkerAbility(0.4f, 0.6f));
        bool said = false;
        float worst = 0f;
        for (int k = 0; k < 90; k++)
        {
            float x = s.Player.GlobalPosition.X;
            s.Player.Command = new CharacterCommand { Move = x < s.OnBridge(0.5f).X ? Vector3.Right : Vector3.Zero };
            await runner.SimulateFrames(6);
            said |= hud.News == $"{weak.DisplayName}: I see no way across";
            worst = Mathf.Max(worst, s.Group.ThicknessAt(weak.Position2D));
        }
        Check.True(said && weak.NoWay && !weak.Raised, $"it did not say so: '{hud.News}'; {Where(s)}");
        CheckExtra.Below(0.3f, worst, "miasma it went into (m)");
        Check.True(s.Group.Members[0].Raised, "the other did not follow: " + Where(s));
    }
}
