using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>Strokes land on the miasma one sees, and the Cut opens the ground under it (risk S9).</summary>
public class StrokeAimTests
{
    private sealed record View(MiasmaSimulation Sim, float[] Haze, Vector2 At, Vector2 Ahead, float Front);

    private static readonly CutShape Shape = new();

    // A player outside the miasma, 3 to 14 m from a mass worth cutting; the level after a minute.
    private static readonly Lazy<List<View>> Views = new(() =>
    {
        MiasmaSettings settings = MiasmaSettings.Default with { Dt = 0.05f * 0.35f };
        MiasmaGrid grid = TestWorld.Grid;
        var sim = new MiasmaSimulation(grid, settings);
        IReadOnlyList<MiasmaZone> zones = MiasmaZone.ForPrototype(TestWorld.World, grid);
        sim.Reset(zones);
        sim.WindNodes = MiasmaZone.WindForPrototype(zones);
        var haze = new AmbientLayer(grid);
        haze.Reset(sim);
        for (int k = 0; k < 600; k++)
        {
            sim.Step();
            if (k % 2 == 0) haze.Update(sim);
        }
        var map = new WalkabilityMap(TestWorld.World);
        var views = new List<View>();
        for (int z = 8; z < 120; z += 5)
        {
            for (int x = 8; x < 120; x += 5)
            {
                var p = new Vector2(x + 0.5f, z + 0.5f);
                if (!map.IsWalkable(x, z) || sim.DensityAt(p) > 0.08f) continue;
                for (int a = 0; a < 16; a++)
                {
                    var d = new Vector2(MathF.Cos(a * MathF.Tau / 16), MathF.Sin(a * MathF.Tau / 16));
                    float front = 0.5f;
                    while (front < 15f && sim.DensityAt(p + d * front) < 0.3f) front += 0.5f;
                    if (front is < 3f or > 14f) continue;
                    int deep = 0;
                    for (float s = front; s < front + 6f; s += 0.5f) if (sim.DensityAt(p + d * s) > 0.3f) deep++;
                    if (deep >= 8) views.Add(new View(sim, haze.Top, p, d, front));
                }
            }
        }
        var random = new Random(7);
        return [.. views.OrderBy(_ => random.Next()).Take(120)];
    });

    private static float Ground(Vector2 p) => TestWorld.World.Terrain.SampleHeight(p.X, p.Y);

    // A point of the screen (shares of its height from the centre, right and up), by a camera like the game's.
    private static (Vector3 Eye, Vector3 Way) Ray(View v, float right, float up)
    {
        var side = new Vector2(-v.Ahead.Y, v.Ahead.X);
        Vector2 eye = v.At - v.Ahead * 4f + side * 0.6f, flat = v.Ahead + side * (right * 1.4f);
        return (new Vector3(eye.X, Ground(v.At) + 1.75f, eye.Y), Vector3.Normalize(new Vector3(flat.X, up * 1.4f, flat.Y)));
    }

    // The middle of the wall on screen, between its foot and the top of the haze.
    private static float Middle(View v)
    {
        Vector2 foot = v.At + v.Ahead * (v.Front + 1.5f);
        float eye = Ground(v.At) + 1.75f, d = v.Front + 4f;
        float top = v.Haze[v.Sim.Grid.Index((int)foot.X, (int)foot.Y)];
        return 0.5f * (MathF.Max(-0.5f, (Ground(foot) - eye) / d / 1.4f) + MathF.Min(0.5f, (top - eye) / d / 1.4f));
    }

    private static CutPlan? Stroke(View v, Vector2 from, Vector2 to)
    {
        var aim = new StrokeAim(v.Sim, v.Haze, new FogSight(), Shape);
        var hits = new List<StrokeHit>();
        for (int k = 0; k <= 12; k++)
        {
            Vector2 p = Vector2.Lerp(from, to, k / 12f);
            (Vector3 eye, Vector3 way) = Ray(v, p.X, p.Y);
            hits.Add(aim.Touch(eye, way, new Vector3(v.At.X, Ground(v.At), v.At.Y)));
        }
        (Vector3 at, _) = Ray(v, 0f, 0f);
        return aim.Plan(hits, new Vector2(to.X - from.X, from.Y - to.Y), v.Ahead, new Vector2(at.X, at.Z), v.At);
    }

    private static float Clear(MiasmaSimulation sim, Vector2 from, Vector2 to)
    {
        Vector2 line = Vector2.Normalize(to - from), side = new(-line.Y, line.X);
        int n = 0, clear = 0;
        for (float s = 0f; s <= Vector2.Distance(from, to); s += 0.5f)
        {
            for (float r = -1f; r <= 1f; r += 0.5f)
            {
                n++;
                if (sim.DensityAt(from + line * s + side * r) < 0.15f) clear++;
            }
        }
        return (float)clear / n;
    }

