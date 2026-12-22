using System.Numerics;

namespace MiasmaGame.Simulation.Bodies;

public enum BodyAction
{
    Ground,
    Air,
    /// <summary>Getting over an edge: <see cref="BodyInput.Edge"/> and <see cref="BodyInput.Inward"/> say where.</summary>
    Climb,
    /// <summary>No strength left: the limbs just lie there (somebody else lays the body down).</summary>
    Limp,
}

/// <summary>What the arms are doing besides walking.</summary>
public enum BodyGesture
{
    None,
    /// <summary>Concentrating: a hand to the temple, the head bowed.</summary>
    Focus,
    /// <summary>Drawing: the same, with the other hand held out towards <see cref="BodyInput.Aim"/>.</summary>
    Reach,
    /// <summary>Cutting: the arm and the body sweep from <see cref="BodyInput.AimFrom"/> to <see cref="BodyInput.Aim"/>.</summary>
    Slash,
    /// <summary>The stroke breaks in the hand: it is snatched back and the head turns away.</summary>
    Flinch,
    /// <summary>Bent down over somebody at <see cref="BodyInput.Aim"/>, both hands on them.</summary>
    Help,
}

/// <summary>All the animator needs to know, every frame. World space, metres and seconds.</summary>
public struct BodyInput
{
    /// <summary>The feet's centre, as shown on screen.</summary>
    public Vector3 Root { get; set; }
    /// <summary>Facing (radians): 0 looks towards -Z.</summary>
    public float Yaw { get; set; }
    public Vector3 Velocity { get; set; }
    public BodyAction Action { get; set; }
    public BodyGesture Gesture { get; set; }
    public Vector3 Aim { get; set; }
    /// <summary>Slash: where it starts, how far through it (0..1), and how much it carries the body along (1 = a Cut that bites).</summary>
    public Vector3 AimFrom { get; set; }
    public float GestureProgress { get; set; }
    public float GestureForce { get; set; }
    /// <summary>Point of the edge being climbed, and the horizontal direction over it.</summary>
    public Vector3 Edge { get; set; }
    public Vector3 Inward { get; set; }
    /// <summary>How fast gestures start and end: over 1 while the game is slowed down.</summary>
    public float GestureRate { get; set; }
    /// <summary>0..1, a nod of the head.</summary>
    public float Nod { get; set; }
    /// <summary>Losing balance: horizontal, towards where it is falling; length 1 = lost.</summary>
    public Vector3 Lean { get; set; }
    /// <summary>Walking with care: a little lower, arms out.</summary>
    public bool Careful { get; set; }
    /// <summary>Landing hard, stumbling, slipping; and how far through it (0..1).</summary>
    public WeightAction Weight { get; set; }
    public float WeightProgress { get; set; }
    /// <summary>What each hand rests on, if anything.</summary>
    public Vector3? GripL { get; set; }
    public Vector3? GripR { get; set; }
}

/// <summary>
/// Poses a body of rigid pieces by code: feet and hands go where they touch something, knees and elbows follow, and the
/// trunk balances over them. Pure C#; the same inputs give the same pose. Nothing here moves the character.
/// </summary>
public sealed class BodyAnimator
{
    // What is worked out each frame before placing the pieces, relative to the body. Kept as a list so that a change of
    // action starts from whatever was on screen: the difference fades away.
    private enum Part { Pelvis, PelvisTurn, ChestTurn, HeadTurn, HandL, HandR, ElbowL, ElbowR, AnkleL, AnkleR, FootTurnL, FootTurnR, KneeL, KneeR }
    private const int Parts = 14;

    private readonly Vector3[] _want = new Vector3[Parts], _shown = new Vector3[Parts], _left = new Vector3[Parts];
    private readonly Stride _stride;
    private BodyAction _action;
    private bool _started;
    private Vector3 _velocity, _push, _lean;
    private float _crouch, _crouchSpeed, _airTime, _fall, _time, _drop, _careful;
    private static readonly BodyGesture[] Gestures = [BodyGesture.Focus, BodyGesture.Reach, BodyGesture.Slash, BodyGesture.Flinch, BodyGesture.Help];
    private readonly float[] _gestures = new float[Gestures.Length];
    // A blow cut short by something else fades from where it was.
    private BodyInput _slash, _flinch;
    private readonly Vector3[] _grip = new Vector3[2];
    private readonly float[] _gripping = new float[2];
    private float _roll;

    public BodyAnimator(BodyShape shape)
    {
        Shape = shape;
        _stride = new Stride(shape);
    }

