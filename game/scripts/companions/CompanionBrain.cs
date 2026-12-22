using System;
using System.Collections.Generic;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Companions;

/// <summary>What the group has been told to do (keys 1 to 4; Valentin, 2026-12-22).</summary>
public enum CompanionOrder
{
    /// <summary>Follow with its own judgement: wanders a little, stops, looks around, goes round the miasma.</summary>
    Free,
    /// <summary>Stay right by the player, also through mist.</summary>
    Close,
    /// <summary>Keep its place behind the player.</summary>
    KeepDistance,
    /// <summary>Go to a point and wait there.</summary>
    GoThere,
}

/// <summary>
/// A companion's mind (Milestone 6): every physics tick decides where it wants to be and fills the
/// <see cref="CharacterCommand"/> of its body, the same controller the player has. Paths come from
/// <see cref="CompanionPathfinder"/>, which knows where the miasma is. Each companion has its own seed, which fixes
/// its side, pace, reaction time, sway and whims: no two walk alike, and the same run always repeats.
/// </summary>
public partial class CompanionBrain : Node
{
    [Export] public MobilityCharacter? Body;
    [Export] public string DisplayName = "Companion";
    [Export] public Color Color = new(0.2f, 0.65f, 0.6f);
    /// <summary>What makes this one different from the others.</summary>
    [Export] public ulong Seed = 1;

    private const float ArriveAt = 0.35f, WaypointAt = 0.5f, StuckCheck = 2f, StuckMoved = 0.5f;

    private readonly RandomNumberGenerator _random = new();
    private readonly List<NVector2> _path = new(64);
    private CompanionGroup? _group;
    private int _next;
    private float _side = 1f, _pace = 1f, _reaction, _swayRate, _swayPhase;
    private float _whimAngle, _whimDistance, _whimLeft, _lookYaw, _lookLeft;
    private float _untilPath, _wait, _time;
    private bool _moving;
    private NVector2 _goal, _orderPoint, _stuckFrom, _detour;
    private float _stuckTime, _detourLeft;

    public CompanionOrder Order { get; private set; } = CompanionOrder.Free;

    /// <summary>With <see cref="CompanionOrder.GoThere"/>: it is where it was sent.</summary>
    public bool Arrived { get; private set; }

    /// <summary>Free and with the player inside the miasma: it is waiting outside.</summary>
    public bool WaitingOutside { get; private set; }

    /// <summary>Times it had to get itself unstuck.</summary>
    public int StuckCount { get; private set; }

    /// <summary>Raised when it hears an order.</summary>
    public event Action? Heard;

    /// <summary>Gone for good: the others no longer make room for it.</summary>
    public bool Gone { get; set; }

    /// <summary>False: it does nothing by itself (fallen).</summary>
    public bool Active { get; set; } = true;

    /// <summary>True: it leaves the miasma before anything else.</summary>
    public bool WantsOut { get; set; }

    public NVector2 Position2D => Body is null ? default : new(Body.GlobalPosition.X, Body.GlobalPosition.Z);

    public override void _Ready()
    {
        ProcessPhysicsPriority = -1; // decides before its body moves
        _random.Seed = Seed;
        _pace = _random.RandfRange(0.94f, 1f);
        _swayRate = _random.RandfRange(0.25f, 0.45f);
        _swayPhase = _random.RandfRange(0f, Mathf.Tau);
    }

    /// <summary>Joins a group. <paramref name="index"/> gives it its side, so two never want the same place.</summary>
    public void Join(CompanionGroup group, int index)
    {
        _group = group;
        _side = index % 2 == 0 ? 1f : -1f;
        _reaction = _random.RandfRange(group.Tuning.ReactionMin, group.Tuning.ReactionMax);
        NewWhim();
        _untilPath = index * 0.13f; // searches take turns
    }

    /// <summary>Gives an order. It reacts after its own reaction time, with a small nod.</summary>
    public void Obey(CompanionOrder order, NVector2 point = default)
    {
        Order = order;
        _orderPoint = point;
        Arrived = false;
        WaitingOutside = false;
        _detourLeft = 0f;
        _wait = _reaction;
        _untilPath = 0f;
        if (Active) Heard?.Invoke();
    }

