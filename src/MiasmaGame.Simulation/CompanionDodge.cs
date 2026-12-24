using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation;

/// <summary>The last of an attack, when it cannot turn any more: from where, which way and to where its teeth go.</summary>
public readonly record struct StrikeLine(Vector2 From, Vector2 Way, Vector2 To);

/// <summary>
/// How a companion gets out of the way of a stalker, each in its own manner: the watchful see it coming sooner, the clumsy
/// later, and those who freeze stay where they are every other time. Pure and deterministic.
/// </summary>
public sealed class CompanionDodge(CompanionStats stats, ulong seed)
{
    /// <summary>Further than this (m) from where its teeth go, it is nothing to them.</summary>
    public const float Minds = 1.8f;
    // It goes on this long after the teeth have closed, and freezes this often if it is one of those.
    private const float GoesOnFor = 0.2f, FreezesAt = 0.5f;
    /// <summary>Nobody is always just as quick.</summary>
    public const float Varies = 0.08f;

    private readonly DeterministicRandom _random = new(seed);
    private float _for, _after, _reacts;
    private Vector2 _side;
    private bool _minds;

    /// <summary>Seconds from the leap until it moves, give or take <see cref="Varies"/>.</summary>
    public float ReactsIn { get; } = 0.38f - 0.18f * stats.Awareness + 0.06f * stats.Clumsiness - (stats.Combat == CombatAttitude.DefendsItself ? 0.04f : 0f);

    /// <summary>It stands and stares, this time.</summary>
    public bool Frozen { get; private set; }
    /// <summary>Attacks it has got out of the way of, or tried to.</summary>
    public int Tries { get; private set; }

    /// <param name="strike">The attack that comes its way, while it lasts.</param>
    /// <param name="cost">How bad a place to step to is: 0 good; infinite, it cannot.</param>
    /// <returns>Which way to run (unit); zero: it stays, frozen; null: nothing the matter.</returns>
    public Vector2? Update(float dt, Vector2 here, StrikeLine? strike, Func<Vector2, float> cost)
    {
        ArgumentNullException.ThrowIfNull(cost);
        if (strike is { } line && (_minds || Vector2.Distance(here, line.To) < Minds))
        {
            if (!_minds)
            {
                (_minds, _for, _side) = (true, 0f, default);
                _reacts = ReactsIn + Varies * _random.Range(-1f, 1f);
                Frozen = stats.Combat == CombatAttitude.Freezes && _random.Range(0f, 1f) < FreezesAt;
            }
            _after = GoesOnFor;
            _for += dt;
            if (Frozen) return Vector2.Zero;
            if (_for < _reacts) return null;
            if (_side == default) _side = Side(here, line, cost);
            return _side == default ? null : _side;
        }
        if (_minds && (_after -= dt) > 0f) return Frozen ? Vector2.Zero : _side == default ? null : _side;
        (_minds, Frozen) = (false, false);
        return null;
    }

    /// <summary>Across it, to the side it is already on unless the other is much better; none: there is no room.</summary>
    private Vector2 Side(Vector2 here, StrikeLine line, Func<Vector2, float> cost)
    {
        Vector2 left = new(line.Way.Y, -line.Way.X);
        float on = Vector2.Dot(here - line.From, left);
        float a = cost(here + 1.6f * left) - 0.5f * on, b = cost(here - 1.6f * left) + 0.5f * on;
        if (float.IsPositiveInfinity(a) && float.IsPositiveInfinity(b)) return default;
        Tries++;
        return a <= b ? left : -left;
    }
}
