using System.Numerics;
using MiasmaGame.Simulation.Bodies;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The body posed by code: limbs reach, planted feet stay put, and nothing jumps from one pose to another.</summary>
public class BodyTests
{
    private const float Dt = 1f / 60f;

    private sealed class Floor(Func<Vector3, float> height) : IGroundProbe
    {
        public bool Below(Vector3 at, float depth, out Vector3 point, out Vector3 normal)
        {
            float y = height(at);
            point = at with { Y = y };
            normal = Vector3.UnitY;
            return y <= at.Y && at.Y - y <= depth;
        }
    }

    private static readonly Floor Flat = new(_ => 0f);

    [Fact]
    public void ALimbReachesItsTarget_BendsTheRightWay_AndStretchesWhenTooFar()
    {
        var root = new Vector3(0f, 0.9f, 0f);
        for (float z = -0.4f; z <= 0.4f; z += 0.1f)
        {
            var target = new Vector3(0.1f, 0.2f, z);
            Vector3 end = TwoBoneSolver.Solve(root, target, -Vector3.UnitZ, 0.43f, 0.41f, out Vector3 knee);
            Assert.True(Vector3.Distance(end, target) < 1e-3f, $"missed by {Vector3.Distance(end, target)}");
            Assert.Equal(0.43f, Vector3.Distance(root, knee), 3);
            Assert.Equal(0.41f, Vector3.Distance(knee, end), 3);
            Assert.True(knee.Z < Vector3.Lerp(root, target, 0.5f).Z, "the knee bends backwards");
        }
        Vector3 far = TwoBoneSolver.Solve(root, new Vector3(0f, -3f, 0f), -Vector3.UnitZ, 0.43f, 0.41f, out _);
        Assert.Equal(0.84f, Vector3.Distance(root, far), 2);
        Vector3 same = TwoBoneSolver.Solve(root, root, -Vector3.UnitZ, 0.43f, 0.41f, out Vector3 bend);
        Assert.True(float.IsFinite(same.Y) && float.IsFinite(bend.Y));
    }

    [Theory]
    [InlineData(1.5f)]
    [InlineData(4.5f)]
    [InlineData(7f)]
    public void AFootOnTheGroundDoesNotSlide_AndNeverGoesUnderIt(float speed)
    {
        var body = new BodyAnimator(new BodyShape());
        var velocity = new Vector3(0f, 0f, -speed);
        Vector3 root = Vector3.Zero;
        var planted = new Vector3?[2];
        float worst = 0f, lowest = 1f;
        int steps = 0, both = 0;
        for (int i = 0; i < 300; i++)
        {
            root += velocity * Dt;
            body.Update(Dt, new BodyInput { Root = root, Velocity = velocity }, Flat);
            for (int k = 0; k < 2; k++)
            {
                Bone foot = Bone.FootL + 3 * k;
                Vector3 toe = root + body.Pose[foot] + Vector3.Transform(new Vector3(0f, -body.Shape.AnkleHeight, -body.Shape.Toe), body.Pose.Rotations[(int)foot]);
                lowest = MathF.Min(lowest, toe.Y);
                if (body.Steps[k].Swinging || body.Steps[k].Roll < -0.03f || i < 60)
                {
                    planted[k] = null;
                    continue;
                }
                if (planted[k] is null) steps++;
                planted[k] ??= toe;
                worst = MathF.Max(worst, Vector3.Distance(planted[k]!.Value, toe));
            }
            if (body.Steps[0].Swinging && body.Steps[1].Swinging) both++;
        }
        Assert.True(steps >= 6, $"only {steps} steps in 4 s");
        Assert.True(worst < 0.03f, $"a planted foot slid {worst:0.000} m");
        Assert.True(lowest > -0.03f, $"a foot went {-lowest:0.000} m under the ground");
        Assert.Equal(speed > 3f, both > 0); // only running (this game's walk is a jog) leaves the ground
    }

    [Fact]
    public void AStepIsClimbedWithTheFoot_NotThroughIt()
    {
        // 0.4 m up from z = -3 on; the body goes up at once, as the controller does.
        var ground = new Floor(p => p.Z < -3f ? 0.4f : 0f);
        var body = new BodyAnimator(new BodyShape());
        var velocity = new Vector3(0f, 0f, -4.5f);
        Vector3 root = Vector3.Zero;
        for (int i = 0; i < 90; i++)
        {
            root += velocity * Dt;
            root.Y = root.Z < -2.7f ? 0.4f : 0f;
            body.Update(Dt, new BodyInput { Root = root, Velocity = velocity }, ground);
            for (int k = 0; k < 2; k++)
            {
                Foot foot = body.Steps[k];
                if (!foot.Swinging) Assert.Equal(foot.Sole.Z < -3f ? 0.4f : 0f, foot.Sole.Y, 2);
            }
        }
    }

