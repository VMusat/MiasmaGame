using System.Numerics;
using MiasmaGame.Simulation;

namespace MiasmaGame.Workshop;

/// <summary>A kind of simulated player: what it knows, what it dares and how it gets by.</summary>
/// <param name="Ahead">Seconds ahead it foresees (Read shows 8); 0 = it only sees the present and takes it to stay.</param>
/// <param name="KnowsCycle">It has watched the cycle and knows it by heart.</param>
/// <param name="Limit">Dissolution it is ready to reach (0..1).</param>
/// <param name="Reaction">Most seconds late it acts each time.</param>
/// <param name="Cuts">It opens its way when it finds it shut.</param>
public sealed record Profile(string Name, string Way, float Speed, float Climb, bool Logs, float Limit, float Ahead, bool KnowsCycle, float Reaction, bool Cuts)
{
    public static readonly Profile[] All =
    [
        new("patient", "wait", 4.5f, 1f, false, 0.1f, 0f, true, 0.8f, false),
        new("climber", "climb", 4.5f, 1.9f, true, 0.1f, 8f, false, 0.6f, false),
        new("cutter", "cut", 4.5f, 1f, false, 0.12f, 8f, false, 0.6f, true),
        new("hurried", "run", 7f, 1.9f, false, 0.35f, 0f, false, 0.4f, false),
        new("careless", "force", 4.5f, 1f, false, 0.7f, 0f, false, 1.2f, false),
    ];
}

/// <summary>How one crossing went.</summary>
public sealed record Trip(string Profile, bool Arrived, float Seconds, float Waited, float Worst, float Aspect, int Cuts, int Climbs, float Running, List<float[]> Path)
{
    /// <summary>A share of a full stamina bar: 14 s of running, about five climbs.</summary>
    public float Stamina => Running / 14f + Climbs * 0.2f;
}

/// <summary>
/// Takes a simulated player and two companions through a level's own live simulation: it looks, plans with what its kind
/// can know, acts a little late, and looks again.
/// </summary>
public static class Traveller
{
    private const float Step = Recording.StepSeconds, TooLong = 200f, FollowerBehind = 1.2f;
    private const float CutLength = 11f, CutCost = 4f + 0.6f * CutLength + 4f * 0.9f, CutCooldown = 3f, Power = 100f;

