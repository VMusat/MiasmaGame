using System.Numerics;
using MiasmaGame.Simulation;

// What one tongue does to somebody who stays 2-3 m from a still edge, with the real rules, against a twin without tongues.
static class People
{
    public static void Measure()
    {
        foreach (var s in new[]
        {
            new TongueSettings(), new TongueSettings(Wind: 9f), new TongueSettings(Thick: 0.6f),
        })
        {
            Console.WriteLine($"wind {s.Wind} gather {s.Gather} half {s.HalfWidth} hold {s.Hold} back {s.Withdraw}");
            Measure(s);
        }
    }

    private static void Measure(TongueSettings how)
    {
        var lines = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(new[] { "forest", "lung", "river", "eye" }, id =>
        {
            MiasmaSettings settings = MiasmaSettings.Default with { Dt = 0.05f * 0.35f };
            LevelData level = id == "forest" ? LevelData.Forest(settings) : LevelData.FromJson(File.ReadAllText($"levels/{id}.json"));
            MiasmaSimulation sim = level.NewSimulation(settings);
            var harm = new List<float>(); var reach = new List<float>(); var peak = new List<float>(); var after = new List<float>();
            int tries = 0, reached = 0;
            for (int start = 0; start < 24; start++)
            {
                sim.Step(37);
                if (Still(sim, start) is not { } by) continue;
                tries++;
                MiasmaSimulation a = sim.Clone(), b = sim.Clone();
                var tongues = new TongueForces { Eagerness = 1f, Settings = how };
                Dissolution hurt = new(), idle = new();
                float warned = -1f, first = -1f, most = 0f, end = 0f;
                for (float t = 0; t < 12f; t += 0.05f)
                {
                    tongues.Mind(0, by, tongues.Lunges == 0 || tongues.Tongues.Count > 0);
                    tongues.Apply(a, 0.05f); a.Step(); b.Step();
                    float h = a.DensityAt(by), h0 = b.DensityAt(by);
                    hurt.Update(h, 0f, 0.05f); idle.Update(h0, 0f, 0.05f);
                    if (warned < 0 && tongues.Tongues.Count > 0) warned = t;
                    if (first < 0 && h > 0.25f && h0 < 0.1f) first = t;
                    if (h0 < 0.25f) most = MathF.Max(most, h);
                    end = h - h0;
                }
                if (idle.Value > 0.05f || tongues.Lunges == 0) { tries--; continue; } // the level itself came
                if (first >= 0) { reached++; reach.Add(first - warned); }
                harm.Add(hurt.Value); peak.Add(most); after.Add(end);
            }
            float Med(List<float> v) => v.Count == 0 ? float.NaN : v.Order().ElementAt(v.Count / 2);
            lines.Add($"{id,-7} {tries,2} still edges, reached {reached,2}  {Med(reach):0.0} s after the warning  peak {Med(peak):0.0} m  dissolved med {Med(harm) * 100:0}% max {(harm.Count == 0 ? 0 : harm.Max()) * 100:0}%  left at 12 s {Med(after):0.00} m");
        });
        foreach (string line in lines.Order()) Console.WriteLine(line);
    }

    // Somebody who hangs about 2 m from the edge, wherever it goes: how often it goes for them, and what they lose.
    // Walks at 3 m/s at most; reacts: true = leaves for 3 s when it warns.
    public static void Linger()
    {
        var lines = new System.Collections.Concurrent.ConcurrentBag<string>();
        var cases = from id in new[] { "lung", "river", "eye" } from eager in new[] { 0f, 1f, 2f } from reacts in new[] { false, true }
                    where eager > 0f || !reacts select (id, eager, reacts);
        Parallel.ForEach(cases, c =>
        {
            MiasmaSettings settings = MiasmaSettings.Default with { Dt = 0.05f * 0.35f };
            LevelData level = LevelData.FromJson(File.ReadAllText($"levels/{c.id}.json"));
            float near = 0f, inside = 0f, seconds = 0f; int lunges = 0, ends = 0; float worst = 0f;
            for (int seed = 0; seed < 6; seed++)
            {
                MiasmaSimulation sim = level.NewSimulation(settings);
                sim.Step(200 + seed * 170);
                var tongues = new TongueForces { Eagerness = c.eager };
                var body = new Dissolution();
                Vector2 at = ByAnEdge(sim, seed); float away = 0f;
                for (float t = 0; t < 60f; t += 0.05f)
                {
                    float here = sim.DensityAt(at);
                    Vector2 toEdge = default; float d = 99f;
                    for (int k = 0; k < 32; k++)
                    {
                        float a = k * MathF.Tau / 32f; var o = new Vector2(MathF.Cos(a), MathF.Sin(a));
                        for (float r = 0.5f; r < MathF.Min(d, 14f); r += 0.5f) if (sim.DensityAt(at + o * r) >= 0.6f) { d = r; toEdge = o; break; }
                    }
                    if (c.reacts && tongues.Tongues.Any(x => x.Phase == TonguePhase.Warning && x.Time > 0.5f)) away = 3f;
                    away -= 0.05f;
                    float speed = away > 0f || here > 0.25f ? -4.3f : d > 2.5f ? 3f : d < 1.6f ? -3f : 0f;
                    Vector2 next = at + toEdge * speed * 0.05f;
                    int n = sim.Grid.Size;
                    if (next.X > 3 && next.Y > 3 && next.X < n - 3 && next.Y < n - 3) { var (x, z) = MiasmaGrid.CellOf(next); int j = sim.Grid.Index(x, z); if (sim.Grid.MobilityEast[j] > 0.1f && sim.Grid.Determination[j] < 0.2f) at = next; }
                    tongues.Mind(0, at, true); tongues.Apply(sim, 0.05f); sim.Step();
                    body.Update(sim.DensityAt(at), 0f, 0.05f);
                    seconds += 0.05f; if (d < 3f && here < 0.25f) near += 0.05f; if (here > 0.25f) inside += 0.05f;
                    worst = MathF.Max(worst, body.Value);
                    if (body.Value >= 1f) { ends++; body = new Dissolution(); at = ByAnEdge(sim, seed + 31 * ends); }
                }
                lunges += tongues.Lunges;
            }
            lines.Add($"{c.id,-6} eager {c.eager} {(c.reacts ? "reacts" : "stays ")}  near {near / seconds * 100:0}%  inside {inside / seconds * 100:0}%  lunges/min {lunges / seconds * 60:0.0}  ended {ends} in {seconds / 60:0} min");
        });
        foreach (string line in lines.Order()) Console.WriteLine(line);
    }