    public BodyShape Shape { get; }
    public BodyPose Pose { get; } = new();
    public Stride Steps => _stride;

    /// <summary>Starts from scratch: placed somewhere else.</summary>
    public void Reset()
    {
        _started = false;
        _stride.Reset();
    }

    public void Update(float dt, in BodyInput input, IGroundProbe ground)
    {
        if (dt <= 0f) return;
        _time += dt;
        if (!_started)
        {
            _velocity = input.Velocity;
            _push = Vector3.Zero;
            _crouch = _crouchSpeed = _drop = _careful = 0f;
            _lean = Vector3.Zero;
        }
        Vector3 local = ToLocal(input.Velocity, input.Yaw);
        Vector3 gained = ToLocal(input.Velocity - _velocity, input.Yaw) / dt;
        _velocity = input.Velocity;
        gained.Y = 0f;
        if (gained.Length() > 30f) gained *= 30f / gained.Length();
        _push = Vector3.Lerp(_push, gained, 1f - MathF.Exp(-9f * dt));

        BodyAction before = _action;
        _action = input.Action;
        if (_action == BodyAction.Air)
        {
            _airTime = before == BodyAction.Air ? _airTime + dt : 0f;
            _fall = MathF.Max(0f, -input.Velocity.Y);
        }
        else if (before == BodyAction.Air && _action == BodyAction.Ground && _started && _airTime > 0.08f)
        {
            _crouchSpeed += MathF.Min(_fall * 0.55f, 4.5f); // the knees take the landing
        }
        // A damped spring: sinks and comes back up without bouncing.
        _crouchSpeed += (-140f * _crouch - 22f * _crouchSpeed) * dt;
        _crouch = Math.Clamp(_crouch + _crouchSpeed * dt, -0.03f, 0.42f);

        if (input.Gesture == BodyGesture.Slash) _slash = input;
        if (input.Gesture == BodyGesture.Flinch) _flinch = input;
        for (int k = 0; k < Gestures.Length; k++)
        {
            // A blow starts quickly; everything else eases in and out.
            float seconds = Gestures[k] is BodyGesture.Slash or BodyGesture.Flinch && input.Gesture == Gestures[k] ? 0.12f : 0.22f;
            _gestures[k] = Approach(_gestures[k], input.Gesture == Gestures[k] ? 1f : 0f, dt * MathF.Max(1f, input.GestureRate) / seconds);
        }

        _roll = 0f;
        switch (_action)
        {
            case BodyAction.Air: InTheAir(local); break;
            case BodyAction.Climb: Climbing(input); break;
            case BodyAction.Limp: Lying(); break;
            default:
                if (before != BodyAction.Ground) _stride.Reset();
                OnTheGround(dt, input, local, ground);
                Rest(dt, input);
                Heavily(input);
                break;
        }
        for (int k = 0; k < Gestures.Length && _action != BodyAction.Limp; k++)
        {
            if (_gestures[k] > 0f) Gesture(Gestures[k], Smooth(0f, 1f, _gestures[k]), input);
        }
        Set(Part.HeadTurn, Get(Part.HeadTurn) + new Vector3(-0.5f * MathF.Sin(Math.Clamp(input.Nod, 0f, 1f) * MathF.PI), 0f, 0f));

        // From one action to another without a jump.
        float fade = MathF.Exp(-dt / 0.07f);
        for (int k = 0; k < Parts; k++)
        {
            _left[k] = !_started ? Vector3.Zero : before != _action ? _shown[k] - _want[k] : _left[k] * fade;
            _shown[k] = _want[k] + _left[k];
        }
        _started = true;
        Place();
    }

    // ---------------------------------------------------------------- Actions

