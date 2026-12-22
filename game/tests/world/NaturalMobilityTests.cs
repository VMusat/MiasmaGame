using System;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.World;
using static MiasmaGame.Tests.Mobility.CheckExtra;

namespace MiasmaGame.Tests.WorldTests;

/// <summary>
/// Mobility on the natural shapes of the forest (risk G6): round fallen logs, tilted rocks, ramps, drops and the
/// bridge log, on the real world built by WorldBuilder. The course ground is flat at <see cref="Ground"/>; every
/// feature is approached from the south, walking north (-Z).
/// </summary>
[TestSuite]
public class NaturalMobilityTests
{
    private const int Second = 60;
    private static readonly Vector3 North = new(0f, 0f, -1f);
    private static float Ground => WorldRig.Data.Layout.BaseHeight;

    private static CharacterCommand Walk(Vector3 d) => new() { Move = d };
    private static CharacterCommand WalkJump(Vector3 d) => new() { Move = d, JumpPressed = true };

    /// <summary>A point on the course ground <paramref name="distance"/> m south of the obstacle's front.</summary>
    private static Vector3 InFrontOf(string name, float distance = 2f)
    {
        Obstacle o = WorldRig.Obstacle(name);
        float front = o.Kind == ObstacleKind.Log ? MathF.Max(o.Start.Z, o.End.Z) + o.Radius : o.Center.Z + o.Size.Z * 0.5f;
        return new Vector3(o.Center.X, Ground + 0.02f, front + distance);
    }

    private static float FrontZ(string name)
    {
        Obstacle o = WorldRig.Obstacle(name);
        return o.Kind == ObstacleKind.Log ? MathF.Max(o.Start.Z, o.End.Z) + o.Radius : o.Center.Z + o.Size.Z * 0.5f;
    }

    // ---------------------------------------------------------------- Fallen logs

