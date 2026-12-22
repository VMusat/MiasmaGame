using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>
/// How much a walker minds the miasma: what a metre through it costs, in extra metres of detour. A walker takes a
/// detour as long as it is shorter than what the miasma in the way costs.
/// </summary>
/// <param name="Tolerated">Thickness (m) it does not mind at all.</param>
/// <param name="PerMetre">Extra metres per metre walked, for every metre of thickness over the tolerated.</param>
/// <param name="Heart">Extra metres per metre walked in the heart (≥ 3 m), which is only ever left, never entered.</param>
public readonly record struct MiasmaAversion(float Tolerated, float PerMetre, float Heart = 60f)
{
    /// <summary>Goes round every pocket it reasonably can.</summary>
    public static readonly MiasmaAversion Careful = new(0.05f, 8f);

    /// <summary>Crosses mist without a second thought and only avoids real fog a little.</summary>
    public static readonly MiasmaAversion Bold = new(0.3f, 2f);

    /// <summary>Extra cost (m) per metre walked in a layer this thick.</summary>
    public float ExtraCost(float thickness) =>
        thickness >= HeartThickness ? Heart + thickness * PerMetre : MathF.Max(0f, thickness - Tolerated) * PerMetre;

    public const float HeartThickness = 3f;
}

/// <summary>What a walker is able to do; heights in metres.</summary>
/// <param name="JumpUp">Highest ledge it gets onto with a jump alone.</param>
/// <param name="ClimbUp">Highest ledge it climbs.</param>
/// <param name="DropDown">Highest drop it dares.</param>
/// <param name="Narrow">Does it walk on logs at all?</param>
/// <param name="NarrowCost">Extra metres per metre along a log: how much it minds.</param>
public readonly record struct WalkerAbility(float JumpUp = 1f, float ClimbUp = 1.9f, float DropDown = 3f, bool Narrow = true, float NarrowCost = 0.1f)
{
    /// <summary>The player's.</summary>
    public static readonly WalkerAbility Full = new(1f, 1.9f, 3f, true, 0.1f);

    public bool Can(WalkLink link) => link.Kind switch
    {
        StepKind.Up => link.Rise <= MathF.Max(JumpUp, ClimbUp),
        StepKind.Down => -link.Rise <= DropDown,
        _ => true,
    };
}

/// <summary>A point of a path, and how one gets to it from the one before.</summary>
public readonly record struct PathStep(Vector3 Position, StepKind Kind = StepKind.Walk, bool Narrow = false, bool Raised = false)
{
    public Vector2 Flat => new(Position.X, Position.Z);
}

public enum PathResult
{
    /// <summary>Nowhere to walk.</summary>
    None,
    /// <summary>No way to the goal: the path ends as near to it as it is sensible to stand.</summary>
    Partial,
    Full,
}

/// <summary>How far from somebody (the player) a path may lead. The default has no limit.</summary>
public readonly record struct Leash(Vector2 Around, float Radius);

/// <summary>
/// Paths for the companions (Milestone 6, risk G2): A* over the cells of a <see cref="WalkabilityMap"/>, which are the
/// cells of the miasma's grid, and the tops of logs and rocks (<see cref="WalkSurfaces"/>), with the thickness of the
/// miasma as a cost. It reads the live simulation, so a new search always knows where the miasma is now. The path is
/// then pulled straight where the way is clear and no worse. Nobody goes into the heart of the miasma, whatever the
/// aversion (Valentin, 2026-12-22); who is in it already may leave. One per companion, because each has its own
/// <see cref="WalkerAbility"/>. Deterministic (fixed tie-breaks); no allocation once the caller's list has grown.
/// </summary>
public sealed class CompanionPathfinder
{
    private const float Diagonal = 1.41421356f;
    private static readonly int[] StepX = [1, -1, 0, 0, 1, 1, -1, -1];
    private static readonly int[] StepZ = [0, 0, 1, -1, 1, -1, 1, -1];

