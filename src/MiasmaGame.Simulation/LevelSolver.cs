using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>Where the miasma will be, moment by moment: kept frames, which repeat if they are of a whole cycle.</summary>
/// <param name="Frames">Thickness per cell, one frame every <paramref name="FrameSeconds"/> of game.</param>
/// <param name="Loops">After the last frame comes the first; otherwise the last one stays.</param>
public sealed record Forecast(IReadOnlyList<float[]> Frames, float FrameSeconds, bool Loops)
{
    public float Seconds => Frames.Count * FrameSeconds;

    // What the frames do to a body, worked out once however many ways are looked for in them.
    internal float[]?[]? RatesKept;
    internal (LevelSolver? Solver, float Tail) RatesFor;

    public int IndexAt(double seconds)
    {
        int k = (int)Math.Floor(seconds / FrameSeconds + 0.5);
        return Loops ? ((k % Frames.Count) + Frames.Count) % Frames.Count : Math.Clamp(k, 0, Frames.Count - 1);
    }
}

/// <summary>Who crosses, and how much they put up with.</summary>
/// <param name="Speed">m/s on open ground.</param>
/// <param name="Limit">Most dissolution anybody may reach on the way (0..1).</param>
/// <param name="Climb">Highest ledge they get up (m). 1 = a jump.</param>
/// <param name="Logs">They walk along fallen logs over the ground.</param>
/// <param name="Tail">Seconds the last of the group walks behind the first: a place must stay good that long.</param>
public sealed record Crossers(float Speed = 4.5f, float Limit = 0.1f, float Climb = 1f, bool Logs = false, float Tail = 1.5f)
{
    /// <summary>The player and two companions, one of them slow, walking: what every compulsory way must allow (risk G10).</summary>
    public static readonly Crossers Escort = new();
}

/// <summary>One place of a way and when one is there.</summary>
public readonly record struct TimedStep(Vector3 Position, float Seconds, float Dissolution);

/// <summary>
/// Finds ways through a level in space and time (Milestone 5): with the least dissolution possible, where one can be at
/// each moment, waiting included. Exact on a 1 m grid and short ticks: the least dissolution at a place and time is always
/// the best one to have, so one pass forward in time over all places is enough. Deterministic.
/// </summary>
public sealed class LevelSolver
{
    private const float MetresPerTick = 0.5f, BackOffSeconds = 8f;
    // What it costs to climb, jump down, and to walk along a log minding one's feet.
    private const float ClimbSeconds = 1.6f, JumpSeconds = 0.4f, DropSeconds = 0.35f, LogPace = 0.5f;

    private readonly WalkSurfaces _surfaces;
    private readonly int _nodes, _ground, _cells;
    private readonly int[] _first;
    private readonly Edge[] _edges;
    private readonly float[] _x, _z;

    private readonly record struct Edge(int To, float Metres, float Rise, bool Narrow, StepKind Kind);