    private void OnTheGround(float dt, in BodyInput input, Vector3 local, IGroundProbe ground)
    {
        _stride.Update(dt, input.Root, input.Yaw, input.Velocity, ground);
        float speed = _stride.Speed, run = Smooth(3.5f, 6.5f, speed), moving = Smooth(0.2f, 1.5f, speed);
        float turn = MathF.Tau * _stride.Phase;

        // Feet: exactly where the steps say.
        for (int k = 0; k < 2; k++)
        {
            ref Foot foot = ref _stride[k];
            float yaw = Stride.Angle(foot.Yaw - input.Yaw);
            Vector3 normal = ToLocal(foot.Normal, input.Yaw);
            float slope = MathF.Atan2(normal.Z, normal.Y), side = -MathF.Atan2(normal.X, normal.Y);
            float flat = foot.Swinging ? Smooth(0.5f, 1f, foot.Progress) : 1f;
            var tilt = new Vector3(slope * flat - foot.Roll, yaw, side * flat);
            // It turns over the ball of the foot or over the heel, whichever is down.
            Vector3 pivot = new(0f, -Shape.AnkleHeight, foot.Roll > 0f ? -Shape.Toe : Shape.Heel);
            Quaternion whole = Turn(tilt), resting = Turn(new Vector3(slope * flat, yaw, side * flat));
            Vector3 sole = ToLocal(foot.Sole - input.Root, input.Yaw);
            Vector3 ankle = sole + Vector3.Transform(new Vector3(0f, Shape.AnkleHeight, 0f), resting);
            ankle += Vector3.Transform(pivot, resting) - Vector3.Transform(pivot, whole);
            Set(Part.AnkleL + k, ankle);
            Set(Part.FootTurnL + k, tilt);
            Set(Part.KneeL + k, new Vector3((k == 0 ? -0.12f : 0.12f) - MathF.Sin(yaw) * 0.6f, 0.15f, -1f));
        }

        // Balance: the trunk goes with the fall, the hips the other way, the arms out and round.
        _lean += (ToLocal(input.Lean, input.Yaw) - _lean) * (1f - MathF.Exp(-14f * dt));
        _careful += ((input.Careful ? 1f : 0f) - _careful) * (1f - MathF.Exp(-7f * dt));
        float unsteady = MathF.Min(1f, _lean.Length());
        float crouch = MathF.Max(_crouch, 0.05f * _careful + 0.07f * unsteady);

        // Hips: up and down twice per stride, low enough for the foot on the ground to reach.
        float bob = MathF.Cos(2f * turn - 2f * MathF.Tau * 0.5f * Stride.Ground(speed)) * (0.012f + 0.018f * run) * moving;
        float hips = Shape.HipHeight - 0.02f * moving - 0.035f * run * moving + bob - crouch;
        float sway = MathF.Cos(turn - MathF.PI * Stride.Ground(speed)) * -0.022f * moving * (1f - 0.6f * run);
        float reach = (Shape.Thigh + Shape.Shin) * 0.997f, lowest = hips;
        for (int k = 0; k < 2; k++)
        {
            ref Foot foot = ref _stride[k];
            if (foot.Swinging) continue;
            Vector3 ankle = Get(Part.AnkleL + k);
            float dx = ankle.X - (k == 0 ? -Shape.HipSide : Shape.HipSide) - sway, dz = ankle.Z;
            float can = ankle.Y + MathF.Sqrt(MathF.Max(0.05f, reach * reach - dx * dx - dz * dz));
            lowest = MathF.Min(lowest, can);
        }
        float drop = MathF.Max(0f, hips - lowest);
        _drop = drop > _drop ? drop : _drop + (drop - _drop) * (1f - MathF.Exp(-9f * dt));
        hips -= _drop;
        Vector3 lean = _push * 0.012f;
        float forward = 0.03f + 0.018f * speed * moving + Math.Clamp(-lean.Z, -0.25f, 0.25f) + crouch * 1.1f - 0.75f * _lean.Z;
        float aside = Math.Clamp(-lean.X, -0.2f, 0.2f) - 0.65f * _lean.X;
        float twist = MathF.Cos(turn) * (0.1f + 0.08f * run) * moving;
        float breath = MathF.Sin(_time * 1.7f) * (1f - moving);
        Set(Part.Pelvis, new Vector3(sway + 0.07f * _lean.X, hips, 0.05f * crouch + 0.05f * _lean.Z));
        Set(Part.PelvisTurn, new Vector3(-forward * 0.4f, -twist * 0.7f, aside * 0.5f + sway * 0.8f));
        Set(Part.ChestTurn, new Vector3(-forward + 0.012f * breath, twist, aside));
        Set(Part.HeadTurn, new Vector3(-forward * 0.15f, 0f, aside * 0.3f) - new Vector3(0.45f * _lean.Z, 0f, 0.5f * aside));

        // Arms: each against the leg of its side.
        for (int k = 0; k < 2; k++)
        {
            float leg = MathF.Cos(turn + MathF.PI * k);
            float swing = -leg * (0.32f + 0.05f * speed) * moving + 0.05f;
            float bend = 0.2f + moving * (0.15f + 0.17f * speed) + MathF.Max(0f, swing) * 0.4f;
            ArmAt(k, swing - 0.12f * run, MathF.Min(bend, 1.65f), 0.1f + 0.06f * run + 0.012f * breath + crouch * 0.7f + ArmOut(k, unsteady));
        }
    }

