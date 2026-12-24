using System;
using System.Collections.Generic;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation;
using MiasmaGame.World;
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
/// <see cref="CompanionPathfinder"/>, which knows where the miasma is. How it goes about it all depends on who it is
/// (<see cref="CompanionSheet"/>).
/// </summary>
public partial class CompanionBrain : Node
{
    [Export] public MobilityCharacter? Body;
    /// <summary>Who it is: made by hand or by chance. None: as plain as can be.</summary>
    [Export] public CompanionProfile? Profile;

    public CompanionSheet Sheet { get; private set; } = new("Companion", CompanionTrade.None, CompanionStats.Plain);

    /// <summary>How it really is, quirk included.</summary>
    public CompanionStats Stats { get; private set; } = CompanionStats.Plain;

    public string DisplayName => Sheet.Name;

    public Color Color => CompanionPalette.Of(Sheet.Look);

    /// <summary>Does the player know about its quirk?</summary>
    public bool QuirkKnown { get; private set; } = true;

    /// <summary>It is somebody else now.</summary>
    public event Action? Changed;

    private const float ArriveAt = 0.35f, WaypointAt = 0.5f, TakeOffAt = 0.3f, LinkPatience = 2.5f, StuckCheck = 2f, StuckMoved = 0.5f;

    private readonly RandomNumberGenerator _random = new();
    private readonly List<PathStep> _path = new(64);
    private CompanionGroup? _group;
    private int _next;
    private float _side = 1f, _pace = 1f, _reaction, _slack = 1f, _balkedUntil, _onNarrowFor, _swayRate, _swayPhase;
    private float _whimAngle, _whimDistance, _whimLeft, _lookYaw, _lookLeft;
    private float _untilPath, _wait, _time;
    private bool _moving;
    private int _orders;
    private NVector2 _stuckFrom, _detour;
    private Vector3 _orderPoint;
    private float _stuckTime, _detourLeft;
    private float _stopShort, _linkTime, _jumpAgain, _noWayFor;
    private int _raisedAt = -1;

    public CompanionOrder Order { get; private set; } = CompanionOrder.Free;

    /// <summary>It knows that a stalker is hunting. Where it was sent it stays; otherwise the timid run and the rest come to the player.</summary>
    public bool Alarmed => _alarmedFor > 1.1f - 0.9f * Stats.Awareness && Order != CompanionOrder.GoThere && !Led;

    /// <summary>It is running away from it.</summary>
    public bool Fleeing => Alarmed && Stats.Combat == CombatAttitude.Flees;

    private float _alarmedFor;

    /// <summary>What it goes by now: with a stalker about, close to the player.</summary>
    private CompanionOrder Follows => Alarmed ? CompanionOrder.Close : Order;

    /// <summary>With <see cref="CompanionOrder.GoThere"/>: it is where it was sent.</summary>
    public bool Arrived { get; private set; }

    /// <summary>Free and with the player inside the miasma: it is waiting outside.</summary>
    public bool WaitingOutside { get; private set; }

    /// <summary>Its own paths: what it can do is not what the others can.</summary>
    public CompanionPathfinder? Finder { get; private set; }

    /// <summary>It stands on a log or a rock.</summary>
    public bool Raised => _raisedAt >= 0;

    /// <summary>It cannot get to the player and waits where the way ends.</summary>
    public bool NoWay { get; private set; }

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

    /// <summary>It stays where it is until the player comes for it.</summary>
    public bool Waiting { get; set; }

    public NVector2 Position2D => Body is null ? default : new(Body.GlobalPosition.X, Body.GlobalPosition.Z);

    public override void _Ready()
    {
        ProcessPhysicsPriority = -1; // decides before its body moves
    }

    /// <summary>Joins a group. <paramref name="index"/> gives it its side, so two never want the same place.</summary>
    public void Join(CompanionGroup group, int index)
    {
        _group = group;
        _side = index % 2 == 0 ? 1f : -1f;
        Become(Sheet);
        _untilPath = index * 0.13f; // searches take turns
    }

