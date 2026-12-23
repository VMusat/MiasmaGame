using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The miasma goes for whoever lingers by its edge, warns, and can be avoided (Valentin, 2026-12-23).</summary>
public class TongueTests
{
    private const float Step = 0.05f;
    private static readonly MiasmaSettings Settings = MiasmaSettings.Default with { Dt = Step * 0.35f, AmbientWind = 0f };
    private static readonly Vector2 Middle = new(64f, 64f);

    /// <summary>A pocket that stays where it is (a spring feeds it) and somebody 2 m from its edge.</summary>
    private static (MiasmaSimulation Sim, Vector2 By) Pocket(Vector2? determined = null)
    {
        MiasmaGrid grid = TestWorld.Grid.WithFlatGround(4f);
        Array.Clear(grid.Determination);
        Array.Clear(grid.Forest);
        Array.Fill(grid.Mobility, 1f); // open ground: trunks hold a tongue back
        grid = grid.WithFlatGround(4f); // works out its edges again
        for (int i = 0; i < grid.Count; i++)
        {
            Vector2 at = new(i % grid.Size + 0.5f, i / grid.Size + 0.5f);
            grid.Ground[i] = 4f + 0.7f * MathF.Max(0f, 8f - Vector2.Distance(at, Middle)) * -1f; // a bowl
            if (determined is { } d && Vector2.Distance(at, d) < 2.5f) grid.Determination[i] = 0.8f;
        }
        var sim = new MiasmaSimulation(grid, Settings);
        sim.Reset([new MiasmaZone("bowl", Middle, 8f, 2.2f)]);
        sim.Step(400);
        float edge = 0f;
        while (sim.DensityAt(Middle + Vector2.UnitX * edge) >= TongueSettings.Edge) edge += 0.25f;
        while (sim.DensityAt(Middle + Vector2.UnitX * edge) > 0.05f) edge += 0.25f;
        return (sim, Middle + Vector2.UnitX * (edge + 0.25f));
    }

    private static float Harm(MiasmaSimulation sim, TongueForces tongues, Func<float, Vector2> where, float seconds, Action<float>? each = null)
    {
        var body = new Dissolution();
        for (float t = 0f; t < seconds; t += Step)
        {
            Vector2 at = where(t);
            tongues.Mind(0, at, true);
            tongues.Apply(sim, Step);
            sim.Step();
            body.Update(sim.DensityAt(at), 0f, Step);
            each?.Invoke(t);
        }
        return body.Value;
    }

    [Fact]
    public void WhoLingersIsReached_AfterAWarning_AndNothingIsCreated()
    {
        var (sim, by) = Pocket();
        var tongues = new TongueForces { Eagerness = 1f };
        double books = sim.Mass() - sim.NetChange;
        float warned = -1f, lunged = -1f, reached = -1f;
        float harm = Harm(sim, tongues, _ => by, 9f, t =>
        {
            if (warned < 0f && tongues.Tongues.Count > 0) warned = t;
            if (lunged < 0f && tongues.Lunges > 0) lunged = t;
            if (reached < 0f && sim.DensityAt(by) > 0.3f) reached = t;
        });
        Assert.InRange(warned, 2.8f, 3.3f);
        Assert.InRange(lunged - warned, 1.4f, 1.6f);
        Assert.True(reached >= warned + 1f, $"reached at {reached}, warned at {warned}");
        Assert.InRange(harm, 0.08f, 0.7f); // it hurts; one alone does not finish anybody
        Assert.Equal(books, sim.Mass() - sim.NetChange, 2);
    }

    [Fact]
    public void WithoutTonguesInTheLevel_OrPassingBy_NothingComes()
    {
        var (sim, by) = Pocket();
        var none = new TongueForces { Eagerness = 0f };
        float idle = Harm(sim.Clone(), none, _ => by, 8f);
        Assert.True(idle < 0.02f, $"dissolved {idle} standing by a still pocket");
        var eager = new TongueForces { Eagerness = 1f };
        Harm(sim, eager, t => by + new Vector2(0f, -10f + 4.5f * t), 5f); // walks past
        Assert.Equal(0, eager.Lunges);
        Assert.Empty(eager.Tongues);
    }

    [Fact]
    public void LeavingWhenItWarns_SavesOne()
    {
        var (sim, by) = Pocket();
        var tongues = new TongueForces { Eagerness = 1f };
        float left = -1f;
        float harm = Harm(sim, tongues, t =>
        {
            if (left < 0f && tongues.Tongues.Count > 0) left = t + 0.5f; // half a second to react
            return left < 0f || t < left ? by : by + Vector2.UnitX * (4.5f * (t - left));
        }, 9f);
        Assert.True(harm < 0.02f, $"dissolved {harm}");
    }

    [Fact]
    public void ACutAcrossIt_SendsItBack()
    {
        var (sim, by) = Pocket();
        var tongues = new TongueForces { Eagerness = 1f };
        bool cut = false;
        Harm(sim, tongues, _ => by, 6f, _ =>
        {
            if (cut || tongues.Tongues.Count == 0 || tongues.Tongues[0].Time < 0.7f) return;
            cut = tongues.Sever(by + new Vector2(-1f, -4f), by + new Vector2(-1f, 4f)) == 1;
        });
        Assert.True(cut);
        Assert.Equal(0, tongues.Lunges);
    }

    [Fact]
    public void ARefugeIsSafe()
    {
        var (_, by) = Pocket();
        var (sim, _) = Pocket(determined: by + Vector2.UnitX);
        var tongues = new TongueForces { Eagerness = 2f };
        Harm(sim, tongues, _ => by, 10f);
        Assert.Equal(0, tongues.Lunges);
    }

    [Fact]
    public void ReadSeesThemComing_Exactly()
    {
        var (sim, by) = Pocket();
        var tongues = new TongueForces { Eagerness = 1f };
        var cuts = new CutForces();
        Harm(sim, tongues, _ => by, 2.5f);
        using var ahead = new Foresight(sim, 14);
        ahead.Start(sim, cuts, Step, tongues);
        ahead.Finish();
        var shown = new float[sim.Density.Length];
        for (int k = 1; k <= 140; k++)
        {
            tongues.Mind(0, by, true);
            tongues.Apply(sim, Step);
            sim.Step();
            if (k % 20 != 0) continue;
            Assert.True(ahead.Look(sim.StepCount, shown));
            Assert.Equal(sim.Density, shown);
        }
        Assert.Equal(1, tongues.Lunges);
    }
}