    /// <summary>Arms held out to balance: the one away from the fall highest, both waving when it is nearly lost.</summary>
    private float ArmOut(int k, float unsteady)
    {
        float side = k == 0 ? -1f : 1f;
        float wave = MathF.Sin(_time * 11f + k * 1.9f) * 0.3f * unsteady;
        return 0.55f * _careful + (0.75f - 0.5f * side * _lean.X) * unsteady + wave;
    }

    private void InTheAir(Vector3 local)
    {
        float up = Smooth(-2.5f, 3f, local.Y), falling = Smooth(-2f, -8f, local.Y);
        float ahead = Math.Clamp(-local.Z / 7f, -1f, 1f);
        // The leg in front keeps the knee high; falling, both look for the ground.
        bool left = _stride.Phase is < 0.25f or >= 0.75f;
        for (int k = 0; k < 2; k++)
        {
            bool front = left == (k == 0);
            float side = (k == 0 ? -1f : 1f) * Shape.HipSide * (1f + 0.5f * falling);
            float high = front ? 0.36f * up + 0.16f : 0.12f + 0.06f * up;
            float z = (front ? -0.3f : 0.28f) * (0.35f + 0.65f * MathF.Abs(ahead)) * (1f - 0.5f * falling);
            Set(Part.AnkleL + k, new Vector3(side, Shape.AnkleHeight + high, z));
            Set(Part.FootTurnL + k, new Vector3(front ? -0.15f - 0.2f * up : -0.6f, 0f, 0f));
            Set(Part.KneeL + k, new Vector3(side, 0.2f, -1f));
            float swing = (front ? -0.4f : 0.7f) * (1f - falling) + 0.3f * falling;
            ArmAt(k, swing, 0.7f - 0.2f * falling, 0.35f + 0.75f * falling);
        }
        Set(Part.Pelvis, new Vector3(0f, Shape.HipHeight + 0.02f, 0f));
        Set(Part.PelvisTurn, new Vector3(-0.08f * ahead, 0f, 0f));
        Set(Part.ChestTurn, new Vector3(-0.12f - 0.12f * ahead, 0f, 0f));
        Set(Part.HeadTurn, new Vector3(0.05f - 0.3f * falling, 0f, 0f));
    }

    private void Climbing(in BodyInput input)
    {
        Vector3 edge = ToLocal(input.Edge - input.Root, input.Yaw), inward = ToLocal(input.Inward, input.Yaw);
        var right = new Vector3(-inward.Z, 0f, inward.X);
        // From hanging (edge over the head) to standing over it (edge at the feet).
        float over = 1f - Math.Clamp(edge.Y / 1.3f, 0f, 1f);
        float past = Math.Clamp(-Vector3.Dot(edge, inward) / 0.5f, 0f, 1f); // the hips are over the edge
        float hips = Shape.HipHeight - 0.3f * Smooth(0.5f, 1f, over) * (1f - 0.7f * past);
        float bend = 0.12f + 0.75f * Smooth(0.35f, 0.85f, over) * (1f - 0.75f * past);
        Set(Part.Pelvis, new Vector3(0f, hips, 0f) - inward * (0.1f * (1f - over)));
        Set(Part.PelvisTurn, new Vector3(-bend * 0.4f, 0f, 0f));
        Set(Part.ChestTurn, new Vector3(-bend, 0f, 0f));
        Set(Part.HeadTurn, new Vector3(0.45f * (1f - over), 0f, 0f));
        for (int k = 0; k < 2; k++)
        {
            float side = k == 0 ? -1f : 1f;
            Vector3 hold = edge + right * (side * 0.24f) + inward * 0.06f + new Vector3(0f, 0.03f, 0f);
            Set(Part.HandL + k, Vector3.Lerp(hold, new Vector3(side * 0.3f, Shape.HipHeight - 0.05f, -0.25f), past));
            Set(Part.ElbowL + k, right * (side * 0.7f) - inward * 0.6f + new Vector3(0f, over > 0.5f ? 0.4f : -0.5f, 0f));
            // One foot pushes against the wall while the other knee comes over the edge.
            bool first = k == 1;
            float wall = Vector3.Dot(edge, inward) - 0.1f;
            float step = Smooth(first ? 0.35f : 0.65f, first ? 0.75f : 1f, over);
            Vector3 pushing = inward * wall + right * (side * 0.12f) + new Vector3(0f, (first ? 0.42f : 0.2f) + 0.13f * MathF.Sin(edge.Y * 7f + k * MathF.PI) * (1f - over), 0f);
            Vector3 up = inward * Math.Clamp(wall + (first ? 0.28f : 0.12f), first ? 0.12f : -0.25f, 0.42f) + right * (side * 0.12f) + new Vector3(0f, MathF.Max(edge.Y, 0f) + Shape.AnkleHeight, 0f);
            Set(Part.AnkleL + k, Vector3.Lerp(pushing, up, step) + new Vector3(0f, 0.12f * MathF.Sin(step * MathF.PI), 0f));
            Set(Part.FootTurnL + k, new Vector3(0.7f * (1f - step), 0f, 0f));
            Set(Part.KneeL + k, inward + new Vector3(0f, 0.6f, 0f) + right * (side * 0.35f));
        }
    }

