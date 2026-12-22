using System.Numerics;

namespace MiasmaGame.Simulation.Bodies;

/// <summary>Looks for something to stand on.</summary>
public interface IGroundProbe
{
    /// <summary>First surface going down from a point (world). False: nothing within <paramref name="depth"/>.</summary>
    bool Below(Vector3 from, float depth, out Vector3 point, out Vector3 normal);
}

/// <summary>One foot: where its sole is (world) and how it is tilted.</summary>
public struct Foot
{
    /// <summary>Point of the ground under the ankle.</summary>
    public Vector3 Sole { get; set; }
    public Vector3 Normal { get; set; }
    public float Yaw { get; set; }
    /// <summary>Radians: above 0 the heel is up (on the ball of the foot), below 0 the toes are.</summary>
    public float Roll { get; set; }
    public bool Swinging { get; set; }
    /// <summary>Of the swing, 0..1.</summary>
    public float Progress { get; set; }
    /// <summary>False when it found nothing to stand on.</summary>
    public bool Supported { get; set; }

    internal Vector3 From, To;
    internal float FromYaw, Share;
}

/// <summary>
/// Steps. A foot on the ground does not move until it is lifted; the next place is predicted from the speed and looked
/// for with a ray, so it lands where there is something to stand on. Standing still, a foot steps only when it is left
/// too far from its place.
/// </summary>
public sealed class Stride(BodyShape shape)
{
    private readonly Foot[] _feet = new Foot[2];
    private float _speed;
    private bool _placed;

    public ref Foot this[int side] => ref _feet[side];

    /// <summary>Of the whole stride (two steps), 0..1; the left foot lands at 0 and the right one at 0.5.</summary>
    public float Phase { get; private set; }

    /// <summary>Speed the steps go at: follows the body's with a little delay.</summary>
    public float Speed => _speed;

    public bool Walking => _speed > 0.35f;

    /// <summary>Metres covered by two steps.</summary>
    public static float Length(float speed) => 0.75f + 0.38f * speed;

    /// <summary>Part of the stride each foot spends on the ground: under a half there is a moment in the air.</summary>
    public static float Ground(float speed) => Math.Clamp(0.66f - 0.065f * speed, 0.3f, 0.62f);

    /// <summary>Next time it starts from scratch, wherever the body is.</summary>
    public void Reset() => _placed = false;