    /// <summary>
    /// Takes on somebody's character. Its seed fixes its pace, reaction time, sway and whims: no two walk alike, and the
    /// same run always repeats.
    /// </summary>
    public void Become(CompanionSheet sheet)
    {
        _dodge = null;
        Sheet = sheet;
        Stats = sheet.Effective;
        QuirkKnown = !sheet.QuirkHidden;
        SetAbility(sheet.Ability);
        _sawNoWay = float.NegativeInfinity;
        Body!.MoveSpeed = Stats.Walk;
        Body.RunSpeed = Stats.Run;
        Body.JumpHeight = Stats.Jump;
        Body.MaxLedgeHeight = Stats.Climb;
        Body.BalanceEnabled = false; // on a log, its nerves decide (Unease)
        Body.Weight.StumbleRise = float.MaxValue; // it does not choose where it runs: no tripping
        Body.Weight.SlipDegrees = 90f;
        BeLed(false);
        Body.MaxHangHeight = 0f; // only the player pulls itself up from high edges
        Body.MaxStamina = Mathf.Lerp(60f, 140f, Stats.Stamina);
        Body.LedgeClimbEnabled = Stats.Climb >= Body.MinLedgeHeight;
        Body.ApplySettings();
        _random.Seed = sheet.Seed;
        _pace = _random.RandfRange(0.94f, 1f);
        _swayRate = _random.RandfRange(0.25f, 0.45f);
        _swayPhase = _random.RandfRange(0f, Mathf.Tau);
        // From a quarter of the usual time (very disciplined) to four times as long.
        _slack = Mathf.Pow(4f, 2f * (0.5f - Stats.Discipline));
        _reaction = _slack * _random.RandfRange(_group!.Tuning.ReactionMin, _group.Tuning.ReactionMax);
        NewWhim();
        Changed?.Invoke();
    }

    /// <summary>The quirk has just mattered: from now on the player knows, if they did not.</summary>
    public void ShowQuirk(CompanionQuirk quirk)
    {
        if (QuirkKnown || Sheet.Quirk != quirk) return;
        QuirkKnown = true;
        _group!.OnQuirkFound(this);
    }

    /// <summary>What it can get over: from now on its paths take it into account.</summary>
    public void SetAbility(WalkerAbility ability) => Finder = new CompanionPathfinder(_group!.Surfaces!, ability);

    /// <summary>Gives an order. It reacts after its own reaction time, with a small nod.</summary>
    public void Obey(CompanionOrder order, Vector3 point = default)
    {
        Order = order;
        _orderPoint = point;
        Arrived = false;
        WaitingOutside = NoWay = false;
        _noWayFor = 0f;
        _detourLeft = 0f;
        _wait = _reaction;
        _untilPath = 0f;
        if (!Active) return;
        Heard?.Invoke();
        if (_orders++ < 1) return; // the first time could be chance
        ShowQuirk(CompanionQuirk.AbsentMinded);
        ShowQuirk(CompanionQuirk.Steady);
    }

    /// <summary>
    /// Away from something that comes for it, for a moment, once it has noticed (the watchful, sooner). Not where it was
    /// told to stay, nor from up on something.
    /// </summary>
    public void StepBack(NVector2 to, float seconds, float notices)
    {
        if (Order == CompanionOrder.GoThere || Raised || Led || Waiting) return;
        (_backTo, _backIn, _backFor) = (to, notices, seconds);
    }

    private NVector2 _backTo;
    private float _backIn = -1f, _backFor, _backLeft;