    [TestCase, RequireGodotRuntime]
    public async Task Log03_IsSteppedOverWalking()
    {
        using var rig = await WorldRig.Create(InFrontOf("log_0.3"));
        float maxY = 0f;
        await rig.Ticks(2 * Second, _ => Walk(North), _ => maxY = Mathf.Max(maxY, rig.Feet.Y));
        Check.True(rig.Feet.Z < FrontZ("log_0.3") - 0.6f, $"did not get over the 0.3 m log (z {rig.Feet.Z:0.00})");
        Check.Equal(0, rig.Character.ClimbCount, "climbs");
        Check.True(rig.Character.StepUpCount >= 1, "no step up onto the log");
        Near(Ground, rig.Feet.Y, 0.03f, "back on the ground beyond the log");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Log06_BlocksWalkingButIsJumped()
    {
        using (var rig = await WorldRig.Create(InFrontOf("log_0.6")))
        {
            await rig.Ticks(2 * Second, _ => Walk(North));
            Check.True(rig.Feet.Z > FrontZ("log_0.6"), "walked through/over the 0.6 m log without jumping");
            Check.Equal(0, rig.Character.ClimbCount, "climbs while walking");
        }
        using (var rig = await WorldRig.Create(InFrontOf("log_0.6", 2.5f)))
        {
            await rig.Ticks(2 * Second, i => i == 18 ? WalkJump(North) : Walk(North));
            Check.True(rig.Feet.Z < FrontZ("log_0.6") - 1f, $"did not get over the 0.6 m log jumping (z {rig.Feet.Z:0.00})");
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task Log14_IsClimbedOnlyAfterAJump()
    {
        using (var rig = await WorldRig.Create(InFrontOf("log_1.4")))
        {
            await rig.Ticks(2 * Second, _ => Walk(North));
            Check.Equal(0, rig.Character.ClimbCount, "climbed the 1.4 m log walking");
            Near(Ground, rig.Feet.Y, 0.03f, "height after walking into it");
        }
        using (var rig = await WorldRig.Create(InFrontOf("log_1.4")))
        {
            float maxY = 0f;
            await rig.Ticks(3 * Second, i => i == 12 ? WalkJump(North) : (i < 70 ? Walk(North) : default),
                _ => maxY = Mathf.Max(maxY, rig.Feet.Y));
            // A round log is not a box: the jump lands on its curved front, which is walkable, and the character
            // rolls over the top without needing the ledge climb (trace checked 2026-12-20). Either way it gets on top.
            Check.True(rig.Character.ClimbCount <= 1, "more than one climb");
            Above(Ground + 1.35f, maxY, "highest point (on top of the log)");
            Check.True(rig.Feet.Z < FrontZ("log_1.4") - 1f, "did not get over the 1.4 m log");
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task LeaningLog_CanBeWalkedUpToItsSupport()
    {
        Obstacle log = WorldRig.Obstacle("log_leaning");
        // Start on the ground just south of the log's low end, walking along its axis.
        var start = new Vector3(log.Start.X, Ground + 0.02f, log.Start.Z + log.Radius + 0.6f);
        using var rig = await WorldRig.Create(start);
        float maxY = 0f;
        await rig.Ticks(4 * Second, _ => Walk(North), _ => maxY = Mathf.Max(maxY, rig.Feet.Y));
        Above(Ground + 1.5f, maxY, "highest point walking up the leaning log");
    }

    [TestCase, RequireGodotRuntime]
    public async Task BridgeLog_CanBeCrossedWithoutFalling()
    {
        Obstacle bridge = WorldRig.Obstacle("log_bridge");
        var start = new Vector3(bridge.Start.X + 1f, bridge.Start.Y + bridge.Radius + 0.05f, bridge.Start.Z);
        using var rig = await WorldRig.Create(start);
        float minY = float.MaxValue;
        var trace = new System.Text.StringBuilder();
        await rig.Ticks(20 * Second, _ => Walk(Vector3.Right) with { Steady = true }, i =>
        {
            // Only while over the log: past its end the character steps down onto the rim, as it should.
            if (rig.Feet.X < bridge.End.X - 1f) minY = Mathf.Min(minY, rig.Feet.Y);
            if (i % 30 == 0) trace.Append($"{i}:({rig.Feet.X:0.0},{rig.Feet.Y:0.00},{rig.Feet.Z:0.00}) ");
        });
        GD.Print($"    bridge: start {start}, end {WorldRig.V(bridge.End)}; {trace}");
        Check.True(rig.Feet.X > bridge.End.X - 2f, $"did not reach the far end (x {rig.Feet.X:0.0} of {bridge.End.X:0.0})");
        Above(Mathf.Min(bridge.Start.Y, bridge.End.Y) - 0.2f, minY, "lowest point while crossing (fell off?)");
    }

    // ---------------------------------------------------------------- Rocky ledges

    [TestCase, RequireGodotRuntime]
    public async Task Ledge04_IsWalkedUp()
    {
        using var rig = await WorldRig.Create(InFrontOf("ledge_0.4"));
        await rig.Ticks(Second, _ => Walk(North));
        Near(Ground + 0.4f, rig.Feet.Y, 0.02f, "height on the 0.4 m ledge");
        Check.Equal(0, rig.Character.ClimbCount, "climbs");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Ledge05_IsNotWalkedUpButIsJumped()
    {
        using (var rig = await WorldRig.Create(InFrontOf("ledge_0.5")))
        {
            await rig.Ticks(Second * 3 / 2, _ => Walk(North));
            Near(Ground, rig.Feet.Y, 0.02f, "height after walking into the 0.5 m ledge");
        }
        using (var rig = await WorldRig.Create(InFrontOf("ledge_0.5")))
        {
            // Stop walking after landing on top: the ledge is only 3 m deep and the character would walk off its back.
            await rig.Ticks(2 * Second, i => i == 10 ? WalkJump(North) : (i < 45 ? Walk(North) : default));
            Near(Ground + 0.5f, rig.Feet.Y, 0.02f, "height after jumping onto the 0.5 m ledge");
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task Ledge12_IsClimbedAfterAJump() => await ClimbsLedge("ledge_1.2", 1.2f);

    [TestCase, RequireGodotRuntime]
    public async Task Ledge17_IsClimbedAfterAJump() => await ClimbsLedge("ledge_1.7", 1.7f);

    private static async Task ClimbsLedge(string name, float height)
    {
        using (var rig = await WorldRig.Create(InFrontOf(name)))
        {
            await rig.Ticks(2 * Second, _ => Walk(North));
            Check.Equal(0, rig.Character.ClimbCount, $"climbed {name} walking");
        }
        using (var rig = await WorldRig.Create(InFrontOf(name)))
        {
            // Stop pushing once on top (ledges are 3 m deep).
            await rig.Ticks(3 * Second, i => i == 12 ? WalkJump(North) : (i < 60 ? Walk(North) : default));
            Check.Equal(1, rig.Character.ClimbCount, $"climbs of {name} after a jump");
            Near(Ground + height, rig.Feet.Y, 0.02f, $"height on {name}");
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task Ledge30_IsNotClimbed()
    {
        using var rig = await WorldRig.Create(InFrontOf("ledge_3.0"));
        // Keep jumping for 3 s, then 1 s to land (so the run never ends in the middle of a jump).
        await rig.Ticks(4 * Second, i => i % 50 == 15 && i < 3 * Second ? WalkJump(North) : Walk(North));
        Check.Equal(0, rig.Character.ClimbCount, "climbs of the 3 m ledge");
        Check.Equal(0, rig.Character.PullCount, "pull-ups of the 3 m ledge");
        Near(Ground, rig.Feet.Y, 0.02f, "final height");
    }

    [TestCase, RequireGodotRuntime]
    public async Task TiltedRock12_IsClimbedAndStoodOn()
    {
        using var rig = await WorldRig.Create(InFrontOf("rock_tilted_12"));
        await rig.Ticks(3 * Second, i => i == 12 ? WalkJump(North) : (i < 60 ? Walk(North) : default));
        Check.Equal(1, rig.Character.ClimbCount, "climbs of the 12 deg rock");
        Above(Ground + 0.8f, rig.Feet.Y, "height standing on the tilted rock");
        Check.True(rig.Character.IsOnFloor(), "not standing on the 12 deg top");
    }

    [TestCase, RequireGodotRuntime]
    public async Task TiltedRock50_CannotBeStoodOn()
    {
        using var rig = await WorldRig.Create(InFrontOf("rock_tilted_50", 2.5f));
        await rig.Ticks(4 * Second, i => i % 50 == 15 && i < 3 * Second ? WalkJump(North) : Walk(North));
        Check.Equal(0, rig.Character.ClimbCount, "climbs of the 50 deg rock");
        Below(Ground + 1.2f, rig.Feet.Y, "final height (should slide back down)");
    }

    // ---------------------------------------------------------------- Ramps

    [TestCase, RequireGodotRuntime] public async Task Ramp20_IsWalkedUp() => await WalksUpRamp("ramp_20", true);
    [TestCase, RequireGodotRuntime] public async Task Ramp35_IsWalkedUp() => await WalksUpRamp("ramp_35", true);
    [TestCase, RequireGodotRuntime] public async Task Ramp45_IsWalkedUp() => await WalksUpRamp("ramp_45", true);
    [TestCase, RequireGodotRuntime] public async Task Ramp55_IsNotWalkedUp() => await WalksUpRamp("ramp_55", false);

    private static async Task WalksUpRamp(string name, bool walkable)
    {
        using var rig = await WorldRig.Create(InFrontOf(name, 1.5f));
        float maxY = 0f;
        await rig.Ticks(3 * Second, _ => Walk(North), _ => maxY = Mathf.Max(maxY, rig.Feet.Y));
        if (walkable) Above(Ground + 1.9f, maxY, $"highest point on {name}");
        else Below(Ground + 1.0f, maxY, $"highest point on {name}");
        Check.Equal(0, rig.Character.ClimbCount, "climbs");
    }

    // ---------------------------------------------------------------- Drops

    [TestCase, RequireGodotRuntime]
    public async Task DropRamp_LeadsToTheTopOfTheTower()
    {
        using var rig = await WorldRig.Create(InFrontOf("drop_ramp", 1.5f));
        await rig.Ticks(4 * Second, i => i < 3 * Second ? Walk(North) : default);
        Near(Ground + 3f, rig.Feet.Y, 0.03f, "height at the top of the drop tower");
    }

    [TestCase, RequireGodotRuntime] public async Task Drop05() => await DropsFromTower(new Vector3(94f, 0f, 20.5f), Vector3.Left, 2.5f);
    [TestCase, RequireGodotRuntime] public async Task Drop10() => await DropsFromTower(new Vector3(98f, 0f, 20.5f), Vector3.Right, 2f);
    // Deeper than 1.2 m, an edge stops it (2026-12-22): only letting go and pressing again goes over. See EdgeTests.
    [TestCase, RequireGodotRuntime] public async Task Drop20() => await DropsFromTower(new Vector3(94.5f, 0f, 20f), North, 1f, stops: true);
    [TestCase, RequireGodotRuntime] public async Task Drop30() => await DropsFromTower(new Vector3(94f, 0f, 23.5f), Vector3.Left, 0f, stops: true);

    /// <summary>Walks off the 3 m platform and checks the landing height, that it settles and does not jitter.</summary>
    private static async Task DropsFromTower(Vector3 startXZ, Vector3 direction, float landingAboveGround, bool stops = false)
    {
        using var rig = await WorldRig.Create(new Vector3(startXZ.X, Ground + 3f + 0.02f, startXZ.Z));
        await rig.Ticks(Second * 6 / 10, _ => Walk(direction));
        if (stops)
        {
            Near(Ground + 3f, rig.Feet.Y, 0.03f, "height while stopped at the edge");
            await rig.Ticks(Second * 7 / 10, i => i < 6 ? default : Walk(direction));
        }
        float minY = float.MaxValue, maxY = float.MinValue;
        await rig.Ticks(2 * Second, _ => default, i =>
        {
            if (i < Second) return; // let it land and settle first
            minY = Mathf.Min(minY, rig.Feet.Y);
            maxY = Mathf.Max(maxY, rig.Feet.Y);
        });
        Near(Ground + landingAboveGround, rig.Feet.Y, 0.03f, "landing height");
        Check.True(rig.Character.IsOnFloor(), "not on the floor after landing");
        Below(0.003f, maxY - minY, "height variation standing after landing (jitter)");
    }

    // ---------------------------------------------------------------- Oblique approaches

    [TestCase, RequireGodotRuntime]
    public async Task Log03_Oblique20_IsSteppedOver()
    {
        Obstacle log = WorldRig.Obstacle("log_0.3");
        float a = Mathf.DegToRad(20f);
        var dir = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
        using var rig = await WorldRig.Create(new Vector3(log.Start.X + 0.3f, Ground + 0.02f, log.Start.Z + log.Radius + 0.45f));
        float minVisual = float.MaxValue;
        await rig.Ticks(Second * 3 / 2, _ => Walk(dir), _ => minVisual = Mathf.Min(minVisual, rig.Feet.Y + rig.Character.VisualOffset));
        Check.True(rig.Feet.Z < log.Start.Z - log.Radius - 0.3f, $"did not get over the log at 20 deg (z {rig.Feet.Z:0.00})");
        Above(Ground - 0.05f, minVisual, "lowest drawn height (model below the floor?)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Ledge04_Oblique20_IsWalkedUp()
    {
        Obstacle o = WorldRig.Obstacle("ledge_0.4");
        float a = Mathf.DegToRad(20f);
        var dir = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
        float left = o.Center.X - o.Size.X * 0.5f;
        using var rig = await WorldRig.Create(new Vector3(left + 0.3f, Ground + 0.02f, FrontZ("ledge_0.4") + 0.45f));
        float yOnTop = float.NaN, minVisual = float.MaxValue;
        await rig.Ticks(Second * 3 / 2, _ => Walk(dir), _ =>
        {
            if (rig.Feet.X < left + o.Size.X - 0.5f) yOnTop = rig.Feet.Y;
            minVisual = Mathf.Min(minVisual, rig.Feet.Y + rig.Character.VisualOffset);
        });
        Near(Ground + 0.4f, yOnTop, 0.07f, "height while still over the ledge");
        Above(Ground - 0.05f, minVisual, "lowest drawn height (model below the floor?)");
    }
}