    private static MiasmaSimulation After(View v, CutPlan cut)
    {
        MiasmaSimulation sim = v.Sim.Clone();
        for (int k = 0; k < 40; k++)
        {
            sim.Cut(cut.From, cut.To, 3.5f, 14f * (1f + 2f * MathF.Exp(-k * 0.05f / 0.25f)), 0.8f, 1);
            sim.Step();
        }
        return sim;
    }

    [Fact]
    public void AnUprightStrokeThroughTheMiddleOfAWall_OpensTheWayAhead()
    {
        List<View> views = Views.Value;
        Assert.True(views.Count >= 80, $"only {views.Count} views");
        int opened = 0; string dbg = "";
        foreach (View v in views)
        {
            float middle = Middle(v);
            if (Stroke(v, new Vector2(0f, middle - 0.18f), new Vector2(0f, middle + 0.18f)) is not { Empty: false } cut) continue;
            Assert.Equal(CutReading.Forward, cut.Reading);
            if (Clear(After(v, cut), v.At + v.Ahead * v.Front, v.At + v.Ahead * (v.Front + 6f)) >= 0.8f) opened++;
            else dbg += $"\n front {v.Front:0.0} start {Vector2.Dot(cut.From - v.At, v.Ahead):0.0} off {Vector2.Dot(cut.From - v.At, new Vector2(-v.Ahead.Y, v.Ahead.X)):0.0}/{Vector2.Dot(cut.To - v.At, new Vector2(-v.Ahead.Y, v.Ahead.X)):0.0} len {cut.Length:0} share {cut.Share:0.00} thick {cut.Thickness:0.0} clear {Clear(After(v, cut), v.At + v.Ahead * v.Front, v.At + v.Ahead * (v.Front + 6f)):0.00} own {Clear(After(v, cut), cut.From + Vector2.Normalize(cut.To-cut.From), cut.To):0.00}";
        }
        Assert.True(opened >= 0.9f * views.Count, $"opened {opened} of {views.Count}" + dbg);
    }

    [Fact]
    public void ALevelStroke_CutsAlongTheMassItTouches()
    {
        List<View> views = Views.Value;
        int cut = 0, clear = 0;
        foreach (View v in views)
        {
            float middle = Middle(v);
            if (Stroke(v, new Vector2(-0.35f, middle), new Vector2(0.35f, middle)) is not { Empty: false } plan) continue;
            cut++;
            Assert.Equal(CutReading.Across, plan.Reading);
            Assert.True(MathF.Abs(Vector2.Dot(Vector2.Normalize(plan.To - plan.From), v.Ahead)) < 0.85f, "it runs ahead, not across");
            if (Clear(After(v, plan), plan.From, plan.To) >= 0.75f) clear++;
        }
        Assert.True(cut >= 0.85f * views.Count, $"{cut} of {views.Count} touched miasma");
        Assert.True(clear >= 0.85f * cut, $"clear along {clear} of {cut}");
    }

    [Fact]
    public void ALongerUprightStroke_ReachesFurther_AndNeverTooFar()
    {
        foreach (View v in Views.Value.Take(30))
        {
            float middle = Middle(v);
            CutPlan small = Stroke(v, new Vector2(0f, middle - 0.06f), new Vector2(0f, middle + 0.06f))!.Value;
            CutPlan big = Stroke(v, new Vector2(0f, middle - 0.27f), new Vector2(0f, middle + 0.27f))!.Value;
            Assert.True(big.Length > small.Length + 3f, $"{small.Length:0.0} m and {big.Length:0.0} m");
            Assert.InRange(big.Length, 1f, Shape.Longest + 0.01f);
        }
    }

    [Fact]
    public void WhereThereIsNoMiasma_TheCutIsEmpty()
    {
        View v = Views.Value[0];
        var none = new MiasmaSimulation(v.Sim.Grid, v.Sim.Settings);
        var haze = new AmbientLayer(v.Sim.Grid);
        haze.Reset(none);
        CutPlan? plan = Stroke(v with { Sim = none, Haze = haze.Top }, new Vector2(0f, -0.3f), new Vector2(0f, 0.1f));
        Assert.True(plan is { Empty: true });
    }

    [Fact]
    public void ASlantedStroke_RunsBetweenAheadAndAcross_ToTheSideItWasDrawn()
    {
        int right = 0, all = 0;
        foreach (View v in Views.Value)
        {
            float middle = Middle(v);
            if (Stroke(v, new Vector2(-0.12f, middle - 0.12f), new Vector2(0.12f, middle + 0.12f)) is not { } plan) continue;
            all++;
            Vector2 way = Vector2.Normalize(plan.To - plan.From), side = new(-v.Ahead.Y, v.Ahead.X);
            Assert.Equal(CutReading.Slanted, plan.Reading);
            if (Vector2.Dot(way, side) > 0.3f && Vector2.Dot(way, v.Ahead) > 0.3f) right++;
        }
        Assert.True(right >= 0.9f * all, $"{right} of {all}");
    }
}
