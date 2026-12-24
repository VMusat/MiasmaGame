using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>Going round its prey, and its three ways of biting.</summary>
public sealed partial class StalkerHunt
{
    // A person's worth to one side: it runs by them, not over them.
    private const float PassesBy = 0.4f, StrikesAside = 0.35f;
    // Of a leap or a strike, when its teeth begin to close.
    private const float BitesFrom = 0.88f;

    private float _flees, _circles, _sense = 1f, _swept, _bearing, _unseenFor;
    private bool _ready, _out;
    private Vector3? _way;
    private float _wayFor;

    /// <summary>How it attacks, or has last attacked.</summary>
    public StalkerAttack Kind { get; private set; }
    /// <summary>They run away from it.</summary>
    public bool Flees => _flees > 0.25f;

    // ---- What the others of its pack tell it (StalkerPair); alone, it does as it likes.
    /// <summary>It is its turn to attack.</summary>
    public bool MayAttack { get; set; } = true;
    /// <summary>Where the other one is, to go round on the far side of the prey.</summary>
    public Vector2? Partner { get; set; }
    /// <summary>Which way round it goes, 1 or -1.</summary>
    public float Sense { get => _sense; set => _sense = value; }

    private StalkerAttack Choose(bool runs)
    {
        // Seldom the same twice; whoever runs away is not gone round.
        Span<float> weights = [1f, 1f, runs ? 0f : 1.2f];
        weights[(int)Kind] *= Leaps == 0 ? 1f : 0.25f;
        float pick = (0.5f + 0.5f * _chance()) * (weights[0] + weights[1] + weights[2]);
        for (int k = 0; k < 2; k++)
        {
            if ((pick -= weights[k]) < 0f) return (StalkerAttack)k;
        }
        return runs ? StalkerAttack.Rush : StalkerAttack.Flank;
    }

    private StalkerWish Attack(StalkerPrey at)
    {
        Go(Kind switch { StalkerAttack.Leap => StalkerAct.Gather, StalkerAttack.Rush => StalkerAct.Rush, _ => StalkerAct.Round });
        _swept = 0f;
        Growled?.Invoke(true);
        return new StalkerWish { Goal = at.Feet, Direct = true, Speed = _t.ChaseSpeed };
    }

    private void StartCircle()
    {
        _circles = float.Lerp(_t.CirclesMin, _t.CirclesMax, 0.5f + 0.5f * _chance());
        (_unseenFor, _ready, _out, _way) = (0f, false, false, null);
        if (Partner is null && _chance() < 0f) _sense = -_sense;
        Go(StalkerAct.Circle);
    }

