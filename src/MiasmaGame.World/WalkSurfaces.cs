using System.Numerics;

namespace MiasmaGame.World;

/// <summary>How one gets to a point of a path.</summary>
public enum StepKind
{
    /// <summary>Walking (steps up to about 0.4 m included).</summary>
    Walk,
    /// <summary>Jumping, and climbing if the jump is not enough.</summary>
    Up,
    /// <summary>Walking off the edge.</summary>
    Down,
}

/// <summary>A place to stand on top of an obstacle.</summary>
/// <param name="Position">Where the feet are.</param>
/// <param name="Cell">The terrain cell below (also the miasma's).</param>
/// <param name="Lift">Height (m) over the ground below.</param>
/// <param name="Narrow">One slip and one is off it: a log.</param>
/// <param name="Along">Narrow ones: the way it runs (unit, X and Z).</param>
/// <param name="Obstacle">Index in <see cref="WorldData.Obstacles"/>.</param>
public readonly record struct RaisedPoint(Vector3 Position, int Cell, float Lift, bool Narrow, Vector2 Along, int Obstacle);

/// <summary>A way from one node to another that is not a step to a neighbouring ground cell.</summary>
/// <param name="Length">Horizontal distance (m).</param>
/// <param name="Rise">Height gained (m; negative = lost).</param>
public readonly record struct WalkLink(int From, int To, float Length, float Rise, StepKind Kind);

/// <summary>
/// The second storey of the <see cref="WalkabilityMap"/>: the tops of logs, rocks and ramps, and how one gets on and off
/// them (Milestone 6: the log over the hollow is above ground one can also walk on). Nodes 0..Cells²-1 are the ground
/// cells; the raised points follow. Built once from the world's data; the limits of each walker are applied later.
/// </summary>
public sealed class WalkSurfaces
{
    /// <summary>Highest step walked up, and highest ledge climbed: the character's (MobilityCharacter).</summary>
    public const float StepHeight = 0.42f, ClimbHeight = 1.9f;
    /// <summary>Highest drop considered.</summary>
    public const float DropHeight = 3f;

    private const float BodyRadius = 0.35f, Reach = 2.3f, MaxApproachDegrees = 40f;

    private readonly WorldData _world;
    private readonly List<RaisedPoint> _points = [];
    private readonly List<WalkLink> _links = [];

    public WalkSurfaces(WorldData world, WalkabilityMap map)
    {
        _world = world;
        Map = map;
        for (int k = 0; k < world.Obstacles.Count; k++)
        {
            Obstacle o = world.Obstacles[k];
            if (o.Kind == ObstacleKind.Log) AddLog(o, k);
            else AddTop(o, k);
        }
        for (int a = 0; a < _points.Count; a++)
        {
            LinkToGround(a);
            for (int b = 0; b < _points.Count; b++)
            {
                if (a != b) LinkRaised(a, b);
            }
        }
    }

    public WalkabilityMap Map { get; }

    public int GroundNodes => Map.Cells * Map.Cells;

    public IReadOnlyList<RaisedPoint> Points => _points;

    public IReadOnlyList<WalkLink> Links => _links;

    public Vector3 PositionOf(int node)
    {
        if (node >= GroundNodes) return _points[node - GroundNodes].Position;
        float x = node % Map.Cells + 0.5f, z = node / Map.Cells + 0.5f;
        return new Vector3(x, _world.Terrain.SampleHeight(x, z), z);
    }

    public Vector3 OnGround(Vector2 p) => new(p.X, _world.Terrain.SampleHeight(p.X, p.Y), p.Y);

    /// <summary>
    /// The raised point somebody with their feet here stands on, or -1 (on the ground). Index in <see cref="Points"/>.
    /// </summary>
    public int RaisedAt(Vector3 feet)
    {
        if (!float.IsFinite(feet.X) || !float.IsFinite(feet.Y) || !float.IsFinite(feet.Z)) return -1;
        int best = -1;
        float nearest = 0.95f * 0.95f;
        for (int k = 0; k < _points.Count; k++)
        {
            Vector3 d = _points[k].Position - feet;
            float flat = d.X * d.X + d.Z * d.Z;
            if (flat >= nearest || MathF.Abs(d.Y) > 0.6f) continue;
            nearest = flat;
            best = k;
        }
        if (best < 0) return -1;
        // On the ground next to a low rock: the ground is nearer to the feet than the top.
        float ground = _world.Terrain.SampleHeight(feet.X, feet.Z);
        return MathF.Abs(feet.Y - ground) < MathF.Abs(feet.Y - _points[best].Position.Y) ? -1 : best;
    }

    // ---- Places to stand.

