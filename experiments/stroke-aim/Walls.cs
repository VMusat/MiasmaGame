using System.Numerics;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace StrokeAim;

/// <summary>Do tall walls (3–4 m) stand, and how long does a Cut through one stay open? (step 0 of Milestone 4)</summary>
internal static class Walls
{
    private const float Dt = 0.05f; // game time per step
    private static WorldData _world = null!;
    private static readonly MiasmaSettings Settings = MiasmaSettings.Default with { Dt = Dt * 0.35f };

    private sealed record Wall(MiasmaSimulation Sim, Vector2 At, Vector2 Along, Vector2 Across);

    public static void Run()
    {
        _world = WorldGenerator.Generate(new WorldLayout());
        Console.WriteLine("1. Does it stand? thickness on the wall's line (mean) after 0, 10, 30, 60, 180 s of game; width over 1 m thick");
        foreach (bool hollow in new[] { false, true })
            foreach (float tall in new[] { 3.5f, 4.5f })
            {
                Wall[] walls = Build(tall, hollow ? tall : 0f, 0.02f);
                Console.Write($"   {(hollow ? "pulled (determination < 0)" : "only more miasma          ")} {tall} m:");
                float before = 0f;
                foreach (float at in new[] { 0f, 10f, 30f, 60f, 180f })
                {
                    float time = at - before;
                    Parallel.ForEach(walls, w => { for (int k = 0; k < time / Dt; k++) w.Sim.Step(); });
                    before = at;
                    Console.Write($"  {walls.Average(w => Height(w)):0.0} m ({walls.Average(w => Width(w)):0} m wide)");
                }
                Console.WriteLine();
            }
        Console.WriteLine("2. A Cut held open for H seconds: seconds the way across stays open (worst third), and when it opens");
        foreach (float tall in new[] { 2.5f, 3.5f, 4.5f })
        {
            Wall[] walls = Build(tall, tall, 0.02f);
            Parallel.ForEach(walls, w => { for (int k = 0; k < 30f / Dt; k++) w.Sim.Step(); });
            foreach (float speed in new[] { 9f, 14f, 20f })
                foreach (float hold in new[] { 2f, 7f })
                {
                    var r = walls.AsParallel().AsOrdered().Select(w => Cut(w, 3.5f, speed, hold)).ToArray();
                    float[] open = r.Select(x => x.Open).Order().ToArray();
                    Console.WriteLine($"   wall {walls.Average(w => Height(w)):0.0} m, speed {speed,2}, hold {hold}: open {open.Average():0.0} s (worst third {open.Take(open.Length / 3).Average():0.0}), from {r.Average(x => x.From):0.0} s, never {open.Count(o => o == 0)}/{open.Length}, mass error {r.Max(x => x.Error):0.000} %");
                }
        }
    }

    private static Wall[] Build(float tall, float pull, float refill)
    {
        var walls = new List<Wall>();
        var random = new Random(3);
        while (walls.Count < 18)
        {
            var at = new Vector2(20f + 88f * random.NextSingle(), 20f + 88f * random.NextSingle());
            float angle = random.NextSingle() * MathF.PI;
            var along = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var across = new Vector2(-along.Y, along.X);
            float a = _world.Terrain.SampleHeight(at.X + across.X * 8, at.Y + across.Y * 8), b = _world.Terrain.SampleHeight(at.X - across.X * 8, at.Y - across.Y * 8);
            if (MathF.Abs(a - b) > 2f || Vector2.Distance(at, _world.Layout.ClearingCenter) < 26f) continue;
            var grid = MiasmaGrid.FromWorld(_world, Settings);
            var sim = new MiasmaSimulation(grid, Settings);
            for (int z = 0; z < grid.Size; z++)
                for (int x = 0; x < grid.Size; x++)
                {
                    float d = Distance(new Vector2(x + 0.5f, z + 0.5f), at - along * 9f, at + along * 9f);
                    float share = 1f - Smooth((d - 1.5f) / 2.5f);
                    if (share <= 0f) continue;
                    int i = grid.Index(x, z);
                    sim.Density[i] = tall * share;
                    grid.Determination[i] -= pull * share / Settings.DeterminationHeight;
                }
            walls.Add(new Wall(sim, at, along, across));
        }
        return [.. walls];
    }

    private static (float Open, float From, double Error) Cut(Wall w, float half, float speed, float hold)
    {
        var sim = w.Sim.Clone();
        double mass = sim.Mass() + sim.Dissipated;
        float open = 0f, first = -1f;
        for (int k = 0; k < 25f / Dt; k++)
        {
            float t = k * Dt;
            if (t < hold) sim.Cut(w.At - w.Across * 7f, w.At + w.Across * 7f, half, speed * (1f + 2f * MathF.Exp(-t / 0.25f)), 0.8f, 1);
            sim.Step();
            if (!IsOpen(sim, w)) { if (first >= 0f && t - first > 1.5f && open > 0f) break; continue; }
            if (first < 0f) first = t;
            open += Dt;
        }
        return (open, first < 0f ? 25f : first, 100.0 * Math.Abs(sim.Mass() + sim.Dissipated - mass) / mass);
    }

    // A person walks across along the middle: every metre has a spot under 0.3 m within a metre to either side.
    private static bool IsOpen(MiasmaSimulation sim, Wall w)
    {
        for (float s = -4.5f; s <= 4.5f; s += 0.5f)
        {
            float best = float.MaxValue;
            for (float r = -1f; r <= 1f; r += 0.5f) best = MathF.Min(best, sim.DensityAt(w.At + w.Across * s + w.Along * r));
            if (best > 0.3f) return false;
        }
        return true;
    }

    private static float Height(Wall w)
    {
        float sum = 0f;
        for (int k = -7; k <= 7; k++) sum += w.Sim.DensityAt(w.At + w.Along * k);
        return sum / 15f;
    }

    private static float Width(Wall w)
    {
        int n = 0;
        for (float s = -20f; s <= 20f; s += 0.5f) if (w.Sim.DensityAt(w.At + w.Across * s) > 1f) n++;
        return n * 0.5f;
    }

    private static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }

    private static float Distance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        return Vector2.Distance(p, a + ab * Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f));
    }
}