    private void Lying()
    {
        Set(Part.Pelvis, new Vector3(0f, Shape.HipHeight, 0f));
        Set(Part.PelvisTurn, Vector3.Zero);
        Set(Part.ChestTurn, new Vector3(0f, 0f, 0.06f));
        Set(Part.HeadTurn, new Vector3(0f, 0.35f, 0.1f));
        for (int k = 0; k < 2; k++)
        {
            float side = k == 0 ? -1f : 1f;
            Set(Part.AnkleL + k, new Vector3(side * 0.2f, Shape.AnkleHeight + (k == 0 ? 0.13f : 0.01f), 0f));
            Set(Part.FootTurnL + k, new Vector3(-0.4f, -side * 0.5f, 0f));
            Set(Part.KneeL + k, new Vector3(side * 0.8f, 0f, -1f));
            ArmAt(k, k == 0 ? 0.1f : -0.02f, k == 0 ? 0.5f : 0.15f, k == 0 ? 0.9f : 0.45f);
        }
    }

    private void Gesture(BodyGesture gesture, float w, in BodyInput input)
    {
        Vector3 aim = ToLocal(input.Aim - input.Root, input.Yaw);
        switch (gesture)
        {
            case BodyGesture.Focus:
                ToTheTemple(w);
                return;
            case BodyGesture.Reach:
                ToTheTemple(w);
                Mix(Part.HandR, ArmTowards(aim, 0.93f), w);
                Mix(Part.ElbowR, new Vector3(0.6f, -1f, 0.2f), w);
                Mix(Part.ChestTurn, new Vector3(-0.08f, 0.22f, 0f), w);
                Mix(Part.HeadTurn, new Vector3(-0.05f, -0.2f, 0f), w);
                return;
            case BodyGesture.Slash:
                Slash(w, ToLocal(_slash.AimFrom - _slash.Root, _slash.Yaw), ToLocal(_slash.Aim - _slash.Root, _slash.Yaw), _slash);
                return;
            case BodyGesture.Flinch:
                float back = MathF.Sin(MathF.PI * MathF.Sqrt(Math.Clamp(_flinch.GestureProgress, 0f, 1f))) * w;
                Mix(Part.HandR, new Vector3(0.2f, Shape.HipHeight + 0.5f, -0.14f), back);
                Mix(Part.ElbowR, new Vector3(1f, -0.4f, 0.4f), back);
                Mix(Part.ChestTurn, new Vector3(0.22f, -0.35f, 0f), back);
                Mix(Part.HeadTurn, new Vector3(-0.2f, 0.55f, 0.1f), back);
                Mix(Part.Pelvis, Get(Part.Pelvis) + new Vector3(0f, -0.05f, 0.09f), back);
                return;
        }
        // Kneeling over somebody.
        Vector3 pelvis = Get(Part.Pelvis);
        Mix(Part.Pelvis, pelvis with { Y = Shape.HipHeight * 0.52f, Z = 0.1f }, w);
        Mix(Part.ChestTurn, new Vector3(-0.65f, 0f, 0f), w);
        Mix(Part.PelvisTurn, new Vector3(-0.2f, 0f, 0f), w);
        Mix(Part.HeadTurn, new Vector3(-0.1f, 0f, 0f), w);
        Vector3 flat = aim with { Y = 0f };
        float far = flat.Length();
        Vector3 at = far > 0.6f ? flat * (0.6f / far) : flat;
        for (int k = 0; k < 2; k++)
        {
            float side = k == 0 ? -1f : 1f, press = 0.025f * MathF.Sin(_time * 5f + k * 1.3f);
            Mix(Part.HandL + k, at + new Vector3(side * 0.13f, 0.38f + press, 0f), w);
            Mix(Part.ElbowL + k, new Vector3(side, -0.2f, 0.4f), w);
        }
    }

