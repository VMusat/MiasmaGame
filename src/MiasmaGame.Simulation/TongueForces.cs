using System.Numerics;

namespace MiasmaGame.Simulation;

/// <summary>Tuning of the tongues that go for people (Milestone 7). Metres and seconds of game.</summary>
/// <param name="Near">This close to the edge the miasma begins to notice somebody.</param>
/// <param name="Notice">Seconds near it, standing, until it has noticed.</param>
/// <param name="MovingShare">How fast it notices somebody on the move, against somebody standing.</param>
/// <param name="Warn">Seconds it swells towards them before it lunges.</param>
/// <param name="Speed">How fast it comes: over a walk (4.5), under a run (7).</param>
/// <param name="Reach">How far from where it starts.</param>
/// <param name="Hold">Seconds it stays out once stretched.</param>
/// <param name="Withdraw">Seconds it draws back for.</param>
/// <param name="Rest">Seconds until it can notice the same person again.</param>
/// <param name="Wind">Strength of the pull (m/s of its own clock); experiments/tongues/REPORT.md.</param>
/// <param name="Thick">About as thick as it gets (m).</param>
/// <param name="Most">Tongues out at once.</param>
public sealed record TongueSettings(
    float Near = 3f, float Notice = 3f, float MovingShare = 0.4f, float Warn = 1.5f, float Speed = 5.5f, float Reach = 7.5f,
    float Hold = 0.3f, float Withdraw = 2.5f, float Rest = 6f, float Wind = 12f, float HalfWidth = 1.2f, float Gather = 4f, float Thick = 1f, int Most = 2)
{
    public static readonly TongueSettings Default = new();

    /// <summary>Miasma this thick is an edge that can reach out; people in more than <see cref="Clear"/> are in it already.</summary>
    public const float Edge = 0.6f, Clear = 0.25f;
}

public enum TonguePhase
{
    /// <summary>It swells towards somebody: time to leave.</summary>
    Warning,
    Lunging,
    /// <summary>Stretched out.</summary>
    Holding,
    Withdrawing,
}

/// <summary>A tongue that is out, or about to be.</summary>
/// <param name="Prey">Index of whom it goes for.</param>
/// <param name="Head">How far from the root its tip is (m).</param>
public readonly record struct HarmfulTongue(int Id, int Prey, Vector2 Root, Vector2 Way, TonguePhase Phase, float Time, float Head)
{
    public Vector2 Tip => Root + Way * Head;
}

/// <summary>
/// The miasma goes for whoever lingers by its edge (Valentin, 2026-12-23): it notices them, swells as a warning, lunges in a
/// tongue and draws back. It is the pocket's own miasma, moved by <see cref="MiasmaSimulation.Draw"/>: none is created and it
/// harms as any other. Determination keeps it away; a Cut across it severs it. Deterministic.
/// </summary>
public sealed class TongueForces
{
    /// <summary>The most people it can mind.</summary>
    public const int People = 8;

    private readonly List<HarmfulTongue> _tongues = [];
    private readonly Vector2[] _at = new Vector2[People], _before = new Vector2[People];
    private readonly bool[] _there = new bool[People];
    private readonly float[] _attention = new float[People], _rest = new float[People];
    private int _count, _next;

    public TongueSettings Settings { get; set; } = TongueSettings.Default;

    /// <summary>How eager it is in this level: 0 = there are none, 1 = as in the settings, 2 = it notices twice as fast.</summary>
    public float Eagerness { get; set; }

    public IReadOnlyList<HarmfulTongue> Tongues => _tongues;

    /// <summary>Lunges so far.</summary>
    public int Lunges { get; private set; }

    /// <summary>How far it has noticed somebody (0..1).</summary>
    public float Attention(int person) => person < _count ? Math.Clamp(_attention[person] / Settings.Notice, 0f, 1f) : 0f;

    /// <summary>Where somebody is now; <paramref name="there"/> false = it does not mind them (fallen, gone, up high).</summary>
    public void Mind(int person, Vector2 at, bool there)
    {
        if (person is < 0 or >= People) return;
        if (person >= _count)
        {
            for (int k = _count; k <= person; k++) _before[k] = at;
            _count = person + 1;
        }
        (_at[person], _there[person]) = (at, there);
    }

    public void Clear()
    {
        _tongues.Clear();
        Array.Clear(_attention);
        Array.Clear(_rest);
        _count = 0;
    }