    public LevelSolver(WorldData world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var map = new WalkabilityMap(world);
        _surfaces = new WalkSurfaces(world, map);
        _cells = map.Cells;
        _ground = _surfaces.GroundNodes;
        _nodes = _ground + _surfaces.Points.Count;
        var from = new List<Edge>[_nodes];
        for (int n = 0; n < _nodes; n++) from[n] = [];
        for (int z = 0; z < _cells; z++)
        {
            for (int x = 0; x < _cells; x++)
            {
                if (!map.IsWalkable(x, z)) continue;
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if ((dx, dz) == (0, 0) || !map.IsWalkable(x + dx, z + dz)) continue;
                        // Not cutting the corner of something solid.
                        if (dx != 0 && dz != 0 && (!map.IsWalkable(x + dx, z) || !map.IsWalkable(x, z + dz))) continue;
                        from[z * _cells + x].Add(new Edge((z + dz) * _cells + x + dx, dx != 0 && dz != 0 ? 1.4142f : 1f, 0f, false, StepKind.Walk));
                    }
                }
            }
        }
        foreach (WalkLink link in _surfaces.Links)
        {
            bool narrow = IsNarrow(link.From) || IsNarrow(link.To);
            from[link.From].Add(new Edge(link.To, MathF.Max(link.Length, 0.5f), link.Rise, narrow, link.Kind));
        }
        _first = new int[_nodes + 1];
        for (int n = 0; n < _nodes; n++) _first[n + 1] = _first[n] + from[n].Count;
        _edges = [.. from.SelectMany(e => e)];
        _x = new float[_nodes];
        _z = new float[_nodes];
        for (int n = 0; n < _nodes; n++)
        {
            Vector3 p = _surfaces.PositionOf(n);
            (_x[n], _z[n]) = (p.X, p.Z);
        }
    }

    public WalkSurfaces Surfaces => _surfaces;

    private bool IsNarrow(int node) => node >= _ground && _surfaces.Points[node - _ground].Narrow;

    /// <summary>The walkable place nearest to a point of the map, on top of a rock if there is one there and it is asked for.</summary>
    public int NodeAt(Vector2 p, bool raised = false)
    {
        int best = -1;
        float nearest = float.MaxValue;
        if (raised)
        {
            for (int n = _ground; n < _nodes; n++)
            {
                float d = Vector2.Distance(p, new Vector2(_x[n], _z[n]));
                if (d < nearest && d < 1.2f) (best, nearest) = (n, d);
            }
            if (best >= 0) return best;
        }
        for (int n = 0; n < _ground; n++)
        {
            if (_first[n + 1] == _first[n]) continue;
            float d = Vector2.Distance(p, new Vector2(_x[n], _z[n]));
            if (d < nearest) (best, nearest) = (n, d);
        }
        return best;
    }

    /// <summary>The place exactly at a position this solver gave, or the nearest one.</summary>
    public int NodeAt(Vector3 p)
    {
        for (int n = _ground; n < _nodes; n++)
        {
            if (Vector3.DistanceSquared(p, _surfaces.PositionOf(n)) < 1e-4f) return n;
        }
        int x = (int)p.X, z = (int)p.Z, i = z * _cells + x;
        return x >= 0 && z >= 0 && x < _cells && z < _cells && _first[i + 1] > _first[i] ? i : NodeAt(new Vector2(p.X, p.Z));
    }

    public Vector3 PositionOf(int node) => _surfaces.PositionOf(node);

    /// <summary>Seconds a step takes these people, or 0 if they cannot take it.</summary>
    private static float SecondsOf(in Edge e, Crossers who)
    {
        if (e.Narrow && !who.Logs) return 0f;
        if (e.Kind == StepKind.Up && e.Rise > who.Climb) return 0f;
        float walk = e.Metres / (who.Speed * (e.Narrow ? LogPace : 1f));
        return e.Kind switch
        {
            StepKind.Up => walk + (e.Rise > 1f ? ClimbSeconds : JumpSeconds),
            StepKind.Down => walk + DropSeconds,
            _ => walk,
        };
    }

    /// <summary>Seconds from every place to a goal with no miasma at all; infinite where there is no way.</summary>
    public float[] SecondsTo(int goal, Crossers who)
    {
        ArgumentNullException.ThrowIfNull(who);
        // Backwards along the steps.
        var into = new List<(int From, float Seconds)>[_nodes];
        for (int n = 0; n < _nodes; n++)
        {
            for (int k = _first[n]; k < _first[n + 1]; k++)
            {
                float seconds = SecondsOf(_edges[k], who);
                if (seconds > 0f) (into[_edges[k].To] ??= []).Add((n, seconds));
            }
        }
        var time = new float[_nodes];
        Array.Fill(time, float.PositiveInfinity);
        time[goal] = 0f;
        var queue = new PriorityQueue<int, float>();
        queue.Enqueue(goal, 0f);
        while (queue.TryDequeue(out int n, out float at))
        {
            if (at > time[n] || into[n] is null) continue;
            foreach ((int from, float seconds) in into[n])
            {
                if (at + seconds >= time[from]) continue;
                time[from] = at + seconds;
                queue.Enqueue(from, time[from]);
            }
        }
        return time;
    }

    /// <summary>
    /// The way that arrives first without anybody passing their limit, leaving at a time of the forecast; null if there
    /// is none within the horizon. With <paramref name="settle"/>, if the goal is out of reach it goes to the best place it
    /// can stay at (near the goal, and out of the miasma).
    /// </summary>
    /// <param name="arriveWithin">Metres from the goal that count as there.</param>
    /// <param name="dissolved">Dissolution they start with.</param>
    /// <param name="linger">Seconds they must be able to stay where they arrive.</param>
    public List<TimedStep>? Find(int start, int goal, Forecast forecast, double leaving, Crossers who, float horizon,
        float arriveWithin = 1f, float dissolved = 0f, bool settle = false, float[]? secondsTo = null, DissolutionSettings? dissolution = null)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        ArgumentNullException.ThrowIfNull(who);
        DissolutionSettings d = dissolution ?? DissolutionSettings.Default;
        float tick = MetresPerTick / who.Speed;
        int ticks = (int)MathF.Ceiling(horizon / tick);
        secondsTo ??= SecondsTo(goal, who);
        if (!float.IsFinite(secondsTo[start]) || !settle && secondsTo[start] > horizon) return null; // no way at all, or too far

        var layers = new float[ticks + 1][];
        var active = new List<int>[ticks + 1];
        int longest = 1;
        var steps = new int[_edges.Length];
        for (int k = 0; k < _edges.Length; k++)
        {
            float seconds = SecondsOf(_edges[k], who);
            steps[k] = seconds > 0f ? Math.Max(1, (int)MathF.Round(seconds / tick)) : 0;
            longest = Math.Max(longest, steps[k]);
        }
        if (forecast.RatesKept is null || forecast.RatesFor != (this, who.Tail))
        {
            forecast.RatesKept = new float[forecast.Frames.Count][];
            forecast.RatesFor = (this, who.Tail);
        }
        float[]?[] rates = forecast.RatesKept;
        void Touch(int t)
        {
            if (layers[t] is not null) return;
            layers[t] = new float[_nodes];
            Array.Fill(layers[t], float.PositiveInfinity);
            active[t] = [];
        }
        float[] RatesAt(int t)
        {
            int frame = forecast.IndexAt(leaving + t * tick);
            return rates[frame] ??= Rates(forecast, frame, who.Tail, d);
        }
        Touch(0);
        layers[0][start] = dissolved;
        active[0].Add(start);
        var goalAt = new Vector2(_x[goal], _z[goal]);
        bool raisedGoal = goal >= _ground;
        // Nobody backs off much farther than where they started: it keeps the search small.
        float farthest = secondsTo[start] + BackOffSeconds;
        int arrived = -1, end = -1;
        for (int t = 0; t <= ticks && arrived < 0; t++)
        {
            if (layers[t] is null) continue;
            float[] now = layers[t], here = RatesAt(t);
            float best = float.PositiveInfinity;
            foreach (int n in active[t])
            {
                float value = now[n];
                if (n == goal || raisedGoal == n >= _ground && Vector2.Distance(goalAt, new Vector2(_x[n], _z[n])) <= arriveWithin)
                {
                    if (value < best) (best, arrived, end) = (value, n, t);
                    continue;
                }
                if (t == ticks) continue;
                Reach(n, t + 1, After(value, here[n], tick), who.Limit);
                for (int k = _first[n]; k < _first[n + 1]; k++)
                {
                    if (steps[k] == 0 || t + steps[k] > ticks) continue;
                    int to = _edges[k].To;
                    if (!settle && t * tick + secondsTo[to] > horizon + 1f) continue;
                    float half = steps[k] * tick * 0.5f;
                    float next = After(After(value, here[n], half), RatesAt(t + steps[k])[to], half);
                    Reach(to, t + steps[k], next, who.Limit);
                }
            }
        }
        void Reach(int n, int t, float value, float limit)
        {
            if (value > limit || secondsTo[n] > farthest) return;
            Touch(t);
            if (layers[t][n] == float.PositiveInfinity) active[t].Add(n);
            if (value < layers[t][n]) layers[t][n] = value;
        }
        if (arrived < 0)
        {
            if (!settle) return null;
            (arrived, end) = BestToWait(layers, active, ticks, secondsTo, RatesAt);
            if (arrived < 0) return null;
        }
        return Trace(layers, steps, arrived, end, start, tick, RatesAt);
    }

    /// <summary>Of the places it can still be at when time runs out, the one nearest the goal that is out of the miasma.</summary>
    private static (int Node, int Tick) BestToWait(float[][] layers, List<int>[] active, int ticks, float[] secondsTo, Func<int, float[]> ratesAt)
    {
        int last = ticks;
        while (last > 0 && (active[last] is null || active[last].Count == 0)) last--;
        int best = -1;
        float least = float.PositiveInfinity;
        float[] rates = ratesAt(last);
        foreach (int n in active[last])
        {
            float score = secondsTo[n] + 40f * layers[last][n] + (rates[n] > 0f ? 60f : 0f);
            if (score < least) (least, best) = (score, n);
        }
        return (best, last);
    }

    // Back from the end: at each place, a step before that gives the value it has.
    private List<TimedStep> Trace(float[][] layers, int[] steps, int node, int t, int start, float tick, Func<int, float[]> ratesAt)
    {
        var way = new List<TimedStep> { new(PositionOf(node), t * tick, layers[t][node]) };
        while (t > 0)
        {
            float value = layers[t][node];
            int before = -1, taken = 0;
            float nearest = 1e-4f;
            if (layers[t - 1] is { } previous && !float.IsInfinity(previous[node]))
            {
                float off = MathF.Abs(After(previous[node], ratesAt(t - 1)[node], tick) - value);
                if (off < nearest) (before, taken, nearest) = (node, 1, off * 0.5f);
            }
            if (before < 0)
            {
                foreach ((int from, int k) in Into(node))
                {
                    if (steps[k] == 0 || t - steps[k] < 0 || layers[t - steps[k]] is not { } layer || float.IsInfinity(layer[from])) continue;
                    float half = steps[k] * tick * 0.5f;
                    float off = MathF.Abs(After(After(layer[from], ratesAt(t - steps[k])[from], half), ratesAt(t)[node], half) - value);
                    if (off < nearest) (before, taken, nearest) = (from, steps[k], off);
                }
            }
            if (before < 0) break; // only by rounding; what is found so far is right
            (node, t) = (before, t - taken);
            way.Add(new TimedStep(PositionOf(node), t * tick, layers[t][node]));
        }
        way.Reverse();
        return way;
    }

    private List<(int From, int Edge)>[]? _into;

    /// <summary>Works out what is shared, before using it from several threads at once.</summary>
    public void Prepare() => Into(0);

    private List<(int From, int Edge)> Into(int node)
    {
        List<(int, int)>[]? into = _into;
        if (into is null)
        {
            into = new List<(int, int)>[_nodes];
            for (int n = 0; n < _nodes; n++) into[n] = [];
            for (int n = 0; n < _nodes; n++)
            {
                for (int k = _first[n]; k < _first[n + 1]; k++) into[_edges[k].To].Add((n, k));
            }
            _into = into;
        }
        return into[node];
    }

    private static float After(float value, float rate, float seconds) => MathF.Max(0f, value + rate * seconds);

    /// <summary>How fast one dissolves (over 0) or recovers (under 0) at every place at a frame, for the first and the last of the group.</summary>
    private float[] Rates(Forecast forecast, int frame, float tail, DissolutionSettings d)
    {
        var rates = new float[_nodes];
        int behind = (int)MathF.Round(tail / forecast.FrameSeconds);
        var body = new Dissolution(d);
        for (int n = 0; n < _nodes; n++)
        {
            int cell = n < _ground ? n : _surfaces.Points[n - _ground].Cell;
            float lift = n < _ground ? 0f : _surfaces.Points[n - _ground].Lift, thickness = 0f;
            for (int k = 0; k <= behind; k++)
            {
                int at = forecast.Loops ? (frame + k) % forecast.Frames.Count : Math.Min(frame + k, forecast.Frames.Count - 1);
                thickness = MathF.Max(thickness, forecast.Frames[at][cell]);
            }
            float covered = Math.Clamp(thickness - lift, 0f, d.BodyHeight) / d.BodyHeight;
            rates[n] = covered >= d.InsideFrom ? body.RateIn(thickness) * (d.AnkleShare + (1f - d.AnkleShare) * covered) : -d.RecoveryRate;
        }
        return rates;
    }

    /// <summary>
    /// When one can leave a place and walk straight to another without waiting on the way and within the limit: the
    /// longest run of such moments in a cycle.
    /// </summary>
    public Window WindowBetween(int from, int to, Forecast cycle, Crossers who, float arriveWithin = 1f, float slack = 1.25f)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        ArgumentNullException.ThrowIfNull(who);
        float[] secondsTo = SecondsTo(to, who);
        float direct = secondsTo[from];
        if (float.IsInfinity(direct)) return new Window(0f, 0f, cycle.Seconds, direct, 0f);
        int moments = cycle.Frames.Count;
        var good = new bool[moments];
        for (int k = 0; k < moments; k++)
        {
            good[k] = Find(from, to, cycle, k * cycle.FrameSeconds, who, direct * slack + 1.5f, arriveWithin, secondsTo: secondsTo) is not null;
        }
        int open = good.Count(g => g);
        if (open == moments) return new Window(cycle.Seconds, 0f, 0f, direct, 1f);
        if (open == 0) return new Window(0f, 0f, cycle.Seconds, direct, 0f);
        int longest = 0, starts = 0, shut = 0;
        int first = Array.IndexOf(good, false);
        for (int k = 0, run = 0, gap = 0; k < moments; k++)
        {
            int at = (first + k) % moments;
            if (good[at]) { run++; gap = 0; }
            else { run = 0; gap++; }
            if (run > longest) (longest, starts) = (run, (at - run + 1 + moments) % moments);
            shut = Math.Max(shut, gap);
        }
        // The wait can go round the end of the cycle.
        int tail = 0;
        while (tail < moments && !good[(first + moments - 1 - tail) % moments]) tail++;
        int head = 0;
        while (head < moments && !good[(first + head) % moments]) head++;
        shut = Math.Max(shut, Math.Min(moments, tail + head));
        return new Window(longest * cycle.FrameSeconds, starts * cycle.FrameSeconds, shut * cycle.FrameSeconds, direct, (float)open / moments);
    }
}

/// <summary>When a stretch can be crossed.</summary>
/// <param name="Open">Seconds of the longest time in the cycle in which one can set out.</param>
/// <param name="From">When in the cycle it starts.</param>
/// <param name="LongestWait">Longest one has to wait for one to open (s).</param>
/// <param name="Crossing">Seconds it takes with no miasma.</param>
/// <param name="Share">Share of the cycle in which one can set out.</param>
public readonly record struct Window(float Open, float From, float LongestWait, float Crossing, float Share);