    public static Trip Go(LevelData level, LevelSolver solver, Recording take, Forecast cycle, Profile profile, int seed)
    {
        var random = new Random(seed * 7919 + profile.Name.Length);
        MiasmaSimulation sim = take.Start.Clone();
        int skip = random.Next(cycle.Frames.Count) * Recording.StepsPerFrame;
        sim.Step(skip);
        var cuts = new CutForces();
        double clock = skip * Step;
        var who = new Crossers(profile.Speed, profile.Limit, profile.Climb, profile.Logs);
        int[] goals = level.Errand is { } errand ? [solver.NodeAt(errand, true), solver.NodeAt(level.Exit)] : [solver.NodeAt(level.Exit)];
        int goal = 0, node = solver.NodeAt(level.Entrance);
        float[][] secondsTo = [.. goals.Select(g => solver.SecondsTo(g, who))];
        Dissolution leader = new(), follower = new();
        var trail = new Queue<Vector3>();
        var path = new List<float[]>();
        float time = 0f, waited = 0f, worst = 0f, power = Power, cooldown = 0f, running = 0f;
        int cutCount = 0, climbs = 0;
        Vector3 at = solver.PositionOf(node);
        List<TimedStep>? plan = null;
        float planned = 0f, late = 0f, replan = 0f;
        MiasmaSimulation? scratch = profile.Ahead > 0f ? sim.Clone() : null;
        var scratchCuts = new CutForces();

        Trip Done(bool arrived) => new(profile.Name, arrived, time, waited, worst, Power - power, cutCount, climbs, running, path);

        while (time < TooLong)
        {
            if (replan <= 0f || plan is null)
            {
                Forecast forecast = Know(out double from);
                float horizon = MathF.Min(profile.KnowsCycle ? 70f : 32f, secondsTo[goal][node] + (profile.KnowsCycle ? 60f : 20f));
                float within = goal == goals.Length - 1 ? level.ExitRadius * 0.7f : 1.5f;
                float limit = MathF.Max(profile.Limit, MathF.Min(0.95f, leader.Value + 0.08f));
                plan = solver.Find(node, goals[goal], forecast, from, who with { Limit = limit }, horizon, within, leader.Value, settle: true, secondsTo: secondsTo[goal]);
                planned = time;
                late = (float)random.NextDouble() * profile.Reaction * (plan is { Count: > 1 } && plan[1].Position == plan[0].Position ? 1f : 0.25f);
                replan = profile.KnowsCycle ? 6f : 2f;
                bool gets = plan is { Count: > 0 } && Near(plan[^1].Position, goals[goal], within);
                if (profile.Cuts && !gets && cooldown <= 0f && power >= CutCost) TryCut();
            }
            // One step of the simulation, and of the walk.
            cuts.Apply(sim, Step);
            sim.Step();
            clock += Step;
            time += Step;
            replan -= Step;
            cooldown -= Step;
            Vector3 before = at;
            if (plan is not null)
            {
                float t = time - planned - late;
                int k = 0;
                while (k + 1 < plan.Count && plan[k + 1].Seconds <= t) k++;
                Vector3 a = plan[k].Position;
                Vector3 next = k + 1 < plan.Count && plan[k + 1].Seconds > plan[k].Seconds
                    ? Vector3.Lerp(a, plan[k + 1].Position, Math.Clamp((t - plan[k].Seconds) / (plan[k + 1].Seconds - plan[k].Seconds), 0f, 1f)) : a;
                if (t >= 0f)
                {
                    if (next.Y - at.Y > 0.9f * 0.05f && k + 1 < plan.Count && plan[k + 1].Position.Y - a.Y > 1f && node != NodeOf(plan[k + 1].Position)) climbs++;
                    at = next;
                    node = NodeOf(plan[k].Position);
                }
            }
            float moved = Vector3.Distance(before, at);
            if (moved < 0.01f) waited += Step;
            else if (profile.Speed > 5f) running += Step;
            leader.Update(Thickness(at, out float lift), lift, Step);
            trail.Enqueue(at);
            Vector3 behind = trail.Count * Step > FollowerBehind ? trail.Dequeue() : trail.Peek();
            follower.Update(Thickness(behind, out lift), lift, Step);
            worst = MathF.Max(worst, MathF.Max(leader.Value, follower.Value));
            if (path.Count == 0 || path.Count * 0.5f < time) path.Add([MathF.Round(at.X, 1), MathF.Round(at.Z, 1)]);
            if (leader.Assimilated || follower.Assimilated) return Done(false);
            if (Near(at, goals[goal], goal == goals.Length - 1 ? level.ExitRadius * 0.7f + 0.5f : 2f))
            {
                if (++goal == goals.Length) return Done(true);
                plan = null;
            }
        }
        return Done(false);

        int NodeOf(Vector3 p) => _nodeOf(solver, p);

        bool Near(Vector3 p, int target, float within)
        {
            Vector3 g = solver.PositionOf(target);
            return Vector2.Distance(new(p.X, p.Z), new(g.X, g.Z)) <= within + 0.01f && MathF.Abs(p.Y - g.Y) < 1.2f;
        }

        float Thickness(Vector3 p, out float lift)
        {
            var (x, z) = MiasmaGrid.CellOf(new Vector2(p.X, p.Z));
            int i = sim.Grid.Index(Math.Clamp(x, 0, sim.Grid.Size - 1), Math.Clamp(z, 0, sim.Grid.Size - 1));
            lift = MathF.Max(0f, p.Y - sim.Grid.Ground[i]);
            return sim.Density[i];
        }

        Forecast Know(out double from)
        {
            from = 0;
            if (profile.KnowsCycle)
            {
                from = clock;
                return cycle;
            }
            if (profile.Ahead <= 0f) return new Forecast([(float[])sim.Density.Clone()], Recording.FrameSeconds, false);
            sim.CopyTo(scratch!);
            cuts.CopyTo(scratchCuts);
            var frames = new List<float[]> { (float[])sim.Density.Clone() };
            for (int k = 0; k < (int)(profile.Ahead / Recording.FrameSeconds); k++)
            {
                for (int s = 0; s < Recording.StepsPerFrame; s++)
                {
                    scratchCuts.Apply(scratch!, Step);
                    scratch!.Step();
                }
                frames.Add((float[])scratch!.Density.Clone());
            }
            return new Forecast(frames, Recording.FrameSeconds, false);
        }

        // Along the way it would walk if there were no miasma, from where that way goes into it.
        void TryCut()
        {
            List<TimedStep>? open = solver.Find(node, goals[goal], new Forecast([new float[sim.Density.Length]], 1f, false), 0, who, secondsTo[goal][node] + 1f, 1.5f, secondsTo: secondsTo[goal]);
            if (open is null) return;
            int into = open.FindIndex(s => Thickness(s.Position, out float l) - l > 0.1f);
            if (into < 0 || Vector3.Distance(open[into].Position, at) > 9f) return; // nothing in the way yet, or too far
            Vector3 a = open[Math.Max(0, into - 1)].Position, b = a;
            for (int k = into; k < open.Count && Vector3.Distance(a, b) < CutLength; k++) b = open[k].Position;
            Vector2 start = new(a.X, a.Z), way = new Vector2(b.X, b.Z) - start;
            if (way.Length() < 2f) return;
            way = Vector2.Normalize(way);
            Vector2 end = start + way * CutLength;
            cuts.Start(start, end, new CutStrength().With(1f, MiasmaWall.ClosingAlong(level.Walls, start, end)));
            power -= CutCost;
            cutCount++;
            cooldown = CutCooldown;
            replan = 0.5f; // looks again once it has opened
        }
    }

    private static int _nodeOf(LevelSolver solver, Vector3 p) => solver.NodeAt(p);
}