    private readonly WalkabilityMap _map;
    private readonly WalkSurfaces _surfaces;
    // Nodes: the ground cells (_ground = n * n of them), then the raised points.
    private readonly int _n, _ground;
    // Per cell, one bit per neighbour (StepX/StepZ order) it can be left towards: the forest does not change.
    private readonly byte[] _exits;
    private readonly int[] _offset = new int[8];
    private readonly float[] _cost, _priority;
    // Which connected area each node belongs to (-1 = not walkable): gaps closed off by trunks lead nowhere.
    private readonly int[] _area;
    // Per area with no ground of its own (a top with no way back up): the biggest one it can be dropped down to, or -1.
    private int[] _below = [];
    private readonly int[] _parent, _seen, _closed, _heap, _heapSlot, _chain;
    private readonly StepKind[] _via;
    private readonly int[] _x, _z; // each node's cell
    private readonly float[] _heights; // of the ground, per cell
    // The links this walker can use, by the node they leave: _links[_linkStart[i].._linkStart[i + 1]].
    private readonly int[] _linkStart;
    private readonly WalkLink[] _links;
    private readonly float[] _linkCost;
    private int _stamp, _heapCount;

    public CompanionPathfinder(WalkSurfaces surfaces, WalkerAbility ability)
    {
        _surfaces = surfaces;
        _map = surfaces.Map;
        _n = _map.Cells;
        _ground = _n * _n;
        int count = _ground + surfaces.Points.Count;
        _cost = new float[count];
        _priority = new float[count];
        _parent = new int[count];
        _seen = new int[count];
        _closed = new int[count];
        _heap = new int[count];
        _heapSlot = new int[count];
        _chain = new int[count];
        _via = new StepKind[count];
        _x = [.. Enumerable.Range(0, count).Select(i => CellOf(i) % _n)];
        _z = [.. Enumerable.Range(0, count).Select(i => CellOf(i) / _n)];
        _heights = [.. Enumerable.Range(0, _ground).Select(i => surfaces.PositionOf(i).Y)];
        _exits = new byte[_ground];
        for (int k = 0; k < 8; k++) _offset[k] = StepZ[k] * _n + StepX[k];
        for (int i = 0; i < _ground; i++)
        {
            int x = i % _n, z = i / _n;
            for (int k = 0; k < 8; k++)
            {
                if (!_map.IsWalkable(x + StepX[k], z + StepZ[k])) continue;
                if (k >= 4 && (!_map.IsWalkable(x + StepX[k], z) || !_map.IsWalkable(x, z + StepZ[k]))) continue; // no cutting corners
                _exits[i] |= (byte)(1 << k);
            }
        }
        bool IsNarrow(int node) => node >= _ground && surfaces.Points[node - _ground].Narrow;
        _links = [.. surfaces.Links
            .Where(l => ability.Can(l) && (ability.Narrow || !IsNarrow(l.To)))
            .OrderBy(l => l.From).ThenBy(l => l.To)];
        _linkStart = new int[count + 1];
        foreach (WalkLink link in _links) _linkStart[link.From + 1]++;
        for (int i = 0; i < count; i++) _linkStart[i + 1] += _linkStart[i];
        _linkCost = [.. _links.Select(l => l.Length * (IsNarrow(l.To) ? 1f + ability.NarrowCost : 1f) + l.Kind switch
        {
            StepKind.Up => 2.5f, // it takes a moment, and looks silly to save one step
            StepKind.Down => 0.5f - 0.5f * l.Rise,
            _ => 0f,
        })];
        _area = new int[count];
        LabelAreas();
    }

