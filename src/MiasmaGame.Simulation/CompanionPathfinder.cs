using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>
/// How much a walker minds the miasma: what a metre through it costs, in extra metres of detour. A walker takes a
/// detour as long as it is shorter than what the miasma in the way costs.
/// </summary>
/// <param name="Tolerated">Thickness (m) it does not mind at all.</param>
/// <param name="PerMetre">Extra metres per metre walked, for every metre of thickness over the tolerated.</param>
/// <param name="Heart">Extra metres per metre walked in the heart (≥ 3 m): only when there is no other way.</param>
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

/// <summary>
/// Paths for the companions (Milestone 6, risk G2): A* over the cells of a <see cref="WalkabilityMap"/>, which are the
/// cells of the miasma's grid, with the thickness of the miasma as a cost. It reads the live simulation, so a new
/// search always knows where the miasma is now. The path is then pulled straight where the way is clear and no worse.
/// Deterministic (fixed tie-breaks); no allocation once the caller's list has grown.
/// </summary>
public sealed class CompanionPathfinder
{
    private const float Diagonal = 1.41421356f;
    private static readonly int[] StepX = [1, -1, 0, 0, 1, 1, -1, -1];
    private static readonly int[] StepZ = [0, 0, 1, -1, 1, -1, 1, -1];

    private readonly WalkabilityMap _map;
    private readonly int _n;
    // Per cell, one bit per neighbour (StepX/StepZ order) it can be left towards: the forest does not change.
    private readonly byte[] _exits;
    private readonly int[] _offset = new int[8];
    private readonly float[] _cost, _priority;
    // Which connected area each walkable cell belongs to (-1 = not walkable): gaps closed off by trunks lead nowhere.
    private readonly int[] _area;
    private readonly int[] _parent, _seen, _closed, _heap, _heapSlot, _chain;
    private int _stamp, _heapCount;

    public CompanionPathfinder(WalkabilityMap map)
    {
        _map = map;
        _n = map.Cells;
        int count = _n * _n;
        _cost = new float[count];
        _priority = new float[count];
        _parent = new int[count];
        _seen = new int[count];
        _closed = new int[count];
        _heap = new int[count];
        _heapSlot = new int[count];
        _chain = new int[count];
        _exits = new byte[count];
        for (int k = 0; k < 8; k++) _offset[k] = StepZ[k] * _n + StepX[k];
        for (int i = 0; i < count; i++)
        {
            int x = i % _n, z = i / _n;
            for (int k = 0; k < 8; k++)
            {
                if (!map.IsWalkable(x + StepX[k], z + StepZ[k])) continue;
                if (k >= 4 && (!map.IsWalkable(x + StepX[k], z) || !map.IsWalkable(x, z + StepZ[k]))) continue; // no cutting corners
                _exits[i] |= (byte)(1 << k);
            }
        }
        _area = new int[count];
        LabelAreas();
    }

    private void LabelAreas()
    {
        Array.Fill(_area, -1);
        int areas = 0;
        for (int first = 0; first < _area.Length; first++)
        {
            if (_area[first] >= 0 || !_map.IsWalkable(first % _n, first / _n)) continue;
            int pending = 0;
            _area[first] = areas;
            _heap[pending++] = first; // the search's own buffer, free until the first search
            while (pending > 0)
            {
                int i = _heap[--pending];
                for (int k = 0; k < 8; k++)
                {
                    int n = i + _offset[k];
                    if ((_exits[i] & (1 << k)) == 0 || _area[n] >= 0) continue;
                    _area[n] = areas;
                    _heap[pending++] = n;
                }
            }
            areas++;
        }
    }

    public WalkabilityMap Map => _map;

