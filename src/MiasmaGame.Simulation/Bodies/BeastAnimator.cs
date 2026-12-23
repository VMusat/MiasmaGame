using System.Numerics;

namespace MiasmaGame.Simulation.Bodies;

/// <summary>One of the two heads: what it looks at and what its mouth does.</summary>
public struct BeastHead
{
    /// <summary>Point it looks at (world); null: it looks about on its own.</summary>
    public Vector3? Gaze { get; set; }
    /// <summary>Of the bite, 0..1; 0 when not biting.</summary>
    public float Bite { get; set; }
    /// <summary>0..1: teeth shown, jaw trembling.</summary>
    public float Growl { get; set; }
    /// <summary>0..1: nose to the ground.</summary>
    public float Sniff { get; set; }
}

/// <summary>What the dog is doing, this frame.</summary>
public struct BeastInput
{
    public Vector3 Root { get; set; }
    public float Yaw { get; set; }
    public Vector3 Velocity { get; set; }
    /// <summary>In the air, in a leap.</summary>
    public bool Airborne { get; set; }
    /// <summary>0..1: gathered to spring.</summary>
    public float Crouch { get; set; }
    public BeastHead Left { get; set; }
    public BeastHead Right { get; set; }
}

/// <summary>
/// Poses the dog from what it does: feet from <see cref="BeastStride"/>, shoulders and hips over them, a spine that bends
/// and stretches at a gallop, and two necks that each mind their own business. Always the same from the same inputs.
/// </summary>
public sealed class BeastAnimator(BeastShape shape)
{
    private readonly float[] _yaw = new float[2], _pitch = new float[2], _jaw = new float[2];
    private float _time, _air, _crouch, _shoulder, _hip, _lastYaw, _turning, _tailYaw, _climb;
    private bool _fresh = true, _flew;

    public BeastShape Shape { get; } = shape;
    public BeastPose Pose { get; } = new();
    public BeastStride Stride { get; } = new(shape);

    /// <summary>Where each head really looks (radians, left and up positive), from the facing of the body.</summary>
    public (float Yaw, float Pitch) Looking(int head) => (_yaw[head], _pitch[head]);

    /// <summary>Between the eyes of a head, relative to the feet.</summary>
    public Vector3 Eyes(int head)
    {
        BeastBone bone = head == 0 ? BeastBone.HeadL : BeastBone.HeadR;
        return Pose[bone] + Vector3.Transform(new Vector3(0f, 0.07f, -0.12f) * Shape.Size, Pose.Rotations[(int)bone]);
    }

    /// <summary>The nearest to a yaw (radians, left positive) a head (0 left, 1 right) can turn from the way the body faces.</summary>
    public static float WithinReach(int head, float yaw) => head == 0 ? Math.Clamp(yaw, -0.75f, 1.7f) : Math.Clamp(yaw, -1.7f, 0.75f);

    /// <summary>Placed somewhere else: it starts from scratch.</summary>
    public void Reset() => _fresh = true;

    public void Update(float dt, in BeastInput input, IGroundProbe ground)
    {
        _time += dt;
        if (_fresh)
        {
            _lastYaw = input.Yaw;
            Stride.Reset();
            (_air, _turning) = (input.Airborne ? 1f : 0f, 0f);
        }
        if (_flew && !input.Airborne) Stride.Reset(); // lands on all four, where it is
        _flew = input.Airborne;
        if (!input.Airborne) Stride.Update(dt, input.Root, input.Yaw, input.Velocity, ground);
        _air = Ease(_air, input.Airborne ? 1f : 0f, dt, input.Airborne ? 14f : 18f);
        _crouch = Ease(_crouch, input.Crouch, dt, 12f);
        _turning = Ease(_turning, dt > 0f ? Math.Clamp(Bodies.Stride.Angle(input.Yaw - _lastYaw) / dt, -5f, 5f) : 0f, dt, 8f);
        _lastYaw = input.Yaw;
        _climb = Ease(_climb, input.Airborne ? Math.Clamp(input.Velocity.Y * 0.11f, -0.5f, 0.5f) : 0f, dt, 10f);

        Trunk(dt, input, out Vector3 hips, out Quaternion hipsTurn, out Vector3 chest, out Quaternion chestTurn);
        Pose.Set(BeastBone.Hips, hips, hipsTurn);
        Pose.Set(BeastBone.Chest, chest, chestTurn);
        for (int leg = 0; leg < BeastShape.Legs; leg++) Leg(leg, input, BeastShape.Fore(leg) ? chest : hips, BeastShape.Fore(leg) ? chestTurn : hipsTurn);
        Neck(0, input.Left, input, dt, chest, chestTurn);
        Neck(1, input.Right, input, dt, chest, chestTurn);
        Tail(dt, hips, hipsTurn);
        _fresh = false;
    }

