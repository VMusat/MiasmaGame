using System.Numerics;

namespace MiasmaGame.Simulation.Tests;

/// <summary>
/// Shapes as a hand would draw them with a mouse: any size, speed, slant and place to start, trembling, bowed and with a
/// hook at the end. Generated, so they do not prove how Valentin's own hand draws (risk G9): only that nothing obvious fails.
/// </summary>
public class StrokeShapesTests
{
    private const int Each = 500;

    private static List<Vector2> Hand(Random random, IReadOnlyList<Vector2> shape)
    {
        float Next(float a, float b) => a + (b - a) * random.NextSingle();
        float size = Next(0.12f, 0.7f), turn = Next(0f, MathF.Tau), squash = Next(0.75f, 1f), tremble = Next(0f, 0.012f) * MathF.Sqrt(size);
        float a1 = Next(0f, 6f), a2 = Next(0f, 6f), pace = Next(0.004f, 0.05f);
        var (sin, cos) = MathF.SinCos(turn);
        var drawn = new List<Vector2>();
        float walked = 0f, since = float.MaxValue;
        for (int k = 0; k < shape.Count; k++)
        {
            int parts = k == 0 ? 1 : 40;
            for (int j = 1; j <= parts; j++)
            {
                Vector2 p = k == 0 ? shape[0] : Vector2.Lerp(shape[k - 1], shape[k], j / 40f);
                p = new Vector2(p.X, p.Y * squash) * size;
                p = new Vector2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos);
                p += tremble * new Vector2(MathF.Sin(walked * 95f + a1), MathF.Sin(walked * 80f + a2)) + 0.001f * new Vector2(Next(-1f, 1f), Next(-1f, 1f));
                if (drawn.Count > 0) (walked, since) = (walked + size / 200f, since + size / 200f);
                // Faster in the middle than at the ends, as a hand is: the mouse leaves fewer points.
                if (since < pace && !(k == shape.Count - 1 && j == parts)) continue;
                drawn.Add(p);
                since = 0f;
            }
        }
        if (random.NextSingle() < 0.3f) drawn.Add(drawn[^1] + 0.03f * size * new Vector2(Next(-1f, 1f), Next(-1f, 1f)));
        return drawn;
    }

    private static List<Vector2> Arc(float degrees, float bend = 0f)
    {
        var arc = new List<Vector2>();
        for (int k = 0; k <= 40; k++)
        {
            float a = degrees * k / 40f * MathF.PI / 180f, r = 0.5f * (1f + bend * k / 40f);
            arc.Add(new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r));
        }
        return arc;
    }

    private static List<Vector2> Bow(float sag)
    {
        var bow = new List<Vector2>();
        for (int k = 0; k <= 20; k++) bow.Add(new Vector2(k / 20f, sag * MathF.Sin(k / 20f * MathF.PI)));
        return bow;
    }

    private static List<Vector2> Teeth(Random random)
    {
        int legs = random.Next(3, 6);
        var teeth = new List<Vector2>();
        for (int k = 0; k <= legs; k++) teeth.Add(new Vector2((float)k / legs, (k % 2 == 0 ? 0f : 1f) * (0.45f + 0.3f * random.NextSingle())));
        return teeth;
    }

    private static float Share(StrokeKind kind, int seed, Func<Random, IReadOnlyList<Vector2>> shape)
    {
        var random = new Random(seed);
        int hits = 0;
        for (int k = 0; k < Each; k++) if (StrokeShapes.Recognize(Hand(random, shape(random)), 0.5f) == kind) hits++;
        return (float)hits / Each;
    }

    [Fact]
    public void AtLeastNineInTenAreRecognisedAtFirst()
    {
        float line = Share(StrokeKind.Line, 1, r => Bow(0.1f * r.NextSingle()));
        float circle = Share(StrokeKind.Circle, 2, r => Arc((r.Next(2) * 2 - 1) * (320f + 80f * r.NextSingle()), 0.3f * r.NextSingle() - 0.15f));
        float zigzag = Share(StrokeKind.Zigzag, 3, Teeth);
        Assert.True(line >= 0.95f && circle >= 0.9f && zigzag >= 0.9f, $"line {line:P0}, circle {circle:P0}, zigzag {zigzag:P0}");
    }

    [Fact]
    public void AlmostNothingElseIsTakenForACut()
    {
        var others = new Dictionary<string, Func<Random, IReadOnlyList<Vector2>>>
        {
            ["circle"] = r => Arc(300f + 100f * r.NextSingle()),
            ["zigzag"] = Teeth,
            ["arc"] = r => Arc(90f + 170f * r.NextSingle()),
            ["corner"] = r => [new(0f, 0f), new(0.3f + 0.4f * r.NextSingle(), 0.35f + 0.3f * r.NextSingle()), new(1f, 0f)],
            ["there and back"] = r => [new(0f, 0f), new(1f, 0.1f), new(0.3f * r.NextSingle(), 0.1f)],
            ["scrawl"] = r => [.. Enumerable.Range(0, 7).Select(_ => new Vector2(r.NextSingle(), r.NextSingle()))],
        };
        string report = "";
        float worst = 0f;
        foreach ((string name, Func<Random, IReadOnlyList<Vector2>> shape) in others)
        {
            float cut = Share(StrokeKind.Line, 4, shape);
            report += $"{name} {cut:P1}, ";
            worst = MathF.Max(worst, cut);
        }
        Assert.True(worst < 0.02f, report);
    }

    [Fact]
    public void AHeldPointIsNotATap()
    {
        Vector2[] still = [new(0.5f, 0.5f), new(0.505f, 0.498f)];
        Assert.Equal(StrokeKind.Point, StrokeShapes.Recognize(still, 0.6f));
        Assert.Equal(StrokeKind.None, StrokeShapes.Recognize(still, 0.1f));
        Assert.Equal(StrokeKind.None, StrokeShapes.Recognize([], 1f));
    }
}
