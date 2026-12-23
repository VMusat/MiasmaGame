using System.Numerics;

namespace MiasmaGame.Simulation.Bodies;

/// <summary>
/// Four feet (docs/tech/quadruped-animation.md): walk, trot and gallop by speed, easing from one to another. As in
/// <see cref="Stride"/>, a foot on the ground does not move until it is lifted, and lands where there is something.
/// Feet: left hind, left fore, right hind, right fore.
/// </summary>
public sealed class BeastStride(BeastShape shape)
{
    // Share of the stride at which each foot lands. Not wrapped, so that easing goes the short way round.
    private static readonly float[] Walk = [0f, 0.25f, 0.5f, 0.75f], Trot = [0f, 0.5f, 0.5f, 1f], Gallop = [0f, 0.5f, 0.1f, 0.6f];

    private readonly Foot[] _feet = new Foot[BeastShape.Legs];
    private readonly float[] _lands = [.. Walk];
    private float _speed;
    private bool _placed;

    public ref Foot this[int leg] => ref _feet[leg];
    /// <summary>Of the whole stride, 0..1: the left hind foot lands at 0.</summary>
    public float Phase { get; private set; }
    public float Speed => _speed;
    public bool Moving => _speed > 0.3f;
    /// <summary>0 at a trot, 1 at full gallop.</summary>
    public float Galloping => FogSight.Smooth(4.2f, 6f, _speed);

    /// <summary>Metres covered by one stride.</summary>
    public static float Length(float speed) => 0.7f + 0.32f * speed;

    /// <summary>Part of the stride each foot is down.</summary>
    public static float Ground(float speed) => speed < 3.5f
        ? float.Lerp(0.68f, 0.5f, Math.Clamp((speed - 0.5f) / 3f, 0f, 1f))
        : float.Lerp(0.5f, 0.3f, Math.Clamp((speed - 3.5f) / 4f, 0f, 1f));

    /// <summary>Share of the stride at which a foot lands at a steady speed.</summary>
    public static float Lands(int leg, float speed) => float.Lerp(
        float.Lerp(Walk[leg], Trot[leg], FogSight.Smooth(1.7f, 2.6f, speed)), Gallop[leg], FogSight.Smooth(4.2f, 6f, speed));

    public void Reset() => _placed = false;

    public void Update(float dt, Vector3 root, float yaw, Vector3 velocity, IGroundProbe ground)
    {
        velocity.Y = 0f;
        float speed = velocity.Length();
        if (!_placed)
        {
            _placed = true;
            _speed = speed;
            for (int k = 0; k < _feet.Length; k++)
            {
                _lands[k] = Lands(k, speed);
                _feet[k] = new Foot { Yaw = yaw, Normal = Vector3.UnitY };
                _feet[k].Sole = Find(Home(k, root, yaw), root.Y, ground, ref _feet[k]);
            }
        }
        _speed += (speed - _speed) * (1f - MathF.Exp(-dt * (speed > _speed ? 9f : 14f)));
        float length = Length(_speed), down = Ground(_speed), advance = Moving ? dt * speed / length : 0f;
        Phase = Wrap(Phase + advance);
        Vector3 way = velocity / MathF.Max(speed, 0.01f);
        for (int k = 0; k < _feet.Length; k++)
        {
            _lands[k] += (Lands(k, _speed) - _lands[k]) * (1f - MathF.Exp(-5f * dt));
            ref Foot foot = ref _feet[k];
            float phase = Wrap(Phase - _lands[k]);
            Vector3 home = Home(k, root, yaw);
            if (!foot.Swinging)
            {
                Vector3 off = (foot.Sole - home) with { Y = 0f };
                // Standing, one at a time, and never two of the same side or end at once.
                bool others = false;
                for (int j = 0; j < _feet.Length; j++) others |= j != k && _feet[j].Swinging;
                bool lift = Moving
                    ? phase >= down && phase < 0.95f || off.Length() > 0.62f * shape.HipHeight && phase > 0.08f
                    : !others && off.Length() > 0.14f * shape.Size;
                if (!lift)
                {
                    float passed = Moving ? Math.Clamp((phase / down - 0.5f) / 0.5f, 0f, 1f) : 0f;
                    foot.Roll += (passed * passed * 0.7f - foot.Roll) * (1f - MathF.Exp(-25f * dt));
                    continue;
                }
                foot.Swinging = true;
                foot.Progress = 0f;
                foot.Share = MathF.Max(0.15f, 1f - phase);
                foot.From = foot.Sole;
            }
            float step = Moving ? advance / foot.Share : dt / 0.2f;
            foot.Progress = MathF.Min(1f, foot.Progress + step);
            float left = Moving ? (1f - foot.Progress) * foot.Share * length / MathF.Max(speed, 0.5f) : 0f;
            Vector3 next = home + velocity * left + (Moving ? way * (0.5f * down * length) : Vector3.Zero);
            if (foot.Progress > step)
            {
                Vector3 change = (next - foot.To) with { Y = 0f };
                float far = change.Length(), most = 12f * dt;
                if (far > most) next = foot.To + change * (most / far);
            }
            foot.To = Find(next, root.Y, ground, ref foot);
            float t = foot.Progress, eased = t * t * (3f - 2f * t);
            Vector3 at = Vector3.Lerp(foot.From, foot.To, eased);
            float rise = foot.To.Y - foot.From.Y, climb = rise > 0f ? MathF.Min(1f, t * 2.2f) : MathF.Max(0f, t * 2.2f - 1.2f);
            at.Y = foot.From.Y + rise * climb * climb * (3f - 2f * climb) + (0.05f + 0.018f * _speed) * shape.Size * MathF.Sin(MathF.PI * t);
            foot.Sole = at;
            // The paw folds back as it is carried forward, and opens to land.
            float roll = t < 0.6f ? 0.7f + 0.1f * MathF.Min(_speed, 8f) : 0f;
            foot.Roll += (roll - foot.Roll) * (1f - MathF.Exp(-20f * dt));
            if (t < 1f) continue;
            foot.Swinging = false;
            foot.Sole = foot.To;
        }
    }

    private Vector3 Home(int leg, Vector3 root, float yaw)
    {
        // Faster, nearer the middle: at a gallop almost in a line.
        Vector3 under = shape.Under(leg);
        under.X *= 1f - 0.07f * MathF.Min(_speed, 8f);
        return root + Vector3.Transform(under, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
    }

    private static Vector3 Find(Vector3 at, float level, IGroundProbe ground, ref Foot foot)
    {
        foot.Supported = ground.Below(new Vector3(at.X, level + 0.8f, at.Z), 1.7f, out Vector3 point, out Vector3 normal) && normal.Y > 0.5f;
        foot.Normal = foot.Supported ? normal : Vector3.UnitY;
        return foot.Supported ? point : new Vector3(at.X, level - 0.03f, at.Z);
    }

    /// <summary>Height of the ground under a foot, also while it is in the air.</summary>
    internal static float Level(in Foot foot) => foot.Swinging ? float.Lerp(foot.From.Y, foot.To.Y, foot.Progress) : foot.Sole.Y;

    private static float Wrap(float v) => v - MathF.Floor(v);
}
