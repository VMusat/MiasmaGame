using System.Numerics;
using System.Text.Json.Serialization;

namespace MiasmaGame.Simulation;

/// <summary>
/// A spring: puts miasma where there is less than its level, never above it (design note "Viento y ciclos"). Steady, or
/// in waves if it has a period.
/// </summary>
/// <param name="Level">Thickness it fills up to at its centre (m), less where determination is high.</param>
/// <param name="Rate">Share of what is missing it puts back each second.</param>
/// <param name="Period">Seconds (of miasma time) between waves; 0 = steady.</param>
/// <param name="Phase">Where in its cycle it starts (0..1).</param>
/// <param name="Share">Share of the cycle its wave lasts. Two short ones in the same place, unevenly apart, leave a long calm and a short, false one.</param>
[method: JsonConstructor]
public readonly record struct MiasmaSpring(string Name, Vector2 Center, float Radius, float Level, float Rate = 0.2f, float Period = 0f, float Phase = 0f, float Share = 0.5f)
{
    /// <summary>How much of itself it gives at a time (0..1): waves that fill for a share of the cycle.</summary>
    public float Pulse(float time) => Wave(time, Period, Phase, Share);

    internal static float Wave(float time, float period, float phase, float share)
    {
        if (period <= 0f) return 1f;
        if (share != 0.5f)
        {
            float turns = time / period + phase, at = turns - MathF.Floor(turns);
            float bump = at < share ? MathF.Sin(MathF.PI * at / share) : 0f;
            return bump * bump;
        }
        float wave = MathF.Max(0f, MathF.Sin(MathF.Tau * (time / period + phase)));
        return wave * wave;
    }
}

/// <summary>
/// A sink: takes the miasma away at a point (cracks, wells). With <paramref name="Rises"/> it is where a chimney lifts it
/// to the high haze.
/// </summary>
/// <param name="Rate">Share of what is there it takes each second, at its centre.</param>
/// <param name="Period">Seconds (of miasma time) between breaths in; 0 = it never stops.</param>
[method: JsonConstructor]
public readonly record struct MiasmaSink(string Name, Vector2 Center, float Radius, float Rate = 0.5f, bool Rises = false, float Period = 0f, float Phase = 0f, float Share = 0.5f)
{
    /// <summary>How hard it takes at a time (0..1), like a spring's waves.</summary>
    public float Pulse(float time) => MiasmaSpring.Wave(time, Period, Phase, Share);
}
