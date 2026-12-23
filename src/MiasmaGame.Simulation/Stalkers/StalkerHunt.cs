using System.Numerics;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>What it is doing about somebody it is sure of.</summary>
public enum StalkerAct
{
    None,
    /// <summary>It has just found somebody: it stands and growls before it comes.</summary>
    Announce,
    Chase,
    /// <summary>Low, growling with both heads: it is about to leap. The warning before every bite.</summary>
    Gather,
    /// <summary>In the air, to where its prey was going to be. It cannot turn any more.</summary>
    Leap,
    /// <summary>After a leap, whatever came of it.</summary>
    Recover,
    /// <summary>Its prey is out of its reach: it prowls underneath, for a while.</summary>
    Below,
}

/// <summary>
/// The dog's hunt (Milestone 7): runs after its prey, gathers itself with a growl, leaps to where the prey is going to be
/// and bites whoever its mouth meets. Changing direction once it is in the air is enough to dodge it. Pure and
/// deterministic; it only knows of its prey what the mind has seen.
/// </summary>
public sealed class StalkerHunt
{
    // Gravity of its body (m/s²), for how high to leap; how far its mouth is ahead of its feet and how near it has to be.
    public const float Gravity = 15f, Mouth = 0.75f;
    // How far (radians) from where it faces it can still leap.
    private const float LeapsAside = 0.8f;

    private readonly StalkerSenses _senses;
    private readonly StalkerTuning _t;
    private readonly CompanionPathfinder _finder;
    private readonly float[] _below = new float[StalkerMind.People];
    private Vector3 _leapTo;
    private Vector2 _leap;
    private Vector3? _prowl;
    private float _leapTime, _cannot, _again, _sinceLeap = float.PositiveInfinity, _stands, _growlIn;
    private int _turn;
    private bool _bitten, _fed;

    public StalkerHunt(StalkerSenses senses, CompanionPathfinder finder)
    {
        ArgumentNullException.ThrowIfNull(senses);
        ArgumentNullException.ThrowIfNull(finder);
        (_senses, _finder, _t) = (senses, finder, senses.Tuning);
    }

    public StalkerAct Act { get; private set; }
    /// <summary>Seconds in what it is doing.</summary>
    public float For { get; private set; }
    /// <summary>Whom it is after, or -1.</summary>
    public int Prey { get; private set; } = -1;
    /// <summary>It finishes what it has started, whatever it sees.</summary>
    public bool Committed => Act is StalkerAct.Gather or StalkerAct.Leap or StalkerAct.Recover;
    /// <summary>Where the leap goes.</summary>
    public Vector3 LeapTo => _leapTo;
    public int Leaps { get; private set; }
    public int Bites { get; private set; }
    /// <summary>Times it gathered itself and did not leap, with nobody gone behind anything: a warning of nothing, so as few as can be.</summary>
    public int Feints { get; private set; }

    /// <summary>It growls: with both heads and close to the leap (true), or only to say it is there.</summary>
    public event Action<bool>? Growled;
    /// <summary>Speed upwards (m/s) of the leap it starts now.</summary>
    public event Action<float>? Leapt;
    /// <summary>Its teeth have closed: on somebody (index) or on nothing (-1).</summary>
    public event Action<int>? Bit;

    public void Reset()
    {
        Go(StalkerAct.None);
        Prey = -1;
        Array.Clear(_below);
        (_again, _cannot, _sinceLeap) = (0f, 0f, float.PositiveInfinity);
    }

    /// <summary>Lets go: it has lost them.</summary>
    public void Stop()
    {
        if (Act != StalkerAct.None) Go(StalkerAct.None);
        Prey = -1;
    }

    /// <summary>It has had enough of waiting under somebody.</summary>
    public bool TiredOf(int who) => _below[who] >= _t.WaitsBelow;

    public void Waits(int who, float dt) => _below[who] += dt;

    public void Forget(int who) => _below[who] = 0f;

    /// <summary>How far (0..1) a head is into its bite; 0 = not biting.</summary>
    /// <param name="second">The other head, a moment later.</param>
    public float Bite(bool second)
    {
        float t = (_sinceLeap - _leapTime + (second ? -0.12f : 0.26f)) / 0.6f;
        return t is > 0f and < 1f ? t : 0f;
    }

    /// <summary>Out of reach of its teeth: up on something, over the ground around it.</summary>
    public bool IsRaised(Vector3 feet) => feet.Y - _finder.Surfaces.OnGround(new(feet.X, feet.Z)).Y > _t.BitesUp;