    private void AddLog(Obstacle o, int index)
    {
        if (o.HeightAboveGround <= 0.45f) return; // stepped over: part of the ground
        Vector3 axis = o.End - o.Start;
        var flat = new Vector2(axis.X, axis.Z);
        float length = flat.Length();
        const float inset = 0.4f;
        if (length < 1.5f || MathF.Abs(axis.Y) > length) return; // too short, or steeper than 45 degrees
        float topOverAxis = o.Radius * axis.Length() / length;
        int count = (int)MathF.Round(length - 2f * inset) + 1;
        for (int k = 0; k < count; k++)
        {
            float t = (inset + (length - 2f * inset) * k / (count - 1)) / length;
            Add(o.Start + axis * t + new Vector3(0f, topOverAxis, 0f), true, flat / length, index);
        }
    }

    private void AddTop(Obstacle o, int index)
    {
        float pitch = o.Kind == ObstacleKind.Ramp ? o.RampDegrees : o.PitchDegrees;
        if (MathF.Abs(pitch) > 45.01f) return;
        int reach = (int)MathF.Ceiling(MathF.Max(o.Size.X, o.Size.Z));
        int cx = (int)o.Center.X, cz = (int)o.Center.Z;
        for (int z = cz - reach; z <= cz + reach; z++)
        {
            for (int x = cx - reach; x <= cx + reach; x++)
            {
                var at = new Vector2(x + 0.5f, z + 0.5f);
                if (TopAt(o, at, out float y)) Add(new Vector3(at.X, y, at.Y), false, default, index);
            }
        }
    }

    /// <summary>Height of the top of a rock or ramp over a point, if there is room for the feet there.</summary>
    private static bool TopAt(Obstacle o, Vector2 p, out float y)
    {
        const float margin = 0.2f;
        Vector2 local = ToLocal(o, p - new Vector2(o.Center.X, o.Center.Z));
        y = 0f;
        if (MathF.Abs(local.X) > o.Size.X * 0.5f - margin) return false;
        if (o.Kind == ObstacleKind.Ramp)
        {
            if (MathF.Abs(local.Y) > o.Size.Z * 0.5f) return false;
            y = o.Center.Y - o.Size.Y * local.Y / o.Size.Z; // rises towards local -Z
            return true;
        }
        // Godot's tilt around X: y' = y cos a - z sin a, z' = y sin a + z cos a, with y = the box's top.
        (float sin, float cos) = MathF.SinCos(o.PitchDegrees * (MathF.PI / 180f));
        float top = o.Size.Y * 0.5f, along = (local.Y - top * sin) / cos;
        if (MathF.Abs(along) > o.Size.Z * 0.5f - margin) return false;
        y = o.Center.Y + top * cos - along * sin;
        return true;
    }

    private static Vector2 ToLocal(Obstacle o, Vector2 d)
    {
        (float sin, float cos) = MathF.SinCos(o.YawDegrees * (MathF.PI / 180f));
        return new Vector2(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos);
    }

    private void Add(Vector3 at, bool narrow, Vector2 along, int obstacle)
    {
        int x = (int)MathF.Floor(at.X), z = (int)MathF.Floor(at.Z);
        if (x < 0 || z < 0 || x >= Map.Cells || z >= Map.Cells) return;
        float lift = at.Y - _world.Terrain.SampleHeight(at.X, at.Z);
        if (lift < 0.05f || !HasRoom(at, obstacle)) return;
        _points.Add(new RaisedPoint(at, z * Map.Cells + x, lift, narrow, along, obstacle));
    }

    /// <summary>No trunk in the way and nothing overhead.</summary>
    private bool HasRoom(Vector3 at, int obstacle)
    {
        var p = new Vector2(at.X, at.Z);
        foreach (TreeTrunk tree in _world.Trees)
        {
            if (Vector2.Distance(p, new Vector2(tree.Base.X, tree.Base.Z)) < tree.Radius + BodyRadius + 0.1f) return false;
        }
        for (int k = 0; k < _world.Obstacles.Count; k++)
        {
            Obstacle o = _world.Obstacles[k];
            if (k == obstacle || o.DistanceToFootprint(p) >= BodyRadius) continue;
            if (o.GroundHeight + o.HeightAboveGround > at.Y + StepHeight) return false;
        }
        return true;
    }

    // ---- Ways between them.

    private void LinkToGround(int point)
    {
        RaisedPoint p = _points[point];
        int node = GroundNodes + point, n = Map.Cells;
        int cx = p.Cell % n, cz = p.Cell / n;
        for (int z = cz - 2; z <= cz + 2; z++)
        {
            for (int x = cx - 2; x <= cx + 2; x++)
            {
                if (!Map.IsWalkable(x, z)) continue;
                int cell = z * n + x;
                Vector3 ground = PositionOf(cell);
                var way = new Vector2(p.Position.X - ground.X, p.Position.Z - ground.Z);
                float length = way.Length(), rise = p.Position.Y - ground.Y;
                if (length > Reach || length < 0.7f || rise > ClimbHeight + 0.05f && rise > DropHeight) continue;
                if (!StraightOn(p, way / length) || !Clear(ground, p.Position)) continue;
                Link(cell, node, length, rise, canClimb: rise <= Thick(p) + StepHeight);
            }
        }
    }