    /// <summary>Two fingers to the temple, the head bowed towards them.</summary>
    private void ToTheTemple(float w)
    {
        Vector3 head = Shape.Rest(Bone.Head);
        Mix(Part.HandL, head + new Vector3(-0.13f, 0.08f, -0.09f), w);
        Mix(Part.ElbowL, new Vector3(-0.7f, -0.8f, -0.5f), w);
        Mix(Part.ChestTurn, Get(Part.ChestTurn) + new Vector3(-0.06f, 0f, 0f), w);
        Mix(Part.HeadTurn, new Vector3(-0.22f, 0.08f, 0.06f), w);
    }

    /// <summary>The right hand, at a share of the arm's length towards a point; never behind the back.</summary>
    private Vector3 ArmTowards(Vector3 aim, float share)
    {
        Vector3 shoulder = Shape.Rest(Bone.UpperArmR), to = aim - shoulder;
        if (to.Z > -0.2f) to.Z = -0.2f;
        return shoulder + Vector3.Normalize(to) * (Shape.UpperArm + Shape.Forearm) * share;
    }

    /// <summary>
    /// From one end of the stroke to the other, with the body behind it: the trunk turns with a level one and bends
    /// with an upright one, so every slant has its own movement. It goes past the end, more so if it found nothing.
    /// </summary>
    private void Slash(float w, Vector3 first, Vector3 last, in BodyInput input)
    {
        Vector3 shoulder = Shape.Rest(Bone.UpperArmR);
        Vector3 a = Direction(first - shoulder), b = Direction(last - shoulder);
        // Strokes look small from here: the arm exaggerates them to a full sweep.
        Vector3 sweep = b - a, middle = (a + b) * 0.5f;
        float size = sweep.Length();
        if (size > 1e-3f) sweep *= MathF.Max(size, 1.5f) / size;
        float t = Smooth(0f, 0.42f, input.GestureProgress), force = MathF.Max(input.GestureForce, 0.5f);
        float past = 0.5f + 0.22f * force * Smooth(0.3f, 0.6f, input.GestureProgress), on = w * (1f - Smooth(0.7f, 1f, input.GestureProgress));
        Vector3 way = middle + sweep * (-0.5f + (0.5f + past) * t);
        if (way.Z > -0.25f) way.Z = -0.25f;
        Mix(Part.HandR, shoulder + Vector3.Normalize(way) * (Shape.UpperArm + Shape.Forearm) * (0.75f + 0.22f * MathF.Sin(MathF.PI * t)), on);
        Mix(Part.ElbowR, new Vector3(0.8f, -0.8f, 0.3f), on);
        // The other arm comes down from the head and swings back a little later, as a counterweight.
        float later = on * Smooth(0.05f, 0.45f, input.GestureProgress);
        Mix(Part.HandL, new Vector3(-0.32f, Shape.HipHeight + 0.18f, 0.12f), later);
        Mix(Part.ElbowL, new Vector3(-0.8f, -0.3f, 1f), later);
        float side = sweep.X / 1.5f, up = sweep.Y / 1.5f, turn = (t - 0.4f) * 1.3f * force;
        Mix(Part.ChestTurn, new Vector3(up * turn * 0.55f - 0.12f * force * t, -side * turn * 0.9f, 0f), on);
        Mix(Part.PelvisTurn, new Vector3(0f, -side * turn * 0.3f, 0f), on);
        Mix(Part.Pelvis, Get(Part.Pelvis) + new Vector3(0f, -0.07f * force * t, -0.08f * force * t), on);
        Mix(Part.HeadTurn, new Vector3(0f, side * turn * 0.4f, 0f), on);
    }

    private static Vector3 Direction(Vector3 v) => v.LengthSquared() > 1e-8f ? Vector3.Normalize(v) : -Vector3.UnitZ;

    /// <summary>A hand on a trunk or a rock in passing.</summary>
    private void Rest(float dt, in BodyInput input)
    {
        for (int k = 0; k < 2; k++)
        {
            Vector3? on = k == 0 ? input.GripL : input.GripR;
            if (on is { } point) _grip[k] = point;
            _gripping[k] = Approach(_gripping[k], on is null ? 0f : 1f, dt / 0.18f);
            if (_gripping[k] <= 0f) continue;
            float w = Smooth(0f, 1f, _gripping[k]), side = k == 0 ? -1f : 1f;
            Mix(Part.HandL + k, ToLocal(_grip[k] - input.Root, input.Yaw), w);
            Mix(Part.ElbowL + k, new Vector3(side * 0.5f, -1f, 0.5f), w);
        }
    }