    /// <summary>Areas one can go round and come back from: a drop with no way up again leads to another one.</summary>
    private void LabelAreas()
    {
        Array.Fill(_area, -1);
        int areas = 0;
        for (int first = 0; first < _area.Length; first++)
        {
            if (_area[first] >= 0 || (first < _ground && !_map.IsWalkable(first % _n, first / _n))) continue;
            int pending = 0;
            _area[first] = areas;
            _heap[pending++] = first; // the search's own buffer, free until the first search
            while (pending > 0)
            {
                int i = _heap[--pending];
                for (int k = 0; i < _ground && k < 8; k++)
                {
                    int n = i + _offset[k];
                    if ((_exits[i] & (1 << k)) == 0 || _area[n] >= 0) continue;
                    _area[n] = areas;
                    _heap[pending++] = n;
                }
                for (int k = _linkStart[i]; k < _linkStart[i + 1]; k++)
                {
                    int n = _links[k].To;
                    if (_area[n] >= 0 || !HasLink(n, i)) continue;
                    _area[n] = areas;
                    _heap[pending++] = n;
                }
            }
            areas++;
        }
        _below = new int[areas];
        Array.Fill(_below, -1);
        var ground = new int[areas];
        for (int i = 0; i < _ground; i++)
        {
            if (_area[i] >= 0) ground[_area[i]]++;
        }
        foreach (WalkLink link in _links)
        {
            int from = _area[link.From], to = _area[link.To];
            if (from == to || ground[from] > 0) continue;
            if (_below[from] < 0 || ground[to] > ground[_below[from]]) _below[from] = to;
        }
    }

    private bool HasLink(int from, int to)
    {
        for (int k = _linkStart[from]; k < _linkStart[from + 1]; k++)
        {
            if (_links[k].To == to) return true;
        }
        return false;
    }

    public WalkSurfaces Surfaces => _surfaces;

    public WalkabilityMap Map => _map;

    /// <summary>
    /// Fills <paramref name="path"/> with the points to walk through, from near <paramref name="from"/> to
    /// <paramref name="to"/> (both where the feet are: on a log, or on the ground under it). Ends on the ground that are
    /// not walkable or are closed off move to the nearest cell that will do. When there is no way (too high for this
    /// walker, the heart of the miasma in between, or too far from the <paramref name="leash"/>) the path is partial.
    /// </summary>
    /// <param name="thickness">The miasma's thickness per cell (<see cref="MiasmaSimulation.Density"/>).</param>
    public PathResult Find(Vector3 from, Vector3 to, float[] thickness, MiasmaAversion aversion, List<PathStep> path, Leash leash = default)
    {
        path.Clear();
        if (thickness.Length != _ground) throw new ArgumentException("the miasma's grid and the walkability map differ in size", nameof(thickness));
        int start = StartNode(from);
        if (start < 0) return PathResult.None;
        int goal = RaisedNode(to);
        if (goal < 0) goal = GroundGoal(start, to);
        if (goal < 0) return PathResult.None;
        PathResult result = PathResult.Full;
        if (!Search(start, goal, thickness, aversion, leash))
        {
            goal = NearestFound(goal, thickness);
            result = PathResult.Partial;
        }
        Straighten(goal, thickness, aversion, path);
        return result;
    }

    /// <summary>
    /// The point nearest to <paramref name="p"/> that can be got to from <paramref name="from"/>: on the log or rock
    /// asked for if this walker can get up there, else on the ground (itself if its cell will do, or a cell centre).
    /// </summary>
    public bool NearestReachable(Vector3 from, Vector3 p, out Vector3 point)
    {
        point = p;
        int start = StartNode(from);
        if (start < 0) return false;
        int raised = RaisedNode(p);
        if (raised >= 0 && Reaches(start, raised))
        {
            point = _surfaces.PositionOf(raised);
            return true;
        }
        int cell = GroundGoal(start, p);
        if (cell < 0) return false;
        bool itself = cell == (int)MathF.Floor(p.Z) * _n + (int)MathF.Floor(p.X) && p.X >= 0f && p.X < _n;
        point = itself ? _surfaces.OnGround(new Vector2(p.X, p.Z)) : _surfaces.PositionOf(cell);
        return true;
    }

    /// <summary>It tried to get up there and could not: from now on it takes a long way round rather than try again.</summary>
    public void Discourage(Vector3 at)
    {
        int node = RaisedNode(at);
        for (int k = 0; k < _links.Length; k++)
        {
            if (_links[k].To == node && _links[k].Kind == StepKind.Up) _linkCost[k] += 25f;
        }
    }