    /// <summary>For looking ahead: there, people stay where they are now.</summary>
    public void CopyTo(TongueForces target)
    {
        ArgumentNullException.ThrowIfNull(target);
        target._tongues.Clear();
        target._tongues.AddRange(_tongues);
        Array.Copy(_at, target._at, People);
        Array.Copy(_at, target._before, People);
        Array.Copy(_there, target._there, People);
        Array.Copy(_attention, target._attention, People);
        Array.Copy(_rest, target._rest, People);
        (target._count, target._next, target.Lunges) = (_count, _next, Lunges);
        (target.Settings, target.Eagerness) = (Settings, Eagerness);
    }

    /// <summary>A Cut along a–b severs the tongues it crosses.</summary>
    public int Sever(Vector2 a, Vector2 b)
    {
        int severed = 0;
        for (int k = 0; k < _tongues.Count; k++)
        {
            HarmfulTongue t = _tongues[k];
            if (t.Phase == TonguePhase.Withdrawing || !Cross(a, b, t.Root - t.Way, t.Root + t.Way * MathF.Max(t.Head, 3f))) continue;
            _tongues[k] = t with { Phase = TonguePhase.Withdrawing, Time = 0f };
            severed++;
        }
        return severed;
    }

    private static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        static float Side(Vector2 o, Vector2 p, Vector2 q) => (p.X - o.X) * (q.Y - o.Y) - (p.Y - o.Y) * (q.X - o.X);
        return Side(a, b, c) * Side(a, b, d) <= 0f && Side(c, d, a) * Side(c, d, b) <= 0f;
    }

    /// <summary>One step: whom it notices, how the tongues go on, and their pull. <paramref name="seconds"/>: of game.</summary>
    public void Apply(MiasmaSimulation simulation, float seconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        if (Eagerness <= 0f && _tongues.Count == 0) return;
        for (int p = 0; p < _count; p++) Notice(simulation, p, seconds);
        for (int k = _tongues.Count - 1; k >= 0; k--)
        {
            HarmfulTongue t = Advance(_tongues[k], seconds);
            if (t.Phase == TonguePhase.Withdrawing && t.Time >= Settings.Withdraw)
            {
                _tongues.RemoveAt(k);
                continue;
            }
            _tongues[k] = t;
            float wind = t.Phase == TonguePhase.Withdrawing ? -Settings.Wind : Settings.Wind * Room(simulation, t);
            if (t.Phase == TonguePhase.Warning) wind *= 0.4f;
            // Where the level's miasma lives slowly it has to be pulled harder to come as fast.
            wind *= Math.Clamp(FastClock * seconds / simulation.Settings.Dt, 1f, 2.5f);
            simulation.Draw(t.Root, t.Tip, Settings.HalfWidth, Settings.Gather, wind);
        }
    }

    private HarmfulTongue Advance(HarmfulTongue t, float seconds)
    {
        t = t with { Time = t.Time + seconds };
        bool there = _there[t.Prey];
        Vector2 to = _at[t.Prey] - t.Root;
        float away = to.Length();
        switch (t.Phase)
        {
            case TonguePhase.Warning:
                if (!there || away > Settings.Reach + 0.5f) return Back(t); // they have left: it gives up
                if (away > 0.5f) t = t with { Way = Turn(t.Way, to / away, 2.5f * seconds) };
                t = t with { Head = MathF.Min(Bulge, t.Head + Bulge * seconds / Settings.Warn) };
                if (t.Time < Settings.Warn) return t;
                Lunges++;
                return t with { Phase = TonguePhase.Lunging, Time = 0f };
            case TonguePhase.Lunging:
                // It hardly turns once it has set off: stepping aside is worth it.
                if (there && away > 0.5f) t = t with { Way = Turn(t.Way, to / away, 0.35f * seconds) };
                t = t with { Head = t.Head + Settings.Speed * seconds };
                return t.Head < Settings.Reach ? t : t with { Head = Settings.Reach, Phase = TonguePhase.Holding, Time = 0f };
            case TonguePhase.Holding:
                return t.Time < Settings.Hold ? t : Back(t);
            default:
                return t;
        }
    }

    private const float Bulge = 2.2f;

    // Miasma time per second of game in the levels it was tuned in (rate 0.35, pace 2).
    private const float FastClock = 0.7f;

    /// <summary>
    /// A tongue, not a wave: the thicker it already is where its prey stands (or would, had they stayed on its way), the
    /// less it is pulled, and past that it is held back. Not measured nearer the root, where there is always miasma.
    /// </summary>
    private float Room(MiasmaSimulation sim, in HarmfulTongue t)
    {
        float along = Math.Clamp(Vector2.Dot(_at[t.Prey] - t.Root, t.Way), Bulge, Settings.Reach);
        float most = MathF.Max(sim.DensityAt(t.Root + t.Way * along), sim.DensityAt(t.Root + t.Way * (along + 1f)));
        return Math.Clamp(1.3f - most / Settings.Thick, -0.6f, 1f);
    }

    private static HarmfulTongue Back(HarmfulTongue t) => t with { Phase = TonguePhase.Withdrawing, Time = 0f };

    private static Vector2 Turn(Vector2 way, Vector2 to, float most)
    {
        float angle = MathF.Atan2(way.X * to.Y - way.Y * to.X, Vector2.Dot(way, to));
        (float sin, float cos) = MathF.SinCos(Math.Clamp(angle, -most, most));
        return new Vector2(way.X * cos - way.Y * sin, way.X * sin + way.Y * cos);
    }

    private void Notice(MiasmaSimulation sim, int p, float seconds)
    {
        Vector2 at = _at[p];
        float speed = Vector2.Distance(at, _before[p]) / seconds;
        _before[p] = at;
        _rest[p] = MathF.Max(0f, _rest[p] - seconds);
        bool near = _there[p] && Eagerness > 0f && _rest[p] <= 0f && NearestEdge(sim, at, out _);
        if (!near)
        {
            _attention[p] = MathF.Max(0f, _attention[p] - seconds);
            return;
        }
        _attention[p] += seconds * Eagerness * (speed > 1f ? Settings.MovingShare : 1f);
        if (_attention[p] < Settings.Notice || _tongues.Count >= Settings.Most || !NearestEdge(sim, at, out Vector2 edge)) return;
        Vector2 way = Vector2.Normalize(at - edge);
        _attention[p] = 0f;
        _rest[p] = Settings.Rest + Settings.Warn;
        // From a little inside, where there is miasma to give.
        Vector2 root = edge - way * 1.5f;
        if (sim.DensityAt(root) < TongueSettings.Edge) root = edge;
        _tongues.Add(new HarmfulTongue(_next++, p, root, way, TonguePhase.Warning, 0f, 0.5f));
    }

    /// <summary>The nearest cell of thick miasma, with nothing determined between; false for who is already in it, or safe.</summary>
    private bool NearestEdge(MiasmaSimulation sim, Vector2 at, out Vector2 edge)
    {
        edge = default;
        MiasmaGrid grid = sim.Grid;
        var (cx, cz) = MiasmaGrid.CellOf(at);
        if (!grid.Contains(cx, cz)) return false;
        int here = grid.Index(cx, cz);
        if (sim.Density[here] > TongueSettings.Clear || grid.Determination[here] > Safe) return false;
        int r = (int)MathF.Ceiling(Settings.Near);
        float best = Settings.Near * Settings.Near;
        bool found = false;
        for (int z = Math.Max(0, cz - r); z <= Math.Min(grid.Size - 1, cz + r); z++)
        {
            for (int x = Math.Max(0, cx - r); x <= Math.Min(grid.Size - 1, cx + r); x++)
            {
                if (sim.Density[grid.Index(x, z)] < TongueSettings.Edge) continue;
                var cell = new Vector2(x + 0.5f, z + 0.5f);
                float d = Vector2.DistanceSquared(cell, at);
                if (d >= best || d < 0.01f || Blocked(grid, cell, at)) continue;
                (best, edge, found) = (d, cell, true);
            }
        }
        return found;
    }

    private const float Safe = 0.2f;

    private static bool Blocked(MiasmaGrid grid, Vector2 from, Vector2 to)
    {
        for (int k = 0; k <= 4; k++)
        {
            var (x, z) = MiasmaGrid.CellOf(Vector2.Lerp(from, to, k / 4f));
            if (!grid.Contains(x, z)) return true;
            int i = grid.Index(x, z);
            if (grid.Determination[i] > Safe || grid.MobilityEast[i] <= 0f) return true;
        }
        return false;
    }
}
