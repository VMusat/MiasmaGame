namespace MiasmaGame.Simulation.Sound;

/// <summary>
/// The sounds of concentrating and cutting, made by code (provisional: risk A6). Each is worked out once, always the
/// same, as samples between -1 and 1. Pure C#, so they can be checked without ears: length, peak, no clicks at the ends.
/// </summary>
public static class AbilitySounds
{
    public const int Rate = 32000;

    /// <summary>The mind closes on one thing: a soft swell going down.</summary>
    public static float[] Focus() => Make(0.9f, 0.5f, 21, (t, s) =>
        s.Tone(Glide(150f, 62f, t / 0.5f)) * Swell(t, 0.12f, 0.9f) + 0.35f * s.Low(300f) * Swell(t, 0.25f, 0.8f));

    /// <summary>A slow heart under everything while it lasts. It loops.</summary>
    public static float[] Pulse() => Make(1.6f, 0.55f, 22, (t, s) =>
    {
        float beat = MathF.Exp(-t * 9f) * MathF.Min(1f, t / 0.012f), second = t > 0.27f ? 0.6f * MathF.Exp(-(t - 0.27f) * 10f) * MathF.Min(1f, (t - 0.27f) / 0.012f) : 0f;
        return s.Tone(54f) * (beat + second) * MathF.Min(1f, (1.6f - t) / 0.1f);
    });

    /// <summary>The hand over the fog: a breath of air with grain. It loops; its loudness follows the hand.</summary>
    public static float[] Brush() => Make(1.2f, 0.4f, 23, (t, s) =>
        (s.Band(2100f, 0.35f) * (0.7f + 0.3f * MathF.Sin(MathF.Tau * 5f * t / 1.2f)) + 0.25f * s.Band(5200f, 0.3f)) * MathF.Min(1f, MathF.Min(t, 1.2f - t) / 0.06f));

    /// <summary>The Cut: cloth torn from end to end, and the weight of the air that gives way.</summary>
    public static float[] Rip() => Make(1.7f, 0.95f, 24, (t, s) =>
    {
        float run = t / 0.25f;
        // Threads giving way one after another, faster and faster, up to where the blow ends.
        float threads = run < 1.15f ? 0.35f + 0.65f * MathF.Pow(MathF.Abs(MathF.Sin(MathF.Tau * (22f * t + 90f * t * t))), 3f) : 0f;
        float tear = s.Band(Glide(1300f, 4200f, run), 0.5f) * threads * MathF.Min(1f, t / 0.004f) * 1.5f;
        float thud = s.Tone(Glide(120f, 38f, t / 0.3f)) * MathF.Exp(-t * 4.2f) * MathF.Min(1f, t / 0.006f) * 1.1f;
        float air = t > 0.08f ? s.Low(700f) * 1.6f * MathF.Exp(-(t - 0.08f) * 3f) * MathF.Min(1f, (t - 0.08f) / 0.1f) : 0f;
        return tear + thud + air;
    });

    /// <summary>A good stroke through nothing: only air, and it goes away.</summary>
    public static float[] Empty() => Make(0.9f, 0.45f, 25, (t, s) =>
        s.Band(Glide(900f, 2600f, t / 0.22f) * (t > 0.22f ? MathF.Exp(-(t - 0.22f) * 1.5f) : 1f), 0.25f) * Swell(t, 0.13f, 0.75f));

    /// <summary>A stroke that is not one: it snaps, and the pieces fall.</summary>
    public static float[] Break() => Make(0.8f, 0.7f, 26, (t, s) =>
    {
        float snap = s.Band(3200f, 0.6f) * MathF.Exp(-t * 60f) * 1.4f, sum = snap;
        for (int k = 0; k < 6; k++)
        {
            float at = 0.03f + 0.055f * k + 0.012f * MathF.Sin(k * 5f), since = t - at;
            if (since < 0f) continue;
            sum += 0.22f * MathF.Sin(MathF.Tau * (1900f - 210f * k) * since) * MathF.Exp(-since * 26f) * MathF.Min(1f, since / 0.002f);
        }
        return sum + 0.5f * s.Tone(Glide(210f, 90f, t / 0.25f)) * MathF.Exp(-t * 9f) * MathF.Min(1f, t / 0.004f);
    });

    /// <summary>The way is about to close: a whisper that comes nearer.</summary>
    public static float[] Closing() => Make(2.2f, 0.5f, 27, (t, s) =>
    {
        float near = t / 2.2f, syllables = 0.35f + 0.65f * MathF.Pow(MathF.Abs(MathF.Sin(MathF.Tau * (2.6f * t + 0.5f * MathF.Sin(3.1f * t)))), 2f);
        return (s.Band(Glide(2600f, 1500f, near), 0.3f) * syllables + 0.5f * s.Low(240f)) * near * near * MathF.Min(1f, (2.2f - t) / 0.35f);
    });

    /// <summary>The miasma has noticed somebody: a breath drawn in for a second and a half, and let out as it lunges.</summary>
    public static float[] Reaching() => Make(3f, 0.7f, 29, (t, s) =>
    {
        float drawn = MathF.Min(1f, t / 1.5f), since = t - 1.5f;
        float breath = since < 0f ? drawn * drawn : MathF.Exp(-since * 2.2f);
        float air = s.Band(since < 0f ? Glide(500f, 1900f, drawn) : Glide(1700f, 420f, since / 1.2f), 0.18f);
        return (air + 0.5f * s.Low(260f) + 0.25f * s.Tone(Glide(70f, 104f, drawn))) * breath;
    });