    /// <summary>
    /// Is a walker coming this way facing the obstacle squarely? A ledge is only climbed head-on, and a log is only
    /// got onto over its nearest side or its end.
    /// </summary>
    private bool StraightOn(RaisedPoint p, Vector2 way)
    {
        Obstacle o = _world.Obstacles[p.Obstacle];
        Vector2 local = p.Narrow
            ? new Vector2(Vector2.Dot(way, p.Along), way.X * p.Along.Y - way.Y * p.Along.X)
            : ToLocal(o, way);
        float square = MathF.Cos(MaxApproachDegrees * (MathF.PI / 180f));
        if (MathF.Abs(local.X) < square && MathF.Abs(local.Y) < square) return false;
        if (!p.Narrow || MathF.Abs(local.X) < square) return true;
        // Along a log: only past its end, so the point must be the last one.
        Vector3 end = local.X > 0f ? o.Start : o.End;
        return Vector2.Distance(new Vector2(end.X, end.Z), new Vector2(p.Position.X, p.Position.Z)) < 0.6f;
    }

    private void LinkRaised(int a, int b)
    {
        RaisedPoint from = _points[a], to = _points[b];
        Vector3 d = to.Position - from.Position;
        float length = new Vector2(d.X, d.Z).Length();
        // The same top: its neighbours. Another one: whatever is within reach.
        if (length > (from.Obstacle == to.Obstacle ? 1.45f : Reach) || length < 1e-3f) return;
        if (from.Obstacle == to.Obstacle)
        {
            if (MathF.Abs(d.Y) <= length * 1.01f) _links.Add(new WalkLink(GroundNodes + a, GroundNodes + b, length, d.Y, StepKind.Walk));
            return;
        }
        if (a > b || MathF.Abs(d.Y) > DropHeight || !Clear(from.Position, to.Position)) return;
        Link(GroundNodes + a, GroundNodes + b, length, d.Y);
    }

    /// <summary>
    /// From its top to its underside. A log that hangs higher than a step over the ground is not climbed from there:
    /// there is no wall to climb, only a log at head height (they jumped at it for ever, 2026-12-22).
    /// </summary>
    private float Thick(RaisedPoint p) => p.Narrow ? 2f * _world.Obstacles[p.Obstacle].Radius : float.MaxValue;

    /// <summary>Both ways: up (walked, or jumped and climbed) and down.</summary>
    private void Link(int low, int high, float length, float rise, bool canClimb = true)
    {
        if (rise < 0f)
        {
            (low, high, rise) = (high, low, -rise);
        }
        bool walked = rise <= StepHeight || rise <= length * 0.6f && IsRampFoot(low, high);
        if (walked)
        {
            _links.Add(new WalkLink(low, high, length, rise, StepKind.Walk));
            _links.Add(new WalkLink(high, low, length, -rise, StepKind.Walk));
            return;
        }
        if (canClimb && rise <= ClimbHeight) _links.Add(new WalkLink(low, high, length, rise, StepKind.Up));
        if (rise <= DropHeight) _links.Add(new WalkLink(high, low, length, -rise, StepKind.Down));
    }

    /// <summary>The foot of a ramp is walked onto although its first point is already some way up.</summary>
    private bool IsRampFoot(int low, int high)
    {
        if (low >= GroundNodes || high < GroundNodes) return false;
        Obstacle o = _world.Obstacles[_points[high - GroundNodes].Obstacle];
        if (o.Kind != ObstacleKind.Ramp) return false;
        Vector3 at = PositionOf(low);
        Vector2 local = ToLocal(o, new Vector2(at.X - o.Center.X, at.Z - o.Center.Z));
        return local.Y > o.Size.Z * 0.5f && MathF.Abs(local.X) < o.Size.X * 0.5f;
    }

    private bool Clear(Vector3 from, Vector3 to)
    {
        Vector2 a = new(from.X, from.Z), ab = new Vector2(to.X, to.Z) - a;
        foreach (TreeTrunk tree in _world.Trees)
        {
            var c = new Vector2(tree.Base.X, tree.Base.Z);
            float t = Math.Clamp(Vector2.Dot(c - a, ab) / ab.LengthSquared(), 0f, 1f);
            if (Vector2.Distance(c, a + ab * t) < tree.Radius + BodyRadius + 0.1f) return false;
        }
        return true;
    }
}