    /// <summary>Landings, stumbles and slips, over whatever the legs are doing.</summary>
    private void Heavily(in BodyInput input)
    {
        float t = input.WeightProgress;
        if (input.Weight == WeightAction.None) return;
        // In fast, out slowly.
        float w = Smooth(0f, 0.15f, t) * (1f - Smooth(0.5f, 1f, t));
        Vector3 pelvis = Get(Part.Pelvis);
        void Both(Vector3 hand, Vector3 elbow, float weight)
        {
            for (int k = 0; k < 2; k++)
            {
                float side = k == 0 ? -1f : 1f;
                Mix(Part.HandL + k, new Vector3(side * hand.X, hand.Y, hand.Z), weight);
                Mix(Part.ElbowL + k, new Vector3(side * elbow.X, elbow.Y, elbow.Z), weight);
            }
        }
        switch (input.Weight)
        {
            case WeightAction.Heavy:
                Mix(Part.Pelvis, pelvis with { Y = Shape.HipHeight * 0.68f, Z = 0.08f }, w);
                Mix(Part.ChestTurn, new Vector3(-0.5f, 0f, 0f), w);
                break;
            case WeightAction.Hands:
                Mix(Part.Pelvis, pelvis with { Y = Shape.HipHeight * 0.5f, Z = 0.12f }, w);
                Mix(Part.PelvisTurn, new Vector3(-0.4f, 0f, 0f), w);
                Mix(Part.ChestTurn, new Vector3(-1.05f, 0f, 0f), w);
                Mix(Part.HeadTurn, new Vector3(0.1f, 0f, 0f), w);
                Both(new Vector3(0.22f, 0.05f, -0.42f), new Vector3(1f, 0.2f, 0.4f), w);
                break;
            case WeightAction.Roll:
                w = Smooth(0f, 0.12f, t) * (1f - Smooth(0.8f, 1f, t));
                Mix(Part.Pelvis, new Vector3(0f, 0.42f, 0.05f), w);
                Mix(Part.PelvisTurn, new Vector3(-0.7f, 0f, 0f), w);
                Mix(Part.ChestTurn, new Vector3(-1.5f, 0f, 0f), w);
                Mix(Part.HeadTurn, new Vector3(-0.5f, 0f, 0f), w);
                Both(new Vector3(0.2f, 0.3f, -0.4f), new Vector3(1f, 0f, 0f), w);
                for (int k = 0; k < 2; k++)
                {
                    float side = k == 0 ? -1f : 1f;
                    Mix(Part.AnkleL + k, new Vector3(side * 0.1f, 0.12f, -0.05f), w);
                    Mix(Part.KneeL + k, new Vector3(side * 0.2f, 0.5f, -1f), w);
                }
                _roll = -MathF.Tau * Smooth(0.08f, 0.85f, t);
                break;
            case WeightAction.Stumble:
                Mix(Part.Pelvis, pelvis with { Y = pelvis.Y - 0.1f }, w);
                Mix(Part.ChestTurn, new Vector3(-0.85f, 0.2f, 0f), w);
                Mix(Part.HeadTurn, new Vector3(0.35f, 0f, 0f), w);
                Both(new Vector3(0.38f, 0.95f, -0.6f), new Vector3(1f, -0.4f, 0.3f), w);
                break;
            case WeightAction.Slip:
                Mix(Part.Pelvis, pelvis with { Y = Shape.HipHeight * 0.66f, Z = 0.28f }, w);
                Mix(Part.PelvisTurn, new Vector3(0.25f, 0f, 0f), w);
                Mix(Part.ChestTurn, new Vector3(0.05f, 0f, 0f), w);
                Both(new Vector3(0.62f, 0.95f, 0.15f), new Vector3(0.6f, -0.6f, 0.6f), w);
                break;
        }
    }

    // ---------------------------------------------------------------- Placing the pieces

