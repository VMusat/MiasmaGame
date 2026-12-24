using System.Numerics;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

internal enum PreyStyle
{
    /// <summary>Does nothing at all.</summary>
    Stands,
    /// <summary>Away from it, whatever it does.</summary>
    Straight,
    /// <summary>Away, and to one side when it leaps.</summary>
    Dodger,
    /// <summary>Stands up to it, and steps aside when it comes.</summary>
    Faces,
    /// <summary>To the nearest rock it can get onto, and stays there until it goes.</summary>
    Climber,
    /// <summary>Out of its sight, and keeps something between them.</summary>
    Hider,
    /// <summary>Stands there and does as a companion does when it comes (<see cref="Person.Dodge"/>).</summary>
    Companion,
    /// <summary>Stays by the first of the others.</summary>
    Follows,
}

/// <summary>
/// A hunt without the engine: the dog and simulated people on a level's ground, with the player's speeds, breath and a
/// person's reflexes. People keep to where one can walk; a leap ends against what is solid.
/// </summary>
internal sealed class HuntGame
{
    public const float Dt = 1f / 60f, Reflex = 0.28f;

    public sealed class Person
    {
        public PreyStyle Style;
        public CompanionDodge? Dodge;
        public float Runs = 7f;
        public float Reflex = HuntGame.Reflex;
        public Vector3 Feet;
        public Vector2 Velocity;
        public readonly Stamina Breath = new();
        public Health Life = new();
        public float Climbing, React, Think;
        public Vector2? Goal;
        public Vector2 Side;
        public bool Up, Aware;
        public Vector2 Flat => new(Feet.X, Feet.Z);
        public readonly List<PathStep> Path = [];
        public int At;
    }

    private readonly CompanionPathfinder _finder;
    private readonly float[] _noMiasma;
    private readonly DeterministicRandom _random;
    private readonly List<StalkerPrey> _seen = [];

    public HuntGame(LevelData level, WalkSurfaces people, WalkSurfaces dogs, SightLines lines, MiasmaSimulation miasma, StalkerTuning tuning, Vector2 dog, Vector2 faces, ulong seed)
    {
        (Level, Lines, Tuning) = (level, lines, tuning);
        _random = new DeterministicRandom(seed);
        _finder = new CompanionPathfinder(people, WalkerAbility.Full with { ClimbUp = 0.5f, JumpUp = 0.5f });
        _noMiasma = new float[people.GroundNodes];
        (_dogs, _miasma) = (dogs, miasma);
        Dog = Bring(dog, faces, seed);
    }

    private readonly WalkSurfaces _dogs;
    private readonly MiasmaSimulation _miasma;

    public sealed class Hound(Stalker self)
    {
        public Stalker Self { get; } = self;
        public Vector3 Feet = self.Feet;
        public float Rise, Warned = float.NegativeInfinity;
    }

    public List<Hound> Hounds { get; } = [];
    public StalkerPair? Pair { get; private set; }

    /// <summary>One more dog; the first two are a pair.</summary>
    public Stalker Bring(Vector2 at, Vector2 faces, ulong seed)
    {
        var hound = new Hound(Stalker.In(Level, _miasma, Lines, _dogs, Tuning, at, StalkerWalk.YawOf(faces - at), seed));
        StalkerHunt hunt = hound.Self.Mind.Hunt;
        hunt.Growled += leaps =>
        {
            Growls++;
            if (leaps) hound.Warned = Time;
        };
        hunt.Leapt += up => hound.Rise = up;
        hunt.Bit += who =>
        {
            if (who < 0) return;
            LeastWarning = MathF.Min(LeastWarning, Time - hound.Warned);
            People[who].Life.Hurt(Tuning.BiteHarm);
            Bitten.Add((Time, who));
        };
        Hounds.Add(hound);
        if (Hounds.Count == 2) Pair = new StalkerPair(Hounds[0].Self, hound.Self);
        return hound.Self;
    }

