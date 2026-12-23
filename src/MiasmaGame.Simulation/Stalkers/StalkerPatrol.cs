using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>
/// Where a stalker goes with nobody about: from place to place, more often to where the world is determined (refuges,
/// lanterns), not back to where it has just been. The same seed always goes the same way.
/// </summary>
public sealed class StalkerPatrol
{
    private const float Every = 7f, Apart = 4f, Nearest = 7f, SeesAround = 10f, Forgets = 120f;

    private readonly StalkerTuning _tuning;
    private readonly DeterministicRandom _random;
    private readonly List<(Vector3 At, float Draw)> _places = [];
    private readonly float[] _been;

    /// <param name="refuges">Places it always knows about.</param>
    public StalkerPatrol(CompanionPathfinder finder, Vector3 from, MiasmaGrid grid, IEnumerable<Vector2> refuges, StalkerTuning tuning, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(finder);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(refuges);
        (_tuning, Finder) = (tuning, finder);
        _random = new DeterministicRandom(seed);
        foreach (Vector2 refuge in refuges) Add(refuge, 1f);
        for (float z = Every * 0.5f; z < finder.Map.Cells; z += Every)
        {
            for (float x = Every * 0.5f; x < finder.Map.Cells; x += Every)
            {
                // Within its square, where the pull is strongest.
                var best = new Vector2(x, z);
                foreach ((float dx, float dz) in (ReadOnlySpan<(float, float)>)[(-2f, 0f), (2f, 0f), (0f, -2f), (0f, 2f)])
                {
                    var p = new Vector2(x + dx, z + dz);
                    if (Determined(p) > Determined(best) + 0.01f) best = p;
                }
                Add(best, Determined(best));
            }
        }
        _been = new float[_places.Count];
        Array.Fill(_been, -Forgets);

        float Determined(Vector2 p)
        {
            var (x, z) = MiasmaGrid.CellOf(p);
            return grid.Contains(x, z) ? grid.Determination[grid.Index(x, z)] : 0f;
        }

        void Add(Vector2 p, float determined)
        {
            if (!finder.NearestReachable(from, finder.Surfaces.OnGround(p), out Vector3 at) || Vector2.Distance(new(at.X, at.Z), p) > Apart) return;
            foreach ((Vector3 other, _) in _places)
            {
                if (Vector3.Distance(other, at) < Apart) return;
            }
            _places.Add((at, 1f + tuning.Drawn * determined));
        }
    }

    public CompanionPathfinder Finder { get; }

    public IReadOnlyList<(Vector3 At, float Draw)> Places => _places;

    /// <summary>The next place, from where it is now.</summary>
    public Vector3? Next(Vector3 from, float now)
    {
        (int best, float most) = (-1, 0f);
        for (int k = 0; k < _places.Count; k++)
        {
            float far = Vector3.Distance(from, _places[k].At), chance = _random.Range(0.4f, 1f);
            if (far < Nearest) continue;
            float score = _places[k].Draw * chance * Math.Clamp((now - _been[k]) / Forgets, 0.02f, 1f) / (1f + far / 25f);
            if (score > most) (best, most) = (k, score);
        }
        if (best < 0) return null;
        // What is around it is seen on the way: it does not hang about one lantern.
        for (int k = 0; k < _places.Count; k++)
        {
            if (Vector3.Distance(_places[k].At, _places[best].At) < SeesAround) _been[k] = now;
        }
        return _places[best].At;
    }

    /// <summary>A place well away from here.</summary>
    public Vector3? Away(Vector3 from)
    {
        (Vector3? best, float most) = (null, 0f);
        foreach ((Vector3 at, _) in _places)
        {
            // Some twenty-five metres is far enough; chance says which.
            float score = MathF.Min(25f, Vector3.Distance(from, at)) * _random.Range(0.8f, 1f);
            if (score > most) (best, most) = (at, score);
        }
        return best;
    }

    public float Stays() => _random.Range(_tuning.StaysMin, _tuning.StaysMax);

    /// <summary>-1..1, for whatever else it leaves to chance.</summary>
    public float Chance() => _random.Range(-1f, 1f);
}