    // Of the open places within 3 m of an edge, how many could be noticed, and what stops the others.
    public static void Why()
    {
        foreach (string id in new[] { "lung", "river", "eye" })
        {
            MiasmaSettings settings = MiasmaSettings.Default with { Dt = 0.05f * 0.35f };
            LevelData level = LevelData.FromJson(File.ReadAllText($"levels/{id}.json"));
            MiasmaSimulation sim = level.NewSimulation(settings);
            MiasmaGrid g = sim.Grid; int n = g.Size;
            int places = 0, determined = 0, blocked = 0, free = 0;
            float det = 0f;
            for (int s = 0; s < 30; s++)
            {
                sim.Step(60);
                for (int z = 4; z < n - 4; z += 2) for (int x = 4; x < n - 4; x += 2)
                {
                    int i = g.Index(x, z);
                    if (sim.Density[i] > 0.25f || g.MobilityEast[i] <= 0.1f) continue;
                    bool edge = false, open = false;
                    for (int dz = -3; dz <= 3; dz++) for (int dx = -3; dx <= 3; dx++)
                    {
                        if (dx * dx + dz * dz > 9 || sim.Density[g.Index(x + dx, z + dz)] < 0.6f) continue;
                        edge = true;
                        bool stop = false;
                        for (int k = 0; k <= 4; k++) { int j = g.Index(x + (int)MathF.Round(dx * k / 4f), z + (int)MathF.Round(dz * k / 4f)); stop |= g.Determination[j] > 0.2f || g.MobilityEast[j] <= 0f; }
                        open |= !stop;
                    }
                    if (!edge) continue;
                    places++; det += g.Determination[i];
                    if (g.Determination[i] > 0.2f) determined++; else if (!open) blocked++; else free++;
                }
            }
            var (ex, ez) = MiasmaGrid.CellOf(level.Entrance);
            Console.WriteLine($"{id,-6} places by an edge {places}: determined {determined}, blocked {blocked}, can be noticed {free}; mean determination {det / Math.Max(1, places):0.00}; entrance {g.Determination[g.Index(ex, ez)]:0.00} thick {sim.Density[g.Index(ex, ez)]:0.00}; background {g.Determination.Order().ElementAt(g.Count / 2):0.00}");
        }
    }

    // Open, not in a refuge, with an edge 2 to 3 m away.
    static Vector2 ByAnEdge(MiasmaSimulation sim, int seed)
    {
        var random = new Random(seed + 1); MiasmaGrid g = sim.Grid;
        for (int k = 0; k < 200000; k++)
        {
            var p = new Vector2(5 + random.NextSingle() * (g.Size - 10), 5 + random.NextSingle() * (g.Size - 10));
            var (x, z) = MiasmaGrid.CellOf(p); int i = g.Index(x, z);
            if (g.Determination[i] > 0.05f || g.MobilityEast[i] < 0.4f || sim.Density[i] > 0.1f) continue;
            for (int a = 0; a < 12; a++)
            {
                var o = new Vector2(MathF.Cos(a * 0.5236f), MathF.Sin(a * 0.5236f));
                if (sim.DensityAt(p + o * 2.5f) >= 0.6f && sim.DensityAt(p + o * 1.5f) < 0.6f) return p;
            }
        }
        throw new InvalidOperationException("no edge");
    }

    static Vector2? Still(MiasmaSimulation sim, int seed)
    {
        int n = sim.Grid.Size;
        for (int k = 0; k < 20000; k++)
        {
            uint h = (uint)(seed * 7919 + k) * 2654435761u >> 7;
            var p = new Vector2(4 + h % (uint)(n - 8) + 0.5f, 4 + h / 997 % (uint)(n - 8) + 0.5f);
            float a = k * 2.399f % MathF.Tau; var o = new Vector2(MathF.Cos(a), MathF.Sin(a));
            if (sim.DensityAt(p) < 0.7f || sim.DensityAt(p - o * 2f) < 0.8f || sim.VelocityAt(p).Length() > 1f) continue;
            bool clear = true;
            for (float d = 2f; d <= 6f && clear; d += 1f)
            {
                var (x, z) = MiasmaGrid.CellOf(p + o * d); int i = sim.Grid.Index(Math.Clamp(x, 0, n - 1), Math.Clamp(z, 0, n - 1));
                clear = sim.Grid.Contains(x, z) && sim.Density[i] < 0.1f && sim.Grid.Determination[i] < 0.1f && sim.Grid.MobilityEast[i] > 0.4f;
            }
            if (clear) return p + o * 2.4f;
        }
        return null;
    }
}
