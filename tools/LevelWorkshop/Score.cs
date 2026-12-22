using System.Numerics;
using MiasmaGame.Simulation;

namespace MiasmaGame.Workshop;

/// <summary>One stretch of the way everybody can take, from one refuge to the next.</summary>
public sealed record Stretch(string From, string To, Window Window, bool Fair);

/// <summary>What a way of getting through costs, over several crossings.</summary>
public sealed record WayCost(string Kind, string Profile, float Success, float Seconds, float Waited, float Dissolved, float Aspect, float Stamina, float Cuts);

/// <summary>The measured half of a level's marks (the other half, originality and spectacle, is for people).</summary>
public sealed record Report(string Level, List<Stretch> Stretches, bool MinimumWindow, List<string> UnsafeRefuges, List<WayCost> Ways,
    int Viable, bool OneIsBestAtAll, float WaitShare, float Difficulty, float Playability, List<string> Rejected, List<object> routes);

public static class Score
{
    /// <summary>A stretch is fair if one can set out in at least this many seconds, once per cycle, waiting no longer than this (risk G10).</summary>
    public const float Margin = 3f, LongestWait = 45f;
    private const float Viable = 0.6f, MostWaiting = 0.35f;

    public static Report Of(LevelData level, Recording take, int trips)
    {
        var solver = new LevelSolver(level.World);
        int perCycle = (int)MathF.Round(take.CycleSeconds / Recording.FrameSeconds);
        var cycle = new Forecast(take.Frames.GetRange(take.Frames.Count - perCycle, perCycle), Recording.FrameSeconds, true);

        // Refuges are in the order of the way anybody can take.
        var stops = new List<(string Name, Vector2 At, float Radius)> { ("entrance", level.Entrance, 2.5f) };
        stops.AddRange(level.Refuges.Select(r => (r.Name, r.At, r.Radius)));
        stops.Add(("exit", level.Exit, 2.5f));
        var stretches = new List<Stretch>();
        for (int k = 1; k < stops.Count; k++)
        {
            Window w = solver.WindowBetween(solver.NodeAt(stops[k - 1].At, true), solver.NodeAt(stops[k].At, true), cycle, Crossers.Escort with { Climb = 1f }, 1.5f);
            stretches.Add(new Stretch(stops[k - 1].Name, stops[k].Name, w, w.Open >= Margin && w.LongestWait <= LongestWait));
        }
        List<string> unsafeStops = [.. stops.Where(s => !StaysClear(level, solver, cycle, s.At, s.Radius)).Select(s => s.Name)];

        var ways = new List<WayCost>();
        var routes = new List<object>();
        foreach (Profile profile in Profile.All)
        {
            var runs = new Trip[trips];
            for (int k = 0; k < trips; k++) runs[k] = Traveller.Go(level, solver, take, cycle, profile, k + 1);
            Trip[] good = [.. runs.Where(r => r.Arrived)];
            float Mean(Func<Trip, float> of) => good.Length == 0 ? 0f : good.Average(of);
            ways.Add(new WayCost(profile.Way, profile.Name, (float)good.Length / trips, Mean(r => r.Seconds), Mean(r => r.Waited), Mean(r => r.Worst), Mean(r => r.Aspect), Mean(r => r.Stamina), Mean(r => r.Cuts)));
            Trip? shown = good.Length > 0 ? good.OrderBy(r => r.Seconds).ElementAt(good.Length / 2) : null;
            if (shown is not null) routes.Add(new { kind = profile.Way, path = shown.Path });
        }

        WayCost[] viable = [.. ways.Where(w => w.Kind != "force" && w.Success >= Viable)];
        bool best = viable.Length > 1 && viable.Any(a => viable.All(b => a == b || Cheaper(a, b)));
        WayCost patient = ways.First(w => w.Kind == "wait");
        float waitShare = patient.Seconds > 0f ? patient.Waited / patient.Seconds : 1f;
        // How often people who do not do the right thing fail, and how tight the right thing is.
        float careless = 1f - ways.First(w => w.Kind == "force").Success, hurried = 1f - ways.First(w => w.Kind == "run").Success;
        float skilled = 1f - (viable.Length == 0 ? 0f : viable.Average(w => w.Success));
        float tight = stretches.Count == 0 ? 0f : stretches.Average(s => 1f - Math.Clamp(s.Window.Share, 0f, 1f));
        float hurt = Math.Clamp(ways.First(w => w.Kind == "run").Dissolved * 2f + ways.First(w => w.Kind == "force").Dissolved, 0f, 1f);
        float difficulty = 1f + 4f * Math.Clamp(0.3f * careless + 0.2f * hurried + 0.15f * skilled * 2f + 0.25f * tight + 0.1f * hurt, 0f, 1f);

        // Ways to choose from, prices that differ, something to do rather than wait.
        float choice = Math.Clamp((viable.Length - 1) / 2f, 0f, 1f);
        float moments = Math.Clamp((stretches.Count(s => s.Window.Share < 0.999f) + viable.Length) / 5f, 0f, 1f);
        float pace = 1f - Math.Clamp((waitShare - 0.15f) / 0.45f, 0f, 1f);
        float playability = 1f + 4f * (0.4f * choice + 0.2f * (best ? 0f : 1f) + 0.2f * moments + 0.2f * pace);

        var rejected = new List<string>();
        if (viable.Length < 2) rejected.Add("fewer than two ways work");
        if (best) rejected.Add("one way is the best at everything");
        if (waitShare > MostWaiting) rejected.Add($"{waitShare:P0} of the time is waiting");
        if (patient.Success < 1f) rejected.Add($"the patient player fails ({patient.Success:P0})");
        if (stretches.Any(s => !s.Fair)) rejected.Add("a compulsory stretch has no fair window");
        if (unsafeStops.Count > 0) rejected.Add("miasma reaches: " + string.Join(", ", unsafeStops));
        return new Report(level.Name, stretches, stretches.All(s => s.Fair), unsafeStops, ways, viable.Length, best, waitShare, difficulty, playability, rejected, routes);
    }

    private static bool Cheaper(WayCost a, WayCost b) =>
        a.Seconds <= b.Seconds * 1.05f && a.Aspect <= b.Aspect + 1f && a.Dissolved <= b.Dissolved + 0.02f && a.Stamina <= b.Stamina + 0.05f && a.Success >= b.Success - 0.02f;

    private static bool StaysClear(LevelData level, LevelSolver solver, Forecast cycle, Vector2 at, float radius)
    {
        Vector3 top = solver.PositionOf(solver.NodeAt(at, true));
        MiasmaGrid grid = level.NewGrid(Recording.Settings);
        foreach (float[] frame in cycle.Frames)
        {
            for (float dz = -radius; dz <= radius; dz++)
            {
                for (float dx = -radius; dx <= radius; dx++)
                {
                    if (dx * dx + dz * dz > radius * radius) continue;
                    var (x, z) = MiasmaGrid.CellOf(at + new Vector2(dx, dz));
                    if (!grid.Contains(x, z)) continue;
                    int i = grid.Index(x, z);
                    if (grid.Ground[i] + frame[i] - top.Y > 0.15f && frame[i] > 0.15f) return false;
                }
            }
        }
        return true;
    }
}
