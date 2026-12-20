using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using MiasmaGame.World;
using MiasmaModels;

// Usage: dotnet run -c Release -- [scenarios|stability|determinism|bench|all]
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string what = args.Length > 0 ? args[0] : "all";
string root = FindRoot();
var world = WorldGenerator.Generate(new WorldLayout());
var grid128 = Grid.FromWorld(world, 128);
var log = new StringBuilder();
void Log(string s) { Console.WriteLine(s); log.AppendLine(s); }

Log($"CPU: {Cpu()} | logical cores: {Environment.ProcessorCount} | .NET {Environment.Version} | {(Debugger.IsAttached ? "debugger" : "no debugger")}");
#if DEBUG
Log("WARNING: Debug build. Use -c Release for timings.");
#endif

var p0 = new Params();
// Darcy needs a weaker pressure term to be stable at 20 Hz (see the stability table: Pressure = 1 oscillates).
const float DarcyPressure = 0.3f;
Func<Grid, Params, Model>[] makers =
[
    (g, p) => new PipesModel(g, p),
    (g, p) => new DarcyModel(g, p with { Pressure = DarcyPressure }),
    (g, p) => new AutomatonModel(g, p),
];

if (what is "scenarios" or "all") Scenarios();
if (what is "stability" or "all") Stability();
if (what is "determinism" or "all") Determinism();
if (what is "bench" or "all") Bench();
File.WriteAllText(Path.Combine(root, $"results-{what}.txt"), log.ToString());
return;

// =====================================================================================================================

void Scenarios()
{
    Log("\n== Scenarios (128 x 128, real terrain, dt = 0.05 s) ==");
    var hDump = new StringBuilder();
    foreach (var make in makers)
    {
        // 1. Settle: 0.5 m of mist everywhere, 60 s. Pools in the hollow, leaves the clearing and the hill.
        {
            var m = make(grid128, p0);
            Array.Fill(m.Density, 0.5f);
            double m0 = m.Mass();
            var frames = new[] { 0, 5, 15, 30, 60 };
            RunFrames(m, "settle", frames, null);
            Log($"[{m.Name}] settle: mass error {Rel(m.Mass(), m0):E2}, min {m.MinDensity():G3}, max {m.MaxDensity():F2} m, " +
                $"clearing mean {Mean(m, (x, z) => grid128.D[z * 128 + x] > 0.99f):F3} m, " +
                $"hollow mean {Mean(m, (x, z) => Vector2.Distance(new(x + .5f, z + .5f), world.Layout.HollowCenter) < 8f):F2} m, " +
                $"hill top mean {Mean(m, (x, z) => Vector2.Distance(new(x + .5f, z + .5f), world.Layout.HillCenter) < 5f):F3} m");
        }
        // 2. Release on the hill's east flank: flows down to the hollow.
        {
            var m = make(grid128, p0);
            Blob(m, new Vector2(70f, 98f), 2.5f, 5f);
            double m0 = m.Mass();
            var frames = new[] { 0, 5, 10, 20, 40 };
            var sb = new StringBuilder();
            RunFrames(m, "release", [0, 10, 30, 60, 120], t => sb.Append($" t={t}s:{100 * MassIn(m, world.Layout.HollowCenter, world.Layout.HollowRadius) / m0:F0}%"));
            Log($"[{m.Name}] release: share of mass in the hollow{sb}; mass error {Rel(m.Mass(), m0):E2}");
        }
        // 3. Porosity on flat ground (control): same blob in the open course and in deep forest.
        {
            var flat = Grid.FromWorld(world, 128, flatTerrain: true);
            var m = make(flat, p0);
            Vector2 open = new(40f, 24f), forest = new(98f, 58f);
            Blob(m, open, 1.5f, 3f); Blob(m, forest, 1.5f, 3f);
            var sb = new StringBuilder();
            RunFrames(m, "porosity", [0, 5, 10, 20], t => sb.Append($" t={t}s: open {Spread(m, open, 14f):F1} m / forest {Spread(m, forest, 14f):F1} m;"));
            Log($"[{m.Name}] porosity (RMS radius on flat ground):{sb}");
        }
        // 4. Growth in deep forest (the only rule that creates mass), plus a blob at the clearing's edge that must not grow.
        {
            var p = p0 with { GrowthRate = 0.02f };
            var m = make(grid128, p);
            Blob(m, new Vector2(98f, 58f), 1f, 3f);
            Blob(m, new Vector2(28f, 78f), 1f, 3f);
            double m0 = m.Mass();
            var sb = new StringBuilder();
            RunFrames(m, "growth", [0, 30, 60, 120], t => sb.Append($" t={t}s: {m.Mass() / m0:F2}x (grown {m.Grown:F0} m3, transport error {Rel(m.Mass() - m.Grown, m0):E1});"));
            Log($"[{m.Name}] growth:{sb}");
        }
        // 5. Abilities on a settled layer over the open course: Cut (left), Whirl (middle), Spin (right), held 1.5 s.
        {
            var m = make(grid128, p0);
            Array.Fill(m.Density, 1f);
            for (int s = 0; s < 400; s++) m.Step(); // settle 20 s
            double m0 = m.Mass();
            Vector2 a = new(22f, 24f), b = new(46f, 24f), whirl = new(64f, 24f), spin = new(90f, 24f);
            float before = LineMean(m, a, b);
            var sb = new StringBuilder();
            RunFrames(m, "abilities", [0, 1, 2, 4, 8, 15], t => sb.Append($" t={t}s: cut line {LineMean(m, a, b) / before:P0}, whirl centre {m.Density[24 * 128 + 64]:F2} m, spin centre {m.Density[24 * 128 + 90]:F2} m;"),
                step =>
                {
                    if (step >= 30) return;
                    m.Cut(a, b, 3f, 6f);
                    m.Whirl(whirl, 7f, 5f);
                    m.Spin(spin, 7f, 6f);
                });
            Log($"[{m.Name}] abilities (layer {before:F2} m):{sb} mass error {Rel(m.Mass(), m0):E2}, min {m.MinDensity():G3}");
        }
        // 6. Walking through a settled layer on the open course: the player pushes it aside, it closes behind.
        {
            var m = make(grid128, p0);
            Array.Fill(m.Density, 1f);
            for (int s = 0; s < 400; s++) m.Step();
            double m0 = m.Mass();
            Vector2 start = new(12f, 30f), dir = new(1f, 0f);
            const float walk = 1.4f; // m/s
            var sb = new StringBuilder();
            RunFrames(m, "walk", [0, 10, 20, 30, 45, 60], t =>
            {
                var at = start + dir * MathF.Min(walk * t, 88f);
                sb.Append($" t={t}s: within 1 m of the player {Mean(m, (x, z) => Vector2.Distance(new(x + .5f, z + .5f), at) < 1.2f):F2} m;");
            }, step =>
            {
                var at = start + dir * (walk * step * m.P.Dt);
                if (at.X < 100f) m.Push(at, dir, 2.5f, 4f);
            });
            Log($"[{m.Name}] walk:{sb} mass error {Rel(m.Mass(), m0):E2}");
        }
    }
}

