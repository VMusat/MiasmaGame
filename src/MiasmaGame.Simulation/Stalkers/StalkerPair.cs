using System.Numerics;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>
/// Two dogs that hunt together (Valentin, 2026-12-24: they take turns to attack and share out the room as they go round).
/// One attacks at a time, then it is the other's turn; the one that waits keeps to the far side of the prey, or cuts
/// them off if they run. Whoever finds somebody calls the other, and waits a while for it unless they run.
/// </summary>
public sealed class StalkerPair
{
    private readonly Stalker[] _dogs;
    private readonly StalkerTuning _t;
    private readonly bool[] _attacking = new bool[2];
    private float _pause, _waits, _held, _sense = 1f;

    public StalkerPair(Stalker one, Stalker other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);
        _dogs = [one, other];
        _t = one.Senses.Tuning;
    }

    /// <summary>Whose turn it is to attack (0 or 1).</summary>
    public int Turn { get; private set; }
    /// <summary>Both are after somebody.</summary>
    public bool Together { get; private set; }

    /// <summary>Before the two of them think, every step.</summary>
    public void Update(float dt)
    {
        StalkerMind a = _dogs[0].Mind, b = _dogs[1].Mind;
        _pause -= dt;
        // They do not walk through each other.
        Vector2 off = Flat(_dogs[0]) - Flat(_dogs[1]);
        float gap = off.Length();
        Vector2 push = gap < 1.6f ? (gap > 0.05f ? off / gap : Vector2.UnitX) * (1.6f - gap) * 3f : default;
        (_dogs[0].Nudge, _dogs[1].Nudge) = (push, -push);
        for (int k = 0; k < 2; k++)
        {
            StalkerHunt hunt = _dogs[k].Mind.Hunt;
            // It has had its go.
            if (_attacking[k] && !hunt.Attacking) (Turn, _pause, _held) = (1 - k, _t.Between, 0f);
            else if (hunt.Attacking && !_attacking[k]) Turn = k;
            _attacking[k] = hunt.Attacking;
        }
        bool hunts0 = a.Hunt.Act != StalkerAct.None, hunts1 = b.Hunt.Act != StalkerAct.None;
        Together = hunts0 && hunts1;
        float apart = Vector2.Distance(Flat(_dogs[0]), Flat(_dogs[1]));
        // The second keeps near the first on their rounds.
        (a.Near, b.Near) = (null, _dogs[0].Feet);
        (a.Shares, b.Shares) = (hunts1 ? b.Hunt.Prey : -1, hunts0 ? a.Hunt.Prey : -1);
        if (Together) BothHunt(dt, a.Hunt, b.Hunt);
        else if (hunts0 || hunts1) OneHunts(dt, hunts0 ? 0 : 1, apart);
        else
        {
            _waits = _held = 0f;
            foreach (Stalker dog in _dogs) (dog.Mind.Hunt.MayAttack, dog.Mind.Hunt.Partner) = (true, null);
        }
    }

    private void OneHunts(float dt, int who, float apart)
    {
        StalkerMind hunter = _dogs[who].Mind, other = _dogs[1 - who].Mind;
        other.Hunt.MayAttack = true;
        other.Hunt.Partner = hunter.Hunt.Partner = null;
        bool comes = apart < _t.CallsWithin && hunter.LastSeen(hunter.Hunt.Prey) is { } at && other.Called(_dogs[1 - who].Feet, at);
        // It holds them there until the other comes, but not for ever, nor if they run.
        _waits = comes ? _waits + dt : _t.WaitsForOther;
        hunter.Hunt.MayAttack = hunter.Hunt.Attacking || hunter.Hunt.Flees || _waits >= _t.WaitsForOther;
        Turn = who;
    }

    private void BothHunt(float dt, StalkerHunt a, StalkerHunt b)
    {
        _held += dt;
        StalkerHunt mine = _dogs[Turn].Mind.Hunt, others = _dogs[1 - Turn].Mind.Hunt;
        // A turn that comes to nothing (too far, somebody up on a rock) goes to the other.
        if (!mine.Attacking && _pause <= 0f && (_held > (mine.Flees ? 2f : 7f) || mine.Act == StalkerAct.Below && others.Act != StalkerAct.Below))
        {
            Turn = 1 - Turn;
            _held = 0f;
            (mine, others) = (others, mine);
        }
        bool same = a.Prey == b.Prey;
        // First each to its place, unless they run or it takes too long.
        bool placed = !same || mine.Flees || _held > _t.Between + 3.5f || _dogs[Turn].Mind.LastSeen(a.Prey) is not { } prey || Between(prey) > 1.75f;
        (mine.MayAttack, others.MayAttack) = (_pause <= 0f && placed || mine.Attacking, false);
        (a.Partner, b.Partner) = (same ? Flat(_dogs[1]) : null, same ? Flat(_dogs[0]) : null);
        // The same way round, whichever of them had to turn back.
        _sense = a.Sense != _sense ? a.Sense : b.Sense;
        a.Sense = b.Sense = _sense;
    }

    /// <summary>The angle (radians) between the two of them, from their prey.</summary>
    private float Between(Vector3 prey)
    {
        Vector2 at = new(prey.X, prey.Z), a = Flat(_dogs[0]) - at, b = Flat(_dogs[1]) - at;
        float sizes = a.Length() * b.Length();
        return sizes < 0.01f ? 0f : MathF.Acos(Math.Clamp(Vector2.Dot(a, b) / sizes, -1f, 1f));
    }

    private static Vector2 Flat(Stalker dog) => new(dog.Feet.X, dog.Feet.Z);
}
