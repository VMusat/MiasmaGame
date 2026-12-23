using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>
/// How a stalker gets about: finds the way, turns into it as well as its speed lets it and only ever moves the way it
/// faces. Whoever has the body moves it and says every step where it really ended up.
/// </summary>
public sealed class StalkerWalk
{
    private const float WaypointAt = 0.7f, ArrivesAt = 0.8f, LooksAgainEvery = 1.5f, GoalMoved = 1.5f, StuckAfter = 1.5f, StuckWithin = 0.35f;

    private readonly StalkerTuning _tuning;
    private readonly float[] _noMiasma; // it is at home in it
    private readonly List<PathStep> _path = new(64);
    private Vector3? _goal;
    private Vector2 _stuckFrom;
    private int _next;
    private float _sinceLooked, _stuckFor;

    public StalkerWalk(WalkSurfaces surfaces, StalkerTuning tuning)
    {
        ArgumentNullException.ThrowIfNull(surfaces);
        ArgumentNullException.ThrowIfNull(tuning);
        _tuning = tuning;
        Finder = new CompanionPathfinder(surfaces, new WalkerAbility(tuning.StepUp, tuning.StepUp, tuning.DropDown, Narrow: false));
        _noMiasma = new float[surfaces.GroundNodes];
    }

    /// <summary>The body is about 0.4 m to each side and long: it keeps further from trunks than people do.</summary>
    public static WalkSurfaces SurfacesOf(WorldData world) => new(world, new WalkabilityMap(world, characterRadius: 0.75f));

    public CompanionPathfinder Finder { get; }
    public float Yaw { get; private set; }
    public float Speed { get; private set; }
    /// <summary>It is where it was going, or as near as it can get.</summary>
    public bool Arrived { get; private set; } = true;
    /// <summary>The way ends short of where it was going.</summary>
    public bool FallsShort { get; private set; }
    /// <summary>Times it stood trying to move.</summary>
    public int StuckCount { get; private set; }
    public IReadOnlyList<PathStep> Path => _path;

    public Vector2 Facing => new(-MathF.Sin(Yaw), -MathF.Cos(Yaw));

    public void Place(float yaw)
    {
        (Yaw, Speed, Arrived) = (yaw, 0f, true);
        _path.Clear();
        _goal = null;
    }

    /// <summary>Yaw (radians, 0 = -Z, left positive) that faces a way.</summary>
    public static float YawOf(Vector2 way) => MathF.Atan2(-way.X, -way.Y);

    public static float Angle(float a) => MathF.IEEERemainder(a, MathF.Tau);

    /// <summary>Moves on: to a goal if there is one, else it stands and turns to face something, if given.</summary>
    /// <returns>The velocity over the ground (X, Z).</returns>
    public Vector2 Update(float dt, Vector3 feet, Vector3? goal, float speed, Vector2? face, bool direct = false)
    {
        var here = new Vector2(feet.X, feet.Z);
        Vector2? to = null;
        if (direct && goal is { } ahead)
        {
            to = new Vector2(ahead.X, ahead.Z);
            _path.Clear();
            _goal = null;
            (Arrived, FallsShort, _stuckFor) = (false, false, 0f);
        }
        else if (goal is { } wanted) to = Follow(dt, feet, here, wanted);
        else
        {
            _goal = null;
            _stuckFor = 0f;
        }
        Vector2 way = to is { } next ? next - here : face is { } f ? f - here : default;
        float off = way.LengthSquared() > 0.01f ? Angle(YawOf(way) - Yaw) : 0f;
        float most = MathF.Min(_tuning.TurnStanding, _tuning.Grip / MathF.Max(0.5f, Speed)) * dt;
        Yaw = Angle(Yaw + Math.Clamp(off, -most, most));
        // It slows into what it cannot turn to at speed, and to stop where it is going.
        float target = 0f;
        if (to is not null)
        {
            target = speed * Math.Clamp(1.15f - MathF.Abs(off) / 1.2f, 0.12f, 1f);
            if (!direct && _next >= _path.Count - 1) target = MathF.Min(target, MathF.Sqrt(2f * 0.6f * _tuning.Acceleration * way.Length()));
        }
        Speed += Math.Clamp(target - Speed, -1.4f * _tuning.Acceleration * dt, _tuning.Acceleration * dt);
        return Facing * Speed;
    }

    /// <summary>In the air: where it leapt to, whatever it would rather do now.</summary>
    public Vector2 Fly(Vector2 velocity)
    {
        (Yaw, Speed) = (YawOf(velocity), velocity.Length());
        _path.Clear();
        _goal = null;
        return velocity;
    }

    /// <summary>On its feet again: most of the run is gone.</summary>
    public void Land() => Speed *= 0.4f;

    private Vector2? Follow(float dt, Vector3 feet, Vector2 here, Vector3 goal)
    {
        _sinceLooked += dt;
        bool moved = _goal is not { } before || Vector3.Distance(before, goal) > GoalMoved;
        if (moved || !Arrived && _sinceLooked > LooksAgainEvery)
        {
            if (moved) (_stuckFrom, _stuckFor) = (here, 0f);
            _goal = goal;
            _sinceLooked = 0f;
            PathResult found = Finder.Find(feet, goal, _noMiasma, default, _path);
            FallsShort = found != PathResult.Full;
            // The first point is the middle of its own cell: going back to it would be a stutter.
            _next = _path.Count > 1 && !_path[0].Raised && !_path[1].Raised && Finder.IsClear(here, _path[1].Flat) ? 1 : 0;
            Arrived = found == PathResult.None;
        }
        if (Arrived) return null;
        while (_next < _path.Count - 1 && Vector2.Distance(here, _path[_next].Flat) < WaypointAt) _next++;
        if (_next >= _path.Count || _next == _path.Count - 1 && Vector2.Distance(here, _path[_next].Flat) < ArrivesAt)
        {
            Arrived = true;
            return null;
        }
        _stuckFor += dt;
        if (Vector2.Distance(here, _stuckFrom) > StuckWithin) (_stuckFrom, _stuckFor) = (here, 0f);
        else if (_stuckFor > StuckAfter)
        {
            StuckCount++;
            _stuckFor = 0f;
            Arrived = FallsShort = true; // it gives that place up
            return null;
        }
        return _path[_next].Flat;
    }
}
