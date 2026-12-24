using System.Numerics;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>
/// A whole stalker without a body: senses, mind and legs. The game gives it one (StalkerBody); a test can just add up the
/// velocity.
/// </summary>
public sealed class Stalker
{
    /// <summary>Between its two heads, over its feet and ahead of them.</summary>
    public const float EyeHeight = 1.05f, EyeAhead = 0.75f;

    public Stalker(StalkerSenses senses, StalkerWalk walk, StalkerPatrol patrol)
    {
        (Senses, Walk) = (senses, walk);
        Mind = new StalkerMind(senses, patrol);
    }

    /// <summary>One in a level, standing at a place.</summary>
    /// <param name="surfaces"><see cref="StalkerWalk.SurfacesOf"/> the level's world: all of its stalkers can share them.</param>
    public static Stalker In(LevelData level, MiasmaSimulation miasma, SightLines lines, WalkSurfaces surfaces, StalkerTuning tuning, Vector2 at, float yaw, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(miasma);
        var walk = new StalkerWalk(surfaces, tuning);
        walk.Finder.NearestReachable(surfaces.OnGround(at), surfaces.OnGround(at), out Vector3 feet);
        var patrol = new StalkerPatrol(walk.Finder, feet, miasma.Grid, level.Refuges.Select(r => r.At), tuning, seed);
        var stalker = new Stalker(new StalkerSenses(lines, miasma, tuning), walk, patrol);
        stalker.Place(feet, yaw);
        return stalker;
    }

    public StalkerSenses Senses { get; }
    public StalkerMind Mind { get; }
    public StalkerWalk Walk { get; }
    public Vector3 Feet { get; private set; }
    /// <summary>Sideways out of the other one's way (m/s).</summary>
    public Vector2 Nudge { get; set; }

    public Vector3 Eye
    {
        get
        {
            Vector2 ahead = Walk.Facing * EyeAhead;
            return Feet + new Vector3(ahead.X, EyeHeight, ahead.Y);
        }
    }

    public void Place(Vector3 feet, float yaw)
    {
        Feet = feet;
        Walk.Place(yaw);
        Mind.Reset();
    }

    public void Hear(Vector3 at, float reach) => Mind.Hear(Eye, at, reach);

    /// <param name="feet">Where its body really is.</param>
    /// <returns>The velocity it wants over the ground (X, Z).</returns>
    public Vector2 Update(float dt, Vector3 feet, IReadOnlyList<StalkerPrey> people)
    {
        Feet = feet;
        StalkerWish wish = Mind.Update(dt, feet, Eye, Walk.Yaw, Walk.Arrived, people, Walk.FallsShort, Walk.Speed);
        if (wish.Leap is { } leap) return Walk.Fly(leap);
        if (wish.Landed) Walk.Land();
        return Walk.Update(dt, feet, wish.Goal, wish.Speed, wish.Face, wish.Direct) + Nudge;
    }

    /// <summary>What a head looks at (world), a few metres off.</summary>
    public Vector3 Gaze(int head)
    {
        float yaw = Walk.Yaw + Mind.Head(head);
        Vector3 at = Eye + new Vector3(-MathF.Sin(yaw), -0.06f, -MathF.Cos(yaw)) * 7f;
        // Whoever it follows, it looks in the face, also up on a rock.
        if (head == Mind.Lead && Mind.Focus >= 0 && Mind.LastSeen(Mind.Focus) is { } feet)
        {
            float far = Vector2.Distance(new(feet.X, feet.Z), new(Eye.X, Eye.Z));
            at.Y = Eye.Y + (feet.Y + 1.2f - Eye.Y) * 7f / MathF.Max(1f, far);
        }
        return at;
    }

    public BeastInput Pose(Vector3 root, Vector3 velocity)
    {
        StalkerHunt hunt = Mind.Hunt;
        float growl = hunt.Act switch
        {
            StalkerAct.None => 0f, StalkerAct.Announce or StalkerAct.Gather or StalkerAct.Rush or StalkerAct.Round or StalkerAct.Strike => 1f, StalkerAct.Below or StalkerAct.Circle => 0.7f, StalkerAct.Chase => 0.4f, _ => 0f,
        };
        bool both = hunt.Act is StalkerAct.Gather or StalkerAct.Announce or StalkerAct.Rush or StalkerAct.Strike;
        BeastHead Head(int k) => new() { Gaze = Gaze(k), Growl = growl * (both || k == Mind.Lead ? 1f : 0.6f), Bite = hunt.Bite(second: k != Mind.Lead), Sniff = Mind.Focus < 0 && Mind.Heard is null && k != Mind.Lead ? Mind.Sniffs : 0f };
        return new BeastInput { Root = root, Yaw = Walk.Yaw, Velocity = velocity, Crouch = hunt.Act switch { StalkerAct.Gather => 1f, StalkerAct.Strike => 0.45f, StalkerAct.Circle => 0.3f, _ => 0f }, Airborne = hunt.Act == StalkerAct.Leap, Left = Head(0), Right = Head(1) };
    }
}
