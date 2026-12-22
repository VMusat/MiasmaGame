using System.Numerics;
using MiasmaGame.Simulation;

namespace MiasmaGame.Workshop;

/// <summary>One stretch of the way everybody can take, from one refuge to the next.</summary>
public sealed record Stretch(string From, string To, Window Window, bool Fair);

/// <summary>A lookout: seconds to get up there from the entrance, and the share of the level's dangerous ground seen from it.</summary>
public sealed record View(string Name, float Seconds, float Seen, float SeenFromEntrance);

/// <summary>What a way of getting through costs, over several crossings.</summary>
public sealed record WayCost(string Kind, string Profile, float Success, float Seconds, float Waited, float Dissolved, float Aspect, float Stamina, float Cuts, bool Own);

/// <summary>The measured half of a level's marks (the other half, originality and spectacle, is for people).</summary>
public sealed record Report(string Level, List<Stretch> Stretches, bool MinimumWindow, List<string> UnsafeRefuges, List<WayCost> Ways,
    int Viable, bool OneIsBestAtAll, List<View> Views, float WaitShare, float Blind, float Bare, float Difficulty, float Playability, List<string> Rejected, List<object> routes);

public static class Score
{
    /// <summary>A stretch is fair if one can set out in at least this many seconds, once per cycle, waiting no longer than this (risk G10).</summary>
    public const float Margin = 3f, LongestWait = 45f;
    /// <summary>Crossings simulated at once.</summary>
    public static readonly int Threads = Math.Max(1, Environment.ProcessorCount - 4);

    /// <summary>Most one may dissolve waiting a whole cycle at a refuge.</summary>
    public const float MostInARefuge = 0.04f;

    /// <summary>
    /// Most often that somebody who only sees the present may get through, and that anybody may without the land's help
    /// (no walls, rocks, steps, logs or lanterns). Valentin, 2026-12-22: one must read and use what is there.
    /// </summary>
    public const float MostBlind = 0.25f, MostBare = 0.35f;

    /// <summary>Cutting blindly may work, but then it takes at least this much of the bar.</summary>
    public const float LeastSlash = 45f;

    private const float Viable = 0.6f, MostWaiting = 0.45f;

    /// <summary>
    /// Can everybody get through, whatever they are good at? The windows of each compulsory stretch, and the refuges and
    /// lookouts the miasma reaches (risk G10).
    /// </summary>
    public static (LevelSolver Solver, Forecast Cycle, List<Stretch> Stretches, List<string> Unsafe) Fairness(LevelData level, Recording take)
    {
        var solver = new LevelSolver(level.World);
        int perCycle = (int)MathF.Round(take.CycleSeconds / Recording.FrameSeconds);
        var cycle = new Forecast(take.Frames.GetRange(take.Frames.Count - perCycle, perCycle), Recording.FrameSeconds, true);

        // Refuges are in the order of the way anybody can take.
        var stops = new List<(string Name, Vector2 At, float Radius)> { ("entrance", level.Entrance, 2.5f) };
        stops.AddRange(level.Refuges.Where(r => !r.Lookout).Select(r => (r.Name, r.At, r.Radius)));
        stops.Add(("exit", level.Exit, 2.5f));
        var stretches = new List<Stretch>();
        for (int k = 1; k < stops.Count; k++)
        {
            Window w = solver.WindowBetween(solver.NodeAt(stops[k - 1].At, true), solver.NodeAt(stops[k].At, true), cycle, Crossers.Escort with { Climb = 1f }, 1.5f);
            if (float.IsInfinity(w.Crossing)) throw new InvalidDataException($"{level.Name}: there is no way on foot from {stops[k - 1].Name} to {stops[k].Name}");
            stretches.Add(new Stretch(stops[k - 1].Name, stops[k].Name, w, w.Open >= Margin && w.LongestWait <= LongestWait));
        }
        List<string> unsafeStops = [.. stops.Concat(level.Refuges.Where(r => r.Lookout).Select(r => (r.Name, r.At, r.Radius))).Select(s => (s.Name, Most: WorstWaitingAt(level, solver, cycle, s.At, s.Radius))).Where(s => s.Most > MostInARefuge).Select(s => $"{s.Name} ({s.Most:P0})")];
        return (solver, cycle, stretches, unsafeStops);
    }

