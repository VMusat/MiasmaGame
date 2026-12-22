using System.Numerics;

namespace MiasmaGame.Simulation.Bodies;

/// <summary>Rigid pieces of a body. Each hangs from its joint: the piece runs along its own -Y.</summary>
public enum Bone
{
    Pelvis, Chest, Head,
    UpperArmL, ForearmL, HandL,
    UpperArmR, ForearmR, HandR,
    ThighL, ShinL, FootL,
    ThighR, ShinR, FootR,
}

/// <summary>Measures (m) of a body standing with its feet at the origin, facing -Z.</summary>
public sealed record BodyShape
{
    public const int Bones = 15;

    public float Height { get; init; } = 1.8f;
    /// <summary>1 = normal; wider shoulders, hips and limbs above it.</summary>
    public float Build { get; init; } = 1f;

    private float Scale => Height / 1.8f;
    public float AnkleHeight => 0.08f * Scale;
    public float Thigh => 0.43f * Scale;
    public float Shin => 0.41f * Scale;
    public float HipHeight => AnkleHeight + Thigh + Shin - 0.01f;
    public float HipSide => 0.1f * Scale * Build;
    /// <summary>Where the chest turns, over the hips.</summary>
    public float Waist => 0.1f * Scale;
    /// <summary>Shoulders over the waist.</summary>
    public float Shoulder => 0.42f * Scale;
    public float ShoulderSide => 0.21f * Scale * Build;
    /// <summary>Base of the neck over the waist.</summary>
    public float Neck => 0.49f * Scale;
    public float UpperArm => 0.29f * Scale;
    public float Forearm => 0.26f * Scale;
    /// <summary>From the ankle to the ball of the foot, and to the heel.</summary>
    public float Toe => 0.15f * Scale;
    public float Heel => 0.07f * Scale;

    /// <summary>Joint of a bone in the standing body.</summary>
    public Vector3 Rest(Bone bone)
    {
        float waist = HipHeight + Waist;
        return bone switch
        {
            Bone.Pelvis => new(0f, HipHeight, 0f),
            Bone.Chest => new(0f, waist, 0f),
            Bone.Head => new(0f, waist + Neck, 0f),
            Bone.UpperArmL => new(-ShoulderSide, waist + Shoulder, 0f),
            Bone.UpperArmR => new(ShoulderSide, waist + Shoulder, 0f),
            Bone.ForearmL => Rest(Bone.UpperArmL) - new Vector3(0f, UpperArm, 0f),
            Bone.ForearmR => Rest(Bone.UpperArmR) - new Vector3(0f, UpperArm, 0f),
            Bone.HandL => Rest(Bone.ForearmL) - new Vector3(0f, Forearm, 0f),
            Bone.HandR => Rest(Bone.ForearmR) - new Vector3(0f, Forearm, 0f),
            Bone.ThighL => new(-HipSide, HipHeight, 0f),
            Bone.ThighR => new(HipSide, HipHeight, 0f),
            Bone.ShinL => new(-HipSide, HipHeight - Thigh, 0f),
            Bone.ShinR => new(HipSide, HipHeight - Thigh, 0f),
            Bone.FootL => new(-HipSide, AnkleHeight, 0f),
            _ => new(HipSide, AnkleHeight, 0f),
        };
    }
}

/// <summary>Where every piece is, relative to the body's feet and facing (-Z forward).</summary>
public sealed class BodyPose
{
    public Vector3[] Joints { get; } = new Vector3[BodyShape.Bones];
    public Quaternion[] Rotations { get; } = new Quaternion[BodyShape.Bones];

    public Vector3 this[Bone bone] => Joints[(int)bone];

    public void Set(Bone bone, Vector3 joint, Quaternion rotation)
    {
        Joints[(int)bone] = joint;
        Rotations[(int)bone] = rotation;
    }
}

/// <summary>Places a joint between two bones of fixed length: an elbow or a knee.</summary>
public static class TwoBoneSolver
{
    /// <summary>
    /// From <paramref name="root"/> towards <paramref name="target"/>, bending towards <paramref name="pole"/> (a
    /// direction). Out of reach, the limb stretches out towards the target. Returns where the end really is.
    /// </summary>
    public static Vector3 Solve(Vector3 root, Vector3 target, Vector3 pole, float upper, float lower, out Vector3 middle)
    {
        Vector3 to = target - root;
        float distance = to.Length();
        Vector3 along = distance > 1e-5f ? to / distance : -Vector3.UnitY;
        distance = Math.Clamp(distance, MathF.Abs(upper - lower) + 0.01f, (upper + lower) * 0.9995f);
        float share = (upper * upper - lower * lower + distance * distance) / (2f * distance);
        float side = MathF.Sqrt(MathF.Max(0f, upper * upper - share * share));
        Vector3 bend = pole - along * Vector3.Dot(pole, along);
        if (bend.LengthSquared() < 1e-6f) bend = Vector3.Cross(along, MathF.Abs(along.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY);
        middle = root + along * share + Vector3.Normalize(bend) * side;
        return root + along * distance;
    }

    /// <summary>Rotation of a piece that runs from one point to another, with its front (-Z) towards a direction.</summary>
    public static Quaternion Aim(Vector3 from, Vector3 to, Vector3 front)
    {
        Vector3 y = from - to;
        y = y.LengthSquared() > 1e-10f ? Vector3.Normalize(y) : Vector3.UnitY;
        Vector3 z = -(front - y * Vector3.Dot(front, y));
        if (z.LengthSquared() < 1e-6f) z = Vector3.Cross(y, MathF.Abs(y.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ);
        z = Vector3.Normalize(z);
        Vector3 x = Vector3.Cross(y, z);
        return Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f));
    }
}