    /// <summary>Round them at a distance, side on, until it is ready or they run. Null: it has changed its mind.</summary>
    private StalkerWish? Circle(float dt, Vector3 feet, Vector2 here, Vector2 facing, StalkerPrey at, bool sees)
    {
        float gap = Vector2.Distance(here, at.Flat);
        _unseenFor = sees ? 0f : _unseenFor + dt;
        // Coming up to it once it was at its distance, not where it has just bitten.
        _out |= gap > _t.TooNear + 1f;
        bool near = _out && gap < _t.TooNear;
        if (Flees || _unseenFor > 1f || gap > _t.CirclesAt + 4f || at.Feet.Y - feet.Y > _t.BitesUp)
        {
            Go(StalkerAct.Chase);
            return null;
        }
        if (sees && MayAttack && _again <= 0f && (_out && For > _circles || near && For > 0.5f || For > _circles + 4f))
        {
            Kind = Choose(runs: false);
            // So near there is no room to go round or to run up.
            if (near) Kind = StalkerAttack.Leap;
            _ready = true;
            if (Kind != StalkerAttack.Leap && Open(feet, at.Feet)) return Attack(at);
            Go(StalkerAct.Chase); // in to where it leaps from
            return null;
        }
        // Out to its distance little by little, so as not to turn its back on them.
        float bearing = Bearing(at.Flat, here), speed = _t.CircleSpeed;
        float radius = gap + Math.Clamp(_t.CirclesAt + (MayAttack ? 0f : 1f) - gap, -1.5f, 1f);
        if (!_out)
        {
            // Off them first, straight out the way it faces if it can.
            Vector2 off = here - at.Flat, way = off.Length() > 1.2f ? Vector2.Normalize(Vector2.Normalize(off) + 0.7f * facing) : facing;
            Vector2 leaves = here + 2.5f * way;
            if (_finder.IsClear(here, leaves)) return new StalkerWish { Goal = _finder.Surfaces.OnGround(leaves), Direct = true, Speed = 1.5f * speed };
        }
        if (Partner is { } other)
        {
            // To the far side from the other: quicker if it is behind its place, slower if it is ahead of it.
            float behind = StalkerWalk.Angle(Bearing(at.Flat, other) + MathF.PI - bearing) * _sense;
            speed *= Math.Clamp(1f + 0.6f * behind, 0.35f, 1.9f);
        }
        for (int k = 0; k < 2; k++)
        {
            Vector2 to = at.Flat + radius * Towards(bearing + _sense * MathF.Min(0.6f, 3f / radius));
            if (_finder.IsClear(here, to)) return new StalkerWish { Goal = _finder.Surfaces.OnGround(to), Direct = true, Speed = speed };
            _sense = -_sense;
        }
        // Against a rock no straight line is clear: by a path, to the next place round them. Failing that, it stands and looks.
        // A new one now and then: that way may be shut too.
        if ((_wayFor += dt) > 2f) (_way, _sense) = (null, -_sense);
        if (_way is null || Vector2.Distance(here, Flat(_way.Value)) < 1f || Vector2.Distance(at.Flat, Flat(_way.Value)) > 9f)
            (_way, _wayFor) = (_finder.NearestReachable(feet, _finder.Surfaces.OnGround(at.Flat + _t.CirclesAt * Towards(bearing + _sense * 0.8f)), out Vector3 spot) ? spot : null, 0f);
        return _way is { } by ? new StalkerWish { Goal = by, Speed = 1.3f * speed } : new StalkerWish { Face = at.Flat };
    }

    /// <summary>Round them at a run, nearer and nearer, before it turns in.</summary>
    private StalkerWish Round(Vector3 feet, Vector2 here, StalkerPrey at, bool sees)
    {
        float bearing = Bearing(at.Flat, here), gap = Vector2.Distance(here, at.Flat);
        if (_swept == 0f) _bearing = bearing;
        _swept += MathF.Abs(StalkerWalk.Angle(bearing - _bearing)) + 1e-6f;
        _bearing = bearing;
        Vector2 to = at.Flat + MathF.Max(3.2f, gap - 1.2f) * Towards(bearing + _sense * 0.7f);
        bool clear = _finder.IsClear(here, to);
        if (_swept > _t.Rounds || For > 1.8f || Flees || !clear || !sees) Go(StalkerAct.Rush);
        return new StalkerWish { Goal = _finder.Surfaces.OnGround(clear ? to : at.Flat), Direct = true, Speed = _t.RoundSpeed };
    }

    /// <summary>At them, turning as they do, until it is near enough to strike. Null: they have spoilt it.</summary>
    private StalkerWish? Rush(Vector3 feet, Vector2 here, Vector2 facing, StalkerPrey at, bool sees)
    {
        bool spoilt = at.Feet.Y - feet.Y > _t.BitesUp || !Open(feet, at.Feet);
        if (spoilt || For > 2.5f)
        {
            if (!spoilt && sees) Feints++;
            (_again, _ready) = (0.4f, false);
            Go(StalkerAct.Chase);
            return null;
        }
        (Vector2 to, float time) = Meets(here, at);
        if (time <= _t.StrikesFor && Vector2.Dot(Vector2.Normalize(to - here), facing) > 0.9f)
        {
            Strike(here, facing, at);
            return new StalkerWish { Leap = _leap };
        }
        return new StalkerWish { Goal = _finder.Surfaces.OnGround(to), Direct = true, Speed = Kind == StalkerAttack.Flank ? _t.RoundSpeed : _t.RushSpeed };
    }

    /// <summary>Where a rush would meet them, and in how long.</summary>
    private (Vector2 At, float Time) Meets(Vector2 here, StalkerPrey at)
    {
        Vector2 to = at.Flat;
        float time = 0f;
        for (int k = 0; k < 6; k++)
        {
            time = MathF.Min(2.5f, MathF.Max(0f, Vector2.Distance(here, to) - Mouth) / _t.RushSpeed);
            to = at.Flat + Flat(at.Velocity) * time;
        }
        return (Vector2.DistanceSquared(here, to) < 0.01f ? here + Vector2.UnitX * 0.1f : to, time);
    }