    /// <param name="who">Whom to go for now.</param>
    /// <param name="at">Where they are, as far as it knows, and how they move.</param>
    /// <param name="sees">It sees them now.</param>
    /// <param name="arrived">Its legs can take it no nearer.</param>
    public StalkerWish Update(float dt, Vector3 feet, Vector2 facing, float speed, int who, StalkerPrey at, bool sees, bool arrived, bool fallsShort, IReadOnlyList<StalkerPrey> people)
    {
        For += dt;
        _sinceLeap += dt;
        _again -= dt;
        var here = new Vector2(feet.X, feet.Z);
        if (!Committed && who != Prey)
        {
            Prey = who;
            _cannot = 0f;
        }
        if (Act == StalkerAct.None)
        {
            Go(StalkerAct.Announce);
            Growled?.Invoke(false);
        }
        switch (Act)
        {
            case StalkerAct.Announce:
                if (For < _t.Announces) return new StalkerWish { Face = at.Flat };
                Go(StalkerAct.Chase);
                break;
            case StalkerAct.Gather:
                if (For < _t.Warns)
                {
                    // Low and still coming, to be at its own distance when it leaps: right by it if they stand, on their heels if they run.
                    Vector2 then = at.Flat + Flat(at.Velocity) * (_t.Warns - For);
                    float over = Vector2.Distance(here, then) - From(Away(here, at));
                    return new StalkerWish { Goal = at.Feet, Direct = true, Speed = Math.Clamp(over / MathF.Max(0.1f, _t.Warns - For), 0f, _t.ChaseSpeed), Face = then };
                }
                if (!TryLeap(feet, here, facing, at))
                {
                    if (sees && Open(feet, at.Feet)) Feints++;
                    _again = 0.4f;
                    Go(StalkerAct.Chase);
                    break;
                }
                return new StalkerWish { Leap = _leap };
            case StalkerAct.Leap:
                Snap(feet, people);
                if (For < _leapTime) return new StalkerWish { Leap = _leap };
                Go(StalkerAct.Recover);
                return new StalkerWish { Landed = true };
            case StalkerAct.Recover:
                if (_sinceLeap < _leapTime + 0.12f) Snap(feet, people);
                else if (!_bitten)
                {
                    _bitten = true;
                    Bit?.Invoke(-1);
                }
                float rests = _fed ? _t.RecoversFed : _t.Recovers;
                if (For < rests) return new StalkerWish { Face = For > 0.5f * rests ? at.Flat : null };
                Go(StalkerAct.Chase);
                break;
        }
        return Act == StalkerAct.Below ? Below(dt, feet, here, at, arrived) : Chase(dt, feet, here, facing, at, sees, arrived, fallsShort);
    }

    private StalkerWish Chase(float dt, Vector3 feet, Vector2 here, Vector2 facing, StalkerPrey at, bool sees, bool arrived, bool fallsShort)
    {
        float gap = Vector2.Distance(here, at.Flat);
        bool high = at.Feet.Y - feet.Y > _t.BitesUp;
        // No nearer than this and still not within its reach.
        _cannot = high && (gap < 4f || arrived) || arrived && fallsShort && gap > 1.5f ? _cannot + dt : MathF.Max(0f, _cannot - dt);
        if (_cannot > 0.8f)
        {
            _cannot = 0f;
            (_prowl, _stands, _growlIn) = (null, 0.8f, 0f);
            Go(StalkerAct.Below);
            return new StalkerWish { Face = at.Flat };
        }
        if (sees && !high && _again <= 0f && WouldReach(feet, here, facing, gap, at))
        {
            Go(StalkerAct.Gather);
            Growled?.Invoke(true);
            return new StalkerWish { Goal = at.Feet, Direct = true, Speed = _t.ChaseSpeed };
        }
        // A little ahead of them, as anything that runs after something does.
        Vector2 ahead = at.Flat + Flat(at.Velocity) * MathF.Min(0.5f, gap / 20f);
        bool straight = _finder.IsClear(here, ahead) && MathF.Abs(at.Feet.Y - feet.Y) < 2f;
        return new StalkerWish { Goal = straight ? _finder.Surfaces.OnGround(ahead) : at.Feet, Direct = straight, Speed = _t.ChaseSpeed };
    }

    /// <summary>If it gathered itself now, would the leap get there?</summary>
    private bool WouldReach(Vector3 feet, Vector2 here, Vector2 facing, float gap, StalkerPrey at)
    {
        if (gap > _t.GathersFrom) return false;
        Vector2 way = at.Flat - here;
        if (gap > 0.5f && Vector2.Dot(way / gap, facing) < 0.75f) return false;
        float away = Away(here, at);
        float then = MathF.Max(MathF.Min(gap, From(away)), gap + (away - _t.ChaseSpeed) * _t.Warns);
        if (then + MathF.Max(0f, away) * 0.72f > _t.LeapsUpTo) return false;
        return Open(feet, at.Feet);
    }

    /// <summary>How fast somebody gets away from it (m/s); negative, they come.</summary>
    private static float Away(Vector2 here, StalkerPrey at)
    {
        Vector2 way = at.Flat - here;
        float gap = way.Length();
        return gap > 0.1f ? Vector2.Dot(Flat(at.Velocity), way / gap) : 0f;
    }