    /// <summary>Puts it somewhere (level start, coming back after the end), with nothing in mind.</summary>
    public void PlaceAt(Vector3 feet)
    {
        Body!.Teleport(feet);
        _path.Clear();
        _raisedAt = -1;
        NoWay = false;
        Unease.Reset();
        Body.Sway = Vector3.Zero;
        BeLed(false);
        _noWayFor = _linkTime = 0f;
        _moving = false;
        _untilPath = 0f;
        _detourLeft = 0f;
        ResetStuck();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Body is null || _group?.Leader is null || Finder is null) return;
        if (!Active)
        {
            Body.Command = default;
            return;
        }
        if (Waiting)
        {
            Body.Command = new CharacterCommand { Look = _group.Leader.GlobalPosition - Body.GlobalPosition };
            return;
        }
        float dt = (float)delta;
        _time += dt;
        NVector2 here = Position2D;
        bool grounded = Body.State == MobilityState.Grounded;
        if (grounded) _raisedAt = _group.Surfaces!.RaisedAt(CompanionGroup.Core(Body.GlobalPosition));
        if (Body.State == MobilityState.Hanging)
        {
            // Holds on and waits for a hand; what it was up to, later.
            Body.Command = default;
            _path.Clear();
            _untilPath = _linkTime = _called = 0f; // whoever called has it by the hand
            _moving = false;
            ResetStuck();
            return;
        }
        if (Body.Weight.Down)
        {
            Body.Command = default;
            return;
        }
        if (grounded && !OnNarrow && _linkTime <= 0f && StepsAside(dt, here)) return;
        _called -= dt;
        bool calm = !Alarmed;
        _alarmedFor = _group.InDanger ? _alarmedFor + dt : 0f;
        if (calm && Alarmed) (_untilPath, _wait) = (0f, 0f);
        if (UpdateNerves(dt, here, grounded)) return;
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
        if (_backIn >= 0f && (_backIn -= dt) < 0f)
        {
            (_detour, _detourLeft, _untilPath, _moving, _backLeft) = (_backTo, _backFor, 0f, true, _backFor);
        }
        // Half way up or down it finishes that first.
        if (_untilPath <= 0f && grounded && _linkTime <= 0f)
        {
            _untilPath = _group.Tuning.PathInterval;
            ChooseGoal(here);
        }
        _backLeft -= dt;
        if (_backLeft <= 0f) UpdateNoWay(dt, here); // stepping back does not make it forget that it has no way across
        if (OnNarrow && (_onNarrowFor += dt) > 2f) ShowQuirk(CompanionQuirk.SureFooted);