    /// <summary>On the heels of somebody who runs: is it near enough to growl and go?</summary>
    private bool WouldRush(Vector3 feet, Vector2 here, Vector2 facing, StalkerPrey at)
    {
        (Vector2 to, float time) = Meets(here, at);
        return time < _t.RushesWithin && Vector2.Dot(Vector2.Normalize(to - here), facing) > 0.8f && Open(feet, at.Feet);
    }

    /// <summary>The way is settled: from here on, whoever changes theirs gets away.</summary>
    private void Strike(Vector2 here, Vector2 facing, StalkerPrey at)
    {
        // Never sooner after the growl than any other bite.
        float time = MathF.Max(_t.StrikesFor, (_t.Warns - (Kind == StalkerAttack.Rush ? For : _t.Warns)) / BitesFrom);
        Vector2 to = at.Flat + Flat(at.Velocity) * time, way = to - here;
        if (Kind == StalkerAttack.Rush && way.LengthSquared() > 1f)
        {
            Vector2 left = Vector2.Normalize(new Vector2(way.Y, -way.X));
            to += left * (Vector2.Dot(left, facing) >= 0f ? PassesBy : -PassesBy);
            way = to - here;
        }
        float far = way.Length();
        way = Within(far < 0.05f ? facing : way / far, facing, StrikesAside);
        float spare = Kind == StalkerAttack.Flank ? 0.3f : 0f;
        far = Math.Clamp(far - Mouth - spare, 0.15f, 1.1f * _t.RushSpeed * time);
        _leap = way * (far / time);
        _leapTo = _finder.Surfaces.OnGround(here + way * (far + Mouth));
        (_leapTime, _sinceLeap, _bitten, _fed, _ready) = (time, 0f, false, false, false);
        Leaps++;
        Go(StalkerAct.Strike);
    }

    /// <summary>On past them, to turn further off. Null: that is enough.</summary>
    private StalkerWish? Pass(Vector2 here, Vector2 facing)
    {
        Vector2 on = here + facing * 2.5f;
        return For < _t.PassesFor && _finder.IsClear(here, on) ? new StalkerWish { Goal = _finder.Surfaces.OnGround(on), Direct = true, Speed = 0.8f * _t.RushSpeed } : null;
    }

    private void Miss()
    {
        _bitten = true;
        Bit?.Invoke(-1);
    }

    private static float Bearing(Vector2 of, Vector2 from) => MathF.Atan2(from.Y - of.Y, from.X - of.X);

    private static Vector2 Towards(float bearing) => new(MathF.Cos(bearing), MathF.Sin(bearing));

    /// <summary>A way, or the nearest to it no further than this (radians) from where it faces.</summary>
    private static Vector2 Within(Vector2 way, Vector2 facing, float most)
    {
        float off = StalkerWalk.Angle(StalkerWalk.YawOf(way) - StalkerWalk.YawOf(facing));
        if (MathF.Abs(off) <= most) return way;
        float yaw = StalkerWalk.YawOf(facing) + Math.Clamp(off, -most, most);
        return new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw));
    }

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
        way = Within(way, facing, LeapsAside);
        Kind = StalkerAttack.Leap;
        // The mouth gets there, and only just if they stand: the body stays short of them.
        float spare = 0.3f * (1f - Math.Clamp(Flat(at.Velocity).Length() / 3f, 0f, 1f));
        far = MathF.Max(0.15f, MathF.Min(far, _t.LeapsUpTo) - Mouth - spare);
        _leap = way * (far / time);
        _leapTo = _finder.Surfaces.OnGround(here + way * far);
        (_leapTime, _sinceLeap, _bitten, _fed) = (time, 0f, false, false);
        (Leaps, _ready) = (Leaps + 1, false);
        Go(StalkerAct.Leap);
        float up = Math.Clamp(at.Feet.Y - feet.Y, -1f, _t.StepUp);
        Leapt?.Invoke(up / time + 0.5f * Gravity * time);
        return true;
    }

    /// <summary>Whoever its mouth meets, once a leap.</summary>
    private void Snap(Vector3 feet, IReadOnlyList<StalkerPrey> people)
    {
        // Where it comes down, which is what one sees coming; not on whoever it flies past.
        if (_bitten || _sinceLeap < BitesFrom * _leapTime) return;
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
}