    /// <summary>The one somebody minds: whichever is in the air at them, else the nearest that hunts, else the nearest.</summary>
    private Hound Minds(Person p)
    {
        (Hound best, float most) = (Hounds[0], float.MinValue);
        foreach (Hound h in Hounds)
        {
            StalkerHunt hunt = h.Self.Mind.Hunt;
            float score = -Vector2.Distance(p.Flat, new(h.Feet.X, h.Feet.Z)) + (hunt.Act is StalkerAct.Leap or StalkerAct.Strike ? 200f : hunt.Act != StalkerAct.None ? 100f : 0f);
            if (score > most) (best, most) = (h, score);
        }
        return best;
    }

    public LevelData Level { get; }
    public SightLines Lines { get; }
    public StalkerTuning Tuning { get; }
    public Stalker Dog { get; }
    public List<Person> People { get; } = [];
    public List<(float At, int Who)> Bitten { get; } = [];
    public float Time { get; private set; }
    public float LeastWarning { get; private set; } = float.PositiveInfinity;
    public int Growls { get; private set; }

    public Vector3 Ground(Vector2 p) => new(p.X, Level.World.Terrain.SampleHeight(p.X, p.Y), p.Y);

    public Person Add(PreyStyle style, Vector2 at)
    {
        _finder.NearestReachable(Ground(at), Ground(at), out Vector3 feet);
        var person = new Person { Style = style, Feet = feet };
        People.Add(person);
        return person;
    }

    public void Run(float seconds, Func<bool>? until = null, Action? each = null)
    {
        for (float end = Time + seconds; Time < end && until?.Invoke() != true; Time += Dt)
        {
            _seen.Clear();
            foreach (Person p in People)
            {
                Move(p);
                _seen.Add(new StalkerPrey(p.Feet, new(p.Velocity.X, 0f, p.Velocity.Y), !p.Life.Empty));
            }
            Pair?.Update(Dt);
            foreach (Hound h in Hounds) MoveDog(h, h.Self.Update(Dt, h.Feet, _seen));
            each?.Invoke();
        }
    }

    private void MoveDog(Hound dog, Vector2 v)
    {
        var here = new Vector2(dog.Feet.X, dog.Feet.Z);
        bool flies = dog.Self.Mind.Hunt.Act == StalkerAct.Leap;
        Vector2 to = here + v * Dt;
        // Against a trunk or a rock it stops.
        if (v.LengthSquared() > 0.01f && Lines.Reach(dog.Feet + new Vector3(0f, 0.9f, 0f), new Vector3(to.X, dog.Feet.Y + 0.9f, to.Y) + 0.4f * new Vector3(v.X, 0f, v.Y) / v.Length()) < 1f) to = here;
        // Nor into a block too low for that line to meet, but too high to step onto.
        if (!flies && !Shut(here) && Shut(to)) to = !Shut(new(to.X, here.Y)) ? new(to.X, here.Y) : !Shut(new(here.X, to.Y)) ? new(here.X, to.Y) : here;
        float size = Level.Land.Size - 1f;
        to = Vector2.Clamp(to, Vector2.One, new(size, size));
        Vector3 ground = Ground(to);
        dog.Rise -= StalkerHunt.Gravity * Dt;
        dog.Feet = flies ? ground with { Y = MathF.Max(ground.Y, dog.Feet.Y + dog.Rise * Dt) } : ground;
    }

    private bool Shut(Vector2 p)
    {
        foreach (RockBlock rock in Level.Land.Rocks)
        {
            if (rock.Size.Y <= Tuning.StepUp) continue;
            (float sin, float cos) = MathF.SinCos(rock.Yaw * MathF.PI / 180f);
            Vector2 d = p - rock.At, on = new(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos);
            if (MathF.Abs(on.X) < 0.5f * rock.Size.X + 0.3f && MathF.Abs(on.Y) < 0.5f * rock.Size.Z + 0.3f) return true;
        }
        return false;
    }

    // ---- People.

