namespace MiasmaGame.World;

/// <summary>Everything that describes the test forest: terrain, standing trees and obstacles.</summary>
public sealed class WorldData(WorldLayout layout, Heightfield terrain, IReadOnlyList<TreeTrunk> trees, IReadOnlyList<Obstacle> obstacles)
{
    public WorldLayout Layout { get; } = layout;
    public Heightfield Terrain { get; } = terrain;
    public IReadOnlyList<TreeTrunk> Trees { get; } = trees;
    public IReadOnlyList<Obstacle> Obstacles { get; } = obstacles;

    /// <summary>The obstacle with this name (throws if missing).</summary>
    public Obstacle Obstacle(string name) =>
        Obstacles.FirstOrDefault(o => o.Name == name) is { Name: not null } o ? o : throw new KeyNotFoundException(name);

    /// <summary>A stable fingerprint of all the data (to check determinism).</summary>
    public ulong Fingerprint()
    {
        ulong h = 1469598103934665603UL;
        void Mix(float v) { h ^= BitConverter.SingleToUInt32Bits(v); h *= 1099511628211UL; }
        foreach (float v in Terrain.Heights) Mix(v);
        foreach (var t in Trees) { Mix(t.Base.X); Mix(t.Base.Y); Mix(t.Base.Z); Mix(t.Radius); Mix(t.Height); }
        foreach (var o in Obstacles)
        {
            Mix(o.Center.X); Mix(o.Center.Y); Mix(o.Center.Z); Mix(o.Size.X); Mix(o.Size.Y); Mix(o.Size.Z);
            Mix(o.Start.X); Mix(o.Start.Y); Mix(o.Start.Z); Mix(o.End.X); Mix(o.End.Y); Mix(o.End.Z); Mix(o.Radius);
        }
        return h;
    }
}