    private void Place()
    {
        Vector3 pelvis = _shown[(int)Part.Pelvis];
        Quaternion hips = Turn(_shown[(int)Part.PelvisTurn]), chest = Turn(_shown[(int)Part.ChestTurn]);
        Quaternion head = chest * Turn(_shown[(int)Part.HeadTurn]);
        // The head stays nearly level whatever the chest does.
        head = Quaternion.Slerp(head, Turn(_shown[(int)Part.HeadTurn]), 0.65f);
        Vector3 waist = pelvis + Vector3.Transform(new Vector3(0f, Shape.Waist, 0f), hips);
        Pose.Set(Bone.Pelvis, pelvis, hips);
        Pose.Set(Bone.Chest, waist, chest);
        Pose.Set(Bone.Head, waist + Vector3.Transform(new Vector3(0f, Shape.Neck, 0f), chest), head);

        for (int k = 0; k < 2; k++)
        {
            float side = k == 0 ? -1f : 1f;
            Vector3 hip = pelvis + Vector3.Transform(new Vector3(side * Shape.HipSide, 0f, 0f), hips);
            Vector3 knee = _shown[(int)Part.KneeL + k];
            Vector3 ankle = TwoBoneSolver.Solve(hip, _shown[(int)Part.AnkleL + k], knee, Shape.Thigh, Shape.Shin, out Vector3 bend);
            Bone thigh = Bone.ThighL + 3 * k;
            Pose.Set(thigh, hip, TwoBoneSolver.Aim(hip, bend, knee));
            Pose.Set(thigh + 1, bend, TwoBoneSolver.Aim(bend, ankle, knee));
            Pose.Set(thigh + 2, ankle, Turn(_shown[(int)Part.FootTurnL + k]));

            Vector3 shoulder = waist + Vector3.Transform(new Vector3(side * Shape.ShoulderSide, Shape.Shoulder, 0f), chest);
            Vector3 elbow = _shown[(int)Part.ElbowL + k];
            Vector3 hand = TwoBoneSolver.Solve(shoulder, _shown[(int)Part.HandL + k], elbow, Shape.UpperArm, Shape.Forearm, out bend);
            Bone upper = Bone.UpperArmL + 3 * k;
            Pose.Set(upper, shoulder, TwoBoneSolver.Aim(shoulder, bend, -elbow));
            Quaternion forearm = TwoBoneSolver.Aim(bend, hand, -elbow);
            Pose.Set(upper + 1, bend, forearm);
            Pose.Set(upper + 2, hand, forearm);
        }
        if (_roll == 0f) return;
        // Head over heels: the whole body round a point low over the ground.
        Quaternion over = Quaternion.CreateFromAxisAngle(Vector3.UnitX, _roll);
        var centre = new Vector3(0f, 0.42f, -0.1f);
        for (int k = 0; k < Pose.Joints.Length; k++)
        {
            Pose.Joints[k] = centre + Vector3.Transform(Pose.Joints[k] - centre, over);
            Pose.Rotations[k] = over * Pose.Rotations[k];
        }
    }

    /// <summary>An arm hanging from its shoulder: forwards (radians), bent at the elbow and away from the body.</summary>
    private void ArmAt(int k, float forward, float bend, float away)
    {
        float side = k == 0 ? -1f : 1f;
        Quaternion chest = Turn(_want[(int)Part.ChestTurn]), hips = Turn(_want[(int)Part.PelvisTurn]);
        Vector3 shoulder = _want[(int)Part.Pelvis] + Vector3.Transform(new Vector3(0f, Shape.Waist, 0f), hips)
            + Vector3.Transform(new Vector3(side * Shape.ShoulderSide, Shape.Shoulder, 0f), chest);
        Quaternion out_ = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * away);
        Vector3 Direction(float angle) => Vector3.Transform(new Vector3(0f, -MathF.Cos(angle), -MathF.Sin(angle)), out_);
        Vector3 elbow = shoulder + Direction(forward) * Shape.UpperArm;
        Set(Part.HandL + k, elbow + Direction(forward + bend) * Shape.Forearm);
        Set(Part.ElbowL + k, Vector3.Transform(new Vector3(0f, -MathF.Sin(forward), MathF.Cos(forward)), out_) + new Vector3(side * 0.15f, 0f, 0f));
    }

    private Vector3 Get(Part part) => _want[(int)part];
    private void Set(Part part, Vector3 value) => _want[(int)part] = value;
    private void Mix(Part part, Vector3 value, float weight) => _want[(int)part] = Vector3.Lerp(_want[(int)part], value, weight);

    /// <summary>Radians about X (above 0 leans back), Y and Z.</summary>
    private static Quaternion Turn(Vector3 angles) => Quaternion.CreateFromYawPitchRoll(angles.Y, angles.X, angles.Z);

    private static Vector3 ToLocal(Vector3 v, float yaw)
    {
        float cos = MathF.Cos(yaw), sin = MathF.Sin(yaw);
        return new Vector3(v.X * cos - v.Z * sin, v.Y, v.X * sin + v.Z * cos);
    }

    private static float Approach(float from, float to, float step) => from < to ? MathF.Min(to, from + step) : MathF.Max(to, from - step);

    private static float Smooth(float from, float to, float v)
    {
        float t = Math.Clamp((v - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