    private bool Reaches(int from, int to) => _area[from] == _area[to] || _below[_area[from]] == _area[to];

    private int RaisedNode(Vector3 feet)
    {
        int point = _surfaces.RaisedAt(feet);
        return point < 0 ? -1 : _ground + point;
    }

    private int StartNode(Vector3 feet)
    {
        int raised = RaisedNode(feet);
        return raised >= 0 ? raised : NearestWalkableCell(new Vector2(feet.X, feet.Z));
    }

    private int GroundGoal(int start, Vector3 p)
    {
        int area = _area[start];
        // Up on a top it could not get back onto: the ground is another area.
        if (_below[area] >= 0) area = _below[area];
        return NearestWalkableCell(new Vector2(p.X, p.Z), area);
    }

    /// <summary>Can a walker go straight from one point to the other (every cell the line touches is walkable)?</summary>
    public bool IsClear(Vector2 from, Vector2 to) => WorstOnLine(from, to, null, default) >= 0f;

    /// <summary>The nearest walkable cell, of one area only if given; ties by index.</summary>
    private int NearestWalkableCell(Vector2 p, int area = -1)
    {
        if (!float.IsFinite(p.X) || !float.IsFinite(p.Y)) return -1;
        int cx = Math.Clamp((int)MathF.Floor(p.X), 0, _n - 1), cz = Math.Clamp((int)MathF.Floor(p.Y), 0, _n - 1);
        bool Fits(int x, int z) => _map.IsWalkable(x, z) && (area < 0 || _area[z * _n + x] == area);
        if (Fits(cx, cz)) return cz * _n + cx;
        for (int r = 1; r < _n; r++)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int z = cz - r; z <= cz + r; z++)
            {
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(z - cz)) != r || !Fits(x, z)) continue;
                    float d = Vector2.DistanceSquared(p, new Vector2(x + 0.5f, z + 0.5f));
                    if (d >= bestDistance) continue;
                    bestDistance = d;
                    best = z * _n + x;
                }
            }
            if (best >= 0) return best;
        }
        return -1;
    }

    private bool Search(int start, int goal, float[] thickness, MiasmaAversion aversion, Leash leash)
    {
        _stamp++;
        _heapCount = 0;
        _seen[start] = _stamp;
        _cost[start] = 0f;
        _parent[start] = -1;
        _via[start] = StepKind.Walk;
        int goalCell = CellOf(goal);
        _goalX = goalCell % _n;
        _goalZ = goalCell / _n;
        _priority[start] = Heuristic(start);
        Push(start);
        bool leashed = leash.Radius > 0f;
        Vector2 around = leash.Around;
        float leashSquared = leash.Radius * leash.Radius;
        while (_heapCount > 0)
        {
            int i = Pop();
            if (i == goal) return true;
            _closed[i] = _stamp;
            float depth = DepthAt(i, thickness);
            bool inHeart = depth >= MiasmaAversion.HeartThickness;
            float here = aversion.ExtraCost(depth);
            int exits = i < _ground ? _exits[i] : 0;
            for (int k = 0; k < 8 && exits != 0; k++)
            {
                if ((exits & (1 << k)) == 0) continue;
                int n = i + _offset[k];
                if (_closed[n] == _stamp || (leashed && IsBeyond(n, around, leashSquared))) continue;
                float there = thickness[n];
                if (there >= MiasmaAversion.HeartThickness && !inHeart) continue;
                float length = k >= 4 ? Diagonal : 1f;
                Reach(n, i, _cost[i] + length * (1f + 0.5f * (here + aversion.ExtraCost(there))), StepKind.Walk);
            }
            for (int k = _linkStart[i]; k < _linkStart[i + 1]; k++)
            {
                int n = _links[k].To;
                if (_closed[n] == _stamp || (leashed && IsBeyond(n, around, leashSquared))) continue;
                float there = DepthAt(n, thickness);
                if (there >= MiasmaAversion.HeartThickness && !inHeart) continue;
                Reach(n, i, _cost[i] + _linkCost[k] + _links[k].Length * 0.5f * (here + aversion.ExtraCost(there)), _links[k].Kind);
            }
        }
        return false;
    }

    private bool IsBeyond(int node, Vector2 around, float squared)
    {
        float dx = _x[node] + 0.5f - around.X, dz = _z[node] + 0.5f - around.Y;
        return dx * dx + dz * dz > squared;
    }

    private void Reach(int node, int from, float cost, StepKind via)
    {
        bool known = _seen[node] == _stamp;
        if (known && cost >= _cost[node]) return;
        _seen[node] = _stamp;
        _cost[node] = cost;
        _parent[node] = from;
        _via[node] = via;
        _priority[node] = cost + Heuristic(node);
        if (known) SiftUp(_heapSlot[node]);
        else Push(node);
    }

    private int CellOf(int node) => node < _ground ? node : _surfaces.Points[node - _ground].Cell;

    /// <summary>Metres of miasma over the feet: on a log, only what rises above it.</summary>
    private float DepthAt(int node, float[] thickness)
    {
        if (node < _ground) return thickness[node];
        RaisedPoint p = _surfaces.Points[node - _ground];
        return MathF.Max(0f, thickness[p.Cell] - p.Lift);
    }

    /// <summary>
    /// After a search that failed: where to wait, of all the places it got to. As near the goal as possible, but out of
    /// the miasma rather than right under a log it cannot climb: however bold it is on the way, it is going to stand there.
    /// </summary>
    private int NearestFound(int goal, float[] thickness)
    {
        Vector3 to = _surfaces.PositionOf(goal);
        int best = -1;
        float least = float.MaxValue;
        for (int i = 0; i < _closed.Length; i++)
        {
            if (_closed[i] != _stamp) continue;
            float dx = i % _n + 0.5f - to.X, dz = i / _n + 0.5f - to.Z;
            if (i >= _ground)
            {
                Vector3 at = _surfaces.Points[i - _ground].Position;
                (dx, dz) = (at.X - to.X, at.Z - to.Z);
            }
            float below = i < _ground ? MathF.Max(0f, to.Y - _heights[i]) : 0f;
            float score = MathF.Sqrt(dx * dx + dz * dz) + 1.5f * below + 3f * MiasmaAversion.Careful.ExtraCost(DepthAt(i, thickness)) + 0.05f * _cost[i];
            if (score >= least) continue;
            least = score;
            best = i;
        }
        return best;
    }

    private int _goalX, _goalZ;

    /// <summary>Distance to the goal over a grid with diagonals: never more than the real cost, so the path is the best.</summary>
    private float Heuristic(int cell)
    {
        int dx = Math.Abs(_x[cell] - _goalX), dz = Math.Abs(_z[cell] - _goalZ);
        return Math.Max(dx, dz) + (Diagonal - 1f) * Math.Min(dx, dz);
    }

    /// <summary>
    /// Walks the nodes found and keeps only the corners: a straight line replaces a stretch of ground when it is walkable
    /// and crosses no thicker miasma than the stretch itself did. Raised points are all kept.
    /// </summary>
    private void Straighten(int goal, float[] thickness, MiasmaAversion aversion, List<PathStep> path)
    {
        int count = 0;
        for (int i = goal; i >= 0; i = _parent[i]) _chain[count++] = i;
        // _chain runs from the goal back to the start.
        int anchor = count - 1;
        path.Add(StepTo(_chain[anchor]));
        float worst = aversion.ExtraCost(DepthAt(_chain[anchor], thickness));
        for (int k = anchor - 1; k >= 0; k--)
        {
            int node = _chain[k];
            if (node >= _ground || _chain[k + 1] >= _ground)
            {
                // On, off or along something: the stretch before ends here.
                if (anchor != k + 1) path.Add(StepTo(_chain[k + 1]));
                path.Add(StepTo(node));
                anchor = k;
                worst = aversion.ExtraCost(DepthAt(node, thickness));
                continue;
            }
            worst = MathF.Max(worst, aversion.ExtraCost(thickness[node]));
            float line = WorstOnLine(Centre(_chain[anchor]), Centre(node), thickness, aversion);
            if (line >= 0f && line <= worst + 0.05f) continue;
            anchor = k + 1;
            path.Add(StepTo(_chain[anchor]));
            worst = MathF.Max(aversion.ExtraCost(thickness[_chain[anchor]]), aversion.ExtraCost(thickness[node]));
        }
        if (anchor > 0) path.Add(StepTo(goal));
    }

    private PathStep StepTo(int node) =>
        new(_surfaces.PositionOf(node), _via[node], node >= _ground && _surfaces.Points[node - _ground].Narrow, node >= _ground);

    /// <summary>Highest extra cost of the cells a line touches, or -1 if one of them is not walkable.</summary>
    private float WorstOnLine(Vector2 from, Vector2 to, float[]? thickness, MiasmaAversion aversion)
    {
        int x = (int)MathF.Floor(from.X), z = (int)MathF.Floor(from.Y);
        int endX = (int)MathF.Floor(to.X), endZ = (int)MathF.Floor(to.Y);
        Vector2 d = to - from;
        int sx = Math.Sign(d.X), sz = Math.Sign(d.Y);
        float stepX = sx == 0 ? float.MaxValue : 1f / MathF.Abs(d.X), stepZ = sz == 0 ? float.MaxValue : 1f / MathF.Abs(d.Y);
        float nextX = sx == 0 ? float.MaxValue : (sx > 0 ? x + 1 - from.X : from.X - x) * stepX;
        float nextZ = sz == 0 ? float.MaxValue : (sz > 0 ? z + 1 - from.Y : from.Y - z) * stepZ;
        float worst = 0f;
        for (int guard = 0; guard <= 4 * _n; guard++)
        {
            if (!_map.IsWalkable(x, z)) return -1f;
            if (thickness is not null) worst = MathF.Max(worst, aversion.ExtraCost(thickness[z * _n + x]));
            if (x == endX && z == endZ) return worst;
            if (MathF.Abs(nextX - nextZ) < 1e-5f)
            {
                // Exactly through a corner: both neighbours must be free too.
                if (!_map.IsWalkable(x + sx, z) || !_map.IsWalkable(x, z + sz)) return -1f;
                x += sx;
                z += sz;
                nextX += stepX;
                nextZ += stepZ;
            }
            else if (nextX < nextZ)
            {
                x += sx;
                nextX += stepX;
            }
            else
            {
                z += sz;
                nextZ += stepZ;
            }
        }
        return -1f;
    }

    private Vector2 Centre(int cell) => new(cell % _n + 0.5f, cell / _n + 0.5f);

    // ---- Binary heap of cells by priority, ties by index (so the result never depends on anything else).

    private bool Before(int a, int b) => _priority[a] < _priority[b] || (_priority[a] == _priority[b] && a < b);

    private void Push(int cell)
    {
        _heap[_heapCount] = cell;
        _heapSlot[cell] = _heapCount;
        SiftUp(_heapCount++);
    }

    private int Pop()
    {
        int top = _heap[0], last = _heap[--_heapCount];
        if (_heapCount == 0) return top;
        int slot = 0;
        while (true)
        {
            int child = 2 * slot + 1;
            if (child >= _heapCount) break;
            if (child + 1 < _heapCount && Before(_heap[child + 1], _heap[child])) child++;
            if (!Before(_heap[child], last)) break;
            _heap[slot] = _heap[child];
            _heapSlot[_heap[slot]] = slot;
            slot = child;
        }
        _heap[slot] = last;
        _heapSlot[last] = slot;
        return top;
    }

    private void SiftUp(int slot)
    {
        int cell = _heap[slot];
        while (slot > 0)
        {
            int up = (slot - 1) / 2;
            if (!Before(cell, _heap[up])) break;
            _heap[slot] = _heap[up];
            _heapSlot[_heap[slot]] = slot;
            slot = up;
        }
        _heap[slot] = cell;
        _heapSlot[cell] = slot;
    }
}
