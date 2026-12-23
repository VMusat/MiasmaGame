using System.Numerics;
using MiasmaGame.Simulation;

if (args.Length > 0 && args[0] == "why") { People.Why(); return; }
if (args.Length > 0 && args[0] == "linger") { People.Linger(); return; }
if (args.Length > 0 && args[0] == "people") { People.Measure(); return; }

// Reach of a tongue beyond the edge it starts from, how thick and wide it is, what it takes from the pocket and how it goes back.
float rate = args.Length > 0 ? float.Parse(args[0]) : 0.35f;
var lines = new System.Collections.Concurrent.ConcurrentBag<string>();
Parallel.ForEach(new[] { "lung", "river", "eye" }, id =>
{
    LevelData level = LevelData.FromJson(File.ReadAllText($"levels/{id}.json"));
    foreach (float speed in new[] { 6f, 12f, 20f })
    {
        var reached = new List<float>(); var thick = new List<float>(); var width = new List<float>(); var left = new List<float>(); var secs = new List<float>();
        double worst = 0;
        MiasmaSettings settings = MiasmaSettings.Default with { Dt = 0.05f * rate };
        MiasmaSimulation sim = level.NewSimulation(settings);
        int tries = 0;
        for (int start = 0; start < 24; start++)
        {
            sim.Step(40);
            if (Edge(sim, start) is not { } e) continue;
            tries++;
            MiasmaSimulation a = sim.Clone(), still = sim.Clone();
            double before = a.Mass() - a.NetChange;
            Vector2 root = e.At - e.Out * 1.5f;
            float best = 0, bestT = 0, tAt = 0;
            for (int s = 0; s < 80; s++) // 4 s of game
            {
                float head = MathF.Min(1.5f + 6f, 1.5f + 5.5f * s * 0.05f);
                a.Draw(root, root + e.Out * head, 1.2f, 4f, speed);
                a.Step(); still.Step();
                float far = 0, sum = 0; int n = 0;
                for (float d = 0.5f; d <= 8f; d += 0.5f)
                {
                    float h = a.DensityAt(e.At + e.Out * d) - still.DensityAt(e.At + e.Out * d);
                    if (h < 0.25f) break;
                    far = d; sum += h; n++;
                }
                if (far > best) { best = far; bestT = sum / n; tAt = (s + 1) * 0.05f; }
            }
            var normal = new Vector2(-e.Out.Y, e.Out.X); int cells = 0;
            for (float o = -5; o <= 5; o += 0.5f) if (a.DensityAt(e.At + e.Out * 3f + normal * o) - still.DensityAt(e.At + e.Out * 3f + normal * o) > 0.25f) cells++;
            if (start == 5 && speed == 12f) lines.Add(Map(id, a, still, e.At, e.Out));
            for (int s = 0; s < 60; s++)
            {
                if (s < 30) a.Draw(root, root + e.Out * 7.5f, 1.2f, 4f, -speed);
                a.Step(); still.Step();
            }
            float rest = 0; for (float d = 1f; d <= 6f; d += 0.5f) rest = MathF.Max(rest, a.DensityAt(e.At + e.Out * d) - still.DensityAt(e.At + e.Out * d));
            worst = Math.Max(worst, Math.Abs(a.Mass() - a.NetChange - before));
            reached.Add(best); thick.Add(bestT); width.Add(cells * 0.5f); left.Add(rest); secs.Add(tAt);
        }
        if (tries == 0) { lines.Add($"{id}: no edge"); continue; }
        float Med(List<float> v) => v.Order().ElementAt(v.Count / 2);
        lines.Add($"{id,-6} speed {speed,3}: {tries,2} tries  reach med {Med(reached):0.0} min {reached.Min():0.0} m  in {Med(secs):0.0} s  thick {Med(thick):0.00} m  wide {Med(width):0.0} m  left 3 s later {Med(left):0.00} m  mass error {worst:0.0000}");
    }
});
foreach (string line in lines.Order()) Console.WriteLine(line);

// Side view from above: rows go outwards from the edge, tenths of a metre, with | without the tongue.
static string Map(string id, MiasmaSimulation a, MiasmaSimulation b, Vector2 at, Vector2 o)
{
    var nrm = new Vector2(-o.Y, o.X); var text = new System.Text.StringBuilder($"{id} map\n");
    for (float d = -3; d <= 8; d++)
    {
        foreach (var sim in new[] { a, b }) { for (float w = -5; w <= 5; w++) text.Append($"{(int)(10 * sim.DensityAt(at + o * d + nrm * w)),3}"); text.Append("   |"); }
        text.Append('\n');
    }
    return text.ToString();
}

// An edge: miasma over 0.6 m whose neighbour 2 to 6 m outwards is clear and open.
static (Vector2 At, Vector2 Out)? Edge(MiasmaSimulation sim, int seed)
{
    int n = sim.Grid.Size;
    for (int k = 0; k < 4000; k++)
    {
        int h = (int)(((uint)(seed * 7919 + k) * 2654435761u) >> 8);
        var p = new Vector2(3 + h % (n - 6) + 0.5f, 3 + h / 997 % (n - 6) + 0.5f);
        float a = (k * 2.399f) % MathF.Tau; var o = new Vector2(MathF.Cos(a), MathF.Sin(a));
        if (sim.DensityAt(p) < 0.5f || sim.DensityAt(p - o * 2f) < 0.7f) continue;
        bool clear = true;
        for (float d = 1f; d <= 7f && clear; d += 1f)
        {
            Vector2 q = p + o * d; var (x, z) = MiasmaGrid.CellOf(q);
            if (!sim.Grid.Contains(x, z) || sim.DensityAt(q) > 0.15f) { clear = false; break; }
            int i = sim.Grid.Index(x, z);
            if (sim.Grid.Determination[i] > 0.1f || sim.Grid.MobilityEast[i] < 0.2f || MathF.Abs(sim.Grid.Ground[i] - sim.Grid.Ground[sim.Grid.Index((int)p.X, (int)p.Y)]) > 1f) clear = false;
        }
        if (clear) return (p, o);
    }
    return null;
}