    private void Trunk(float dt, in BeastInput input, out Vector3 hips, out Quaternion hipsTurn, out Vector3 chest, out Quaternion chestTurn)
    {
        float s = Shape.Size, speed = Stride.Speed, gallop = Stride.Galloping * (1f - _air), turn = MathF.Tau * Stride.Phase;
        float moving = Math.Clamp(speed / 1.5f, 0f, 1f) * (1f - _air);
        float fore = 0.5f * (BeastStride.Level(Stride[1]) + BeastStride.Level(Stride[3])) - input.Root.Y;
        float hind = 0.5f * (BeastStride.Level(Stride[0]) + BeastStride.Level(Stride[2])) - input.Root.Y;
        if (input.Airborne) (fore, hind) = (0f, 0f);
        _shoulder = _fresh ? fore : Ease(_shoulder, fore, dt, 14f);
        _hip = _fresh ? hind : Ease(_hip, hind, dt, 14f);

        // The back arches as the hind feet come under and stretches as the fore feet reach.
        float arch = gallop * (0.09f + 0.22f * MathF.Cos(turn + 0.7f)) + 0.22f * _crouch - 0.16f * _air;
        float bob = (1f - gallop) * moving * 0.014f * MathF.Cos(2f * turn);
        float rock = gallop * 0.055f;
        float breath = (1f - moving) * 0.006f * MathF.Sin(2.1f * _time);
        float low = 0.05f * moving + 0.05f * gallop;
        float shoulderY = Shape.ShoulderHeight + _shoulder + s * (bob + breath - low - 0.24f * _crouch + rock * MathF.Cos(turn - 0.6f));
        float hipY = Shape.HipHeight + _hip + s * (bob - low - 0.13f * _crouch + rock * MathF.Cos(turn - 0.6f + MathF.PI));
        float apart = Shape.Back * MathF.Cos(arch);
        float back = 0.13f * s * _crouch; // the weight goes behind before it springs
        float slope = MathF.Atan2(shoulderY - hipY - (Shape.ShoulderHeight - Shape.HipHeight), Shape.Back) + _climb;
        var middle = new Vector3(0f, 0.5f * (shoulderY + hipY), back);
        float lean = Math.Clamp(-_turning * speed * 0.022f, -0.35f, 0.35f) * -1f;
        float sway = (1f - gallop) * moving * 0.035f * MathF.Sin(turn), bend = Math.Clamp(_turning * 0.1f, -0.35f, 0.35f);
        float half = 0.5f * apart, level = 0.5f * (shoulderY - hipY) + half * MathF.Sin(_climb);
        chest = middle + new Vector3(-MathF.Sin(bend) * half * 0.5f, level, -half * MathF.Cos(_climb));
        hips = middle + new Vector3(-MathF.Sin(bend) * half * 0.5f, -level, half * MathF.Cos(_climb));
        chestTurn = Quaternion.CreateFromYawPitchRoll(bend + sway, slope - arch, lean);
        hipsTurn = Quaternion.CreateFromYawPitchRoll(-bend - sway, slope + arch, lean * 0.8f);
    }

