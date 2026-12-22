using System;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using static MiasmaGame.Tests.Mobility.CheckExtra;
using static MiasmaGame.Tests.Mobility.MobilityRig;

namespace MiasmaGame.Tests.Mobility;

/// <summary>
/// Drives the character through the obstacle course with scripted commands, headless, at a fixed 60 Hz tick.
/// Runs with GdUnit4Net under --fixed-fps 60 (see game/tests/godot.runsettings), so each frame is one physics tick.
/// </summary>
[TestSuite]
public class MobilityTests
{
    private static SceneTree Tree => (SceneTree)Engine.GetMainLoop();

    private const int Second = 60;
    private static readonly Vector3 Start = Vector3.Zero;

    // ---------- Slopes ----------

    [TestCase, RequireGodotRuntime] public async Task Slope20_WalksUp() => await WalksUpSlope(Tree, Lane.Slope20, 20f);
    [TestCase, RequireGodotRuntime] public async Task Slope35_WalksUp() => await WalksUpSlope(Tree, Lane.Slope35, 35f);
    [TestCase, RequireGodotRuntime] public async Task Slope45_WalksUp() => await WalksUpSlope(Tree, Lane.Slope45, 45f);

    private static async Task WalksUpSlope(SceneTree tree, Lane lane, float degrees)
    {
        using var rig = await Create(tree, lane, Start);
        await rig.Ticks(3 * Second, _ => Walk(Forward));
        Near(TestCourse.SlopeRise, rig.Feet.Y, 0.03f, $"height after walking up {degrees} deg");
        Check.True(rig.Feet.Z > TestCourse.SlopeTopZ(degrees), $"did not reach the top (z = {rig.Feet.Z:0.00})");
        Check.Equal(0, rig.Character.ClimbCount, "climbed a ledge on a slope");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Slope55_IsNotClimbable()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Slope55, Start);
        float maxY = 0f;
        await rig.Ticks(4 * Second, _ => Walk(Forward), _ => maxY = Mathf.Max(maxY, rig.Feet.Y));
        Below(0.35f, maxY, "highest point on a 55 deg slope");
        Check.Equal(0, rig.Character.ClimbCount, "climbed the 55 deg slope as a ledge");
        Check.Equal(0, rig.Character.StepUpCount, "stepped up the 55 deg slope");
    }

    [TestCase, RequireGodotRuntime] public async Task Slope20_WalksDownWithoutLeavingGround() => await WalksDownSlope(Tree, Lane.Slope20, 20f);
    [TestCase, RequireGodotRuntime] public async Task Slope35_WalksDownWithoutLeavingGround() => await WalksDownSlope(Tree, Lane.Slope35, 35f);
    [TestCase, RequireGodotRuntime] public async Task Slope45_WalksDownWithoutLeavingGround() => await WalksDownSlope(Tree, Lane.Slope45, 45f);

    private static async Task WalksDownSlope(SceneTree tree, Lane lane, float degrees)
    {
        var top = new Vector3(0f, TestCourse.SlopeRise, TestCourse.SlopeTopZ(degrees) + 1.5f);
        using var rig = await Create(tree, lane, top);
        int airborne = 0;
        float maxUp = 0f;
        await rig.Ticks(4 * Second, _ => Walk(Back), _ =>
        {
            if (rig.Character.State != MobilityState.Grounded) airborne++;
            maxUp = Mathf.Max(maxUp, rig.Character.Velocity.Y);
        });
        Near(0f, rig.Feet.Y, 0.02f, "height at the bottom");
        Check.Equal(0, airborne, $"ticks off the ground walking down {degrees} deg");
        Below(0.05f, maxUp, "upward speed (bounce) walking down");
    }

    // ---------- Steps ----------

    [TestCase, RequireGodotRuntime] public async Task Step20_StepsUp() => await StepsUp(Tree, Lane.Step20, 0.2f);
    [TestCase, RequireGodotRuntime] public async Task Step30_StepsUp() => await StepsUp(Tree, Lane.Step30, 0.3f);
    [TestCase, RequireGodotRuntime] public async Task Step40_StepsUp() => await StepsUp(Tree, Lane.Step40, 0.4f);

    private static async Task StepsUp(SceneTree tree, Lane lane, float height)
    {
        using var rig = await Create(tree, lane, Start);
        await rig.Ticks(2 * Second, _ => Walk(Forward));
        Near(height, rig.Feet.Y, 0.01f, $"height after walking into a {height} m step");
        Check.Equal(1, rig.Character.StepUpCount, "step-up count");
        Check.Equal(0, rig.Character.ClimbCount, "used a ledge climb for a step");
        Check.True(rig.Feet.Z > TestCourse.FeatureZ + 0.5f, "did not keep walking on top of the step");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Step40_StepsUpWhenApproachingDiagonally()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Step40, new Vector3(-1f, 0f, 0.5f));
        Vector3 dir = new Vector3(0.5f, 0f, 1f).Normalized();
        await rig.Ticks(70, _ => Walk(dir)); // stop before walking off the side of the 3 m wide block
        Near(0.4f, rig.Feet.Y, 0.01f, "height after a diagonal approach");
        Check.Equal(1, rig.Character.StepUpCount, "step-up count");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Step30_UnderLowCeiling_IsNotStepped()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.StepUnderCeiling, Start);
        await rig.Ticks(2 * Second, _ => Walk(Forward));
        Near(0f, rig.Feet.Y, 0.01f, "height in front of a step without headroom");
        Check.Equal(0, rig.Character.StepUpCount, "stepped into a space too low to stand");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Step50_CanBeJumpedOnto()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Step50, Start);
        await rig.Ticks(2 * Second, i => i == 30 ? WalkJump(Forward) : Walk(Forward));
        Near(0.5f, rig.Feet.Y, 0.01f, "height after jumping onto a 0.5 m step");
        Check.Equal(0, rig.Character.ClimbCount, "used a ledge climb for a jumpable step");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Step50_BlocksAndDoesNotJitter()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Step50, Start);
        float minY = float.MaxValue, maxY = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        await rig.Ticks(3 * Second, _ => Walk(Forward), i =>
        {
            if (i < 2 * Second) return;
            minY = Mathf.Min(minY, rig.Feet.Y); maxY = Mathf.Max(maxY, rig.Feet.Y);
            minZ = Mathf.Min(minZ, rig.Feet.Z); maxZ = Mathf.Max(maxZ, rig.Feet.Z);
        });
        Near(0f, rig.Feet.Y, 0.01f, "height in front of a 0.5 m step");
        Check.Equal(0, rig.Character.StepUpCount, "stepped up 0.5 m");
        Check.Equal(0, rig.Character.ClimbCount, "climbed 0.5 m as a ledge");
        Below(0.002f, maxY - minY, "vertical jitter pushing into the 0.5 m step");
        Below(0.002f, maxZ - minZ, "horizontal jitter pushing into the 0.5 m step");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Step40_StandingOnEdge_DoesNotJitter()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Step40, Start);
        // Walk until the step happens, then let go of the stick right on the edge.
        int stepTick = -1;
        await rig.Ticks(2 * Second, i => stepTick < 0 ? Walk(Forward) : default, i =>
        {
            if (stepTick < 0 && rig.Character.StepUpCount > 0) stepTick = i;
        });
        Check.True(stepTick >= 0, "never stepped up");
        Vector3 rest = rig.Feet;
        float minY = float.MaxValue, maxY = float.MinValue, maxDrift = 0f;
        await rig.Ticks(2 * Second, _ => default, _ =>
        {
            minY = Mathf.Min(minY, rig.Feet.Y); maxY = Mathf.Max(maxY, rig.Feet.Y);
            maxDrift = Mathf.Max(maxDrift, (rig.Feet - rest).Length());
        });
        Near(0.4f, rig.Feet.Y, 0.01f, "standing height on the step");
        Below(0.001f, maxY - minY, "vertical jitter standing on the step edge");
        Below(0.01f, maxDrift, "drift standing on the step edge");
        Check.True(rig.Character.IsOnFloor(), "not on floor standing on the step");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Stairs_WalksUpAtSteadyPace()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Stairs, Start);
        int topTick = -1;
        await rig.Ticks(3 * Second, _ => Walk(Forward), i =>
        {
            if (topTick < 0 && rig.Feet.Y > TestCourse.StairsTopY - 0.01f) topTick = i;
        });
        Near(TestCourse.StairsTopY, rig.Feet.Y, 0.01f, "height at the top of the stairs");
        Check.Equal(TestCourse.StairCount, rig.Character.StepUpCount, "one step-up per stair");
        // Flat walking would reach the top edge in (distance / speed) seconds; stairs should not be much slower.
        float flatTicks = (TestCourse.StairsTopZ - 0.35f) / rig.Character.MoveSpeed * Second;
        Below(flatTicks * 1.3f, topTick, "ticks to reach the top (vs flat walking)");
        GD.Print($"    stairs: top reached at tick {topTick} (flat estimate {flatTicks:0}), " +
                 $"tick cost avg {rig.Character.TotalTickMicroseconds / rig.Character.TickCount:0.0} us, max {rig.Character.MaxTickMicroseconds:0.0} us");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Stairs_WalksDownStayingGrounded()
    {
        SceneTree tree = Tree;
        var top = new Vector3(0f, TestCourse.StairsTopY, TestCourse.StairsTopZ + 1.5f);
        using var rig = await Create(tree, Lane.Stairs, top);
        int airborne = 0;
        await rig.Ticks(4 * Second, _ => Walk(Back), _ => { if (rig.Character.State != MobilityState.Grounded) airborne++; });
        Near(0f, rig.Feet.Y, 0.01f, "height at the bottom of the stairs");
        Check.Equal(0, airborne, "ticks airborne walking down the stairs");
    }

    [TestCase, RequireGodotRuntime]
    public async Task TrimeshStairs_UpAndDown()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.TrimeshStairs, Start);
        await rig.Ticks(3 * Second, _ => Walk(Forward));
        Near(TestCourse.StairsTopY, rig.Feet.Y, 0.01f, "height at the top of the triangle-mesh stairs");
        Check.Equal(TestCourse.StairCount, rig.Character.StepUpCount, "one step-up per stair");
        int airborne = 0;
        await rig.Ticks(3 * Second, _ => Walk(Back), _ => { if (rig.Character.State != MobilityState.Grounded) airborne++; });
        Near(0f, rig.Feet.Y, 0.01f, "height at the bottom");
        Check.Equal(0, airborne, "ticks airborne walking down the triangle-mesh stairs");
    }

    [TestCase, RequireGodotRuntime]
    public async Task HeightmapHill_UpAndDownStayingGrounded()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.HeightmapHill, Start);
        int airborne = 0;
        System.Action<int> watch = i => { if (i > 0 && rig.Character.State != MobilityState.Grounded) airborne++; };
        await rig.Ticks(4 * Second, _ => Walk(Forward), watch);
        float topZ = rig.Feet.Z;
        Above(TestCourse.FeatureZ + 12f, topZ, "distance walked up the hill in 4 s");
        await rig.Ticks(4 * Second, _ => Walk(Back), watch);
        Check.Equal(0, airborne, "ticks airborne on the bumpy heightmap hill");
        Check.Equal(0, rig.Character.ClimbCount, "ledge climbs on the hill");
        GD.Print($"    heightmap hill: reached z = {topZ:0.0}, step-ups on bumps: {rig.Character.StepUpCount}");
    }

    [TestCase, RequireGodotRuntime]
    public async Task NoStepUpWhileAirborne()
    {
        SceneTree tree = Tree;
        // Walk off a 1 m platform towards a 0.4 m step; the body hits the step face while falling.
        var spawn = new Vector3(0f, TestCourse.DropPlatformHeight, 0f);
        using var rig = await Create(tree, Lane.DropToStep, spawn);
        bool wasOnFloor = true;
        int airborneSteps = 0, steps = 0, airborneTicks = 0;
        await rig.Ticks(3 * Second, _ => Walk(Forward), _ =>
        {
            if (rig.Character.StepUpCount > steps)
            {
                steps = rig.Character.StepUpCount;
                if (!wasOnFloor) airborneSteps++;
            }
            if (!rig.Character.IsOnFloor()) airborneTicks++;
            wasOnFloor = rig.Character.IsOnFloor();
        });
        Check.True(airborneTicks > 5, "the character never fell");
        Check.Equal(0, airborneSteps, "step-ups started in the air");
        Check.Equal(0, rig.Character.ClimbCount, "climbed while falling past a low step");
    }

    // ---------- Jump ----------

    [TestCase, RequireGodotRuntime]
    public async Task Jump_ReachesConfiguredHeight()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Flat, Start, c => c.JumpHeight = 1.2f);
        float maxY = 0f;
        await rig.Ticks(2 * Second, i => i == 0 ? WalkJump(Vector3.Zero) : default, _ => maxY = Mathf.Max(maxY, rig.Feet.Y));
        Near(1.2f, maxY, 0.04f, "jump apex");
        Near(0f, rig.Feet.Y, 0.001f, "back on the ground");
    }

    // ---------- Ledges ----------

    // Design decision 2026-12-20: ledges are climbed only after a jump; a jump reaches ledges up to ~1.9 m
    // (higher ones, up to 2.6 m, by hanging and pulling up: HangingTests).

    [TestCase, RequireGodotRuntime] public async Task Ledge100_NotClimbedWalking() => await NotClimbed(Tree, Lane.Ledge100, jump: false);
    [TestCase, RequireGodotRuntime] public async Task Ledge130_NotClimbedWalking() => await NotClimbed(Tree, Lane.Ledge130, jump: false);
    [TestCase, RequireGodotRuntime] public async Task Ledge150_NotClimbedWalking() => await NotClimbed(Tree, Lane.Ledge150, jump: false);

    [TestCase, RequireGodotRuntime] public async Task Ledge100_ReachedWhenJumping() => await ClimbsJumping(Tree, Lane.Ledge100, 1.0f, mayLandWithoutClimb: true);
    [TestCase, RequireGodotRuntime] public async Task Ledge130_ClimbsWhenJumping() => await ClimbsJumping(Tree, Lane.Ledge130, 1.3f);
    [TestCase, RequireGodotRuntime] public async Task Ledge150_ClimbsWhenJumping() => await ClimbsJumping(Tree, Lane.Ledge150, 1.5f);
    [TestCase, RequireGodotRuntime] public async Task Ledge180_ClimbsWhenJumping() => await ClimbsJumping(Tree, Lane.Ledge180, 1.8f);

    /// <summary>Running jump about 1 m before the wall.</summary>
    private static async Task ClimbsJumping(SceneTree tree, Lane lane, float height, bool mayLandWithoutClimb = false)
    {
        using var rig = await Create(tree, lane, Start);
        await rig.Ticks(3 * Second, i => i == 20 ? WalkJump(Forward) : Walk(Forward));
        Near(height, rig.Feet.Y, 0.01f, $"height after jumping at a {height} m ledge");
        if (mayLandWithoutClimb) Check.True(rig.Character.ClimbCount <= 1, "climb count");
        else Check.Equal(1, rig.Character.ClimbCount, "climb count");
        Check.True(rig.Character.IsOnFloor(), "not on floor after climbing");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Ledge130_ClimbsFromStandingJumpAtTheWall()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Ledge130, Start);
        // Walk into the wall and stay there (no climb), then jump while still pushing.
        await rig.Ticks(3 * Second, i => i == 2 * Second ? WalkJump(Forward) : Walk(Forward));
        Near(1.3f, rig.Feet.Y, 0.01f, "height after a standing jump at the wall");
        Check.Equal(1, rig.Character.ClimbCount, "climb count");
    }

    [TestCase, RequireGodotRuntime] public async Task Ledge200_NotClimbedWalking() => await NotClimbed(Tree, Lane.Ledge200, jump: false);
    // Jumping, 2 m is within reach since 2026-12-22, slowly: see HangingTests.
    [TestCase, RequireGodotRuntime] public async Task LowCeiling_NotClimbedWalking() => await NotClimbed(Tree, Lane.LowCeiling, jump: false);
    [TestCase, RequireGodotRuntime] public async Task LowCeiling_NotClimbedJumping() => await NotClimbed(Tree, Lane.LowCeiling, jump: true);
    [TestCase, RequireGodotRuntime] public async Task Wall_NotClimbedWalking() => await NotClimbed(Tree, Lane.Wall, jump: false);
    [TestCase, RequireGodotRuntime] public async Task Wall_NotClimbedJumping() => await NotClimbed(Tree, Lane.Wall, jump: true);

    private static async Task NotClimbed(SceneTree tree, Lane lane, bool jump)
    {
        using var rig = await Create(tree, lane, Start);
        float maxY = 0f;
        // Walk into it, then keep jumping against it.
        await rig.Ticks(4 * Second, i => jump && i % 50 == 20 && i < 3 * Second ? WalkJump(Forward) : Walk(Forward),
            _ => maxY = Mathf.Max(maxY, rig.Feet.Y));
        Check.Equal(0, rig.Character.ClimbCount, "climb count");
        if (!jump) Check.True(rig.Character.IsOnFloor(), "on the floor after walking into it");
        Near(0f, rig.Feet.Y, 0.01f, "final height");
        Below(rig.Character.JumpHeight + 0.05f, maxY, "highest point (no wall climbing)");
        Check.True(rig.Feet.Z < TestCourse.FeatureZ, "ended up past the obstacle face");
    }

    // ---------- Oblique approach to steps (bug reported by Valentin 2026-12-20, video) ----------

    [TestCase, RequireGodotRuntime] public async Task Step40_Oblique10() => await StepsUpObliquely(Tree, Lane.Step40, 0.4f, 10f);
    [TestCase, RequireGodotRuntime] public async Task Step40_Oblique15() => await StepsUpObliquely(Tree, Lane.Step40, 0.4f, 15f);
    [TestCase, RequireGodotRuntime] public async Task Step40_Oblique20() => await StepsUpObliquely(Tree, Lane.Step40, 0.4f, 20f);
    [TestCase, RequireGodotRuntime] public async Task Step40_Oblique30() => await StepsUpObliquely(Tree, Lane.Step40, 0.4f, 30f);
    [TestCase, RequireGodotRuntime] public async Task Step40_Oblique45() => await StepsUpObliquely(Tree, Lane.Step40, 0.4f, 45f);
    [TestCase, RequireGodotRuntime] public async Task Step20_Oblique10() => await StepsUpObliquely(Tree, Lane.Step20, 0.2f, 10f);
    [TestCase, RequireGodotRuntime] public async Task Step20_Oblique20() => await StepsUpObliquely(Tree, Lane.Step20, 0.2f, 20f);

    /// <summary>
    /// Walks into the step face at <paramref name="degrees"/> from it (0 = parallel). The body must end on top,
    /// never sink below the floor it walks on, and never sit on the corner (between the two heights) for long.
    /// </summary>
    private static async Task StepsUpObliquely(SceneTree tree, Lane lane, float height, float degrees)
    {
        float a = Mathf.DegToRad(degrees);
        Vector3 dir = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
        // Start 0.1 m from the face (capsule radius 0.35), at the left end of the 3 m wide step.
        using var rig = await Create(tree, lane, new Vector3(-1.2f, 0f, TestCourse.FeatureZ - 0.45f));
        float minY = float.MaxValue, minVisualY = float.MaxValue;
        float yAtEnd = float.NaN;
        int onCorner = 0, lastOnCorner = -1;
        var trace = new System.Text.StringBuilder();
        // Only measure while the body is still beside / over the 3 m wide step (X < 1.0); then it walks off its end.
        await rig.Ticks(2 * Second, _ => Walk(dir), i =>
        {
            Vector3 f = rig.Feet;
            if (f.X >= 1.0f) return;
            minY = Mathf.Min(minY, f.Y);
            // Where the model is drawn: the step smoothing lowers it after a step up.
            minVisualY = Mathf.Min(minVisualY, f.Y + rig.Character.VisualOffset);
            yAtEnd = f.Y;
            // After a step up the capsule lands a few cm low (its round bottom still rests on the edge: ~3.4 cm head-on,
            // ~6 cm at 10 deg, where it moves onto the step slowly) and then rises smoothly as it walks on; that is
            // normal. More than 8 cm below the top means stuck halfway on the corner.
            if (f.Y > 0.02f && f.Y < height - 0.08f) { onCorner++; lastOnCorner = i; }
            if (i < 60 && i % 2 == 0) trace.Append($"{i}:({f.X:0.00},{f.Y:0.000},{f.Z:0.00}) ");
        });
        GD.Print($"    oblique {degrees} deg on {height} m: minY {minY:0.000}, min visual Y {minVisualY:0.000}, Y at X=1 {yAtEnd:0.000}, " +
                 $"ticks between heights {onCorner} (last {lastOnCorner}), steps {rig.Character.StepUpCount}");
        GD.Print($"      {trace}");
        Check.True(minY > -0.01f, $"sank below the floor (min feet Y {minY:0.000})");
        Check.True(minVisualY > -0.05f, $"model drawn below the floor (min visual Y {minVisualY:0.000})");
        Near(height, yAtEnd, 0.01f, "height while still over the step (on top of it)");
        Check.True(onCorner <= 2, $"stayed on the step corner for {onCorner} ticks");
        Check.Equal(1, rig.Character.StepUpCount, "step ups (more than one means it fell back and retried)");
    }

    // ---------- Running ----------

    [TestCase, RequireGodotRuntime]
    public async Task Sprint_ReachesRunSpeed()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Flat, Start);
        // Read the speed inside the run (observe): once Ticks returns, the driver has already sent a stop command.
        float walk = 0f, run = 0f;
        float Speed() => new Vector2(rig.Character.Velocity.X, rig.Character.Velocity.Z).Length();
        await rig.Ticks(Second, _ => Walk(Forward), _ => walk = Speed());
        await rig.Ticks(Second, _ => new CharacterCommand { Move = Forward, Sprint = true }, _ => run = Speed());
        Near(rig.Character.MoveSpeed, walk, 0.01f, "walking speed");
        Near(rig.Character.RunSpeed, run, 0.01f, "running speed");
        Check.True(rig.Character.IsOnFloor(), "left the floor while running");
    }

    // ---------- Facing ----------

    [TestCase, RequireGodotRuntime]
    public async Task Facing_TurnsTowardsMovement()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Flat, Start);
        Vector3[] directions = [Vector3.Right, Vector3.Back, Vector3.Left, new Vector3(1f, 0f, -1f).Normalized()];
        foreach (Vector3 dir in directions)
        {
            await rig.Ticks(Second, _ => Walk(dir));
            float dot = rig.Character.FacingDirection.Dot(dir);
            Check.True(dot > 0.995f, $"facing {rig.Character.FacingDirection} after walking towards {dir} (dot {dot})");
        }
        // Standing still keeps the last facing.
        Vector3 last = rig.Character.FacingDirection;
        await rig.Ticks(Second, _ => default);
        Check.True(rig.Character.FacingDirection.Dot(last) > 0.999f, "facing changed while standing still");
    }

    // ---------- Walls and corners ----------

    [TestCase, RequireGodotRuntime]
    public async Task VCorner_NoJitterAndCanLeave()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.VCorner, Start);
        float minY = float.MaxValue, maxY = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        await rig.Ticks(3 * Second, _ => Walk(Forward), i =>
        {
            if (i < 2 * Second) return;
            minY = Mathf.Min(minY, rig.Feet.Y); maxY = Mathf.Max(maxY, rig.Feet.Y);
            minZ = Mathf.Min(minZ, rig.Feet.Z); maxZ = Mathf.Max(maxZ, rig.Feet.Z);
        });
        Below(0.002f, maxY - minY, "vertical jitter in the V corner");
        Below(0.005f, maxZ - minZ, "horizontal jitter in the V corner");
        Near(0f, rig.Feet.Y, 0.01f, "height in the V corner");
        float apexZ = rig.Feet.Z;
        await rig.Ticks(1 * Second, _ => Walk(Back));
        Above(3f, apexZ - rig.Feet.Z, "distance walked back out of the V corner in 1 s");
        Check.Equal(0, rig.Character.ClimbCount + rig.Character.StepUpCount, "climbs/steps in the V corner");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Wall_SlidesAlongWhenWalkingDiagonally()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Wall, new Vector3(-2f, 0f, 2f));
        Vector3 dir = new Vector3(1f, 0f, 1f).Normalized();
        await rig.Ticks(1 * Second, _ => Walk(dir));
        Above(2.5f, rig.Feet.X + 2f, "distance slid along the wall in 1 s");
        Check.Equal(0, rig.Character.ClimbCount, "climbed the wall");
    }

    // ---------- Engineering properties ----------

    [TestCase, RequireGodotRuntime]
    public async Task Deterministic_SameInputsSameResult()
    {
        SceneTree tree = Tree;
        Vector3 a = await RunStairsAndLedge(tree);
        Vector3 b = await RunStairsAndLedge(tree);
        Check.True(a == b, $"two identical runs differ: {a} vs {b}");
        GD.Print($"    deterministic end position: {a.X:R} {a.Y:R} {a.Z:R}");
    }

    private static async Task<Vector3> RunStairsAndLedge(SceneTree tree)
    {
        using var rig = await Create(tree, Lane.Stairs, Start);
        await rig.Ticks(3 * Second, i => i == 100 ? WalkJump(Forward) : Walk(new Vector3(0.2f, 0f, 1f)));
        return rig.Feet;
    }

    [TestCase, RequireGodotRuntime]
    public async Task NoAllocationsPerTick()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Stairs, Start, c => c.MeasureAllocations = true);
        await rig.Ticks(30, _ => Walk(Forward)); // warm-up (JIT, first-use caches)
        rig.Character.ResetStats();
        await rig.Ticks(3 * Second, i => i == 150 ? WalkJump(Forward) : Walk(Forward));
        GD.Print($"    allocations over {rig.Character.TickCount} ticks: {rig.Character.AllocatedBytes} bytes; " +
                 $"tick avg {rig.Character.TotalTickMicroseconds / rig.Character.TickCount:0.0} us, max {rig.Character.MaxTickMicroseconds:0.0} us");
        Check.Equal(0L, rig.Character.AllocatedBytes, "bytes allocated by the character tick");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Cost_ComparedWithPlainMoveAndSlide()
    {
        SceneTree tree = Tree;
        // Same 3 s walk towards the stairs, with and without the step-up / ledge / step-down logic.
        double full = await AverageTickCost(tree, c => { });
        double plain = await AverageTickCost(tree, c => { c.StepUpEnabled = false; c.LedgeClimbEnabled = false; });
        GD.Print($"    tick cost on stairs: full controller {full:0.0} us, plain move_and_slide {plain:0.0} us");
    }

    private static async Task<double> AverageTickCost(SceneTree tree, System.Action<MobilityCharacter> configure)
    {
        double best = double.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            using var rig = await Create(tree, Lane.Stairs, Start, configure);
            await rig.Ticks(3 * Second, _ => Walk(Forward));
            best = System.Math.Min(best, rig.Character.TotalTickMicroseconds / rig.Character.TickCount);
        }
        return best;
    }

    [TestCase, RequireGodotRuntime]
    public async Task Ledge_ClimbCost()
    {
        SceneTree tree = Tree;
        using var rig = await Create(tree, Lane.Ledge130, Start, c => c.MeasureAllocations = true);
        await rig.Ticks(3 * Second, i => i == 20 ? WalkJump(Forward) : Walk(Forward));
        GD.Print($"    ledge run: tick avg {rig.Character.TotalTickMicroseconds / rig.Character.TickCount:0.0} us, " +
                 $"max {rig.Character.MaxTickMicroseconds:0.0} us, allocated {rig.Character.AllocatedBytes} bytes");
        Check.Equal(1, rig.Character.ClimbCount, "climb count");
    }
}
