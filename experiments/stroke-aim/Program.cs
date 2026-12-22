using System.Globalization;
using System.Numerics;
using MiasmaGame.Simulation;
using MiasmaGame.World;

// A player just outside the miasma aims at the middle of the wall they see, as the game's camera shows it, and draws a
// vertical or a horizontal stroke. Where does each way of aiming put the Cut, and does it open the ground ahead?
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["walls"]) { StrokeAim.Walls.Run(); return; }
const float Range = 25f, Fov = 70f;
WorldData world = WorldGenerator.Generate(new WorldLayout());
MiasmaSettings settings = MiasmaSettings.Default with { Dt = 0.05f * 0.35f };
var grid = MiasmaGrid.FromWorld(world, settings);
var map = new WalkabilityMap(world);
var warm = new MiasmaSimulation(grid, settings);
var zones = MiasmaZone.ForPrototype(world, grid);
warm.Reset(zones);
warm.WindNodes = MiasmaZone.WindForPrototype(zones);
var high = new AmbientLayer(grid);
high.Reset(warm);

var cases = new List<Case>();
for (int moment = 0; moment < 4; moment++)
{
    for (int k = 0; k < 300; k++) { warm.Step(); if (k % 2 == 0) high.Update(warm); }
    var state = warm.Clone();
    float[] top = (float[])high.Top.Clone();
    for (int z = 8; z < 120; z += 5)
        for (int x = 8; x < 120; x += 5)
        {
            var p = new Vector2(x + 0.5f, z + 0.5f);
            if (!map.IsWalkable(x, z) || state.DensityAt(p) > 0.08f) continue;
            for (int a = 0; a < 16; a++)
            {
                var d = new Vector2(MathF.Cos(a * MathF.Tau / 16), MathF.Sin(a * MathF.Tau / 16));
                float front = Front(state, p, d);
                if (front is < 3f or > 14f) continue;
                // A wall worth cutting: at least 4 m of it, a metre thick at the most.
                float most = 0f; int deep = 0;
                for (float s = front; s < front + 6f; s += 0.5f) { float t = state.DensityAt(p + d * s); most = MathF.Max(most, t); if (t > 0.3f) deep++; }
                if (most < 0.8f || deep < 8) continue;
                cases.Add(new Case(state, top, p, d, front, most));
            }
        }
}
var random = new Random(7);
cases = cases.OrderBy(_ => random.Next()).Take(240).ToList();
Console.WriteLine($"cases {cases.Count}; wall {cases.Average(c => c.Front):0.0} m away, base at most {cases.Average(c => c.Most):0.00} m thick (max {cases.Max(c => c.Most):0.00}), haze top {cases.Average(c => HazeOver(c)):0.0} m over the ground");
Console.WriteLine($"rays through the middle of the wall that never touch the base layer: {100.0 * cases.Count(c => !Touch(c, Ray(c, 0f, Middle(c)), Aim.Base, out _)) / cases.Count:0} %");
Console.WriteLine("ahead = share of a 2 m wide path from the wall's front to 6 m in that is walkable-clear (<0.15 m); at 1, 2, 4, 8 s");
Report("no cut", null, false);
foreach (bool vertical in new[] { true, false })
    foreach (Aim aim in new[] { Aim.Ground, Aim.Base, Aim.Seen })
        Report($"{(vertical ? "vertical  " : "horizontal")} {aim}", aim, vertical);
Console.WriteLine("Seen + two readings, sweep of the cut:");
foreach (float half in new[] { 2.5f, 3.5f, 4.5f })
    foreach (float speed in new[] { 9f, 14f })
        foreach (float seconds in new[] { 2f, 4f })
            Report($"vertical Seen half {half} speed {speed} s {seconds}", Aim.Seen, true, half, speed, seconds);

void Report(string name, Aim? aim, bool vertical, float half = 3.5f, float speed = 9f, float seconds = 2f)
{
    float[] at = [1f, 2f, 4f, 8f];
    var clear = new double[cases.Count, at.Length];
    var worst = new double[cases.Count];
    int none = 0;
    Parallel.For(0, cases.Count, i =>
    {
        Case c = cases[i];
        var sim = c.Sim.Clone();
        sim.WindNodes = c.Sim.WindNodes;
        bool cut = false; Vector2 a = default, b = default;
        if (aim is { } how) cut = Place(c, how, vertical, out a, out b);
        if (aim is not null && !cut) Interlocked.Increment(ref none);
        int next = 0;
        for (int k = 0; k < 160; k++)
        {
            float t = k * 0.05f;
            if (cut && t < seconds) sim.Cut(a, b, half, speed * (1f + 2f * MathF.Exp(-t / 0.25f)), 0.8f, 1);
            sim.Step();
            if (next < at.Length && t + 0.051f >= at[next]) clear[i, next++] = Clear(sim, c);
        }
    });
    var means = Enumerable.Range(0, at.Length).Select(j => Enumerable.Range(0, cases.Count).Average(i => clear[i, j]));
    int good = Enumerable.Range(0, cases.Count).Count(i => clear[i, 1] >= 0.8);
    Console.WriteLine($"{name,-42} ahead {string.Join(" ", means.Select(m => $"{100 * m,4:0}%"))} | opens the way (≥80 % at 2 s) {100.0 * good / cases.Count,4:0} % | no target {none}");
}

