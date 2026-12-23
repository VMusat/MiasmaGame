using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation.Bodies;

namespace MiasmaGame.Stalkers;

/// <summary>
/// The provisional body of the two-headed dog (Milestone 7): lean, deep in the chest, with matted grey hair in clumps
/// along the back and the necks. Pieces as in <see cref="BeastBone"/>.
/// </summary>
public static class BeastMesh
{
    private static readonly Color Coat = new(0.36f, 0.36f, 0.38f), Under = new(0.27f, 0.27f, 0.29f), Clump = new(0.46f, 0.46f, 0.47f),
        Mane = new(0.2f, 0.2f, 0.22f), Skin = new(0.3f, 0.26f, 0.27f), Nose = new(0.07f, 0.07f, 0.08f), Mouth = new(0.34f, 0.09f, 0.1f),
        Teeth = new(0.85f, 0.82f, 0.72f), Eye = new(0.86f, 0.9f, 0.78f);

    public static ArrayMesh Build(BeastShape shape)
    {
        var b = new MeshPieces();
        float s = shape.Size;
        void On(BeastBone bone) => b.On((int)bone, shape.Rest(bone).ToGodot());
        // Along Z: from the front end to the back one; sizes are half width and half height.
        void Trunk(Vector3 front, Vector3 back, Vector2 frontSize, Vector2 backSize, Color color) =>
            b.Tube(front * s, back * s, new Vector2(frontSize.Y, frontSize.X) * s, new Vector2(backSize.Y, backSize.X) * s, color);
        // Hair in a clump: a flattened spike lying backwards.
        void Tuft(Vector3 at, float length, float up, float side, Color color) =>
            b.Tube(at * s, (at + new Vector3(side, up, length)) * s, new Vector2(0.045f, 0.03f) * s, new Vector2(0.004f, 0.004f) * s, color);

        On(BeastBone.Chest);
        Trunk(new(0f, 0f, -0.24f), new(0f, -0.03f, -0.02f), new(0.11f, 0.13f), new(0.17f, 0.24f), Coat);
        Trunk(new(0f, -0.03f, -0.02f), new(0f, 0.01f, 0.44f), new(0.17f, 0.24f), new(0.125f, 0.16f), Coat);
        Trunk(new(0f, -0.17f, -0.05f), new(0f, -0.08f, 0.34f), new(0.1f, 0.1f), new(0.07f, 0.07f), Under);
        On(BeastBone.Hips);
        Trunk(new(0f, 0.02f, -0.42f), new(0f, 0f, -0.02f), new(0.115f, 0.145f), new(0.135f, 0.155f), Coat);
        Trunk(new(0f, 0f, -0.02f), new(0f, 0.02f, 0.2f), new(0.135f, 0.155f), new(0.07f, 0.08f), Coat);
        for (int k = 0; k < 8; k++)
        {
            float z = -0.14f + 0.075f * k, side = k % 2 == 0 ? 1f : -1f;
            On(BeastBone.Chest);
            if (k < 7) Tuft(new(0.035f * side, 0.2f - 0.012f * k, z), 0.17f, 0.05f, 0.03f * side, k % 3 == 0 ? Mane : Clump);
            if (k < 6) Tuft(new(0.13f * side, 0.07f - 0.02f * (k % 3), z + 0.02f), 0.16f, -0.07f, 0.035f * side, k % 3 == 1 ? Mane : Clump);
            On(BeastBone.Hips);
            if (k < 6) Tuft(new(0.03f * side, 0.145f, z - 0.2f), 0.16f, 0.025f, 0.03f * side, k % 3 == 1 ? Clump : Mane);
            if (k < 5) Tuft(new(0.1f * side, 0.02f, z - 0.1f), 0.15f, -0.08f, 0.04f * side, Clump);
        }

        for (int k = 0; k < 2; k++)
        {
            float side = k == 0 ? -1f : 1f;
            On(BeastBone.NeckL + 3 * k);
            Trunk(new(0f, 0f, -0.36f), new(0f, -0.03f, 0.1f), new(0.07f, 0.085f), new(0.11f, 0.15f), Coat);
            for (int j = 0; j < 5; j++)
            {
                Tuft(new(0.02f * (j % 2 == 0 ? 1f : -1f), 0.08f + 0.012f * j, -0.32f + 0.085f * j), 0.16f, 0.07f, 0.03f * side, j % 2 == 0 ? Mane : Clump);
                if (j < 4) Tuft(new(0.06f * side, -0.02f, -0.28f + 0.09f * j), 0.14f, -0.06f, 0.05f * side, Clump);
                if (j < 3) Tuft(new(0f, -0.08f, -0.26f + 0.1f * j), 0.1f, -0.1f, 0.01f, Mane);
            }
            On(BeastBone.HeadL + 3 * k);
            b.Ball(new Vector3(0f, 0.01f, -0.01f) * s, 0.09f * s, Coat);
            Trunk(new(0f, 0.035f, -0.17f), new(0f, 0.03f, 0.03f), new(0.055f, 0.045f), new(0.088f, 0.08f), Coat);
            Trunk(new(0f, 0.012f, -0.34f), new(0f, 0.025f, -0.16f), new(0.03f, 0.028f), new(0.052f, 0.045f), Skin); // muzzle
            b.Box(new Vector3(0f, 0.022f, -0.348f) * s, new Vector3(0.04f, 0.03f, 0.025f) * s, Nose);
            b.Box(new Vector3(0f, -0.018f, -0.24f) * s, new Vector3(0.06f, 0.008f, 0.17f) * s, Mouth);
            foreach (float x in (System.ReadOnlySpan<float>)[-1f, 1f])
            {
                b.Box(new Vector3(0.052f * x, 0.06f, -0.15f) * s, new Vector3(0.018f, 0.016f, 0.03f) * s, Eye);
                b.Box(new Vector3(0.05f * x, 0.079f, -0.15f) * s, new Vector3(0.03f, 0.014f, 0.055f) * s, Mane); // brow
                // Ears: one of the four is torn.
                float ear = k == 1 && x > 0f ? 0.055f : 0.11f;
                b.Tube(new Vector3(0.055f * x, 0.08f, 0f) * s, new Vector3(0.085f * x, 0.08f + ear, 0.045f) * s, new Vector2(0.035f, 0.02f) * s, new Vector2(0.006f, 0.004f) * s, Under);
                b.Tube(new Vector3(0.024f * x, -0.012f, -0.315f) * s, new Vector3(0.026f * x, -0.062f, -0.31f) * s, Vector2.One * 0.008f * s, Vector2.One * 0.002f * s, Teeth);
                for (int j = 0; j < 3; j++) b.Box(new Vector3(0.032f * x, -0.022f, -0.28f + 0.035f * j) * s, new Vector3(0.007f, 0.018f, 0.016f) * s, Teeth);
            }
            On(BeastBone.JawL + 3 * k);
            Trunk(new(0f, -0.035f, -0.315f), new(0f, -0.035f, -0.03f), new(0.026f, 0.014f), new(0.055f, 0.03f), Skin);
            b.Box(new Vector3(0f, -0.018f, -0.2f) * s, new Vector3(0.045f, 0.01f, 0.18f) * s, Mouth);
            foreach (float x in (System.ReadOnlySpan<float>)[-1f, 1f])
                b.Tube(new Vector3(0.018f * x, -0.03f, -0.3f) * s, new Vector3(0.02f * x, 0.012f, -0.3f) * s, Vector2.One * 0.007f * s, Vector2.One * 0.002f * s, Teeth);
        }

        for (int leg = 0; leg < BeastShape.Legs; leg++)
        {
            bool fore = BeastShape.Fore(leg);
            float side = BeastShape.Side(leg), upper = shape.Upper(leg), lower = shape.Lower(leg), paw = shape.Paw(leg);
            On(BeastBone.UpperLH + 3 * leg);
            b.Ball(new Vector3(0f, -0.02f * s, 0f), (fore ? 0.085f : 0.1f) * s, Coat);
            b.Tube(new(0f, 0f, 0f), new(0f, -upper, 0f), (fore ? new Vector2(0.062f, 0.085f) : new Vector2(0.075f, 0.12f)) * s, new Vector2(0.042f, 0.05f) * s, Coat);
            b.Tube(new Vector3(0.03f * side, -0.08f, 0.02f) * s, new Vector3(0.05f * side, -0.24f, 0.1f) * s, new Vector2(0.03f, 0.05f) * s, Vector2.One * 0.004f * s, Clump);
            On(BeastBone.LowerLH + 3 * leg);
            b.Ball(Vector3.Zero, 0.046f * s, Coat);
            b.Tube(Vector3.Zero, new(0f, -lower, 0f), new Vector2(0.042f, 0.052f) * s, new Vector2(0.024f, 0.028f) * s, Under);
            b.Tube(new Vector3(0f, -0.04f, 0.02f) * s, new Vector3(0f, -0.2f, 0.07f) * s, new Vector2(0.02f, 0.03f) * s, Vector2.One * 0.003f * s, Mane);
            On(BeastBone.PawLH + 3 * leg);
            b.Ball(Vector3.Zero, 0.029f * s, Under);
            b.Tube(Vector3.Zero, new(0f, -paw + 0.03f * s, 0f), Vector2.One * 0.025f * s, new Vector2(0.027f, 0.03f) * s, Under);
            b.Box(new Vector3(0f, -paw + 0.025f * s, -0.03f * s), new Vector3(0.075f, 0.05f, 0.11f) * s, Mane);
            for (int j = -1; j <= 1; j++) b.Box(new Vector3(0.024f * j * s, -paw + 0.014f * s, -0.093f * s), new Vector3(0.012f, 0.016f, 0.03f) * s, Nose);
        }
        On(BeastBone.Tail);
        Trunk(Vector3.Zero, new(0f, 0f, 0.28f), new(0.035f, 0.035f), new(0.045f, 0.045f), Coat);
        Tuft(new(0f, -0.02f, 0.08f), 0.18f, -0.06f, 0.01f, Clump);
        On(BeastBone.TailTip);
        Trunk(Vector3.Zero, new(0f, 0f, 0.26f), new(0.045f, 0.045f), new(0.006f, 0.006f), Mane);
        return b.ToMesh();
    }
}
