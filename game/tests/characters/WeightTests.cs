using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.Tests.WorldTests;
using MiasmaGame.World;

namespace MiasmaGame.Tests.CharactersTests;

/// <summary>Landings, stumbles and hands in the real world (the rules are tested in the core).</summary>
[TestSuite]
public class WeightTests
{
    private static int Count(WorldRig rig, WeightAction action) => rig.Character.Weight.Counts[(int)action];

    [TestCase(false), TestCase(true), RequireGodotRuntime]
    public async Task A3mDrop_PutsTheHandsDown_OrRolls(bool running)
    {
        using var rig = await WorldRig.Create(new Vector3(running ? 97f : 93.6f, 7.02f, 23.5f));
        int down = 0;
        await rig.Ticks(170, i => new CharacterCommand
        {
            Move = running || i is < 10 or > 14 and < 40 ? Vector3.Left : default,
            Sprint = running,
            JumpPressed = running && rig.Feet.X < 93.9f && rig.Character.State == MobilityState.Grounded && rig.Feet.Y > 6.9f,
        }, _ => { if (rig.Character.Weight.Down) down++; });
        CheckExtra.Near(4f, rig.Feet.Y, 0.05f, "height after the drop");
        Check.Equal(1, Count(rig, running ? WeightAction.Roll : WeightAction.Hands), "hard landings of that kind");
        Check.True(down is > 15 and < 50, $"down for {down} ticks");
    }

    [TestCase(false), TestCase(true), RequireGodotRuntime]
    public async Task AStep_TripsWhoRunsIntoIt_NotWhoWalks(bool running)
    {
        Obstacle ledge = WorldRig.Obstacle("ledge_0.4");
        using var rig = await WorldRig.Create(new Vector3(ledge.Center.X, 4.02f, ledge.Center.Z + 6f));
        await rig.Ticks(running ? 60 : 85, _ => new CharacterCommand { Move = Vector3.Forward, Sprint = running });
        CheckExtra.Near(4.4f, rig.Feet.Y, 0.05f, "height on the step");
        Check.Equal(running ? 1 : 0, Count(rig, WeightAction.Stumble), "stumbles");
    }

    [TestCase, RequireGodotRuntime]
    public async Task WalkingPastATrunk_TheHandRestsOnIt()
    {
        TreeTrunk trunk = WorldRig.Data.Trees.Where(t => t.Base.X is > 30f and < 90f && t.Base.Z is > 45f and < 75f).MaxBy(t => t.Radius);
        float x = trunk.Base.X - trunk.Radius - 0.45f, z = trunk.Base.Z + 2f;
        using var rig = await WorldRig.Create(new Vector3(x, WorldRig.Data.Terrain.SampleHeight(x, z) + 0.05f, z));
        var body = rig.Character.GetNode<BodyRig>("Visual/Rig");
        int resting = 0;
        await rig.Ticks(60, _ => new CharacterCommand { Move = Vector3.Forward * 0.5f }, _ =>
        {
            Vector3 hand = body.GlobalTransform * body.Animator.Pose[Bone.HandR].ToGodot();
            float off = new Vector2(hand.X - trunk.Base.X, hand.Z - trunk.Base.Z).Length() - trunk.Radius;
            if (Mathf.Abs(off) < 0.06f) resting++;
        });
        Check.True(resting > 12, $"the hand was on the trunk only {resting} frames");
    }
}
