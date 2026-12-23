using System.Numerics;

namespace MiasmaGame.World;

/// <summary>
/// What can be seen from where, over the same trunks, rocks, ruins, logs and ground the game builds. Pure data, so whoever
/// looks (the stalkers) can be tried without the engine and always sees the same.
/// </summary>
public sealed class SightLines
{
    // How often (m) the ground is looked at along a line.
    private const float GroundStep = 0.5f;
    // The trunks by squares of this side (m): a line only minds those it passes by.
    private const float Square = 6f;

    private readonly WorldData _world;
    // Around each obstacle, seen from above.
    private readonly (Vector2 At, float Radius)[] _around;
    private readonly Quaternion[] _unturned;
    private readonly List<TreeTrunk>[] _trees;
    private readonly int _side;

    public SightLines(WorldData world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
        _side = (int)(world.Terrain.Size / Square) + 1;
        _trees = [.. Enumerable.Range(0, _side * _side).Select(_ => new List<TreeTrunk>())];
        foreach (TreeTrunk tree in world.Trees)
        {
            // In every square it reaches into.
            for (int z = At(tree.Base.Z - tree.Radius); z <= At(tree.Base.Z + tree.Radius); z++)
            {
                for (int x = At(tree.Base.X - tree.Radius); x <= At(tree.Base.X + tree.Radius); x++) _trees[z * _side + x].Add(tree);
            }
        }
        _around = [.. world.Obstacles.Select(o => (new Vector2(o.Center.X, o.Center.Z), o.Kind == ObstacleKind.Log
            ? 0.5f * Vector3.Distance(o.Start, o.End) + o.Radius
            : 0.5f * o.Size.Length()))];
        _unturned = [.. world.Obstacles.Select(o => Quaternion.Conjugate(
            Quaternion.CreateFromYawPitchRoll(o.YawDegrees * (MathF.PI / 180f), o.PitchDegrees * (MathF.PI / 180f), 0f)))];
    }

    public WorldData World => _world;

    private int At(float metres) => Math.Clamp((int)(metres / Square), 0, _side - 1);

    public bool Clear(Vector3 from, Vector3 to) => Reach(from, to) >= 1f;

    /// <summary>Share of the way (0..1) one sees before something solid; 1 = all of it.</summary>
    public float Reach(Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        var from2 = new Vector2(from.X, from.Z);
        var way2 = new Vector2(way.X, way.Z);
        float square = way2.LengthSquared(), reach = 1f;
        for (int z = At(MathF.Min(from.Z, to.Z)); z <= At(MathF.Max(from.Z, to.Z)); z++)
        {
            for (int x = At(MathF.Min(from.X, to.X)); x <= At(MathF.Max(from.X, to.X)); x++)
            {
                if (!Near(new Vector2(x + 0.5f, z + 0.5f) * Square - from2, way2, square, 0.7072f * Square)) continue;
                foreach (TreeTrunk tree in _trees[z * _side + x])
                {
                    var off = new Vector2(tree.Base.X, tree.Base.Z) - from2;
                    if (!Near(off, way2, square, tree.Radius) || !Interval(-off, way2, square, tree.Radius, out float enter, out _) || enter >= reach) continue;
                    float y = from.Y + way.Y * enter;
                    if (y >= tree.Base.Y && y <= tree.Base.Y + tree.Height) reach = enter;
                }
            }
        }
        for (int k = 0; k < _around.Length; k++)
        {
            (Vector2 at, float radius) = _around[k];
            if (!Near(at - from2, way2, square, radius)) continue;
            Obstacle o = _world.Obstacles[k];
            float hit = o.Kind == ObstacleKind.Log ? Log(o, from, way) : Block(o, _unturned[k], from, way);
            reach = MathF.Min(reach, hit);
        }
        float length = way.Length();
        for (float d = GroundStep; d < length * reach; d += GroundStep)
        {
            Vector3 p = from + way * (d / length);
            if (p.Y < _world.Terrain.SampleHeight(p.X, p.Z)) return d / length;
        }
        return reach;
    }

    private static bool Near(Vector2 off, Vector2 way, float square, float radius)
    {
        float t = square > 1e-6f ? Math.Clamp(Vector2.Dot(off, way) / square, 0f, 1f) : 0f;
        return (off - way * t).LengthSquared() < radius * radius;
    }

    /// <summary>Where a line from <paramref name="p"/> goes in and out of a circle around the origin, as shares of its way.</summary>
    private static bool Interval(Vector2 p, Vector2 way, float square, float radius, out float enter, out float leave)
    {
        (enter, leave) = (0f, 1f);
        float outside = p.LengthSquared() - radius * radius;
        if (square < 1e-6f) return outside < 0f;
        float b = Vector2.Dot(p, way), inside = b * b - square * outside;
        if (inside <= 0f) return false;
        float root = MathF.Sqrt(inside);
        (enter, leave) = (MathF.Max(0f, (-b - root) / square), MathF.Min(1f, (-b + root) / square));
        return enter < leave;
    }

    private static float Block(Obstacle o, Quaternion unturned, Vector3 from, Vector3 way)
    {
        Vector3 p = Vector3.Transform(from - o.Center, unturned), d = Vector3.Transform(way, unturned), half = o.Size * 0.5f;
        float enter = 0f, leave = 1f;
        bool hit = Side(p.X, d.X, half.X) && Side(-p.X, -d.X, half.X) && Side(p.Y, d.Y, half.Y) && Side(-p.Y, -d.Y, half.Y)
                   && Side(p.Z, d.Z, half.Z) && Side(-p.Z, -d.Z, half.Z);
        // A ramp is the half of its box under the slope.
        if (hit && o.Kind == ObstacleKind.Ramp) hit = Side(p.Y + p.Z * o.Size.Y / o.Size.Z, d.Y + d.Z * o.Size.Y / o.Size.Z, 0f);
        return hit && enter < leave ? enter : 1f;

        // Keeps the part of the line where value + rate * t <= limit.
        bool Side(float value, float rate, float limit)
        {
            if (MathF.Abs(rate) < 1e-7f) return value <= limit;
            float t = (limit - value) / rate;
            if (rate > 0f) leave = MathF.Min(leave, t);
            else enter = MathF.Max(enter, t);
            return enter < leave;
        }
    }

    /// <summary>A cylinder without its flat ends: inside its radius, between its two ends.</summary>
    private static float Log(Obstacle o, Vector3 from, Vector3 way)
    {
        Vector3 axis = o.End - o.Start;
        float length = axis.Length();
        if (length < 1e-4f) return 1f;
        axis /= length;
        Vector3 off = from - o.Start;
        float along = Vector3.Dot(off, axis), rate = Vector3.Dot(way, axis);
        Vector3 p = off - axis * along, d = way - axis * rate;
        float a = d.LengthSquared(), b = Vector3.Dot(p, d), outside = p.LengthSquared() - o.Radius * o.Radius;
        float enter = 0f, leave = 1f;
        if (a > 1e-7f)
        {
            float inside = b * b - a * outside;
            if (inside <= 0f) return 1f;
            float root = MathF.Sqrt(inside);
            (enter, leave) = (MathF.Max(0f, (-b - root) / a), MathF.Min(1f, (-b + root) / a));
        }
        else if (outside > 0f) return 1f;
        if (MathF.Abs(rate) > 1e-7f)
        {
            float t0 = -along / rate, t1 = (length - along) / rate;
            enter = MathF.Max(enter, MathF.Min(t0, t1));
            leave = MathF.Min(leave, MathF.Max(t0, t1));
        }
        else if (along < 0f || along > length) return 1f;
        return enter < leave ? enter : 1f;
    }
}
