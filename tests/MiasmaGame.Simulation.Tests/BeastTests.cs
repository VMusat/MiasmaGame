using System.Numerics;
using MiasmaGame.Simulation.Bodies;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The body of the two-headed dog: feet that hold, legs that reach, heads that mind their own business.</summary>
public class BeastTests
{
    private const float Dt = 1f / 60f;

    private sealed class Flat : IGroundProbe
    {
        public bool Below(Vector3 from, float depth, out Vector3 point, out Vector3 normal)
        {
            (point, normal) = (@from with { Y = 0f }, Vector3.UnitY);
            return from.Y >= 0f && from.Y <= depth;
        }
    }

    private static BeastAnimator Run(float speed, float seconds, Action<BeastAnimator, Vector3>? each = null, Func<float, BeastInput, BeastInput>? change = null)
    {
        var dog = new BeastAnimator(new BeastShape());
        Vector3 at = Vector3.Zero;
        for (float t = 0f; t < seconds; t += Dt)
        {
            var input = new BeastInput { Root = at, Velocity = new Vector3(0f, 0f, -speed) };
            if (change is not null) input = change(t, input);
            dog.Update(Dt, input, new Flat());
            each?.Invoke(dog, at);
            at.Z -= speed * Dt;
        }
        return dog;
    }

    [Theory]
    [InlineData(1.4f, 1.9f, 0.3f)]
    [InlineData(3.5f, 1.5f, 0.35f)]
    [InlineData(8f, 0.7f, 0.5f)]
    public void FeetOnTheGroundDoNotSlide_AndAsManyAsTheGaitSays(float speed, float leastDown, float reach)
    {
        var before = new (bool Down, Vector3 Sole)[4];
        float down = 0f, frames = 0f, worst = 0f, time = 0f;
        Run(speed, 6f, (dog, at) =>
        {
            time += Dt;
            for (int k = 0; k < 4; k++)
            {
                Foot foot = dog.Stride[k];
                if (before[k].Down && !foot.Swinging) Assert.Equal(before[k].Sole, foot.Sole);
                before[k] = (!foot.Swinging, foot.Sole);
                if (time < 2f) continue;
                if (!foot.Swinging) down++;
                float off = MathF.Abs(foot.Sole.Z - at.Z - dog.Shape.Under(k).Z);
                if (!foot.Swinging) worst = MathF.Max(worst, off);
            }
            if (time >= 2f) frames++;
        });
        Assert.InRange(down / frames, leastDown, 4f * BeastStride.Ground(speed) + 0.4f);
        Assert.InRange(worst, 0.1f, reach + 0.12f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1.4f)]
    [InlineData(3.5f)]
    [InlineData(8f)]
    public void LegsKeepTheirLength_AndPawsReachTheGround(float speed)
    {
        float apart = 0f, time = 0f;
        Run(speed, 4f, (dog, at) =>
        {
            time += Dt;
            for (int k = 0; k < 4; k++)
            {
                BeastBone upper = BeastBone.UpperLH + 3 * k;
                Vector3 hip = dog.Pose[upper], knee = dog.Pose[upper + 1], ankle = dog.Pose[upper + 2];
                Assert.Equal(dog.Shape.Upper(k), Vector3.Distance(hip, knee), 3);
                Assert.Equal(dog.Shape.Lower(k), Vector3.Distance(knee, ankle), 3);
                if (time < 1f || dog.Stride[k].Swinging) continue;
                Vector3 paw = ankle + Vector3.Transform(new Vector3(0f, -dog.Shape.Paw(k), 0f), dog.Pose.Rotations[(int)upper + 2]);
                apart = MathF.Max(apart, Vector3.Distance(paw, dog.Stride[k].Sole - at));
            }
        });
        Assert.InRange(apart, 0f, 0.06f);
    }

    [Fact]
    public void EachHeadLooksWhereItWants()
    {
        BeastAnimator dog = Run(0f, 2f, null, (_, input) =>
        {
            input.Left = new BeastHead { Gaze = new Vector3(-5f, 1f, 0f) };
            input.Right = new BeastHead { Gaze = new Vector3(3f, 1f, -3f) };
            return input;
        });
        Assert.InRange(dog.Looking(0).Yaw, 1f, 1.7f);
        Assert.InRange(dog.Looking(1).Yaw, -1.2f, -0.4f);
        Assert.True(Vector3.Distance(dog.Pose[BeastBone.HeadL], dog.Pose[BeastBone.HeadR]) > 0.25f);
    }

    [Fact]
    public void CrouchingIsSeen_AndTheSameInputsGiveTheSamePose()
    {
        static BeastInput Low(float t, BeastInput input)
        {
            input.Crouch = t > 1f ? 1f : 0f;
            return input;
        }
        BeastAnimator up = Run(0f, 0.9f), a = Run(0f, 1.6f, null, Low), b = Run(0f, 1.6f, null, Low);
        Assert.True(up.Pose[BeastBone.HeadL].Y - a.Pose[BeastBone.HeadL].Y > 0.3f);
        Assert.Equal(a.Pose.Joints, b.Pose.Joints);
        Assert.Equal(a.Pose.Rotations, b.Pose.Rotations);
    }
}