    /// <summary>The two-headed dog lets it be known that it is there: two throats, a little apart, that do not agree.</summary>
    public static float[] Growl() => Make(1.5f, 0.75f, 30, (t, s) => Throats(t, s, 1f) * Swell(t, 0.25f, 1.5f));

    /// <summary>It is about to leap: the same growl, rising for as long as the warning lasts, and cut short.</summary>
    public static float[] Threat() => Make(0.75f, 0.95f, 31, (t, s) =>
        Throats(t, s, 1f + 0.5f * MathF.Min(1f, t / 0.6f)) * (0.35f + 0.65f * MathF.Min(1f, t / 0.55f)) * MathF.Min(1f, t / 0.03f) * MathF.Min(1f, (0.75f - t) / 0.12f));

    /// <summary>Teeth that close.</summary>
    public static float[] Snap() => Make(0.35f, 0.9f, 32, (t, s) =>
        (s.Band(2300f, 0.5f) * MathF.Exp(-t * 70f) * 1.6f + s.Tone(Glide(190f, 70f, t / 0.1f)) * MathF.Exp(-t * 24f) + 0.3f * s.Low(500f) * MathF.Exp(-t * 12f)) * MathF.Min(1f, t / 0.002f));

    /// <summary>A growl is a low note chopped some twenty-five times a second, through a wide mouth.</summary>
    private static float Throats(float t, Voice s, float pitch)
    {
        float One(float rate, float phase) => MathF.Pow(0.5f + 0.5f * MathF.Sin(MathF.Tau * rate * pitch * t + phase + 1.5f * MathF.Sin(9f * t + phase)), 2f);
        float left = One(24f, 0f), right = One(31f, 2f);
        return s.Tone(68f * pitch) * left + 0.8f * s.Band(320f * pitch, 0.35f) * left + 0.75f * s.Band(520f * pitch, 0.4f) * right + 0.4f * s.Low(180f) * right;
    }

    /// <summary>Wind on its way: air with a note of its own, that comes and goes a little. It loops.</summary>
    /// <param name="note">The note it whistles (hertz): each kind of wind has one.</param>
    public static float[] Whistle(float note) => Make(3f, 0.5f, 28, (t, s) =>
    {
        float turn = MathF.Tau * t / 3f, waver = 1f + 0.05f * MathF.Sin(2f * turn) + 0.03f * MathF.Sin(5f * turn);
        float air = 0.55f * s.Low(420f) + s.Band(note * waver, 0.05f) * (0.65f + 0.35f * MathF.Sin(3f * turn)) + 0.35f * s.Band(note * 1.51f * waver, 0.08f);
        return air * MathF.Min(1f, MathF.Min(t, 3f - t) / 0.12f);
    });

    // ---------------------------------------------------------------- Making them

    private sealed class Voice(int seed)
    {
        private readonly Random _random = new(seed);
        private double _phase;
        private readonly float[] _low = new float[2], _band = new float[4], _mid = new float[4];
        private int _filter;

        public void Next() => _filter = 0;

        private float White() => 2f * _random.NextSingle() - 1f;

        public float Tone(float hertz)
        {
            _phase += hertz / Rate;
            return (float)Math.Sin(Math.Tau * _phase);
        }

        /// <summary>Noise under a frequency.</summary>
        public float Low(float hertz)
        {
            float a = 1f - MathF.Exp(-MathF.Tau * hertz / Rate);
            _low[0] += (White() - _low[0]) * a;
            _low[1] += (_low[0] - _low[1]) * a;
            return _low[1] * MathF.Sqrt(Rate / hertz) * 0.25f;
        }

        /// <summary>Noise around a frequency (state variable filter); smaller width, more of a note.</summary>
        public float Band(float hertz, float width)
        {
            int k = _filter++;
            float f = 2f * MathF.Sin(MathF.PI * MathF.Min(hertz, Rate / 7f) / Rate);
            _band[k] += f * _mid[k];
            float high = White() - _band[k] - width * _mid[k];
            _mid[k] += f * high;
            return _mid[k] * MathF.Sqrt(width) * 0.6f;
        }
    }

    private static float[] Make(float seconds, float peak, int seed, Func<float, Voice, float> sound)
    {
        var samples = new float[(int)(seconds * Rate)];
        var voice = new Voice(seed);
        float loudest = 1e-6f;
        for (int k = 0; k < samples.Length; k++)
        {
            voice.Next();
            samples[k] = sound((float)k / Rate, voice);
            loudest = MathF.Max(loudest, MathF.Abs(samples[k]));
        }
        // To its loudness, and both ends to silence so that nothing clicks.
        int edge = Rate / 200;
        for (int k = 0; k < samples.Length; k++)
            samples[k] *= peak / loudest * MathF.Min(1f, MathF.Min(k, samples.Length - 1 - k) / (float)edge);
        return samples;
    }

    private static float Glide(float from, float to, float t) => from * MathF.Pow(to / from, Math.Clamp(t, 0f, 1f));

    private static float Swell(float t, float rise, float end) => t < rise ? FogSight.Smooth(0f, rise, t) : MathF.Pow(MathF.Max(0f, 1f - (t - rise) / (end - rise)), 2f);
}