void RunFrames(Model m, string scenario, int[] seconds, Action<int>? onFrame, Action<long>? beforeStep = null)
{
    int stepsPerSecond = (int)MathF.Round(1f / m.P.Dt);
    long step = 0;
    foreach (int t in seconds)
    {
        while (step < t * stepsPerSecond) { beforeStep?.Invoke(step); m.Step(); step++; }
        Image.Write(Path.Combine(root, "images", "raw", scenario, $"{m.Name}_{t:D3}.ppm"), m, world.Layout);
        onFrame?.Invoke(t);
    }
}

void Stability()
{
    Log("\n== Stability: settle 1.5 m of mist for 60 s (thick, worst case) at several time steps ==");
    Log("model | dt (s) | min | max (m) | mass rel. error | roughness (m) | jitter (m/step, last 2 s) | verdict");
    Func<Grid, Params, Model> darcyFull = (g, p) => new DarcyModel(g, p with { Pressure = 1f });
    foreach (var make in makers.Append(darcyFull))
    {
        foreach (float dt in new[] { 0.0125f, 0.025f, 0.05f, 0.1f, 0.2f })
        {
            var p = p0 with { Dt = dt };
            var m = make(grid128, p);
            Array.Fill(m.Density, 1.5f);
            double m0 = m.Mass();
            int steps = (int)MathF.Round(60f / dt), last = (int)MathF.Round(2f / dt);
            var prev = new float[m.Density.Length];
            double jitter = 0;
            for (int s = 0; s < steps; s++)
            {
                if (s >= steps - last) Array.Copy(m.Density, prev, prev.Length);
                m.Step();
                if (s >= steps - last) for (int i = 0; i < prev.Length; i++) jitter += MathF.Abs(m.Density[i] - prev[i]);
            }
            jitter /= last * (double)prev.Length;
            float min = m.MinDensity(), max = m.MaxDensity();
            double rough = Roughness(m);
            bool blown = float.IsNaN(max) || max > 50f;
            string verdict = blown ? "BLOW-UP" : min < -1e-6f ? "NEGATIVE" : rough > 0.05 || jitter > 1e-3 ? "OSCILLATES" : "ok";
            Log($"{m.Name}{(m.P.Pressure < 1f ? $" (pressure {m.P.Pressure})" : "")} | {dt} | {min:G3} | {max:F2} | {Rel(m.Mass(), m0):E1} | {rough:F4} | {jitter:E1} | {verdict}");
        }
    }
    // The fastest the miasma gets in the settle scenario (for the CFL number).
    foreach (var make in makers.Take(2))
    {
        var m = make(grid128, p0);
        Array.Fill(m.Density, 0.5f);
        float vmax = 0f;
        for (int s = 0; s < 400; s++) { m.Step(); vmax = MathF.Max(vmax, MaxSpeed((FluxModel)m)); }
        Log($"{m.Name}: max speed in the first 20 s of 'settle' {vmax:F2} m/s -> CFL at dt 0.05 = {vmax * 0.05f:F2}");
    }
}

