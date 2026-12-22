using System.Numerics;
using MiasmaGame.Simulation;

namespace MiasmaGame.Workshop;

/// <summary>A kind of simulated player: what it knows, what it dares and how it gets by.</summary>
/// <param name="Ahead">Seconds ahead it foresees (Read shows 8); 0 = it only sees the present and takes it to stay.</param>
/// <param name="KnowsCycle">It has watched the cycle and knows what comes after what it reads.</param>
/// <param name="Limit">Dissolution it is ready to reach (0..1).</param>
/// <param name="Reaction">Most seconds late it acts each time.</param>
/// <param name="Cuts">It opens its way when it finds it shut.</param>
public sealed record Profile(string Name, string Way, float Speed, float Climb, bool Logs, float Limit, float Ahead, bool KnowsCycle, float Reaction, bool Cuts)
{
    public const float Walk = 4.5f;

    /// <summary>Does it know what comes, because it reads or has watched the cycle?</summary>
    public bool Foresees => KnowsCycle || Ahead > 0f;

    public static readonly Profile[] All =
    [
        new("patient", "wait", 4.5f, 1f, false, 0.1f, 8f, true, 0.8f, false),
        new("reader", "read", 4.5f, 1f, false, 0.1f, 8f, false, 0.6f, false),
        new("climber", "climb", 4.5f, 1.9f, true, 0.04f, 8f, false, 0.6f, false),
        new("cutter", "cut", 4.5f, 1f, false, 0.12f, 8f, false, 0.6f, true),
        // The rest see only what is there now: they must not get through often.
        new("newcomer", "look", 4.5f, 1f, false, 0.1f, 0f, false, 0.8f, false),
        new("slasher", "slash", 4.5f, 1f, false, 0.12f, 0f, false, 0.6f, true),
        new("hurried", "run", 7f, 1.9f, false, 0.35f, 0f, false, 0.4f, false),
        new("careless", "force", 4.5f, 1f, false, 0.7f, 0f, false, 1.2f, false),
    ];
}

/// <summary>How one crossing went.</summary>
public sealed record Trip(string Profile, bool Arrived, float Seconds, float Waited, float Worst, float Aspect, int Cuts, int Climbs, bool Raised, float Running, List<float[]> Path)
{
    /// <summary>A share of a full stamina bar: 14 s of running, about five climbs.</summary>
    public float Stamina => Running / 14f + Climbs * 0.2f;

    /// <summary>It got through by its own means, not just by walking like anybody.</summary>
    public bool UsedItsWay(string way) => way switch { "cut" => Cuts > 0, "climb" => Raised, "run" => Running > 0f, _ => true };
}

/// <summary>
/// Takes a simulated player and two companions through a level's own live simulation: it looks, plans with what its kind
/// can know, acts a little late, and looks again.
/// </summary>
public static class Traveller
{
    private const float Step = Recording.StepSeconds, TooLong = 120f, FollowerBehind = 1.2f;
    private const float CutLength = 11f, CutCost = 4f + 0.6f * CutLength + 4f * 0.9f, CutCooldown = 3f, Power = 100f;

    public static Trip Go(LevelData level, LevelSolver solver, Recording take, Forecast cycle, Profile profile, int seed)
    {
        var random = new Random(seed * 7919 + profile.Name.Length);
        MiasmaSimulation sim = take.Start.Clone();
        int skip = random.Next(cycle.Frames.Count) * Recording.StepsPerFrame;
        sim.Step(skip);
        var cuts = new CutForces();
        double clock = skip * Step;
        var who = new Crossers(profile.Speed, profile.Limit, profile.Climb, profile.Logs, profile.Foresees ? 2.2f : 1.5f); // who knows leaves some room
        int[] goals = level.Errand is { } errand ? [solver.NodeAt(errand, true), solver.NodeAt(level.Exit)] : [solver.NodeAt(level.Exit)];
        int goal = 0, node = solver.NodeAt(level.Entrance);
        float[][] secondsTo = [.. goals.Select(g => solver.SecondsTo(g, who))];
        Dissolution leader = new(), follower = new();
        var trail = new Queue<Vector3>();
        var path = new List<float[]>();
        float time = 0f, waited = 0f, worst = 0f, power = Power, cooldown = 0f, running = 0f;
        int cutCount = 0, climbs = 0;
        bool raised = false;
        float breath = 1f; // stamina: 14 s of running; out of it, it walks until it has some back
        bool winded = false;
        float committed = 0f; // having paid for a way, it follows it through
        Vector3 at = solver.PositionOf(node);
        List<TimedStep>? plan = null;
        float planned = 0f, late = 0f, replan = 0f;
        MiasmaSimulation? scratch = profile.Ahead > 0f ? sim.Clone() : null;
        var scratchCuts = new CutForces();

        Trip Done(bool arrived) => new(profile.Name, arrived, time, waited, worst, Power - power, cutCount, climbs, raised, running, path);

        while (time < TooLong)
        {
            if (replan <= 0f)
            {
                Forecast forecast = Know(out double from);
                float horizon = secondsTo[goal][node] * 1.3f + (profile.KnowsCycle ? 45f : profile.Ahead > 0f ? 10f : 3f);
                float within = goal == goals.Length - 1 ? level.ExitRadius * 0.7f : 1.5f;
                float limit = MathF.Max(profile.Limit, MathF.Min(0.95f, leader.Value + 0.08f));
                plan = null;
                if (time < committed)
                {
                    // Straight on through what it opened, or as far in as it stays open until it can cut again.
                    plan = solver.Find(node, goals[goal], forecast, from, who with { Limit = limit }, secondsTo[goal][node] + 2f, within, leader.Value, secondsTo: secondsTo[goal])
                        ?? solver.Find(node, goals[goal], forecast, from, who with { Limit = limit }, MathF.Max(0.6f, cooldown + 0.2f), within, leader.Value, settle: true, secondsTo: secondsTo[goal]);
                }
                plan ??= solver.Find(node, goals[goal], forecast, from, who with { Limit = limit }, horizon, within, leader.Value, settle: true, secondsTo: secondsTo[goal]);
                // Caught in it: the way that hurts least, whatever it takes.
                plan ??= solver.Find(node, goals[goal], forecast, from, who with { Limit = 1f }, horizon, within, leader.Value, settle: true, secondsTo: secondsTo[goal]);
                planned = time;
                late = (float)random.NextDouble() * profile.Reaction * (plan is { Count: > 1 } && plan[1].Position == plan[0].Position ? 1f : 0.25f);
                replan = profile.KnowsCycle ? 2f : time < committed ? MathF.Max(0.3f, MathF.Min(cooldown + 0.05f, 2f)) : 2f;
                bool gets = plan is { Count: > 0 } && Near(plan[^1].Position, goals[goal], within);
                // It would rather pay than stand about or go round.
                float longer = plan is { Count: > 0 } ? plan[^1].Seconds - secondsTo[goal][node] : 0f;
                if (profile.Cuts && (!gets || longer > 3f) && cooldown <= 0f && power >= CutCost) TryCut();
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
                    at = next;
                    int now = NodeOf(a);
                    if (now != node && now >= solver.Surfaces.GroundNodes)
                    {
                        raised = true;
                        if (a.Y - solver.PositionOf(node).Y > 1f) climbs++;
                    }
                    node = now;
                }
            }
            float moved = Vector3.Distance(before, at);
            if (moved < 0.01f) waited += Step;
            else if (profile.Speed > 5f && !winded) running += Step;
            if (profile.Speed > 5f)
            {
                breath = Math.Clamp(breath + (moved < 0.01f || winded ? Step / 10f : -Step / 14f), 0f, 1f);
                winded = breath <= 0f || winded && breath < 0.3f;
                if (winded && moved >= 0.01f) late += Step * (1f - Profile.Walk / profile.Speed);
            }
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
                replan = 0f;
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
            // After what it reads, what it remembers of the cycle.
            for (int k = frames.Count; profile.KnowsCycle && k < 160; k++) frames.Add(cycle.Frames[cycle.IndexAt(clock + k * Recording.FrameSeconds)]);
            return new Forecast(frames, Recording.FrameSeconds, false);
        }

