using System.Numerics;

namespace MiasmaGame.Simulation.Bodies;

/// <summary>
/// Rigid pieces of the two-headed dog. Trunk, necks and heads run along their own -Z; legs hang along their own -Y, as in
/// <see cref="Bone"/>. Legs: left hind, left fore, right hind, right fore, three pieces each.
/// </summary>
public enum BeastBone
{
    Hips, Chest,
    NeckL, HeadL, JawL,
    NeckR, HeadR, JawR,
    UpperLH, LowerLH, PawLH,
    UpperLF, LowerLF, PawLF,
    UpperRH, LowerRH, PawRH,
    UpperRF, LowerRF, PawRF,
    Tail, TailTip,
}

/// <summary>Measures (m) of the dog standing with its feet around the origin, facing -Z. About 0.95 at the withers.</summary>
public sealed record BeastShape
{
    public const int Bones = 22, Legs = 4;

    public float Size { get; init; } = 1f;

    /// <summary>From hips to shoulders.</summary>
    public float Back => 0.84f * Size;
    public float HipHeight => 0.76f * Size;
    public float ShoulderHeight => 0.72f * Size;
    public float LegSide => 0.15f * Size;
    public float Neck => 0.34f * Size;
    /// <summary>The necks leave the chest this much to either side, over the shoulders, and ahead of them.</summary>
    public Vector3 NeckBase => new Vector3(0.1f, 0.1f, -0.17f) * Size;
    public float Tail => 0.27f * Size;

    public static bool Fore(int leg) => leg % 2 == 1;
    /// <summary>-1 left, 1 right.</summary>
    public static float Side(int leg) => leg < 2 ? -1f : 1f;
    public float Upper(int leg) => (Fore(leg) ? 0.33f : 0.36f) * Size;
    public float Lower(int leg) => (Fore(leg) ? 0.34f : 0.36f) * Size;
    /// <summary>From the wrist or the hock down to the sole: dogs walk on their toes.</summary>
    public float Paw(int leg) => (Fore(leg) ? 0.13f : 0.21f) * Size;
    public float Height(int leg) => Fore(leg) ? ShoulderHeight : HipHeight;
    /// <summary>Where a leg hangs from, seen from above.</summary>
    public Vector3 Under(int leg) => new(Side(leg) * LegSide, 0f, Fore(leg) ? -0.5f * Back : 0.5f * Back);

    /// <summary>Joint of a piece in the mesh, before it is posed.</summary>
    public Vector3 Rest(BeastBone bone)
    {
        var chest = new Vector3(0f, ShoulderHeight, -0.5f * Back);
        var hips = new Vector3(0f, HipHeight, 0.5f * Back);
        switch (bone)
        {
            case BeastBone.Hips: return hips;
            case BeastBone.Chest: return chest;
            case BeastBone.Tail: return hips + new Vector3(0f, 0.08f, 0.2f) * Size;
            case BeastBone.TailTip: return Rest(BeastBone.Tail) + new Vector3(0f, 0f, Tail);
        }
        if (bone <= BeastBone.JawR)
        {
            float side = bone < BeastBone.NeckR ? -1f : 1f;
            Vector3 neck = chest + NeckBase with { X = NeckBase.X * side };
            return ((int)bone - 2) % 3 == 0 ? neck : neck - new Vector3(0f, 0f, Neck);
        }
        int leg = ((int)bone - (int)BeastBone.UpperLH) / 3, piece = ((int)bone - (int)BeastBone.UpperLH) % 3;
        Vector3 at = Under(leg) with { Y = Height(leg) };
        return at - new Vector3(0f, piece == 0 ? 0f : piece == 1 ? Upper(leg) : Upper(leg) + Lower(leg), 0f);
    }
}

/// <summary>Where every piece of the dog is, relative to its feet and facing (-Z forward).</summary>
public sealed class BeastPose
{
    public Vector3[] Joints { get; } = new Vector3[BeastShape.Bones];
    public Quaternion[] Rotations { get; } = new Quaternion[BeastShape.Bones];

    public Vector3 this[BeastBone bone] => Joints[(int)bone];

    public void Set(BeastBone bone, Vector3 joint, Quaternion rotation)
    {
        Joints[(int)bone] = joint;
        Rotations[(int)bone] = rotation;
    }
}
