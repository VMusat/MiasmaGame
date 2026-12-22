using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.Tests.WorldTests;

namespace MiasmaGame.Tests.CharactersTests;

/// <summary>The visible body in the real world (its poses are tested in the core).</summary>
[TestSuite]
public class BodyRigTests
{
    [TestCase, RequireGodotRuntime]
    public async Task WalkingAndRunningOverTheCourse_PlantedFeetStayOnTheGround_AndItCostsLittle()
    {
        // Towards the 0.4 m ledge: flat, up and off again.
        var ledge = WorldRig.Data.Obstacle("ledge_0.4");
        using var rig = await WorldRig.Create(new Vector3(ledge.Center.X, 4.05f, ledge.Center.Z + 7f));
        var body = rig.Character.GetNode<BodyRig>("Visual/Rig");
        var planted = new Vector3?[2];
        float slid = 0f, off = 0f;
        double cost = 0;
        int frames = 0, checks = 0;
        await rig.Ticks(170, i => new CharacterCommand { Move = Vector3.Forward, Sprint = i > 90 }, _ =>
        {
            cost += body.Milliseconds;
            frames++;
            for (int k = 0; k < 2; k++)
            {
                Foot foot = body.Animator.Steps[k];
                if (foot.Swinging || rig.Character.State != MobilityState.Grounded)
                {
                    planted[k] = null;
                    continue;
                }
                Vector3 sole = foot.Sole.ToGodot();
                planted[k] ??= sole;
                slid = Mathf.Max(slid, planted[k]!.Value.DistanceTo(sole));
                if (!foot.Supported) continue;
                var query = PhysicsRayQueryParameters3D.Create(sole + Vector3.Up * 0.3f, sole - Vector3.Up * 0.5f, 1u);
                var hit = rig.Root.GetWorld3D().DirectSpaceState.IntersectRay(query);
                if (hit.Count == 0) continue;
                checks++;
                off = Mathf.Max(off, Mathf.Abs(((Vector3)hit["position"]).Y - sole.Y));
            }
        });
        GD.Print($"Body: planted feet slid {slid * 100f:0.0} cm, off the ground {off * 100f:0.0} cm ({checks} checks); {cost / frames:0.000} ms per frame");
        Check.True(checks > 40, $"only {checks} checks");
        CheckExtra.Below(0.03f, slid, "slide of a planted foot (m)");
        CheckExtra.Below(0.05f, off, "planted foot off the ground (m)");
        CheckExtra.Below(0.5f, (float)(cost / frames), "cost per frame, unoptimised (ms)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task InTheGame_TradesLookDifferent_AndDrawingHoldsOutAHand()
    {
        using var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(60); // landed and standing
        var group = runner.Scene().GetNode<CompanionGroup>("Companions");
        BodyRig hunter = group.Members[0].Body!.GetNode<BodyRig>("Visual/Rig"), peddler = group.Members[1].Body!.GetNode<BodyRig>("Visual/Rig");
        Check.True(peddler.Build > hunter.Build + 0.2f && peddler.Extras.HasFlag(BodyExtras.Pack), "the peddler looks like the hunter");

        var player = runner.Scene().GetNode<BodyRig>("Player/Visual/Rig");
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        float before = -player.Animator.Pose[Bone.HandR].Z;
        try
        {
            Check.True(concentration.Begin(), "could not concentrate");
            Vector2 middle = runner.Scene().GetViewport().GetVisibleRect().Size * 0.5f;
            concentration.Cursor = middle;
            await runner.SimulateFrames(40);
            // First a hand to the temple; the other goes out only to draw.
            System.Numerics.Vector3 temple = player.Animator.Pose[Bone.Head] - player.Animator.Pose[Bone.HandL];
            CheckExtra.Below(0.32f, temple.Length(), "distance from the left hand to the head (m)");
            concentration.StartStroke(middle);
            await runner.SimulateFrames(40);
            CheckExtra.Above(before + 0.2f, -player.Animator.Pose[Bone.HandR].Z, "how far forward the hand is");
        }
        finally
        {
            concentration.End();
        }
        await runner.SimulateFrames(40);
        Check.True(player.Reaching is null, "still reaching out");
        CheckExtra.Near(before, -player.Animator.Pose[Bone.HandR].Z, 0.08f, "the hand afterwards");
    }
}