        // Along the way it would walk if there were no miasma, from where that way goes into it.
        void TryCut()
        {
            List<TimedStep>? open = solver.Find(node, goals[goal], new Forecast([new float[sim.Density.Length]], 1f, false), 0, who, secondsTo[goal][node] + 1f, 1.5f, secondsTo: secondsTo[goal]);
            if (open is null) return;
            int into = open.FindIndex(s => Thickness(s.Position, out float l) - l > 0.1f);
            if (into < 0) return; // nothing in the way
            if (Vector3.Distance(open[into].Position, at) > 4f)
            {
                // Up to the edge first, to make the most of it.
                plan = open[..Math.Max(1, into - 2)];
                planned = time;
                replan = MathF.Min(2f, plan[^1].Seconds + 0.1f);
                return;
            }
            Vector3 a = open[Math.Max(0, into - 1)].Position, b = a;
            for (int k = into; k < open.Count && Vector3.Distance(a, b) < CutLength; k++) b = open[k].Position;
            Vector2 start = new(a.X, a.Z), way = new Vector2(b.X, b.Z) - start;
            if (way.Length() < 2f) return;
            way = Vector2.Normalize(way);
            Vector2 end = start + way * CutLength;
            CutStrength strength = new CutStrength().With(1f, level.Pace * MiasmaWall.ClosingAlong(level.Walls, start, end));
            if (profile.Ahead > 0f && !Helps(start, end, strength)) return;
            cuts.Start(start, end, strength);
            power -= CutCost;
            cutCount++;
            cooldown = CutCooldown;
            committed = profile.Ahead > 0f ? 0f : time + 7f; // whoever reads goes when it is best to
            replan = 0.5f; // looks again once it has opened
        }

        // Whoever reads sees the Cut before making it: is it worth more than waiting?
        bool Helps(Vector2 start, Vector2 end, CutStrength strength)
        {
            sim.CopyTo(scratch!);
            cuts.CopyTo(scratchCuts);
            scratchCuts.Start(start, end, strength);
            var frames = new List<float[]>();
            for (int k = 0; k <= (int)(profile.Ahead / Recording.FrameSeconds); k++)
            {
                frames.Add((float[])(k == 0 ? new float[sim.Density.Length] : scratch!.Density).Clone());
                for (int s = 0; s < Recording.StepsPerFrame; s++)
                {
                    scratchCuts.Apply(scratch!, Step);
                    scratch!.Step();
                }
            }
            float within = goal == goals.Length - 1 ? level.ExitRadius * 0.7f : 1.5f;
            List<TimedStep>? way = solver.Find(node, goals[goal], new Forecast(frames, Recording.FrameSeconds, false), 0, who with { Limit = MathF.Max(profile.Limit, leader.Value + 0.12f) }, profile.Ahead, within, leader.Value, settle: true, secondsTo: secondsTo[goal]);
            float LeftAfter(List<TimedStep>? p) => p is not { Count: > 0 } ? float.PositiveInfinity : secondsTo[goal][NodeOf(p[^1].Position)] + p[^1].Seconds;
            return LeftAfter(way) < LeftAfter(plan) - 1f;
        }
    }

    private static int _nodeOf(LevelSolver solver, Vector3 p) => solver.NodeAt(p);
}
