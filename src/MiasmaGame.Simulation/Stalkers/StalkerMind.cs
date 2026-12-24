using System.Numerics;

namespace MiasmaGame.Simulation.Stalkers;

public enum StalkerMood
{
    /// <summary>Nobody about: from place to place.</summary>
    Patrol,
    /// <summary>It has noticed something: it stops and looks.</summary>
    Wary,
    /// <summary>It is sure of somebody and hunts them (<see cref="StalkerMind.Hunt"/>).</summary>
    Sure,
    /// <summary>It goes where it last knew of somebody, or where a sound came from, and looks about.</summary>
    Search,
}

/// <summary>What a stalker wants to do now; its body does it.</summary>
public struct StalkerWish
{
    /// <summary>Where to; null: it stands.</summary>
    public Vector3? Goal { get; set; }
    public float Speed { get; set; }
    /// <summary>Standing, what it turns its body to.</summary>
    public Vector2? Face { get; set; }
    /// <summary>The goal is right ahead with nothing in between: no path to look for.</summary>
    public bool Direct { get; set; }
    /// <summary>In the air, at this velocity over the ground.</summary>
    public Vector2? Leap { get; set; }
    /// <summary>It has just come down from a leap.</summary>
    public bool Landed { get; set; }
}

/// <summary>
/// The dog's mind (Milestone 7): two heads that look for themselves, a suspicion of each person that grows with what they
/// see, sounds that say which way but not where, and what it does about it all. Pure and deterministic: it is told where it
/// is and who is about, and says what it wants.
/// </summary>
public sealed class StalkerMind
{
    public const int People = 4;
    // How often (s) it takes in what it sees, and how fast (rad/s) a head turns to something and looking about.
    private const float LooksEvery = 0.1f, HeadTurns = 4.5f, HeadWanders = 1.3f;
    private static readonly float[] Side = [1f, -1f]; // left is positive

    private readonly StalkerSenses _senses;
    private readonly StalkerPatrol _patrol;
    private readonly StalkerTuning _t;
    private readonly float[] _suspicion = new float[People], _unseen = new float[People], _exposed = new float[People];
    private readonly Vector3[] _lastSeen = new Vector3[People];
    private readonly bool[] _known = new bool[People];
    private readonly float[] _head = new float[2], _scan = new float[2], _scanLeft = new float[2];
    private float _untilLook, _moodFor, _stays, _heardLeft, _searchLeft;
    private Vector3? _goal;
    private Vector3 _searchAt;
    private int _lead;

    public StalkerMind(StalkerSenses senses, StalkerPatrol patrol)
    {
        ArgumentNullException.ThrowIfNull(senses);
        ArgumentNullException.ThrowIfNull(patrol);
        (_senses, _patrol, _t) = (senses, patrol, senses.Tuning);
        Hunt = new StalkerHunt(senses, patrol.Finder, patrol.Chance);
    }

    public StalkerMood Mood { get; private set; }
    /// <summary>What it does about whoever it is sure of.</summary>
    public StalkerHunt Hunt { get; }
    /// <summary>Seconds since it came in.</summary>
    public float Now { get; private set; }
    /// <summary>Whom it minds most, or -1.</summary>
    public int Focus { get; private set; } = -1;
    /// <summary>0..1: how much it has heard lately.</summary>
    public float Alarm { get; private set; }
    /// <summary>The last sound it is still thinking of.</summary>
    public HeardSound? Heard { get; private set; }
    /// <summary>Which head follows what it minds (0 left, 1 right); the other goes on looking about.</summary>
    public int Lead => _lead;
    /// <summary>0..1: nose to the ground.</summary>
    public float Sniffs { get; private set; }

    /// <summary>It is sure of somebody (index), for the first time or again.</summary>
    public event Action<int>? Found;
    /// <summary>It has lost whoever it was sure of.</summary>
    public event Action<int>? Lost;

    public float Suspicion(int who) => _suspicion[who];
    /// <summary>Share of somebody's body in the open for it, whichever way it looks, the last time it looked.</summary>
    public float Exposed(int who) => _exposed[who];
    /// <summary>Where it last saw somebody, if it remembers.</summary>
    public Vector3? LastSeen(int who) => _known[who] ? _lastSeen[who] : null;
    /// <summary>Where a head looks, from the way the body faces (radians, left positive).</summary>
    public float Head(int head) => _head[head];