    /// <summary>
    /// Fills <paramref name="path"/> with the points to walk through, from near <paramref name="from"/> to
    /// <paramref name="to"/>. Ends that are not walkable, or a goal closed off from the start, move to the nearest cell
    /// that will do, so the path ends as near as one can get. False (and an empty path) when there is nowhere to walk.
    /// </summary>
    /// <param name="thickness">The miasma's thickness per cell (<see cref="MiasmaSimulation.Density"/>).</param>
    public bool Find(Vector2 from, Vector2 to, float[] thickness, MiasmaAversion aversion, List<Vector2> path)
    {
        path.Clear();
        if (thickness.Length != _n * _n) throw new ArgumentException("the miasma's grid and the walkability map differ in size", nameof(thickness));
        int start = NearestWalkableCell(from);
        int goal = start < 0 ? -1 : NearestWalkableCell(to, _area[start]);
        if (goal < 0) return false;
        if (!Search(start, goal, thickness, aversion)) return false;
        Straighten(goal, thickness, aversion, path);
        return true;
    }

    /// <summary>
    /// The point nearest to <paramref name="p"/> that can be walked to from <paramref name="from"/>: itself if its cell
    /// will do, else a cell centre.
    /// </summary>
    public bool NearestReachable(Vector2 from, Vector2 p, out Vector2 point)
    {
        point = p;
        int start = NearestWalkableCell(from);
        int cell = start < 0 ? -1 : NearestWalkableCell(p, _area[start]);
        if (cell < 0) return false;
        if (cell != (int)MathF.Floor(p.Y) * _n + (int)MathF.Floor(p.X) || p.X < 0f || p.X >= _n) point = Centre(cell);
        return true;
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

    private bool Search(int start, int goal, float[] thickness, MiasmaAversion aversion)
    {
        _stamp++;
        _heapCount = 0;
        _seen[start] = _stamp;
        _cost[start] = 0f;
        _parent[start] = -1;
        _goalX = goal % _n;
        _goalZ = goal / _n;
        _priority[start] = Heuristic(start);
        Push(start);
        while (_heapCount > 0)
        {
            int i = Pop();
            if (i == goal) return true;
            _closed[i] = _stamp;
            int exits = _exits[i];
            float here = aversion.ExtraCost(thickness[i]);
            for (int k = 0; k < 8; k++)
            {
                if ((exits & (1 << k)) == 0) continue;
                int n = i + _offset[k];
                if (_closed[n] == _stamp) continue;
                float length = k >= 4 ? Diagonal : 1f;
                float cost = _cost[i] + length * (1f + 0.5f * (here + aversion.ExtraCost(thickness[n])));
                bool known = _seen[n] == _stamp;
                if (known && cost >= _cost[n]) continue;
                _seen[n] = _stamp;
                _cost[n] = cost;
                _parent[n] = i;
                _priority[n] = cost + Heuristic(n);
                if (known) SiftUp(_heapSlot[n]);
                else Push(n);
            }
        }
        return false;
    }

    private int _goalX, _goalZ;

    /// <summary>Distance to the goal over a grid with diagonals: never more than the real cost, so the path is the best.</summary>
    private float Heuristic(int cell)
    {
        int z = cell / _n, dx = Math.Abs(cell - z * _n - _goalX), dz = Math.Abs(z - _goalZ);
        return Math.Max(dx, dz) + (Diagonal - 1f) * Math.Min(dx, dz);
    }

    /// <summary>
    /// Walks the cells found and keeps only the corners: a straight line replaces a stretch when it is walkable and
    /// crosses no thicker miasma than the stretch itself did.
    /// </summary>
    private void Straighten(int goal, float[] thickness, MiasmaAversion aversion, List<Vector2> path)
    {
        int count = 0;
        for (int i = goal; i >= 0; i = _parent[i]) _chain[count++] = i;
        // _chain runs from the goal back to the start.
        int anchor = count - 1;
        path.Add(Centre(_chain[anchor]));
        float worst = aversion.ExtraCost(thickness[_chain[anchor]]);
        for (int k = anchor - 1; k >= 0; k--)
        {
            worst = MathF.Max(worst, aversion.ExtraCost(thickness[_chain[k]]));
            float line = WorstOnLine(Centre(_chain[anchor]), Centre(_chain[k]), thickness, aversion);
            if (line >= 0f && line <= worst + 0.05f) continue;
            anchor = k + 1;
            path.Add(Centre(_chain[anchor]));
            worst = MathF.Max(aversion.ExtraCost(thickness[_chain[anchor]]), aversion.ExtraCost(thickness[_chain[k]]));
        }
        if (count > 1) path.Add(Centre(goal));
    }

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
