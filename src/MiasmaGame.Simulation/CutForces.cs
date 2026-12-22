using System.Numerics;

namespace MiasmaGame.Simulation;

/// <summary>How hard a Cut pushes, and for how long.</summary>
/// <param name="HalfWidth">Half the width of the way it opens (m).</param>
/// <param name="Speed">How fast it blows the miasma aside while it holds the way open (m/s).</param>
/// <param name="Burst">How many times harder the first blow hits.</param>
/// <param name="Turbulence">0 = a clean strip, 1 = very ragged.</param>
/// <param name="Hold">Seconds of game it holds the edges apart, for a power of 1 where the miasma closes at its usual pace.</param>
/// <param name="Run">Seconds the blow takes to run along the stroke.</param>
public sealed record CutStrength(float HalfWidth = 3.5f, float Speed = 18f, float Burst = 10f, float Turbulence = 0.8f, float Hold = 3.5f, float Run = 0.25f)
{
    /// <summary>Half the width of the way that is really clear (m): the edges lean in.</summary>
    public float ClearHalf => 0.7f * HalfWidth;

    /// <summary>
    /// The strength of a Montaraz of this power (1 = at the start; progression raises it), where the miasma closes
    /// <paramref name="closing"/> times as fast as usual. Its thickness needs no rule: thick miasma pushes back harder.
    /// </summary>
    public CutStrength With(float power, float closing) => this with { Hold = Hold * power / MathF.Max(closing, 0.1f) };
}

/// <summary>
/// The Cuts at work: each runs along its stroke like a blade, hits hard, holds the edges apart and eases off. Only wind:
/// miasma is moved, never made or destroyed. Part of the state that Read copies to look ahead.
/// </summary>
public sealed class CutForces
{
    private readonly record struct Active(Vector2 From, Vector2 To, CutStrength Strength, int Seed, int Step);

    // The last second of the hold: the edges are let go, not dropped.
    private const float EaseSeconds = 1f, BurstFade = 0.25f;

    private readonly List<Active> _cuts = [];
    private int _seed;

    public int Count => _cuts.Count;

    public void Start(Vector2 from, Vector2 to, CutStrength strength) => _cuts.Add(new Active(from, to, strength, ++_seed, 0));

    public void Clear() => _cuts.Clear();

    public void CopyTo(CutForces target)
    {
        ArgumentNullException.ThrowIfNull(target);
        target._cuts.Clear();
        target._cuts.AddRange(_cuts);
        target._seed = _seed;
    }

    /// <summary>Writes the wind of this step. <paramref name="seconds"/>: seconds of game a step lasts.</summary>
    public void Apply(MiasmaSimulation simulation, float seconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        for (int k = _cuts.Count - 1; k >= 0; k--)
        {
            Active cut = _cuts[k];
            CutStrength s = cut.Strength;
            float t = cut.Step * seconds, head = Math.Clamp((t + seconds) / MathF.Max(s.Run, seconds), 0f, 1f);
            float since = MathF.Max(0f, t - s.Run);
            float speed = s.Speed * (1f + (s.Burst - 1f) * MathF.Exp(-since / BurstFade)) * Math.Clamp((s.Run + s.Hold - t) / EaseSeconds, 0.25f, 1f);
            simulation.Cut(cut.From, Vector2.Lerp(cut.From, cut.To, head), s.HalfWidth, speed, s.Turbulence, cut.Seed);
            if (t + seconds >= s.Run + s.Hold) _cuts.RemoveAt(k);
            else _cuts[k] = cut with { Step = cut.Step + 1 };
        }
    }
}