    /// <summary>From how near it wants to leap: the faster they run away, the nearer, or it would fall short.</summary>
    private float From(float away) => MathF.Max(0.8f, _t.LeapsFrom - 0.6f * MathF.Max(0f, away));

    private bool Open(Vector3 from, Vector3 to) => _senses.Lines.Clear(from + new Vector3(0f, 0.7f, 0f), to + new Vector3(0f, 0.7f, 0f));

    private bool TryLeap(Vector3 feet, Vector2 here, Vector2 facing, StalkerPrey at)
    {
        Vector2 to = at.Flat;
        float time = 0.4f;
        for (int k = 0; k < 4; k++)
        {
            to = at.Flat + Flat(at.Velocity) * time;
            time = Math.Clamp(Vector2.Distance(here, to) / _t.LeapSpeed, _t.LeapsFor, 0.75f);
        }
        Vector2 way = to - here;
        float far = way.Length();
        if (far < 0.05f) (way, far) = (facing, 1f);
        way /= far;
        // Whoever has got up on something or behind it has spoilt the leap. Otherwise, once it has growled it leaps: if they
        // have slipped to one side or got too far, it misses.
        if (at.Feet.Y - feet.Y > _t.BitesUp || !Open(feet, at.Feet)) return false;
        float off = StalkerWalk.Angle(StalkerWalk.YawOf(way) - StalkerWalk.YawOf(facing));
        if (MathF.Abs(off) > LeapsAside)
        {
            float yaw = StalkerWalk.YawOf(facing) + Math.Clamp(off, -LeapsAside, LeapsAside);
            way = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw));
        }
        // The mouth gets there, and only just if they stand: the body stays short of them.
        float spare = 0.3f * (1f - Math.Clamp(Flat(at.Velocity).Length() / 3f, 0f, 1f));
        far = MathF.Max(0.15f, MathF.Min(far, _t.LeapsUpTo) - Mouth - spare);
        _leap = way * (far / time);
        _leapTo = _finder.Surfaces.OnGround(here + way * far);
        (_leapTime, _sinceLeap, _bitten, _fed) = (time, 0f, false, false);
        Leaps++;
        Go(StalkerAct.Leap);
        float up = Math.Clamp(at.Feet.Y - feet.Y, -1f, _t.StepUp);
        Leapt?.Invoke(up / time + 0.5f * Gravity * time);
        return true;
    }

    /// <summary>Whoever its mouth meets, once a leap.</summary>
    private void Snap(Vector3 feet, IReadOnlyList<StalkerPrey> people)
    {
        // Where it comes down, which is what one sees coming; not on whoever it flies past.
        if (_bitten || _sinceLeap < 0.88f * _leapTime) return;
        Vector2 mouth = Flat(feet) + Vector2.Normalize(_leap) * Mouth;
        (int who, float nearest) = (-1, _t.BiteReach);
        for (int k = 0; k < people.Count; k++)
        {
            float up = people[k].Feet.Y - feet.Y, d = Vector2.Distance(people[k].Flat, mouth);
            if (!people[k].There || up > _t.BitesUp || up < -1.6f || d >= nearest) continue;
            (who, nearest) = (k, d);
        }
        if (who < 0) return;
        _bitten = _fed = true;
        Bites++;
        Bit?.Invoke(who);
    }

    /// <summary>Round the foot of whatever they are on, looking up.</summary>
    private StalkerWish Below(float dt, Vector3 feet, Vector2 here, StalkerPrey at, bool arrived)
    {
        if (at.Feet.Y - feet.Y <= _t.BitesUp && _finder.IsClear(here, at.Flat))
        {
            Go(StalkerAct.Chase);
            return new StalkerWish { Goal = at.Feet, Direct = true, Speed = _t.ChaseSpeed };
        }
        if ((_growlIn -= dt) <= 0f)
        {
            _growlIn = 4.5f;
            Growled?.Invoke(false);
        }
        if (_prowl is not null && arrived)
        {
            (_prowl, _stands) = (null, 1.3f);
        }
        if ((_stands -= dt) > 0f) return new StalkerWish { Face = at.Flat };
        if (_prowl is null)
        {
            // Another side of it, always round the same way.
            _turn++;
            (float sin, float cos) = MathF.SinCos(MathF.Atan2(here.Y - at.Flat.Y, here.X - at.Flat.X) + 1.1f + 0.4f * (_turn % 3));
            Vector2 to = at.Flat + new Vector2(cos, sin) * (4f + _turn % 2);
            _prowl = _finder.NearestReachable(feet, _finder.Surfaces.OnGround(to), out Vector3 spot) ? spot : feet;
        }
        return new StalkerWish { Goal = _prowl, Speed = _t.PatrolSpeed };
    }

    private void Go(StalkerAct act) => (Act, For) = (act, 0f);

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
}