    [Fact]
    public void StandingStill_TheFeetStayUnderTheBody_AndFollowATurn()
    {
        var body = new BodyAnimator(new BodyShape());
        for (int i = 0; i < 120; i++) body.Update(Dt, new BodyInput { Yaw = i < 30 ? 0f : MathF.PI / 2f }, Flat);
        for (int k = 0; k < 2; k++)
        {
            Assert.False(body.Steps[k].Swinging);
            Assert.Equal(MathF.PI / 2f, body.Steps[k].Yaw, 1);
            Assert.True(new Vector2(body.Steps[k].Sole.X, body.Steps[k].Sole.Z).Length() < 0.25f);
        }
    }

    [Fact]
    public void FromAnyActionToAnyOther_NoPieceJumps()
    {
        var body = new BodyAnimator(new BodyShape());
        var last = new Vector3[BodyShape.Bones];
        Vector3 root = Vector3.Zero;
        float worst = 0f;
        string where = "";
        for (int i = 0; i < 540; i++)
        {
            // Walk, jump, land, reach out, help, climb, stand, fall down and get up: 0.6 s each.
            int part = i / 36;
            var input = new BodyInput { Aim = root + new Vector3(1f, 1.4f, -5f), Inward = -Vector3.UnitZ };
            if (part is 0 or 2 or 9) input.Velocity = new Vector3(0f, 0f, -4.5f);
            if (part == 1)
            {
                input.Action = BodyAction.Air;
                input.Velocity = new Vector3(0f, 5f - 0.3f * (i - 36), -4.5f);
            }
            if (part is 3) input.Gesture = BodyGesture.Reach;
            if (part is 5) input.Gesture = BodyGesture.Help;
            if (part is 7)
            {
                input.Action = BodyAction.Climb;
                input.Edge = root + new Vector3(0f, 1.4f - 1.4f * (i - 252) / 36f, -0.3f);
            }
            if (part is 10) input.Action = BodyAction.Limp;
            if (part is 12) input.Gesture = BodyGesture.Focus;
            if (part is 13 or 14)
            {
                input.Gesture = part == 13 ? BodyGesture.Slash : BodyGesture.Flinch;
                input.AimFrom = root + new Vector3(-2f, 2.4f, -5f);
                input.GestureProgress = i % 36 / 48f;
                input.GestureForce = 1.6f;
            }
            root += input.Velocity with { Y = 0f } * Dt;
            input.Root = root;
            body.Update(Dt, input, Flat);
            for (int k = 0; k < BodyShape.Bones; k++)
            {
                Vector3 now = body.Pose.Joints[k];
                Assert.True(float.IsFinite(now.X + now.Y + now.Z), $"{(Bone)k} at step {i}");
                float moved = i == 0 ? 0f : Vector3.Distance(now, last[k]) / Dt;
                if (moved > worst) (worst, where) = (moved, $"{(Bone)k} in part {part}, step {i % 36}");
                last[k] = now;
            }
        }
        Assert.True(worst < 17f, $"{where} moved at {worst:0.0} m/s");
    }

    [Fact]
    public void SameInputsSamePose_AndNothingIsAllocated()
    {
        BodyAnimator a = Run(), b = Run();
        for (int k = 0; k < BodyShape.Bones; k++) Assert.Equal(a.Pose.Joints[k], b.Pose.Joints[k]);
        var input = new BodyInput { Velocity = new Vector3(0f, 0f, -4.5f) };
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) a.Update(Dt, input, Flat);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        static BodyAnimator Run()
        {
            var body = new BodyAnimator(new BodyShape { Height = 1.7f, Build = 1.2f });
            Vector3 root = Vector3.Zero;
            for (int i = 0; i < 200; i++)
            {
                var v = new Vector3(MathF.Sin(i * 0.05f) * 3f, 0f, -4f);
                root += v * Dt;
                body.Update(Dt, new BodyInput { Root = root, Velocity = v, Yaw = MathF.Atan2(-v.X, -v.Z) }, Flat);
            }
            return body;
        }
    }
}

public class StaminaTests
{
    [Fact]
    public void ItRunsOut_ComesBackAfterAPause_FasterStandingStill()
    {
        var s = new Stamina(50f);
        Assert.True(s.Spend(30f));
        s.Update(0.1f, still: true);
        Assert.Equal(20f, s.Current); // the pause
        Assert.False(s.Spend(30f));
        Assert.True(s.Winded);
        float Rest(bool still)
        {
            var t = new Stamina(50f);
            t.Spend(50f);
            float time = 0f;
            while (t.Winded && time < 60f)
            {
                t.Update(0.05f, still);
                time += 0.05f;
            }
            return time;
        }
        Assert.InRange(Rest(true), 0.7f, 2f);
        Assert.True(Rest(false) > Rest(true) * 1.3f);
        s.Resize(100f);
        Assert.Equal(0f, s.Share);
    }
}