    public static Report Of(LevelData level, Recording take, int trips)
    {
        (LevelSolver solver, Forecast cycle, List<Stretch> stretches, List<string> unsafeStops) = Fairness(level, take);
        var ways = new List<WayCost>();
        var routes = new List<object>();
        solver.Prepare();
        float[] toExit = solver.SecondsTo(solver.NodeAt(level.Exit), Crossers.Escort);
        if (float.IsInfinity(toExit[solver.NodeAt(level.Entrance)])) throw new InvalidDataException($"{level.Name}: there is no way on foot from the entrance to the exit");
        var all = new Trip[Profile.All.Length * trips];
        Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = Threads }, k =>
            all[k] = Traveller.Go(level, solver, take, cycle with { }, Profile.All[k / trips], k % trips + 1));
        // The same level with nothing to shelter behind, for those who foresee.
        LevelData bareLevel = Bare(level);
        Recording bareTake = Recording.Of(bareLevel);
        var bareSolver = new LevelSolver(bareLevel.World);
        bareSolver.Prepare();
        int bareCycle = (int)MathF.Round(bareTake.CycleSeconds / Recording.FrameSeconds);
        var bareForecast = new Forecast(bareTake.Frames.GetRange(bareTake.Frames.Count - bareCycle, bareCycle), Recording.FrameSeconds, true);
        var lost = new bool[2 * trips];
        Parallel.For(0, lost.Length, new ParallelOptions { MaxDegreeOfParallelism = Threads }, k =>
            lost[k] = !Traveller.Go(bareLevel, bareSolver, bareTake, bareForecast with { }, Profile.All[k / trips], k % trips + 1).Arrived);
        float bare = (float)lost.Count(l => !l) / lost.Length;
        for (int p = 0; p < Profile.All.Length; p++)
        {
            Profile profile = Profile.All[p];
            Trip[] runs = all[(p * trips)..((p + 1) * trips)];
            Trip[] good = [.. runs.Where(r => r.Arrived)];
            float Mean(Func<Trip, float> of) => good.Length == 0 ? 0f : good.Average(of);
            ways.Add(new WayCost(profile.Way, profile.Name, (float)good.Length / trips, Mean(r => r.Seconds), Mean(r => r.Waited), Mean(r => r.Worst), Mean(r => r.Aspect), Mean(r => r.Stamina), Mean(r => r.Cuts), good.Count(r => r.UsedItsWay(profile.Way)) * 3 >= good.Length && good.Length > 0));
            Trip? shown = good.Length > 0 ? good.OrderBy(r => r.Seconds).ElementAt(good.Length / 2) : null;
            if (shown is not null) routes.Add(new { kind = profile.Way, path = shown.Path });
        }

        WayCost[] viable = [.. ways.Where(w => Foresees(w) && w.Own && w.Success >= Viable)];
        // Any way that works is a price to weigh, blind cutting too.
        WayCost[] working = [.. ways.Where(w => w.Kind != "force" && w.Own && w.Success >= Viable)];
        bool best = viable.Any(a => working.Any(b => !Alike(a, b)) && working.All(b => Alike(a, b) || Cheaper(a, b)));
        WayCost patient = ways.First(w => w.Kind == "wait");
        float waitShare = patient.Seconds > 0f ? patient.Waited / patient.Seconds : 1f;
        // 5 = nobody gets through without doing the right thing. How often people who do not do the right thing fail, and how tight the right thing is.
        float blind = ways.Where(w => !Foresees(w) && w.Kind != "slash").Average(w => w.Success);
        WayCost slash = ways.First(w => w.Kind == "slash");
        float skilled = 1f - (viable.Length == 0 ? 0f : viable.Average(w => w.Success));
        float tight = stretches.Count == 0 ? 0f : stretches.Average(s => 1f - Math.Clamp(s.Window.Share, 0f, 1f));
        float difficulty = 1f + 4f * Math.Clamp(0.4f * (1f - blind) + 0.6f * skilled + 0.4f * tight, 0f, 1f);

        // Ways to choose from, prices that differ, something to do rather than wait.
        float choice = Math.Clamp((viable.Length - 1) / 2f, 0f, 1f);
        float moments = Math.Clamp((stretches.Count(s => s.Window.Share < 0.999f) + viable.Length) / 5f, 0f, 1f);
        float pace = 1f - Math.Clamp((waitShare - 0.15f) / 0.45f, 0f, 1f);
        float playability = 1f + 4f * (0.4f * choice + 0.2f * (best ? 0f : 1f) + 0.2f * moments + 0.2f * pace);

        var rejected = new List<string>();
        if (viable.Length < 2) rejected.Add("fewer than two ways work");
        if (best) rejected.Add("one way is the best at everything");
        if (waitShare > MostWaiting) rejected.Add($"{waitShare:P0} of the time is waiting");
        if (blind > MostBlind) rejected.Add($"{blind:P0} get through without reading");
        if (slash.Success > MostBlind && slash.Aspect < LeastSlash) rejected.Add($"cutting blindly is cheap ({slash.Success:P0}, {slash.Aspect:0} of aspect)");
        if (bare > MostBare) rejected.Add($"{bare:P0} get through without the land's help");
        if (patient.Success < 0.85f) rejected.Add($"the patient player fails ({patient.Success:P0})");
        if (stretches.Any(s => !s.Fair)) rejected.Add("a compulsory stretch has no fair window");
        if (unsafeStops.Count > 0) rejected.Add("miasma reaches: " + string.Join(", ", unsafeStops));
        return new Report(level.Name, stretches, stretches.All(s => s.Fair), unsafeStops, ways, viable.Length, best, Views(level, solver, cycle), waitShare, blind, bare, difficulty, playability, rejected, routes);
    }

    // Knowing the cycle by heart and reading it are the same way through, told apart only by what one knows.
    private static bool Alike(WayCost a, WayCost b) => a == b || a.Kind is "wait" or "read" && b.Kind is "wait" or "read";

    private static bool Foresees(WayCost way) => Profile.All.First(p => p.Name == way.Profile).Foresees;

    /// <summary>The level with only its ground, its miasma, and the determination of its two ends.</summary>
    private static LevelData Bare(LevelData level) => level with
    {
        Land = level.Land with { Walls = [], Rocks = [], Steps = [], Logs = [] },
        Determined = [.. level.Determined.Where(d => Vector2.Distance(d.From, level.Entrance) < 3f || Vector2.Distance(d.From, level.Exit) < 3f)],
    };

    private static bool Cheaper(WayCost a, WayCost b) =>
        a.Seconds <= b.Seconds * 1.05f && a.Aspect <= b.Aspect + 1f && a.Dissolved <= b.Dissolved + 0.02f && a.Stamina <= b.Stamina + 0.05f && a.Success >= b.Success - 0.02f;

    private static List<View> Views(LevelData level, LevelSolver solver, Forecast cycle)
    {
        // Ground the miasma covers at some moment, and could be seen from up there.
        var risky = new List<Vector3>();
        MiasmaGrid grid = level.NewGrid(Recording.Settings);
        for (int i = 0; i < grid.Ground.Length; i += 3)
        {
            if (cycle.Frames.Any(f => f[i] > 0.5f)) risky.Add(new Vector3(i % grid.Size + 0.5f, grid.Ground[i] + 0.3f, i / grid.Size + 0.5f));
        }
        float Seen(Vector3 feet)
        {
            Vector3 eye = feet + new Vector3(0f, 1.6f, 0f);
            return risky.Count == 0 ? 1f : (float)risky.Count(p => Sees(eye, p)) / risky.Count;
        }
        // Over the ground and the walls; trunks are thin, one looks past them.
        bool Sees(Vector3 eye, Vector3 p)
        {
            int steps = (int)(Vector3.Distance(eye, p) / 0.7f);
            for (int k = 2; k < steps - 1; k++)
            {
                Vector3 at = Vector3.Lerp(eye, p, (float)k / steps);
                if (at.Y < grid.Ground[grid.Index((int)at.X, (int)at.Z)]) return false;
            }
            return true;
        }
        int start = solver.NodeAt(level.Entrance);
        float first = Seen(solver.PositionOf(start));
        var views = new List<View>();
        foreach (Refuge r in level.Refuges.Where(r => r.Lookout))
        {
            int top = solver.NodeAt(r.At, true);
            float seconds = solver.SecondsTo(top, Crossers.Escort)[start];
            if (float.IsInfinity(seconds)) throw new InvalidDataException($"{level.Name}: nobody can walk up to {r.Name}");
            views.Add(new View(r.Name, seconds, Seen(solver.PositionOf(top)), first));
        }
        return views;
    }

    /// <summary>The most any of three people waiting there dissolves in a whole cycle: they take the three best spots of five.</summary>
    private static float WorstWaitingAt(LevelData level, LevelSolver solver, Forecast cycle, Vector2 at, float radius)
    {
        var spots = new List<float>();
        Vector3 top = solver.PositionOf(solver.NodeAt(at, true));
        MiasmaGrid grid = level.NewGrid(Recording.Settings);
        float round = radius * 0.7f;
        foreach (Vector2 off in (Vector2[])[Vector2.Zero, new(round, 0), new(-round, 0), new(0, round), new(0, -round)])
        {
            var (x, z) = MiasmaGrid.CellOf(at + off);
            int i = grid.Index(x, z);
            float lift = MathF.Max(0f, top.Y - grid.Ground[i]);
            var body = new Dissolution();
            float most = 0f;
            foreach (float[] frame in cycle.Frames)
            {
                body.Update(frame[i], lift > 1f ? lift : 0f, cycle.FrameSeconds);
                most = MathF.Max(most, body.Value);
            }
            spots.Add(most);
        }
        spots.Sort();
        return spots[2];
    }
}