    public void Update(float dt, Vector3 root, float yaw, Vector3 velocity, IGroundProbe ground)
    {
        velocity.Y = 0f;
        float speed = velocity.Length();
        if (!_placed)
        {
            _placed = true;
            _speed = speed;
            for (int k = 0; k < 2; k++)
            {
                ref Foot foot = ref _feet[k];
                foot = new Foot { Yaw = yaw, Normal = Vector3.UnitY };
                foot.Sole = Find(Home(k, root, yaw, speed), root.Y, ground, ref foot);
            }
        }
        bool walked = Walking;
        _speed += (speed - _speed) * (1f - MathF.Exp(-dt * (speed > _speed ? 9f : 16f)));
        float length = Length(_speed), down = Ground(_speed);
        if (Walking && !walked)
        {
            // Sets off with the foot that is further behind.
            Vector3 forward = velocity / MathF.Max(speed, 0.01f);
            bool left = Vector3.Dot(_feet[0].Sole - _feet[1].Sole, forward) <= 0f;
            Phase = left ? down : Wrap(down + 0.5f);
        }
        float advance = Walking ? dt * speed / length : 0f;
        Phase = Wrap(Phase + advance);

        for (int k = 0; k < 2; k++)
        {
            ref Foot foot = ref _feet[k];
            float phase = Wrap(Phase + 0.5f * k);
            Vector3 home = Home(k, root, yaw, _speed);
            float left = 0.2f;
            if (!foot.Swinging)
            {
                Vector3 off = foot.Sole - home;
                off.Y = 0f;
                float turned = MathF.Abs(Angle(yaw - foot.Yaw));
                bool lift = Walking
                    ? phase >= down && phase < 0.97f || off.Length() > 0.78f * shape.HipHeight && phase > 0.1f
                    : !_feet[1 - k].Swinging && (off.Length() > 0.13f || turned > 0.6f);
                if (lift)
                {
                    foot.Swinging = true;
                    foot.Progress = 0f;
                    foot.Share = MathF.Max(0.15f, 1f - phase);
                    foot.From = foot.Sole;
                    foot.FromYaw = foot.Yaw;
                }
                else
                {
                    // Going back over the toes as the body passes over it.
                    float passed = Walking ? Math.Clamp((phase / down - 0.55f) / 0.45f, 0f, 1f) : 0f;
                    foot.Roll += (passed * passed * 0.75f - foot.Roll) * (1f - MathF.Exp(-25f * dt));
                }
            }
            if (!foot.Swinging) continue;

            float step = Walking ? advance / foot.Share : dt / 0.24f;
            foot.Progress = MathF.Min(1f, foot.Progress + step);
            if (Walking) left = (1f - foot.Progress) * foot.Share * length / MathF.Max(speed, 0.5f);
            // Where the body will be when it lands, plus half of what the foot then stays behind.
            Vector3 ahead = Walking ? velocity * left + velocity / MathF.Max(speed, 0.01f) * (0.5f * down * length) : Vector3.Zero;
            Vector3 next = home + ahead;
            if (foot.Progress > step)
            {
                // Stopping or turning sharply changes the mind of a foot in the air, but does not throw it.
                Vector3 change = (next - foot.To) with { Y = 0f };
                float far = change.Length(), most = 9f * dt;
                if (far > most) next = foot.To + change * (most / far);
            }
            foot.To = Find(next, root.Y, ground, ref foot);
            float t = foot.Progress, eased = t * t * (3f - 2f * t);
            Vector3 at = Vector3.Lerp(foot.From, foot.To, eased);
            // Up early and down late, to clear a step on either side.
            float rise = foot.To.Y - foot.From.Y;
            float climb = rise > 0f ? MathF.Min(1f, t * 2.2f) : MathF.Max(0f, t * 2.2f - 1.2f);
            float lift2 = 0.05f + 0.022f * _speed;
            at.Y = foot.From.Y + rise * climb * climb * (3f - 2f * climb) + lift2 * MathF.Sin(MathF.PI * t);
            foot.Sole = at;
            foot.Yaw = foot.FromYaw + Angle(yaw - foot.FromYaw) * eased;
            float roll = Walking ? (t < 0.45f ? 0.5f + 0.07f * _speed : -0.3f * MathF.Sin(MathF.PI * (t - 0.45f) / 0.55f)) : 0.1f;
            foot.Roll += (roll - foot.Roll) * (1f - MathF.Exp(-22f * dt));
            if (t < 1f) continue;
            foot.Swinging = false;
            foot.Sole = foot.To;
            foot.Yaw = yaw;
        }
    }

    /// <summary>Under its hip; closer together the faster it goes.</summary>
    private Vector3 Home(int side, Vector3 root, float yaw, float speed)
    {
        float x = (side == 0 ? -1f : 1f) * shape.HipSide * (1.1f - 0.07f * MathF.Min(speed, 7f));
        return root + new Vector3(MathF.Cos(yaw) * x, 0f, -MathF.Sin(yaw) * x);
    }

    private static Vector3 Find(Vector3 at, float level, IGroundProbe ground, ref Foot foot)
    {
        foot.Supported = ground.Below(new Vector3(at.X, level + 0.6f, at.Z), 1.2f, out Vector3 point, out Vector3 normal) && normal.Y > 0.5f;
        foot.Normal = foot.Supported ? normal : Vector3.UnitY;
        return foot.Supported ? point : new Vector3(at.X, level - 0.03f, at.Z);
    }

    private static float Wrap(float v) => v - MathF.Floor(v);

    internal static float Angle(float a) => a - MathF.Tau * MathF.Round(a / MathF.Tau);
}