    /// <summary>Puts it somewhere (level start, coming back after the end), with nothing in mind.</summary>
    public void PlaceAt(Vector3 feet)
    {
        Body!.Teleport(feet);
        _path.Clear();
        _moving = false;
        _untilPath = 0f;
        _detourLeft = 0f;
        ResetStuck();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Body is null || _group?.Leader is null || _group.Finder is null) return;
        if (!Active)
        {
            Body.Command = default;
            return;
        }
        float dt = (float)delta;
        _time += dt;
        NVector2 here = Position2D;
        if (_wait > 0f)
        {
            // It has heard: looks at the player for a moment, then acts.
            _wait -= dt;
            Body.Command = new CharacterCommand { Look = _group.Leader.GlobalPosition - Body.GlobalPosition };
            return;
        }

        _whimLeft -= dt;
        if (_whimLeft <= 0f) NewWhim();
        _detourLeft -= dt;
        _untilPath -= dt;
        if (_untilPath <= 0f)
        {
            _untilPath = _group.Tuning.PathInterval;
            ChooseGoal(here);
        }

        NVector2 along = FollowPath(here, out float remaining);
        UpdateMoving(remaining);
        float amount = 0f;
        bool sprint = false;
        if (_moving && along != NVector2.Zero)
        {
            float leaderSpeed = Order == CompanionOrder.GoThere || WantsOut ? 0f : _group.LeaderVelocity.Length();
            sprint = WantsOut || remaining > _group.Tuning.RunFrom || leaderSpeed > Body.MoveSpeed + 0.5f
                || (Order == CompanionOrder.Close && remaining > 2.5f);
            float top = sprint ? Body.RunSpeed : Body.MoveSpeed;
            // Slows down on arrival, but never below the player's own speed while following.
            amount = Mathf.Clamp(Mathf.Max(remaining / 1.2f, leaderSpeed / top), 0.35f, 1f) * (remaining > 3f ? 1f : _pace);
            along = Sway(here, along, remaining);
        }
        NVector2 move = along * amount + KeepRoom(here);
        if (move.Length() > 1f) move = NVector2.Normalize(move);
        if (move.Length() < 0.08f) move = NVector2.Zero;
        WatchForStuck(here, dt, amount > 0.3f);
        Body.Command = new CharacterCommand
        {
            Move = new Vector3(move.X, 0f, move.Y),
            Sprint = sprint,
            Look = amount > 0f ? Vector3.Zero : LookAround(here, dt),
        };
    }

    // ---- Where to be.

    private void ChooseGoal(NVector2 here)
    {
        CompanionGroup g = _group!;
        CompanionTuning t = g.Tuning;
        CompanionPathfinder finder = g.Finder!;
        WaitingOutside = false;
        MiasmaAversion aversion = Order switch
        {
            CompanionOrder.Close => MiasmaAversion.Bold,
            CompanionOrder.KeepDistance => new MiasmaAversion(0.15f, 4f),
            CompanionOrder.Free => FreeAversion(NVector2.Distance(here, g.LeaderPosition)),
            _ => MiasmaAversion.Careful,
        };
        // A little ahead of where the player is now, so that following does not mean stop and go.
        NVector2 lead = g.LeaderPosition + g.LeaderVelocity * 0.5f;
        NVector2 goal;
        if (WantsOut && g.NearestClear(here, out NVector2 clear)) goal = clear;
        else if (_detourLeft > 0f) goal = _detour;
        else
        {
            goal = Order switch
            {
                CompanionOrder.GoThere => _orderPoint,
                CompanionOrder.Close => lead + Turn(g.LeaderHeading, _side * 125f) * t.CloseDistance,
                CompanionOrder.KeepDistance => lead + Turn(g.LeaderHeading, _side * 160f) * t.KeepDistance,
                _ => FreePlace(here, lead, aversion),
            };
        }
        if (!finder.NearestReachable(here, goal, out _goal) || !finder.Find(here, _goal, g.Thickness, aversion, _path))
        {
            _untilPath = 1f; // no way: do not search the whole map again at once
            return;
        }
        // The first point is the centre of the cell it is in: turning back to it would look odd.
        _next = _path.Count > 1 && finder.IsClear(here, _path[1]) ? 1 : 0;
        _path[^1] = _goal;
    }

    /// <summary>
    /// Careful near the player; the further behind it is left, the less it minds thin miasma. Otherwise, with the player
    /// crossing a long pocket, it would take a detour of tens of metres and be left alone.
    /// </summary>
    private MiasmaAversion FreeAversion(float distance)
    {
        float left = Mathf.Clamp((distance - 8f) / 8f, 0f, 1f);
        MiasmaAversion careful = MiasmaAversion.Careful, bold = MiasmaAversion.Bold;
        return new MiasmaAversion(Mathf.Lerp(careful.Tolerated, bold.Tolerated, left), Mathf.Lerp(careful.PerMetre, bold.PerMetre, left));
    }

    /// <summary>
    /// Its present fancy around the player, or the nearest one that is out of the miasma. With the player inside, it
    /// waits outside (stepping back if the miasma comes to it), unless it is too far behind.
    /// </summary>
    private NVector2 FreePlace(NVector2 here, NVector2 leader, MiasmaAversion aversion)
    {
        CompanionGroup g = _group!;
        for (int k = 0; k < 8; k++)
        {
            // 0, +45, -45, +90...: the closest to what it wanted first.
            float angle = _whimAngle + (k + 1) / 2 * 45f * (k % 2 == 0 ? 1f : -1f);
            NVector2 at = leader + Turn(g.LeaderHeading, angle) * _whimDistance;
            if (g.ThicknessAt(at) <= aversion.Tolerated) return at;
        }
        bool canWait = NVector2.Distance(here, leader) < g.Tuning.FreeWaitsUpTo
            && g.ThicknessAt(g.LeaderPosition) >= g.Tuning.FreeWaitsAt;
        NVector2 clear = here;
        if (!canWait || (g.ThicknessAt(here) > aversion.Tolerated && !g.NearestClear(here, out clear)))
        {
            return leader + Turn(g.LeaderHeading, _whimAngle) * g.Tuning.FreeNear;
        }
        WaitingOutside = true;
        return clear;
    }

    private void NewWhim()
    {
        CompanionTuning t = _group!.Tuning;
        _whimLeft = _random.RandfRange(t.WhimMin, t.WhimMax);
        _whimDistance = _random.RandfRange(t.FreeNear, t.FreeFar);
        // Mostly beside or behind on its own side; now and then a little ahead.
        _whimAngle = _side * (_random.Randf() < 0.25f ? _random.RandfRange(25f, 60f) : _random.RandfRange(75f, 165f));
    }

    // ---- How to get there.

    private NVector2 FollowPath(NVector2 here, out float remaining)
    {
        remaining = 0f;
        if (_path.Count == 0) return NVector2.Zero;
        while (_next < _path.Count - 1 && NVector2.Distance(here, _path[_next]) < WaypointAt) _next++;
        NVector2 to = _path[_next] - here;
        remaining = to.Length();
        NVector2 along = remaining > 1e-3f ? to / remaining : NVector2.Zero;
        for (int k = _next + 1; k < _path.Count; k++) remaining += NVector2.Distance(_path[k - 1], _path[k]);
        return along;
    }

    /// <summary>Starts only when its place is some way off and stops on it: no shuffling on the spot.</summary>
    private void UpdateMoving(float remaining)
    {
        bool sent = Order == CompanionOrder.GoThere && !WantsOut && _detourLeft <= 0f && _path.Count > 0;
        if (_moving)
        {
            if (remaining >= ArriveAt) return;
            _moving = false;
            Arrived = sent;
            return;
        }
        float from = Order switch
        {
            CompanionOrder.Free when !WaitingOutside => 1.5f,
            CompanionOrder.KeepDistance => 1f,
            _ => 0.7f,
        };
        if (WantsOut) from = ArriveAt;
        if (remaining <= from)
        {
            Arrived = sent;
            return;
        }
        _moving = true;
        Arrived = false;
        ResetStuck();
        // The player sets off: each one notices in its own time.
        if (Order != CompanionOrder.GoThere && !WantsOut) _wait = _reaction * 0.7f;
    }

    /// <summary>A slight weave of its own, only with room to spare: nobody walks along a ruler.</summary>
    private NVector2 Sway(NVector2 here, NVector2 along, float remaining)
    {
        if (remaining < 1.5f) return along;
        NVector2 swayed = Turn(along, 11f * Mathf.Sin(_swayPhase + _time * _swayRate * Mathf.Tau));
        return _group!.Finder!.IsClear(here, here + swayed * 1.2f) ? swayed : along;
    }

    /// <summary>Keeps its distance to the player and the others, and steps aside when the player walks at it.</summary>
    private NVector2 KeepRoom(NVector2 here)
    {
        CompanionGroup g = _group!;
        NVector2 push = AwayFrom(here, g.LeaderPosition);
        foreach (CompanionBrain other in g.Members)
        {
            if (other != this && !other.Gone) push += AwayFrom(here, other.Position2D);
        }
        NVector2 toMe = here - g.LeaderPosition, v = g.LeaderVelocity;
        float distance = toMe.Length();
        if (v.Length() > 1f && distance is < 2.4f and > 1e-3f)
        {
            NVector2 heading = NVector2.Normalize(v);
            if (NVector2.Dot(heading, toMe / distance) > 0.75f)
            {
                float side = heading.X * toMe.Y - heading.Y * toMe.X;
                if (Mathf.Abs(side) < 0.05f) side = _side;
                push += Turn(heading, side > 0f ? 90f : -90f) * 0.9f;
            }
        }
        return push;
    }

    private NVector2 AwayFrom(NVector2 here, NVector2 other)
    {
        NVector2 away = here - other;
        float d = away.Length(), room = _group!.Tuning.PersonalSpace;
        if (d >= room) return NVector2.Zero;
        away = d > 1e-3f ? away / d : Turn(_group.LeaderHeading, _side * 90f);
        return away * ((room - d) / room * 1.5f);
    }

    /// <summary>
    /// Wanting to move and not moving: look for another path from somewhere near. It never jumps through space.
    /// </summary>
    private void WatchForStuck(NVector2 here, float dt, bool wantsToMove)
    {
        if (!wantsToMove)
        {
            ResetStuck();
            return;
        }
        _stuckTime += dt;
        if (_stuckTime < StuckCheck) return;
        bool stuck = NVector2.Distance(here, _stuckFrom) < StuckMoved;
        ResetStuck();
        if (!stuck) return;
        StuckCount++;
        _untilPath = 0f;
        for (int k = 0; k < 6; k++)
        {
            NVector2 near = here + Turn(NVector2.UnitX, _random.RandfRange(0f, 360f)) * _random.RandfRange(1.2f, 2.5f);
            if (!_group!.Finder!.IsClear(near, near)) continue;
            _detour = near;
            _detourLeft = 1.2f;
            return;
        }
    }

    private void ResetStuck()
    {
        _stuckTime = 0f;
        _stuckFrom = Position2D;
    }

    /// <summary>Standing still: glances around, about the way the player is; right by the player it mostly minds them.</summary>
    private Vector3 LookAround(NVector2 here, float dt)
    {
        _lookLeft -= dt;
        if (_lookLeft <= 0f)
        {
            _lookLeft = _random.RandfRange(1.5f, 4f);
            _lookYaw = _random.RandfRange(-110f, 110f);
        }
        NVector2 look = Turn(_group!.LeaderPosition - here, Order == CompanionOrder.Close ? _lookYaw * 0.3f : _lookYaw);
        return new Vector3(look.X, 0f, look.Y);
    }

    private static NVector2 Turn(NVector2 v, float degrees)
    {
        (float sin, float cos) = Mathf.SinCos(Mathf.DegToRad(degrees));
        return new NVector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}