void Determinism()
{
    Log("\n== Determinism: abilities scenario (settle 20 s + Cut/Whirl/Spin), 600 steps ==");
    foreach (var make in makers)
    {
        ulong Run(bool parallel)
        {
            var m = make(grid128, p0 with { Parallel = parallel, GrowthRate = 0.05f });
            Array.Fill(m.Density, 1f);
            for (int s = 0; s < 600; s++)
            {
                if (s is >= 400 and < 430) { m.Cut(new(22f, 24f), new(46f, 24f), 3f, 6f); m.Whirl(new(64f, 24f), 7f, 5f); m.Spin(new(90f, 24f), 7f, 6f); }
                m.Step();
            }
            return m.Hash();
        }
        ulong a = Run(false), b = Run(false);
        string mt = make(grid128, p0) is FluxModel ? (Run(true) == a && Run(true) == a ? "parallel = same bits" : "PARALLEL DIFFERS") : "parallel n/a";
        Log($"{make(grid128, p0).Name}: run1 {a:X16} run2 {b:X16} -> {(a == b ? "bit-identical" : "DIFFERENT")}; {mt}");

        // Read: a clone fast-forwarded 10 s must match the original simulated for the same 10 s.
        var orig = make(grid128, p0);
        Array.Fill(orig.Density, 1f);
        for (int s = 0; s < 100; s++) orig.Step();
        orig.Cut(new(22f, 24f), new(46f, 24f), 3f, 6f);
        var clone = orig.CreateEmpty(); clone.P = orig.P;
        orig.CopyTo(clone);
        for (int s = 0; s < 200; s++) clone.Step();
        for (int s = 0; s < 200; s++) orig.Step();
        Log($"  read: clone + 10 s {(clone.Hash() == orig.Hash() ? "matches the real future bit for bit" : "DIFFERS from the real future")}");

        // Long-run conservation: one hour of simulated time (72 000 steps), no growth, forces every 5 s.
        var lr = make(grid128, p0);
        Array.Fill(lr.Density, 0.8f);
        double m0 = lr.Mass();
        for (int s = 0; s < 72000; s++)
        {
            if (s % 100 < 20) lr.Cut(new(22f, 24f + (s / 100) % 10), new(46f, 24f), 3f, 6f);
            if (s % 100 is >= 50 and < 70) lr.Whirl(new(64f + (s / 100) % 20, 70f), 7f, 5f);
            lr.Step();
        }
        Log($"  1 h simulated: mass {m0:F3} -> {lr.Mass():F3} m3, relative drift {Rel(lr.Mass(), m0):E2}, min {lr.MinDensity():G3}, max {lr.MaxDensity():F2}");
    }
}