    private void Leg(int leg, in BeastInput input, Vector3 girdle, Quaternion turn)
    {
        bool fore = BeastShape.Fore(leg);
        float s = Shape.Size, side = BeastShape.Side(leg);
        Vector3 top = girdle + Vector3.Transform(new Vector3(side * Shape.LegSide, 0f, 0f), turn);
        Quaternion facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -input.Yaw);
        ref Foot foot = ref Stride[leg];
        Vector3 sole = Vector3.Transform(foot.Sole - input.Root, facing);
        // In the air: fore legs out in front, hind legs trailing.
        Vector3 flying = girdle + Vector3.Transform(new Vector3(side * Shape.LegSide * 0.9f, fore ? -0.36f : -0.4f, fore ? -0.46f : 0.5f) * new Vector3(1f, s, s), turn);
        sole = Vector3.Lerp(sole, flying, _air);
        // Hocks lean back, wrists nearly upright; both go over the toes as the foot leaves.
        float lean = (fore ? -0.12f : -0.42f) + foot.Roll * (1f - _air) + _air * (fore ? 0.2f : 1.3f);
        Vector3 ankle = sole + new Vector3(0f, MathF.Cos(lean), -MathF.Sin(lean)) * Shape.Paw(leg);
        Vector3 pole = Vector3.Transform(new Vector3(0f, 0f, fore ? 1f : -1f), turn), front = -Vector3.UnitZ;
        ankle = TwoBoneSolver.Solve(top, ankle, pole, Shape.Upper(leg), Shape.Lower(leg), out Vector3 bent);
        BeastBone upper = BeastBone.UpperLH + 3 * leg;
        Pose.Set(upper, top, TwoBoneSolver.Aim(top, bent, front));
        Pose.Set(upper + 1, bent, TwoBoneSolver.Aim(bent, ankle, front));
        // Out of reach the paw goes with the leg, it does not come off.
        Pose.Set(upper + 2, ankle, TwoBoneSolver.Aim(Vector3.Zero, new Vector3(0f, -MathF.Cos(lean), MathF.Sin(lean)), front));
    }

    private void Neck(int k, in BeastHead head, in BeastInput input, float dt, Vector3 chest, Quaternion turn)
    {
        float s = Shape.Size, side = k == 0 ? -1f : 1f, fast = Math.Clamp(Stride.Speed / 7f, 0f, 1f);
        Vector3 root = chest + Vector3.Transform(Shape.NeckBase with { X = Shape.NeckBase.X * side }, turn);
        float yaw, pitch;
        if (head.Gaze is { } gaze)
        {
            Vector3 to = Vector3.Transform(gaze - input.Root, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -input.Yaw)) - (root + new Vector3(0f, 0.15f * s, -0.2f * s));
            yaw = MathF.Atan2(-to.X, -to.Z);
            pitch = MathF.Atan2(to.Y, MathF.Max(0.2f, new Vector2(to.X, to.Z).Length()));
        }
        else
        {
            // Each at its own pace: glances that last, not a pendulum.
            float t = _time * 0.45f + 37f * k;
            yaw = (Glance(t, 3 + k) * 0.95f + -side * 0.25f) * (1f - 0.7f * fast);
            pitch = Glance(t * 0.8f + 5f, 11 + k) * 0.2f - 0.05f;
        }
        // Further out than in: the other neck is there.
        yaw = WithinReach(k, yaw);
        pitch = Math.Clamp(pitch, -0.9f, 0.8f);
        pitch = float.Lerp(pitch, -1.15f, head.Sniff);
        float quick = head.Bite > 0f ? 22f : head.Gaze is null ? 5f : 9f;
        _yaw[k] = _fresh ? yaw : Ease(_yaw[k], yaw, dt, quick);
        _pitch[k] = _fresh ? pitch : Ease(_pitch[k], pitch, dt, quick);

        // The bite: drawn back with the mouth open, thrown forward, shut, and a pull.
        float b = head.Bite, thrown = 0f, open = 0f, pull = 0f;
        if (b > 0f)
        {
            thrown = b < 0.3f ? -0.6f * FogSight.Smooth(0f, 0.3f, b) : float.Lerp(-0.6f, 1f, FogSight.Smooth(0.3f, 0.5f, b)) * (1f - FogSight.Smooth(0.7f, 1f, b));
            open = FogSight.Smooth(0f, 0.25f, b) * (1f - FogSight.Smooth(0.46f, 0.54f, b));
            pull = b > 0.54f ? MathF.Sin((b - 0.54f) * 40f) * (1f - b) * 1.2f : 0f;
        }
        float held = 0.62f - 0.4f * fast - 0.55f * _crouch - 0.35f * _air - 1.35f * head.Sniff - 0.3f * MathF.Max(0f, thrown);
        Quaternion neck = turn * Quaternion.CreateFromYawPitchRoll(-side * 0.22f + 0.5f * _yaw[k], held + 0.25f * _pitch[k], 0f);
        Vector3 at = root + Vector3.Transform(new Vector3(0f, 0f, -0.1f * s * thrown), neck);
        Vector3 end = at + Vector3.Transform(new Vector3(0f, 0f, -Shape.Neck), neck);
        float tremble = head.Growl * 0.025f * MathF.Sin(_time * 71f + 2f * k);
        // The head keeps its own level: it does not pitch with the gallop, only a little.
        Quaternion look = Quaternion.CreateFromYawPitchRoll(_yaw[k] + pull * 0.4f, _pitch[k] + 0.35f * MathF.Max(0f, open - 0.5f) + tremble, pull * 0.5f);
        Pose.Set(k == 0 ? BeastBone.NeckL : BeastBone.NeckR, at, neck);
        Pose.Set(k == 0 ? BeastBone.HeadL : BeastBone.HeadR, end, look);
        float pant = 0.12f * fast * (1f + MathF.Sin(_time * 11f + 2f * k));
        float jaw = MathF.Max(MathF.Max(open * 0.85f, head.Growl * 0.28f + tremble), pant * (b > 0f ? 0f : 1f));
        _jaw[k] = _fresh ? jaw : Ease(_jaw[k], jaw, dt, 30f);
        Pose.Set(k == 0 ? BeastBone.JawL : BeastBone.JawR, end, look * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -_jaw[k]));
    }

    private void Tail(float dt, Vector3 hips, Quaternion turn)
    {
        float fast = Math.Clamp(Stride.Speed / 7f, 0f, 1f);
        _tailYaw = Ease(_tailYaw, Math.Clamp(_turning * 0.25f, -0.8f, 0.8f), dt, 5f);
        float wave = 0.12f * MathF.Sin(_time * (1.3f + 5f * fast));
        Vector3 at = hips + Vector3.Transform(new Vector3(0f, 0.08f, 0.2f) * Shape.Size, turn);
        // It runs backwards: pitch up of its front is its tip down.
        Quaternion first = turn * Quaternion.CreateFromYawPitchRoll(_tailYaw + wave, 0.9f - 0.7f * fast - 0.4f * _crouch, 0f);
        Quaternion second = turn * Quaternion.CreateFromYawPitchRoll(1.8f * (_tailYaw + wave), 1.15f - 1f * fast - 0.7f * _crouch, 0f);
        Pose.Set(BeastBone.Tail, at, first);
        Pose.Set(BeastBone.TailTip, at + Vector3.Transform(new Vector3(0f, 0f, Shape.Tail), first), second);
    }

    /// <summary>-1..1: stays on something for a moment, then goes to something else.</summary>
    private static float Glance(float t, int seed)
    {
        float whole = MathF.Floor(t);
        return float.Lerp(Pick((int)whole, seed), Pick((int)whole + 1, seed), FogSight.Smooth(0.7f, 1f, t - whole));
    }

    private static float Pick(int n, int seed)
    {
        uint h = (uint)(n * 374761393 + seed * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFF) / 32767.5f - 1f;
    }

    private static float Ease(float from, float to, float dt, float rate) => from + (to - from) * (1f - MathF.Exp(-rate * dt));
}