    private void Move(Person p)
    {
        if (p.Life.Empty || p.Style == PreyStyle.Stands) return;
        Hound minds = Minds(p);
        StalkerMind mind = minds.Self.Mind;
        StalkerHunt hunt = mind.Hunt;
        Vector2 dog = new(minds.Feet.X, minds.Feet.Z), away = p.Flat - dog;
        float gap = away.Length();
        away = gap > 0.01f ? away / gap : Vector2.UnitX;
        // It starts when the dog growls, not before.
        if (!p.Aware)
        {
            if (hunt.Act == StalkerAct.None) return;
            if ((p.React += Dt) < p.Reflex) return;
            (p.Aware, p.React) = (true, 0f);
        }
        if (p.Up)
        {
            // Down again when it has been gone for a moment.
            p.React = mind.Mood == StalkerMood.Patrol && gap > 14f ? p.React + Dt : 0f;
            if (p.React < 2f) return;
            _finder.NearestReachable(Ground(p.Flat), Ground(p.Flat), out Vector3 down);
            (p.Feet, p.Up, p.Aware, p.Goal, p.React) = (down, false, false, null, 0f);
            return;
        }
        Vector2 way = p.Style switch
        {
            PreyStyle.Climber => Climb(p, dog),
            PreyStyle.Hider => Hide(p, dog, gap, away),
            PreyStyle.Follows => Vector2.Distance(p.Flat, People[0].Flat) > 1.6f ? People[0].Flat - p.Flat : default,
            PreyStyle.Faces => default,
            PreyStyle.Companion => p.Dodge!.Update(Dt, p.Flat, hunt.Act is StalkerAct.Leap or StalkerAct.Strike ? new StrikeLine(dog, minds.Self.Walk.Facing, new(hunt.LeapTo.X, hunt.LeapTo.Z)) : null, to => Free(to) ? 0f : float.PositiveInfinity) ?? default,
            _ => Flee(p, away),
        };
        if (p.Style is PreyStyle.Dodger or PreyStyle.Hider or PreyStyle.Faces)
        {
            // Its own reflexes after the leap, straight across it.
            if (hunt.Act is StalkerAct.Leap or StalkerAct.Strike)
            {
                if ((p.React += Dt) >= p.Reflex)
                {
                    if (p.Side == default) p.Side = Across(p, dog);
                    way = p.Side;
                }
            }
            else if (hunt.Act is StalkerAct.Recover or StalkerAct.Pass && p.Side != default && hunt.For < 0.25f) way = p.Side;
            else (p.React, p.Side) = (0f, default);
        }
        bool runs = way != default && !p.Breath.Winded && (hunt.Act != StalkerAct.None || mind.Mood == StalkerMood.Search);
        // Who knows better keeps some breath for when it is near.
        if (p.Style is PreyStyle.Dodger or PreyStyle.Hider && gap > 7f && p.Breath.Share < 0.9f) runs = false;
        Vector2 wants = way == default ? default : Vector2.Normalize(way) * (runs ? p.Runs : 4.5f);
        Vector2 change = wants - p.Velocity;
        float most = 30f * Dt;
        p.Velocity += change.Length() > most ? Vector2.Normalize(change) * most : change;
        if (p.Velocity.Length() > 5.2f) p.Breath.Spend(7f * MathF.Min(1.2f, (p.Velocity.Length() - 5.2f) / 1.8f) * Dt);
        p.Breath.Update(Dt, p.Velocity.Length() < 0.2f);
        Vector2 to = p.Flat + p.Velocity * Dt;
        if (!Free(to))
        {
            // Along whatever is in the way.
            Vector2 x = new(to.X, p.Feet.Z), z = new(p.Feet.X, to.Y);
            to = Free(x) ? x : Free(z) ? z : p.Flat;
        }
        p.Velocity = (to - p.Flat) / Dt;
        p.Feet = Ground(to);
    }

    private bool Free(Vector2 p)
    {
        var (x, z) = MiasmaGrid.CellOf(p);
        return x > 0 && z > 0 && x < _finder.Map.Cells - 1 && z < _finder.Map.Cells - 1 && _finder.Map.IsWalkable(x, z);
    }

    private float Room(Vector2 from, Vector2 way, float upTo)
    {
        float d = 0f;
        while (d < upTo && Free(from + way * (d + 0.5f))) d += 0.5f;
        return d;
    }

    private Vector2 Across(Person p, Vector2 dog)
    {
        Vector2 line = Vector2.Normalize(p.Flat - dog), left = new(-line.Y, line.X);
        return Room(p.Flat, left, 4f) + 0.1f * _random.Range(-1f, 1f) >= Room(p.Flat, -left, 4f) ? left : -left;
    }