// Where the Cut goes for a stroke across the middle of the wall.
bool Place(Case c, Aim aim, bool vertical, out Vector2 a, out Vector2 b)
{
    a = b = default;
    float middle = Middle(c);
    var hits = new List<Vector2>();
    for (int k = 0; k <= 12; k++)
    {
        float s = k / 12f - 0.5f;
        Ray ray = vertical ? Ray(c, 0f, middle + s * 0.5f) : Ray(c, s * 0.7f, middle);
        if (Touch(c, ray, aim, out Vector2 hit)) hits.Add(hit);
    }
    if (hits.Count < 2 && !(vertical && hits.Count > 0 && aim != Aim.Ground)) return false;
    if (aim == Aim.Ground || !vertical)
    {
        a = hits[0]; b = hits[^1];
        if (Vector2.Distance(a, b) < 1f) return false;
        if (Vector2.Distance(a, b) > 18f) b = a + Vector2.Normalize(b - a) * 18f;
        return true;
    }
    Vector2 near = hits.MinBy(h => Vector2.Distance(h, c.At));
    a = near - c.Dir; b = a + c.Dir * 14f;
    return true;
}

// Screen offsets in tangents: x to the right, y up, of a camera looking level along the case's direction.
Ray Ray(Case c, float x, float y)
{
    var right = new Vector2(-c.Dir.Y, c.Dir.X);
    Vector2 eye = c.At - c.Dir * 4f + right * 0.6f;
    float feet = Ground(c.At);
    Vector2 flat = c.Dir + right * x;
    return new Ray(new Vector3(eye.X, feet + 1.75f, eye.Y), Vector3.Normalize(new Vector3(flat.X, y, flat.Y)));
}

// Height on screen (tangent) of the middle of what is seen of the wall: from its foot to the haze's top, within the screen.
float Middle(Case c)
{
    float eye = Ground(c.At) + 1.75f, d = c.Front + 4f, screen = MathF.Tan(Fov * MathF.PI / 360f);
    Vector2 foot = c.At + c.Dir * (c.Front + 1.5f);
    float low = MathF.Max(-screen, (Ground(foot) - eye) / d), up = MathF.Min(screen, (Sample(c.Top, foot) - eye) / d);
    return (low + up) * 0.5f;
}

bool Touch(Case c, Ray ray, Aim aim, out Vector2 hit)
{
    hit = default;
    float depth = 0f;
    const float step = 0.25f;
    for (float s = 0f; s < 60f; s += step)
    {
        Vector3 p = ray.From + ray.Dir * s;
        var flat = new Vector2(p.X, p.Z);
        if (Vector2.Distance(flat, c.At) > Range) break;
        if (flat.X < 1 || flat.Y < 1 || flat.X > 126 || flat.Y > 126) break;
        float ground = Ground(flat), t = Sample(c.Sim.Density, flat), topAt = ground + t, haze = Sample(c.Top, flat);
        if (p.Y <= ground) { hit = flat; return true; }
        if (aim == Aim.Ground) continue;
        if (t > 0.05f && p.Y < topAt) { if (aim == Aim.Base) { hit = flat; return true; } depth += 1.6f * step * Math.Clamp(t / 1.5f, 0.35f, 1f); }
        else if (haze - topAt > 0.5f && p.Y < topAt + (haze - topAt) * 0.8f) depth += 0.17f * step;
        if (aim == Aim.Seen && depth > 0.7f) { hit = flat; return true; }
    }
    if (aim != Aim.Ground) return false;
    hit = c.At + Vector2.Normalize(new Vector2(ray.Dir.X, ray.Dir.Z)) * Range; // as the game does now
    return true;
}

double Clear(MiasmaSimulation sim, Case c)
{
    var right = new Vector2(-c.Dir.Y, c.Dir.X);
    int n = 0, ok = 0;
    for (float s = c.Front; s <= c.Front + 6f; s += 0.5f)
        for (float r = -1f; r <= 1f; r += 0.5f) { n++; if (sim.DensityAt(c.At + c.Dir * s + right * r) < 0.15f) ok++; }
    return (double)ok / n;
}

float HazeOver(Case c) { Vector2 p = c.At + c.Dir * (c.Front + 3f); return Sample(c.Top, p) - Ground(p); }
float Ground(Vector2 p) => Sample(grid.Ground, p);
float Sample(float[] v, Vector2 p)
{
    float x = Math.Clamp(p.X - 0.5f, 0, grid.Size - 1.001f), z = Math.Clamp(p.Y - 0.5f, 0, grid.Size - 1.001f);
    int ix = (int)x, iz = (int)z; float fx = x - ix, fz = z - iz; int i = grid.Index(ix, iz), n = grid.Index(0, 1);
    return (v[i] * (1 - fx) + v[i + 1] * fx) * (1 - fz) + (v[i + n] * (1 - fx) + v[i + n + 1] * fx) * fz;
}
static float Front(MiasmaSimulation sim, Vector2 p, Vector2 d)
{
    for (float s = 0.5f; s < 15f; s += 0.5f)
    {
        Vector2 q = p + d * s;
        if (q.X < 4 || q.Y < 4 || q.X > 124 || q.Y > 124) return 99f;
        if (sim.DensityAt(q) > 0.3f) return s;
    }
    return 99f;
}

enum Aim { Ground, Base, Seen }
readonly record struct Ray(Vector3 From, Vector3 Dir);
sealed record Case(MiasmaSimulation Sim, float[] Top, Vector2 At, Vector2 Dir, float Front, float Most);