void Bench()
{
    Log("\n== Cost per step (Release), mist settled 5 s first; allocations measured over the timed steps ==");
    Log("model | grid | threads | ms/step | steps/s | alloc bytes/step | clone ms | clone + 10 s fast-forward ms");
    foreach (int n in new[] { 128, 256, 512 })
    {
        var g = n == 128 ? grid128 : Grid.FromWorld(world, n);
        foreach (var make in makers)
        {
            foreach (bool parallel in new[] { false, true })
            {
                var m = make(g, p0 with { Parallel = parallel });
                if (parallel && m is not FluxModel) continue;
                Array.Fill(m.Density, 0.5f);
                for (int s = 0; s < 100; s++) m.Step(); // warm-up (JIT tiers) and some motion
                int steps = n switch { 128 => 2000, 256 => 500, _ => 150 };
                long a0 = GC.GetAllocatedBytesForCurrentThread(), t0 = GC.GetTotalAllocatedBytes(true);
                var sw = Stopwatch.StartNew();
                for (int s = 0; s < steps; s++) m.Step();
                sw.Stop();
                long allocThread = GC.GetAllocatedBytesForCurrentThread() - a0, allocTotal = GC.GetTotalAllocatedBytes(true) - t0;
                double ms = sw.Elapsed.TotalMilliseconds / steps;

                // Read: clone into a preallocated copy, then simulate 10 s (200 steps) ahead.
                var clone = m.CreateEmpty();
                clone.P = m.P;
                m.CopyTo(clone); clone.Step(); // warm-up
                sw.Restart();
                const int reps = 20;
                for (int r = 0; r < reps; r++) m.CopyTo(clone);
                double cloneMs = sw.Elapsed.TotalMilliseconds / reps;
                int ff = (int)MathF.Round(10f / m.P.Dt);
                sw.Restart();
                m.CopyTo(clone);
                for (int s = 0; s < ff; s++) clone.Step();
                double ffMs = sw.Elapsed.TotalMilliseconds;
                long alloc = parallel ? allocTotal : allocThread;
                Log($"{m.Name} | {n} | {(parallel ? Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture) : "1")} | {ms:F3} | {1000 / ms:F0} | {alloc / (double)steps:F0} | {cloneMs:F3} | {ffMs:F1}");
            }
        }
    }
}

// =====================================================================================================================

static void Blob(Model m, Vector2 c, float peak, float sigma)
{
    int n = m.N;
    for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            float d2 = Vector2.DistanceSquared(new Vector2(x + 0.5f, z + 0.5f), c);
            m.Density[z * n + x] += peak * MathF.Exp(-d2 / (2f * sigma * sigma));
        }
}

static double Rel(double a, double b) => (a - b) / b;

static double Mean(Model m, Func<int, int, bool> where)
{
    double s = 0; int c = 0;
    for (int z = 0; z < m.N; z++) for (int x = 0; x < m.N; x++) if (where(x, z)) { s += m.Density[z * m.N + x]; c++; }
    return c > 0 ? s / c : 0;
}

static double MassIn(Model m, Vector2 c, float r)
{
    double s = 0;
    for (int z = 0; z < m.N; z++) for (int x = 0; x < m.N; x++)
        if (Vector2.Distance(new Vector2(x + .5f, z + .5f), c) < r) s += m.Density[z * m.N + x];
    return s;
}

static double Spread(Model m, Vector2 c, float window)
{
    double s = 0, w = 0;
    for (int z = 0; z < m.N; z++) for (int x = 0; x < m.N; x++)
    {
        float d2 = Vector2.DistanceSquared(new Vector2(x + .5f, z + .5f), c);
        if (d2 > window * window * 4) continue;
        s += m.Density[z * m.N + x] * d2; w += m.Density[z * m.N + x];
    }
    return Math.Sqrt(s / w);
}

static float LineMean(Model m, Vector2 a, Vector2 b)
{
    float s = 0; int c = 0;
    for (float t = 0.1f; t <= 0.9f; t += 0.05f) { var p = a + (b - a) * t; s += m.Density[(int)p.Y * m.N + (int)p.X]; c++; }
    return s / c;
}

/// <summary>Mean |h − average of the 4 neighbours| over wet interior cells: checkerboard / ripples.</summary>
static double Roughness(Model m)
{
    int n = m.N; double s = 0; int c = 0;
    var h = m.Density;
    for (int z = 1; z < n - 1; z++) for (int x = 1; x < n - 1; x++)
    {
        int i = z * n + x;
        if (h[i] < 0.05f) continue;
        s += MathF.Abs(h[i] - 0.25f * (h[i - 1] + h[i + 1] + h[i - n] + h[i + n])); c++;
    }
    return c > 0 ? s / c : 0;
}

static float MaxSpeed(FluxModel m)
{
    // |Q| / upwind thickness on east edges, wet cells only.
    var qe = (float[])typeof(FluxModel).GetProperty("QE", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(m)!;
    float v = 0f;
    for (int i = 0; i < qe.Length - 1; i++)
    {
        float h = 0.5f * (m.Density[i] + m.Density[i + 1]); // mean thickness on the edge
        if (h > 0.05f) v = MathF.Max(v, MathF.Abs(qe[i]) / h);
    }
    return v;
}

static string FindRoot()
{
    var d = new DirectoryInfo(AppContext.BaseDirectory);
    while (d != null && !File.Exists(Path.Combine(d.FullName, "MiasmaModels.csproj"))) d = d.Parent;
    return d?.FullName ?? Directory.GetCurrentDirectory();
}

static string Cpu()
{
    try
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "unknown";
    }
    catch (Exception) { return "unknown"; }
}
