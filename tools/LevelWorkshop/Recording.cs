using MiasmaGame.Simulation;

namespace MiasmaGame.Workshop;

/// <summary>What a level's miasma does while nobody touches it, sampled over a few cycles at the game's own pace.</summary>
public sealed class Recording
{
    /// <summary>The game steps 20 times a second and each step advances 35 % of that (MiasmaTuning.TimeRate).</summary>
    public const float StepSeconds = 0.05f, TimeRate = 0.35f;
    public const int StepsPerFrame = 10;
    public const float FrameSeconds = StepSeconds * StepsPerFrame;

    public static readonly MiasmaSettings Settings = MiasmaSettings.Default with { Dt = StepSeconds * TimeRate };

    public required MiasmaSimulation Start { get; init; }
    public required List<float[]> Frames { get; init; }
    public required List<double> Mass { get; init; }
    public required float CycleSeconds { get; init; }
    public double Drained { get; private set; }

    public static Recording Of(LevelData level, int cycles = 3)
    {
        MiasmaSimulation sim = level.NewSimulation(Settings);
        float cycle = CycleOf(level) / (TimeRate * level.Pace);
        var take = new Recording { Start = sim.Clone(), Frames = [], Mass = [], CycleSeconds = cycle };
        int frames = (int)MathF.Ceiling(cycle * cycles / FrameSeconds) + 1;
        for (int k = 0; k < frames; k++)
        {
            take.Frames.Add((float[])sim.Density.Clone());
            take.Mass.Add(sim.Mass());
            sim.Step(StepsPerFrame);
        }
        take.Drained = sim.Drained;
        return take;
    }

    /// <summary>Seconds (of miasma time) after which every wind and spring is back where it was.</summary>
    public static float CycleOf(LevelData level)
    {
        float[] periods = [.. level.Winds.Where(w => w.Kind != WindKind.Chimney).Select(w => w.Period).Concat(level.Springs.Where(s => s.Period > 0f).Select(s => s.Period)).Concat(level.Sinks.Where(s => s.Period > 0f).Select(s => s.Period)).Distinct()];
        if (periods.Length == 0) return 12f;
        float longest = periods.Max();
        for (int k = 1; k <= 6; k++)
        {
            if (periods.All(p => MathF.Abs(k * longest / p - MathF.Round(k * longest / p)) < 0.01f)) return k * longest;
        }
        return 6 * longest;
    }
}