    /// <summary>The way with most room that is still away.</summary>
    private Vector2 Flee(Person p, Vector2 away)
    {
        if ((p.Think -= Dt) > 0f && p.Goal is { } on) return on;
        p.Think = p.Style == PreyStyle.Straight ? 1f : 0.4f;
        (Vector2 best, float most) = (away, float.MinValue);
        for (int k = -4; k <= 4; k++)
        {
            (float sin, float cos) = MathF.SinCos(k * 0.35f);
            var way = new Vector2(away.X * cos - away.Y * sin, away.X * sin + away.Y * cos);
            float score = Room(p.Flat, way, 14f) - 1.2f * MathF.Abs(k);
            if (score > most) (best, most) = (way, score);
        }
        p.Goal = best;
        return best;
    }

    private Vector2 Follow(Person p, Vector2 goal)
    {
        if ((p.Think -= Dt) <= 0f)
        {
            p.Think = 0.6f;
            _finder.Find(p.Feet, Ground(goal), _noMiasma, default, p.Path);
            p.At = p.Path.Count > 1 ? 1 : 0;
        }
        while (p.At < p.Path.Count - 1 && Vector2.Distance(p.Flat, p.Path[p.At].Flat) < 0.5f) p.At++;
        return p.At < p.Path.Count && Vector2.Distance(p.Flat, p.Path[p.At].Flat) > 0.2f ? p.Path[p.At].Flat - p.Flat : default;
    }

    private Vector2 Climb(Person p, Vector2 dog)
    {
        // The rock it gets to with the most to spare over the dog.
        (RockBlock? best, float most) = (null, float.MinValue);
        foreach (RockBlock rock in Level.Land.Rocks)
        {
            if (rock.Size.Y is < 1.3f or > 1.9f) continue;
            float score = Vector2.Distance(dog, rock.At) * 0.5f - Vector2.Distance(p.Flat, rock.At);
            if (score > most) (best, most) = (rock, score);
        }
        if (best is not { } up) return p.Flat - dog;
        float reach = 0.5f * MathF.Max(up.Size.X, up.Size.Z) + 1.2f;
        if (Vector2.Distance(p.Flat, up.At) > reach)
        {
            p.Climbing = 0f;
            return Follow(p, up.At);
        }
        // Up the side of it.
        if ((p.Climbing += Dt) < 0.75f) return default;
        (p.Up, p.Velocity, p.React) = (true, default, 0f);
        p.Feet = new Vector3(up.At.X, Ground(up.At).Y + up.Size.Y, up.At.Y);
        return default;
    }

    private Vector2 Hide(Person p, Vector2 dog, float gap, Vector2 away)
    {
        if (p.Goal is null || (p.Breath.Max > 0f && (p.Climbing -= Dt) <= 0f))
        {
            p.Climbing = 0.5f;
            Vector3 eye = Ground(dog) + new Vector3(0f, Stalker.EyeHeight, 0f);
            (Vector2 best, float most) = (p.Flat + away * 8f, float.MinValue);
            for (int k = 0; k < 90; k++)
            {
                float turn = k * 2.399963f, far = 1.5f + 13f * k / 90f;
                Vector2 at = p.Flat + far * new Vector2(MathF.Cos(turn), MathF.Sin(turn));
                if (!Free(at)) continue;
                float hidden = Lines.Clear(eye, Ground(at) + new Vector3(0f, 1.5f, 0f)) ? 0f : Lines.Clear(eye, Ground(at) + new Vector3(0f, 0.9f, 0f)) ? 3f : 10f;
                float score = hidden - 0.55f * far + 0.5f * MathF.Min(16f, Vector2.Distance(at, dog)) - (Vector2.Dot(at - p.Flat, away) < -0.5f * far ? 5f : 0f);
                if (score > most) (best, most) = (at, score);
            }
            p.Goal = best;
        }
        return Hounds.TrueForAll(h => h.Self.Mind.Mood == StalkerMood.Patrol) && gap > 10f ? default : Follow(p, p.Goal.Value);
    }
}