        NVector2 along = FollowPath(here, out float remaining);
        UpdateMoving(remaining);
        float amount = 0f;
        bool sprint = false;
        if (_moving && along != NVector2.Zero)
        {
            float leaderSpeed = Order == CompanionOrder.GoThere || WantsOut ? 0f : _group.LeaderVelocity.Length();
            sprint = WantsOut || remaining > _group.Tuning.RunFrom || leaderSpeed > Body.MoveSpeed + 0.05f
                || (Follows == CompanionOrder.Close && remaining > (Alarmed ? 1f : 2.5f));
            sprint &= !Body.Stamina.Winded;
            float top = sprint ? Body.RunSpeed : Body.MoveSpeed;
            // Slows down on arrival, but never below the player's own speed while following.
            amount = Mathf.Clamp(Mathf.Max(remaining / 1.2f, leaderSpeed / top), 0.35f, 1f) * (remaining > 3f ? 1f : _pace);
            if (OnNarrow || NextIsNarrow)
            {
                sprint = false;
                amount *= Mathf.Lerp(1f, 0.4f, Mathf.Max(Stats.Clumsiness, Unease.Value));
            }
            if (_linkTime <= 0f) along = Sway(here, along, remaining);
        }
        bool jump = TakeLink(here, dt, grounded, ref along, ref amount, ref sprint);
        NVector2 room = _linkTime > 0f ? NVector2.Zero : KeepRoom(here);
        // On a log there is no stepping aside: only forwards or back.
        if (OnNarrow) room = Along * NVector2.Dot(room, Along) * 0.5f;
        NVector2 move = along * amount + room;
        if (move.Length() > 1f) move = NVector2.Normalize(move);
        if (move.Length() < 0.08f) move = NVector2.Zero;
        WatchForStuck(here, dt, amount > 0.3f);
        Body.Command = new CharacterCommand
        {
            Move = new Vector3(move.X, 0f, move.Y),
            Sprint = sprint,
            JumpPressed = jump,
            Look = amount > 0f ? Vector3.Zero : LookAround(here, dt),
            Steady = OnNarrow, // shown by the body
        };
    }

    private CompanionDodge? _dodge;

    /// <summary>It gets out of a stalker's way, or stands there frozen.</summary>
    private bool StepsAside(float dt, NVector2 here)
    {
        _dodge ??= new CompanionDodge(Stats, Sheet.Seed);
        bool frozen = _dodge.Frozen;
        if (_dodge.Update(dt, here, _group!.StrikeAt(here), CostOf) is not { } way) return false;
        if (_dodge.Frozen && !frozen) _group.Freezes(this);
        Body!.Command = new CharacterCommand { Move = new Vector3(way.X, 0f, way.Y), Sprint = !Body.Stamina.Winded };
        _untilPath = 0f; // it is not where it was
        return true;
        float CostOf(NVector2 to) => Finder!.IsClear(here, to) ? 3f * Mathf.Max(0f, _group.ThicknessAt(to) - _group.ThicknessAt(here)) : float.PositiveInfinity;
    }

    // ---- Where to be.

    private void ChooseGoal(NVector2 here)
    {
        CompanionGroup g = _group!;
        CompanionTuning t = g.Tuning;
        CompanionPathfinder finder = Finder!;
        _stopShort = 0f;
        WaitingOutside = false;
        MiasmaAversion aversion = Follows switch
        {
            CompanionOrder.Close => MiasmaAversion.Bold,
            CompanionOrder.KeepDistance => new MiasmaAversion(0.15f, 4f),
            CompanionOrder.Free => FreeAversion(NVector2.Distance(here, g.LeaderPosition)),
            _ => MiasmaAversion.Careful,
        };
        aversion = Sheet.Mind(aversion);
        // A little ahead of where the player is now, so that following does not mean stop and go.
        NVector2 lead = g.LeaderPosition + g.LeaderVelocity * 0.5f;
        NVector2 goal;
        Vector3? exact = null;
        bool follows = false;
        if (WantsOut && g.NearestClear(here, out NVector2 clear)) goal = clear;
        else if (_detourLeft > 0f) goal = _detour;
        else if (_called > 0f)
        {
            goal = new NVector2(_calledTo.X, _calledTo.Z);
        }
        else if (Fleeing) goal = Away(here);
        else if (Led)
        {
            goal = default;
            exact = g.LeaderFeet;
            follows = true;
            _stopShort = 1.3f;
        }
        else if (Order == CompanionOrder.GoThere)
        {
            goal = default;
            exact = _orderPoint;
        }
        else if (g.LeaderRaisedAt >= 0)
        {
            // The player is up on something: behind them, one after the other, wherever the path then runs.
            goal = default;
            exact = g.LeaderFeet;
            follows = true;
            _stopShort = QueueGap(t);
        }
        else
        {
            follows = true;
            goal = Follows switch
            {
                CompanionOrder.Close => lead + Turn(g.LeaderHeading, _side * 125f) * t.CloseDistance,
                CompanionOrder.KeepDistance => lead + Turn(g.LeaderHeading, _side * 160f) * t.KeepDistance,
                _ => FreePlace(here, lead, aversion),
            };
        }
        System.Numerics.Vector3 feet = CompanionGroup.Core(Body!.GlobalPosition), to = CompanionGroup.Core(exact ?? g.OnGround(goal));
        if (exact is null && finder.NearestReachable(feet, to, out System.Numerics.Vector3 near)) to = near;
        // With no way to the player it stays put, even if the miasma opens for a moment: it would be caught half way.
        if (follows && NoWay && _backLeft <= 0f && NVector2.Distance(g.LeaderPosition, _noWayLeader) < 4f)
        {
            if (g.ThicknessAt(here) <= MiasmaAversion.Careful.Tolerated)
            {
                _path.Clear();
                return;
            }
            if (g.NearestClear(here, out NVector2 back))
            {
                to = CompanionGroup.Core(g.OnGround(back));
                follows = false;
                _stopShort = 0f;
            }
        }
        // Following, it does not go off on a detour that leaves the player alone; sent somewhere, it does.
        Leash leash = follows
            ? new Leash(g.LeaderPosition, Mathf.Max(t.DetourUpTo, NVector2.Distance(here, g.LeaderPosition) + 2f))
            : default;
        PathResult result = finder.Find(feet, to, g.Thickness, aversion, _path, leash);
        _partial = result != PathResult.Full || (NoWay && !follows && Order != CompanionOrder.GoThere);
        if (_partial) _stopShort = 0f;
        if (result == PathResult.None)
        {
            _untilPath = 1f; // do not search the whole map again at once
            return;
        }
        // The first point is the middle of the cell it is in: turning back to it would look odd.
        bool skip = _path.Count > 1 && (_path[0].Raised
            ? _path[1].Kind == StepKind.Walk
            : !_path[1].Raised && finder.IsClear(here, _path[1].Flat));
        _next = skip ? 1 : 0;
        // Its exact place, unless it is up on something (the points there are where one stands).
        if (!_partial && !_path[^1].Raised) _path[^1] = _path[^1] with { Position = to };
    }

    // ---- Nerves and helping hands.

    /// <summary>On a log over a drop: how near it is to falling.</summary>
    public CompanionUnease Unease { get; } = new();

    /// <summary>The player is taking it across something it would not dare alone.</summary>
    public bool Led { get; private set; }

    /// <summary>Not long ago it saw no way after the player: once they are back by its side, they can take it.</summary>
    public bool WouldBeLed => !Led && _time - _sawNoWay < 60f;

    private float _sawNoWay = float.NegativeInfinity;
    private float _called, _ledFor, _offFor;
    private Vector3 _calledTo;
    private bool _ledOverIt;

    /// <summary>The player beckons it to a place (the foot of a wall), for a moment.</summary>
    public void Call(Vector3 to)
    {
        if (_called <= 0f || _calledTo.DistanceTo(to) > 0.6f) _untilPath = 0f;
        _called = 0.5f;
        _calledTo = to;
        _wait = 0f;
        NoWay = false;
        _noWayFor = 0f;
    }

    /// <summary>With the player by its side it dares: right behind them, wherever they go, until the log is over.</summary>
    public void BeLed(bool led)
    {
        if (Led == led) return;
        Led = led;
        _ledFor = _offFor = 0f;
        _ledOverIt = false;
        SetAbility(led ? Sheet.Ability with { Narrow = true, NarrowCost = 0f } : Sheet.Ability);
        NoWay = false;
        _noWayFor = 0f;
        _untilPath = 0f;
        if (led) Heard?.Invoke();
    }

    /// <summary>True if it has just lost its balance.</summary>
    private bool UpdateNerves(float dt, NVector2 here, bool grounded)
    {
        float away = NVector2.Distance(here, _group!.LeaderPosition);
        if (Led)
        {
            _ledFor += dt;
            _ledOverIt |= OnNarrow;
            _offFor = _ledOverIt && !Raised && _group.LeaderRaisedAt < 0 ? _offFor + dt : 0f;
            if (_offFor > 2f) _sawNoWay = float.NegativeInfinity;
            // Never half way: without the player's word it could not take another step up there.
            if (_offFor > 2f || away > 12f && !Raised || !_ledOverIt && _ledFor > 25f) BeLed(false);
        }
        bool exposed = OnNarrow && grounded && _group.DropBelow(_raisedAt) > 1.2f;
        if (!exposed)
        {
            Unease.Reset();
            Body!.Sway = Vector3.Zero;
            return false;
        }
        bool hurried = away > _group.Tuning.HurriesFrom || away < 14f && _group.LeaderVelocity.Length() > 5.2f;
        // Taken across against its fears it is worse on its feet than it would be.
        Unease.Update(dt, Led ? Mathf.Max(Stats.Clumsiness, 0.6f) : Stats.Clumsiness, hurried);
        if (Unease.Warns) _group.OnSaid(this, "wait, slowly!");
        NVector2 along = Along;
        var side = new Vector3(-along.Y, 0f, along.X) * (Mathf.Sin(_time * 0.8f + _swayPhase) >= 0f ? 1f : -1f);
        Body!.Sway = new Vector3(-along.Y, 0f, along.X) * (Unease.Value * Mathf.Sin(_time * 3.2f + _swayPhase));
        if (!Unease.Falls) return false;
        Unease.Reset();
        Body.Sway = Vector3.Zero;
        BeLed(false);
        bool caught = Body.LoseBalance(side);
        _group.OnSaid(this, caught ? "help, I'm slipping!" : "aaah!");
        return true;
    }

    /// <summary>Where it runs to from a stalker: as far from it as it gets, not into the miasma, nor out of the player's sight for good.</summary>
    private NVector2 Away(NVector2 here)
    {
        CompanionGroup g = _group!;
        NVector2 away = here - g.DangerAt;
        float gap = away.Length();
        if (gap > g.Tuning.FleesTo) return here;
        away = gap > 0.1f ? away / gap : NVector2.UnitX;
        (NVector2 best, float most) = (g.LeaderPosition, 0f);
        for (int k = 0; k < 9; k++)
        {
            NVector2 way = Turn(away, (k + 1) / 2 * 25f * (k % 2 == 0 ? 1f : -1f));
            for (float far = 9f; far > 2f; far -= 3f)
            {
                NVector2 at = here + way * far;
                if (g.ThicknessAt(at) > 0.1f || !Finder!.IsClear(here, at)) continue;
                float score = far - 0.7f * k - 2f * Mathf.Max(0f, NVector2.Distance(at, g.LeaderPosition) - g.Tuning.FleesUpTo);
                if (score > most) (best, most) = (at, score);
                break;
            }
        }
        return best;
    }

    private bool _partial;
    private NVector2 _noWayLeader;

    /// <summary>How far behind the player it keeps on a log: one after the other.</summary>
    private float QueueGap(CompanionTuning t)
    {
        float first = Order == CompanionOrder.KeepDistance ? t.KeepDistance * 0.7f : t.CloseDistance;
        return first + (_side > 0f ? 0f : 1.6f);
    }

    /// <summary>Notices, after a moment, that it cannot follow; and that it can again.</summary>
    private void UpdateNoWay(float dt, NVector2 here)
    {
        if (NoWay && NVector2.Distance(_group!.LeaderPosition, _noWayLeader) >= 4f && !_partial) _noWayFor = 0f;
        bool cannot = _partial && Order != CompanionOrder.GoThere && !WantsOut && !_moving
            && NVector2.Distance(here, _group!.LeaderPosition) > _group.Tuning.FreeFar + 1f;
        _noWayFor = cannot ? _noWayFor + dt : _partial ? _noWayFor : 0f;
        bool now = _noWayFor > 1.2f;
        if (now == NoWay) return;
        NoWay = now;
        _noWayLeader = _group!.LeaderPosition;
        if (!now) return;
        _sawNoWay = _time;
        _group.OnNoWay(this);
        if (_group.LeaderRaisedAt < 0) return;
        ShowQuirk(CompanionQuirk.AfraidOfHeights);
        ShowQuirk(CompanionQuirk.BadKnee);
    }

    // ---- Up onto things, along them and down again.

    private bool OnNarrow => _raisedAt >= 0 && _group!.Surfaces!.Points[_raisedAt].Narrow;

    private NVector2 Along => _group!.Surfaces!.Points[_raisedAt].Along;

    private bool NextIsNarrow => _next < _path.Count && _path[_next].Narrow;

    /// <summary>
    /// The next point is up or down from here: goes straight at it, jumps when it is near enough, and does nothing else
    /// until it is there. True on the tick it jumps.
    /// </summary>
    private bool TakeLink(NVector2 here, float dt, bool grounded, ref NVector2 along, ref float amount, ref bool sprint)
    {
        if (_next >= _path.Count || _path[_next].Kind == StepKind.Walk || (_linkTime <= 0f && !_moving))
        {
            _linkTime = 0f;
            return false;
        }
        PathStep step = _path[_next];
        if (step.Narrow && _linkTime <= 0f && Stats.Clumsiness > 0.3f && _time > _balkedUntil)
        {
            // Looks at the log for a while before getting on it.
            _wait = 1.6f * Stats.Clumsiness;
            _balkedUntil = _time + _wait + 8f;
            amount = 0f;
            return false;
        }
        NVector2 to = step.Flat - here;
        float off = to.Length();
        bool there = grounded && off < 0.45f && Mathf.Abs(Body!.GlobalPosition.Y - step.Position.Y) < 0.5f;
        _linkTime += dt;
        if (there || _linkTime > LinkPatience)
        {
            if (!there)
            {
                StuckCount++;
                Finder!.Discourage(step.Position);
            }
            else if (_next < _path.Count - 1) _next++;
            _linkTime = 0f;
            _untilPath = 0f;
            _jumpAgain = 0f;
            ResetStuck();
            return false;
        }
        sprint = false;
        along = off > 1e-3f ? to / off : NVector2.Zero;
        // In the air over it: slows down, or it would fly past a log.
        amount = grounded || Body!.State == MobilityState.Climbing ? 1f : Mathf.Clamp(off / 0.6f, 0f, 1f);
        _jumpAgain -= dt;
        if (step.Kind != StepKind.Up || !grounded || _jumpAgain > 0f || off > 1.45f) return false;
        if (step.Position.Y - Body!.GlobalPosition.Y < WalkSurfaces.StepHeight) return false;
        _jumpAgain = 0.7f;
        return true;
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
        _whimDistance = _random.RandfRange(t.FreeNear, Mathf.Max(t.FreeNear + 0.5f, t.FreeFar * (0.6f + 0.8f * Stats.Curiosity)));
        // Mostly beside or behind on its own side; now and then a little ahead.
        _whimAngle = _side * (_random.Randf() < 0.5f * Stats.Curiosity ? _random.RandfRange(25f, 60f) : _random.RandfRange(75f, 165f));
    }

    // ---- How to get there.

    private NVector2 FollowPath(NVector2 here, out float remaining)
    {
        remaining = 0f;
        if (_path.Count == 0) return NVector2.Zero;
        while (_next < _path.Count - 1 && _path[_next].Kind == StepKind.Walk)
        {
            // Before a jump it lines up properly.
            float at = _path[_next + 1].Kind == StepKind.Up ? TakeOffAt : WaypointAt;
            if (NVector2.Distance(here, _path[_next].Flat) >= at) break;
            _next++;
        }
        NVector2 to = _path[_next].Flat - here;
        remaining = to.Length();
        NVector2 along = remaining > 1e-3f ? to / remaining : NVector2.Zero;
        for (int k = _next + 1; k < _path.Count; k++) remaining += NVector2.Distance(_path[k - 1].Flat, _path[k].Flat);
        remaining = Mathf.Max(0f, remaining - _stopShort);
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
        float from = Follows switch
        {
            CompanionOrder.Free when !WaitingOutside => 1.5f,
            CompanionOrder.KeepDistance => 1f,
            _ => 0.7f,
        };
        // The disciplined keep their place to the step.
        if (Order != CompanionOrder.GoThere) from *= Mathf.Clamp(Mathf.Sqrt(_slack), 0.7f, 1.6f);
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
        if (remaining < 1.5f || Raised || (_next < _path.Count && _path[_next].Raised)) return along;
        NVector2 swayed = Turn(along, 11f * Mathf.Sin(_swayPhase + _time * _swayRate * Mathf.Tau));
        return Finder!.IsClear(here, here + swayed * 1.2f) ? swayed : along;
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
        if (Raised) return; // no wandering about up there
        for (int k = 0; k < 6; k++)
        {
            NVector2 near = here + Turn(NVector2.UnitX, _random.RandfRange(0f, 360f)) * _random.RandfRange(1.2f, 2.5f);
            if (!Finder!.IsClear(near, near)) continue;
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
