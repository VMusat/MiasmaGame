using System.Numerics;

namespace MiasmaGame.World.Tests;

/// <summary>Prints figures about the generated world (useful when tuning it); always passes.</summary>
public class WorldStatsTests(ITestOutputHelper output)
{
    [Fact]
    public void PrintStats()
    {
        var start = DateTime.UtcNow;
        WorldData w = WorldGenerator.Generate(new WorldLayout());
        double ms = (DateTime.UtcNow - start).TotalMilliseconds;
        var t = w.Terrain;
        output.WriteLine($"generated in {ms:0} ms; heights {t.Heights.Min():0.00}..{t.Heights.Max():0.00} m");
        output.WriteLine($"trees {w.Trees.Count}, obstacles {w.Obstacles.Count}");
        var map = new WalkabilityMap(w);
        output.WriteLine($"path clearing -> hollow: {map.PathLength(w.Layout.ClearingCenter, w.Layout.HollowCenter)} cells");
        output.WriteLine($"fingerprint {w.Fingerprint():X16}");
        Assert.True(w.Trees.Count > 0);
        _ = Vector2.Zero;
    }
}