    /// <summary>Forgets everything (placed somewhere else).</summary>
    public void Reset()
    {
        Array.Clear(_suspicion);
        Array.Clear(_known);
        Array.Clear(_head);
        Array.Clear(_ignored);
        Hunt.Reset();
        (Alarm, Heard, Focus, _goal, Sniffs) = (0f, null, -1, null, 0f);
        _rests = _patrol.Stays(); // it takes the place in before it sets off
        Change(StalkerMood.Patrol);
    }

    /// <summary>A sound that carries as far as <paramref name="reach"/> metres.</summary>
    public void Hear(Vector3 eye, Vector3 at, float reach)
    {
        if (!_senses.Hears(eye, at, reach, _patrol.Chance(), out HeardSound heard)) return;
        Alarm = MathF.Min(1f, Alarm + _t.Alarms * heard.Strength);
        // A faint one does not take its mind off a clear one.
        if (Heard is { } before && _heardLeft > 1f && before.Strength > 1.5f * heard.Strength) return;
        Heard = heard;
        _heardLeft = 2.5f;
    }

    public StalkerWish Update(float dt, Vector3 feet, Vector3 eye, float yaw, bool arrived, IReadOnlyList<StalkerPrey> people, bool fallsShort = false, float speed = 0f)
    {
        ArgumentNullException.ThrowIfNull(people);
        Now += dt;
        _moodFor += dt;
        Alarm = MathF.Max(0f, Alarm - _t.Calms * dt);
        if ((_heardLeft -= dt) <= 0f) Heard = null;
        _untilLook -= dt;
        if (_untilLook <= 0f)
        {
            _untilLook += LooksEvery;
            Look(LooksEvery, eye, yaw, people);
        }
        _sinceChose += dt;
        for (int k = 0; k < People; k++)
        {
            if (_ignored[k] > 0f && (_ignored[k] -= dt) <= 0f) Hunt.Forget(k);
        }
        StalkerWish wish = Hunts(dt, feet, yaw, speed, arrived, fallsShort, people) ?? Decide(dt, feet, arrived);
        TurnHeads(dt, eye, yaw);
        return wish;
    }

    private void Look(float dt, Vector3 eye, float yaw, IReadOnlyList<StalkerPrey> people)
    {
        Focus = -1;
        float most = 0f;
        for (int k = 0; k < People; k++)
        {
            StalkerPrey prey = k < people.Count ? people[k] : default;
            if (!prey.There)
            {
                (_suspicion[k], _exposed[k], _known[k]) = (0f, 0f, false);
                continue;
            }
            float distance = Vector3.Distance(eye, prey.Feet + new Vector3(0f, 1f, 0f)), rate = 0f;
            _where[k] = prey.Flat;
            _raised[k] = Hunt.IsRaised(prey.Feet);
            // It has given this one up: up there, or far enough, it is as if they were not there.
            bool ignored = _ignored[k] > 0f && (_raised[k] || distance > 8f);
            _exposed[k] = ignored || distance > _t.Sight ? 0f : _senses.Exposed(eye, prey.Feet);
            if (_exposed[k] > 0f)
            {
                float at = StalkerWalk.YawOf(prey.Flat - new Vector2(eye.X, eye.Z)) - yaw;
                float left = _senses.InCone(StalkerWalk.Angle(at - _head[0])), right = _senses.InCone(StalkerWalk.Angle(at - _head[1]));
                // Two looks are better than one.
                float cone = MathF.Min(1f, MathF.Max(left, right) + 0.3f * MathF.Min(left, right));
                rate = _senses.Notices(_exposed[k], cone, distance, prey.Speed) * (Mood == StalkerMood.Sure ? _t.Alert : 1f);
            }
            if (rate > 0f)
            {
                _unseen[k] = 0f;
                (_lastSeen[k], _known[k]) = (prey.Feet, true);
                _suspicion[k] = MathF.Min(1f, _suspicion[k] + rate * dt);
            }
            else
            {
                _unseen[k] += dt;
                if (_unseen[k] > _t.Holds) _suspicion[k] = MathF.Max(0f, _suspicion[k] - _t.Fades * dt);
                if (_suspicion[k] <= 0f) _known[k] = false;
            }
            // It does not swap one for another over a trifle.
            float weight = _suspicion[k] + (k == _minded ? 0.15f : 0f);
            if (_suspicion[k] < _t.OneHead || weight <= most) continue;
            (Focus, most) = (k, weight);
        }
        if (Focus >= 0) Choose(eye, people);
        if (Focus >= 0) _minded = Focus;
    }

