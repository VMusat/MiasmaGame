using System.Numerics;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>What it is doing about somebody it is sure of.</summary>
public enum StalkerAct
{
    None,
    /// <summary>It has just found somebody: it stands and growls before it comes.</summary>
    Announce,
    Chase,
    /// <summary>Its prey stands up to it: it goes round them at a distance and makes ready.</summary>
    Circle,
    /// <summary>Low, growling with both heads: it is about to leap. The warning before every bite.</summary>
    Gather,
    /// <summary>In the air, to where its prey was going to be. It cannot turn any more.</summary>
    Leap,
    /// <summary>Growling, it comes running to bite as it goes by, or from one side after going round.</summary>
    Rush,
    /// <summary>Growling, it goes round fast and closes in, to come in from the side.</summary>
    Round,
    /// <summary>The last of a rush: the way it goes is settled and its mouth opens.</summary>
    Strike,
    /// <summary>It has bitten, or not, and runs on.</summary>
    Pass,
    /// <summary>After an attack, whatever came of it.</summary>
    Recover,
    /// <summary>Its prey is out of its reach: it prowls underneath, for a while.</summary>
    Below,
}

/// <summary>The ways it has of biting. They all begin with a growl.</summary>
public enum StalkerAttack
{
    /// <summary>Gathers itself, leaps, and bites where it lands.</summary>
    Leap,
    /// <summary>Comes running, bites in passing and goes on.</summary>
    Rush,
    /// <summary>Goes round and in from the side, and stays by them.</summary>
    Flank,
}

/// <summary>
/// The dog's hunt (Milestone 7): runs after its prey, warns with a growl and attacks in one of three ways (the rest of it, in
/// StalkerHunt.Attacks.cs), biting whoever its mouth meets. Who faces it is gone round first; who runs away is attacked at
/// once (Valentin, 2026-12-24). Every attack ends going where its prey was going to be: changing direction then dodges it. Pure and
/// deterministic; it only knows of its prey what the mind has seen.
/// </summary>
public sealed partial class StalkerHunt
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
    private readonly Func<float> _chance;

    /// <param name="chance">Seeded, -1..1.</param>
    public StalkerHunt(StalkerSenses senses, CompanionPathfinder finder, Func<float> chance)
    {
        ArgumentNullException.ThrowIfNull(senses);
        ArgumentNullException.ThrowIfNull(finder);
        ArgumentNullException.ThrowIfNull(chance);
        (_senses, _finder, _t, _chance) = (senses, finder, senses.Tuning, chance);
    }

    public StalkerAct Act { get; private set; }
    /// <summary>Seconds in what it is doing.</summary>
    public float For { get; private set; }
    /// <summary>Whom it is after, or -1.</summary>
    public int Prey { get; private set; } = -1;
    /// <summary>It finishes what it has started, whatever it sees.</summary>
    public bool Committed => Attacking || Act == StalkerAct.Recover;
    /// <summary>From the growl until its teeth have closed and it has run on.</summary>
    public bool Attacking => Act is StalkerAct.Gather or StalkerAct.Leap or StalkerAct.Rush or StalkerAct.Round or StalkerAct.Strike or StalkerAct.Pass;
    /// <summary>Where the leap, or the last of a rush, goes.</summary>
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
        (_again, _cannot, _sinceLeap, _flees) = (0f, 0f, float.PositiveInfinity, 0f);
        _ready = false;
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
            (_cannot, _flees) = (0f, 0f); // what it had made ready for one does for another
        }
        // Running away for a moment, not a step back.
        _flees = Math.Clamp(_flees + (Away(here, at) > _t.FleesAt ? dt : -dt), 0f, 0.5f);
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
            case StalkerAct.Circle:
                if (Circle(dt, feet, here, facing, at, sees) is { } round) return round;
                break;
            case StalkerAct.Round:
                return Round(feet, here, at, sees);
            case StalkerAct.Rush:
                if (Rush(feet, here, facing, at, sees) is { } rush) return rush;
                break;
            case StalkerAct.Strike:
                Snap(feet, people);
                if (For < _leapTime + 0.1f) return new StalkerWish { Leap = _leap };
                if (!_bitten) Miss();
                Go(Kind == StalkerAttack.Rush ? StalkerAct.Pass : StalkerAct.Recover);
                return new StalkerWish { Landed = Kind != StalkerAttack.Rush };
            case StalkerAct.Pass:
                if (Pass(here, facing) is { } on) return on;
                Go(StalkerAct.Recover);
                return new StalkerWish { Landed = true };
            case StalkerAct.Leap:
                Snap(feet, people);
                if (For < _leapTime) return new StalkerWish { Leap = _leap };
                Go(StalkerAct.Recover);
                return new StalkerWish { Landed = true };
            case StalkerAct.Recover:
                if (_sinceLeap < _leapTime + 0.12f) Snap(feet, people);
                else if (!_bitten) Miss();
                float rests = (_fed ? _t.RecoversFed : _t.Recovers) * (Kind == StalkerAttack.Rush ? 0.6f : 1f); // it has been running on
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
        // Whoever does not run it goes round first.
        bool flees = Flees;
        if (sees && !high && !flees && (!_ready || !MayAttack) && gap < _t.CirclesAt + 1.5f && Open(feet, at.Feet))
        {
            StartCircle();
            return new StalkerWish { Goal = at.Feet, Direct = true, Speed = _t.CircleSpeed };
        }
        if (sees && !high && _again <= 0f && MayAttack && (flees || _ready))
        {
            if (flees && !_ready) (Kind, _ready) = (Choose(runs: true), true);
            if (Kind == StalkerAttack.Leap ? WouldReach(feet, here, facing, gap, at) : WouldRush(feet, here, facing, at)) return Attack(at);
        }
        // A little ahead of them, as anything that runs after something does.
        // The one whose turn it is not cuts them off.
        Vector2 ahead = at.Flat + Flat(at.Velocity) * (MayAttack ? MathF.Min(0.5f, gap / 20f) : MathF.Min(_t.CutsOffBy, 0.2f + gap / 8f));
        if (!MayAttack && flees && Flat(at.Velocity).Length() > 0.5f)
        {
            // Beside them, on its own side, not into them.
            Vector2 way = Vector2.Normalize(Flat(at.Velocity)), left = new(-way.Y, way.X);
            ahead += left * (Vector2.Dot(here - at.Flat, left) >= 0f ? 3.5f : -3.5f);
        }
        bool straight = _finder.IsClear(here, ahead) && MathF.Abs(at.Feet.Y - feet.Y) < 2f;
        float pace = flees || _ready || high || !sees ? _t.ChaseSpeed : _t.ApproachSpeed;
        // Somebody near who does not run: slow enough to turn to them, or it would go round and round them.
        if (!flees && gap > 0.1f)
        {
            float aside = MathF.Sqrt(MathF.Max(0f, 1f - MathF.Pow(Vector2.Dot((at.Flat - here) / gap, facing), 2f)));
            if (Vector2.Dot(at.Flat - here, facing) < 0f) aside = 1f;
            pace = MathF.Min(pace, MathF.Max(1f, MathF.Sqrt(0.4f * _t.Grip * gap / MathF.Max(0.1f, aside))));
        }
        return new StalkerWish { Goal = straight ? _finder.Surfaces.OnGround(ahead) : at.Feet, Direct = straight, Speed = pace };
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