    private readonly Vector2[] _where = new Vector2[People];
    private readonly bool[] _raised = new bool[People], _candidates = new bool[People];
    private readonly float[] _ignored = new float[People];
    private float _sinceChose = float.PositiveInfinity;

    /// <summary>Sure of somebody, whom of all it has in sight it goes for.</summary>
    private void Choose(Vector3 eye, IReadOnlyList<StalkerPrey> people)
    {
        if (_suspicion[Focus] < 1f && Mood != StalkerMood.Sure) return;
        int current = Mood == StalkerMood.Sure ? _sureOf : -1;
        bool holds = current >= 0 && current < people.Count && people[current].There && _unseen[current] < _t.LosesAfter;
        if (holds && (_sinceChose < _t.ChoosesEvery || Hunt.Committed))
        {
            Focus = current;
            return;
        }
        for (int k = 0; k < People; k++) _candidates[k] = _suspicion[k] >= _t.Knows && _unseen[k] < _t.LosesAfter;
        int best = PreyChoice.Pick(Flat(eye), people, _candidates, _raised, current, _t, Shares);
        if (best < 0) return;
        if (best != current) _sinceChose = 0f;
        Focus = best;
    }

    private int _minded = -1;

    /// <summary>The hunt, while there is one; null: it has other things to think of.</summary>
    private StalkerWish? Hunts(float dt, Vector3 feet, float yaw, float speed, bool arrived, bool fallsShort, IReadOnlyList<StalkerPrey> people)
    {
        // All the time it hangs about under somebody counts, whether it sees them or not from down there.
        if (Mood is StalkerMood.Sure or StalkerMood.Search && _sureOf >= 0 && _known[_sureOf] && Hunt.IsRaised(_lastSeen[_sureOf]) && Vector3.Distance(feet, _lastSeen[_sureOf]) < 10f)
        {
            Hunt.Waits(_sureOf, dt);
            if (Hunt.TiredOf(_sureOf) && !Hunt.Committed) return Leave(feet, _sureOf);
        }
        // Once sure, only time out of sight makes it doubt, not the first hint of forgetting.
        bool sure = Focus >= 0 && (_suspicion[Focus] >= 1f || Mood == StalkerMood.Sure && _suspicion[Focus] >= _t.Knows) && _unseen[Focus] < _t.LosesAfter;
        if (!sure && !Hunt.Committed)
        {
            Hunt.Stop();
            return null;
        }
        if (sure)
        {
            if (Mood != StalkerMood.Sure)
            {
                Change(StalkerMood.Sure);
                Found?.Invoke(Focus);
            }
            else if (Focus != _sureOf) Turned?.Invoke(Focus);
            _sureOf = Focus;
        }
        // What it knows of them: how they are while it sees them, then where they were.
        bool sees = _sureOf < people.Count && people[_sureOf].There && _unseen[_sureOf] < 0.15f;
        StalkerPrey at = sees ? people[_sureOf] : new StalkerPrey(_lastSeen[_sureOf], default);
        var facing = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw));
        return Hunt.Update(dt, feet, facing, speed, _sureOf, at, sees, arrived, fallsShort, people);
    }

    /// <summary>Up there they can stay: it goes, and far.</summary>
    private StalkerWish Leave(Vector3 feet, int left)
    {
        (_ignored[left], _suspicion[left], _known[left], Focus) = (_t.Ignores, 0f, false, -1);
        Hunt.Stop();
        GaveUp?.Invoke(left);
        (Alarm, Heard) = (0f, null);
        Change(StalkerMood.Patrol);
        (_rests, _stays, _goal) = (0f, _patrol.Stays(), _patrol.Away(feet));
        return new StalkerWish { Goal = _goal, Speed = _t.PatrolSpeed };
    }

    /// <summary>It goes for another one now.</summary>
    public event Action<int>? Turned;
    /// <summary>It leaves somebody it cannot get at.</summary>
    public event Action<int>? GaveUp;

    private StalkerWish Decide(float dt, Vector3 feet, bool arrived)
    {
        Sniffs = MathF.Max(0f, Sniffs - 2f * dt);
        switch (Mood)
        {
            case StalkerMood.Sure:
                Lost?.Invoke(_sureOf);
                if (_known[_sureOf]) GoSearch(_lastSeen[_sureOf]);
                else Change(StalkerMood.Patrol);
                break;
            case StalkerMood.Patrol when Minds():
                Change(StalkerMood.Wary);
                break;
            case StalkerMood.Wary:
                if (Alarm >= _t.GoesToSee && Heard is { } heard && _moodFor > 0.8f) GoSearch(Reachable(feet, heard.Guess));
                else if (Focus >= 0 && _suspicion[Focus] >= _t.BothHeads && _unseen[Focus] > _t.Holds) GoSearch(_lastSeen[Focus]);
                else if (!Minds() && _moodFor > 2f) Change(StalkerMood.Patrol);
                break;
        }
        return Mood switch
        {
            StalkerMood.Wary => new StalkerWish { Face = Turns() },
            StalkerMood.Search => Search(dt, feet, arrived),
            StalkerMood.Patrol => Patrol(dt, feet, arrived),
            _ => default,
        };
    }

    private int _sureOf = -1;

    /// <summary>Is there something it would stop for?</summary>
    private bool Minds() => Focus >= 0 || Heard is not null && Alarm > 0.12f;

    /// <summary>What it turns its body to while wary: with little to go on, only a head turns.</summary>
    private Vector2? Turns()
    {
        if (Focus >= 0 && (_suspicion[Focus] >= _t.BothHeads || MathF.Abs(_wanted) > 1.4f)) return Flat(_lastSeen[Focus]);
        return Focus < 0 && Heard is { } heard && (Alarm > 0.3f || MathF.Abs(_wanted) > 1.4f) ? Flat(heard.Guess) : null;
    }

    private float _rests;

    /// <summary>Where the other one of its pair is, to keep near it on its rounds.</summary>
    public Vector3? Near { get; set; }
    /// <summary>Whom the other one is after, or -1.</summary>
    public int Shares { get; set; } = -1;

    private float _hurries;

    /// <summary>The other one has found somebody there: it goes, at a run. False: it does not mind.</summary>
    public bool Called(Vector3 feet, Vector3 at)
    {
        if (Mood == StalkerMood.Sure) return true;
        if (_hurries <= 0f || Vector3.Distance(at, _searchAt) > 5f || Mood != StalkerMood.Search) GoSearch(Reachable(feet, at));
        _hurries = 0.5f;
        return true;
    }

    private StalkerWish Patrol(float dt, Vector3 feet, bool arrived)
    {
        if (Near is { } other && Vector3.Distance(feet, other) > _t.KeepsWithin)
        {
            if (_goal is not { } to || Vector3.Distance(to, other) > 0.7f * _t.KeepsWithin) _goal = Reachable(feet, other + new Vector3(_patrol.Chance(), 0f, _patrol.Chance()) * 3f);
            (_rests, _stays) = (0f, _patrol.Stays());
            return new StalkerWish { Goal = _goal, Speed = 1.4f * _t.PatrolSpeed };
        }
        if ((_rests -= dt) > 0f) return default;
        if (_goal is null || arrived && _moodFor > 0.5f)
        {
            if (_goal is not null && _stays > 0f)
            {
                _stays -= dt;
                Sniffs = MathF.Min(1f, Sniffs + 5f * dt);
                return default;
            }
            _goal = _patrol.Next(feet, Now);
            _stays = _patrol.Stays();
            _moodFor = 0f;
        }
        return new StalkerWish { Goal = _goal, Speed = _t.PatrolSpeed };
    }

    private StalkerWish Search(float dt, Vector3 feet, bool arrived)
    {
        _hurries -= dt;
        // Once there it counts the time, also between one try and the next.
        if (arrived && _moodFor > 0.5f) _atPlace = true;
        if (_atPlace) _searchLeft -= dt;
        if (arrived && _moodFor > 0.5f)
        {
            _stays -= dt;
            Sniffs = MathF.Min(1f, Sniffs + 5f * dt);
            if (_stays > 0f) return default;
            _goal = Reachable(feet, _searchAt + new Vector3(_patrol.Chance(), 0f, _patrol.Chance()) * _t.SearchRadius);
            (_stays, _moodFor) = (1.2f, 0f);
        }
        if (_searchLeft <= 0f)
        {
            Array.Clear(_suspicion);
            Array.Clear(_known);
            (Alarm, _goal) = (0f, null);
            Change(StalkerMood.Patrol);
            return default;
        }
        // Something new to go on is worth more than an old place.
        if (Alarm >= _t.GoesToSee && Heard is { } heard && _moodFor > 1f && Vector3.Distance(heard.Guess, _searchAt) > _t.SearchRadius) GoSearch(Reachable(feet, heard.Guess));
        return new StalkerWish { Goal = _goal, Speed = _hurries > 0f ? _t.ChaseSpeed : _t.SearchSpeed };
    }

    /// <summary>Seconds it will still look about, once it is there.</summary>
    public float SearchLeft => Mood == StalkerMood.Search ? MathF.Max(0f, _searchLeft) : 0f;

    private bool _atPlace;

    private void GoSearch(Vector3 at)
    {
        Change(StalkerMood.Search);
        (_searchAt, _goal, _searchLeft, _stays, _atPlace) = (at, at, _t.Searches, 1.5f, false);
    }

    private Vector3 Reachable(Vector3 feet, Vector3 p) => _patrol.Finder.NearestReachable(feet, _patrol.Finder.Surfaces.OnGround(Flat(p)), out Vector3 at) ? at : feet;

    private void Change(StalkerMood mood) => (Mood, _moodFor) = (mood, 0f);

    // ---- Two heads, two looks.

    private float _wanted;

    private void TurnHeads(float dt, Vector3 eye, float yaw)
    {
        Vector3? minded = Focus >= 0 ? _lastSeen[Focus] : Heard?.Guess;
        // Already where it lost them: both heads look about.
        if (Mood == StalkerMood.Search && _atPlace && (Focus < 0 || _unseen[Focus] > _t.Holds)) minded = Heard?.Guess;
        float sure = Focus >= 0 ? _suspicion[Focus] : Alarm * 0.9f;
        if (minded is { } at)
        {
            _wanted = StalkerWalk.Angle(StalkerWalk.YawOf(Flat(at) - Flat(eye)) - yaw);
            // The head on that side takes it; right in front, the one that had it.
            if (MathF.Abs(_wanted) > 0.35f) _lead = _wanted > 0f ? 0 : 1;
        }
        bool both = minded is not null && sure >= _t.BothHeads && Mood != StalkerMood.Sure;
        for (int k = 0; k < 2; k++)
        {
            bool follows = minded is not null && (both || k == _lead);
            // On the hunt the other one goes to whoever else shows at the corner of its eye.
            float? other = follows || Mood != StalkerMood.Sure ? null : Other(eye, yaw);
            if (!follows && (_scanLeft[k] -= dt) <= 0f)
            {
                _scanLeft[k] = 1.4f + 0.7f * _patrol.Chance();
                // Mostly to its own side, now and then across.
                _scan[k] = Side[k] * (0.55f + 0.75f * _patrol.Chance());
            }
            float target = Bodies.BeastAnimator.WithinReach(k, follows ? _wanted : other ?? _scan[k]);
            float most = (follows || other is not null ? HeadTurns : HeadWanders) * dt;
            _head[k] += Math.Clamp(target - _head[k], -most, most);
        }
    }

    /// <summary>Where the one it knows least of all it could see is, from the way the body faces; null: nobody else.</summary>
    private float? Other(Vector3 eye, float yaw)
    {
        (float? at, float least) = (null, 0.99f);
        for (int k = 0; k < People; k++)
        {
            if (k == Focus || _exposed[k] <= 0f || _suspicion[k] >= least) continue;
            float off = StalkerWalk.Angle(StalkerWalk.YawOf(_where[k] - Flat(eye)) - yaw);
            if (MathF.Abs(off) < 1.75f) (at, least) = (off, _suspicion[k]);
        }
        return at;
    }

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
}
