using System.Numerics;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>What the two-headed dog sees, hears and does about it, without its body (Milestone 7).</summary>
public class StalkerTests
{
    private const float Dt = 1f / 60f;
    private static readonly StalkerTuning Tuning = new();

    /// <summary>Flat and open, 60 m a side, with a tall rock, a trunk's worth of one, and a low ledge.</summary>
    private static readonly LevelData Open = LevelTests.Plain(60) with { Refuges = [new("lantern", new(48, 48), 3f)], Determined = [new("lantern", new(48, 48), 7f, 1f)] };
    private static readonly LevelData Rocky = Open with { Land = Open.Land with { Rocks = [new("tall", new(30, 30), new(6, 3, 1.2f)), new("low", new(14, 30), new(4, 0.7f, 1.2f))] } };

    private sealed class Clearing
    {
        public Clearing(LevelData level, Vector2 at, Vector2 towards, ulong seed = 1, IReadOnlyList<MiasmaZone>? fog = null)
        {
            Level = level with { Zones = fog ?? [] };
            Miasma = Level.NewSimulation(MiasmaSettings.Default with { AmbientWind = 0f });
            Dog = Stalker.In(Level, Miasma, new SightLines(Level.World), StalkerWalk.SurfacesOf(Level.World), Tuning, at, StalkerWalk.YawOf(towards - at), seed);
            _feet = Ground(at);
            Dog.Place(_feet, Dog.Walk.Yaw);
        }

        private Vector3 _feet;
        public LevelData Level { get; }
        public MiasmaSimulation Miasma { get; }
        public Stalker Dog { get; }
        public List<StalkerPrey> People { get; } = [];
        public float Time { get; private set; }
        public float Fastest { get; private set; }

        public Vector3 Ground(Vector2 p) => new(p.X, Level.World.Terrain.SampleHeight(p.X, p.Y), p.Y);

        public void Run(float seconds, Func<bool>? until = null, Action? each = null)
        {
            for (float end = Time + seconds; Time < end && until?.Invoke() != true; Time += Dt)
            {
                each?.Invoke();
                Vector2 v = Dog.Update(Dt, _feet, People);
                Fastest = MathF.Max(Fastest, v.Length());
                _feet = Ground(new Vector2(_feet.X, _feet.Z) + v * Dt);

            }
        }

        public float SecondsToBeSure(float patience = 12f)
        {
            float from = Time;
            Run(patience, () => Dog.Mind.Mood == StalkerMood.Sure);
            return Dog.Mind.Mood == StalkerMood.Sure ? Time - from : float.PositiveInfinity;
        }
    }

    private static Clearing Facing(LevelData level, Vector2 dog, Vector2 person, bool turned = false, IReadOnlyList<MiasmaZone>? fog = null)
    {
        var c = new Clearing(level, dog, turned ? 2f * dog - person : person, fog: fog);
        c.People.Add(new StalkerPrey(c.Ground(person), default));
        return c;
    }

    [Fact]
    public void ItMakesSureOfYou_SoonerTheNearerYouAre_AndNotBeyondItsSight()
    {
        float near = Facing(Open, new(20, 10), new(20, 15)).SecondsToBeSure();
        float middle = Facing(Open, new(20, 10), new(20, 22)).SecondsToBeSure();
        float far = Facing(Open, new(20, 10), new(20, 36)).SecondsToBeSure(3f);
        Assert.InRange(near, 0.2f, 2f);
        Assert.InRange(middle, near + 0.5f, 8f);
        Assert.Equal(float.PositiveInfinity, far);
    }

    [Theory]
    [InlineData(6f)]
    [InlineData(12f)]
    [InlineData(18f)]
    public void BehindIt_YouAreNotSeen(float metres)
    {
        Clearing c = Facing(Open, new(30, 30), new(30, 30 - metres), turned: true);
        // While it goes nowhere: patrolling it would turn round.
        var mind = new StalkerMind(c.Dog.Senses, new StalkerPatrol(c.Dog.Walk.Finder, c.Dog.Feet, c.Miasma.Grid, [], Tuning, 3));
        for (float t = 0f; t < 20f; t += Dt) mind.Update(Dt, c.Dog.Feet, c.Dog.Eye, c.Dog.Walk.Yaw, true, c.People);
        Assert.Equal(0f, mind.Suspicion(0));
        Assert.True(mind.Exposed(0) > 0.9f, "nothing hid them but where it looked");
    }

    [Fact]
    public void ATallRockHides_AndALowOneOnlyTheLegs()
    {
        var c = new Clearing(Rocky, new(30, 24), new(30, 30));
        Assert.Equal(0f, c.Dog.Senses.Exposed(c.Dog.Eye, c.Ground(new(30, 36))));
        Assert.True(c.Dog.Senses.Exposed(c.Dog.Eye, c.Ground(new(38, 36))) > 0.9f);
        var low = new Clearing(Rocky, new(14, 24), new(14, 30));
        Assert.InRange(low.Dog.Senses.Exposed(low.Dog.Eye, low.Ground(new(14, 32))), 0.6f, 0.8f);
    }

    [Fact]
    public void FogHides_AndIsNotEnoughWhenThin()
    {
        float Behind(float thickness) => Facing(Open, new(20, 10), new(20, 24), fog: [new("bank", new(20, 18), 4f, thickness)]).SecondsToBeSure();
        float clear = Facing(Open, new(20, 10), new(20, 24)).SecondsToBeSure();
        Assert.InRange(Behind(0.2f), clear - 1f, clear + 1f);
        Assert.Equal(float.PositiveInfinity, Behind(3.5f));
        // Inside it, a couple of metres from the edge.
        Clearing inside = Facing(Open, new(20, 10), new(20, 22), fog: [new("bank", new(20, 24), 6f, 3f)]);
        Assert.Equal(0f, inside.Dog.Senses.Exposed(inside.Dog.Eye, inside.People[0].Feet));
    }

    [Fact]
    public void KeepingStill_BuysTime_AndRunningCostsIt()
    {
        float Seconds(float speed)
        {
            Clearing c = Facing(Open, new(20, 10), new(20, 24));
            c.People[0] = c.People[0] with { Velocity = new(speed, 0f, 0f) };
            return c.SecondsToBeSure();
        }
        Assert.True(Seconds(0f) > 1.2f * Seconds(4f));
        Assert.True(Seconds(4f) > 1.1f * Seconds(7f));
    }

    [Fact]
    public void OneHeadTurnsFirst_ThenTheOther_AndNobodyIsFoundWithoutWarning()
    {
        Clearing c = Facing(Open, new(20, 10), new(32, 21));
        c.Dog.Place(c.Dog.Feet, StalkerWalk.YawOf(new(0.6f, 1f)));
        (float one, float both, float sure) = (-1f, -1f, -1f);
        float to() => StalkerWalk.Angle(StalkerWalk.YawOf(c.People[0].Flat - new Vector2(c.Dog.Eye.X, c.Dog.Eye.Z)) - c.Dog.Walk.Yaw);
        c.Run(14f, () => sure >= 0f, () =>
        {
            StalkerMind m = c.Dog.Mind;
            bool other = MathF.Abs(m.Head(1 - m.Lead) - to()) < 0.12f, lead = MathF.Abs(m.Head(m.Lead) - to()) < 0.12f;
            if (one < 0f && m.Focus == 0 && lead) one = c.Time;
            if (both < 0f && m.Suspicion(0) >= Tuning.BothHeads && lead && other) both = c.Time;
            if (m.Mood == StalkerMood.Sure) sure = c.Time;
        });
        Assert.True(one >= 0f && both > one + 0.3f && sure > both, $"one {one}, both {both}, sure {sure}");
    }

    [Fact]
    public void ASound_TellsItWhichWay_ButNotThatYouAreThere()
    {
        Clearing c = Facing(Rocky, new(30, 22), new(30, 36));
        c.Run(0.1f);
        for (int k = 0; k < 3; k++)
        {
            c.Dog.Hear(c.People[0].Feet, 24f);
            c.Run(0.4f);
        }
        StalkerMind mind = c.Dog.Mind;
        Assert.True(mind.Heard is not null && mind.Mood == StalkerMood.Wary, mind.Mood.ToString());
        Assert.Equal(0f, mind.Suspicion(0));
        Vector3 guess = mind.Heard!.Value.Guess - c.Dog.Eye, real = c.People[0].Feet - c.Dog.Eye;
        float off = MathF.Abs(StalkerWalk.Angle(StalkerWalk.YawOf(new(guess.X, guess.Z)) - StalkerWalk.YawOf(new(real.X, real.Z))));
        Assert.True(off < Tuning.EarError * MathF.PI / 180f + 1e-3f, $"{off}");
        // Too far, or muffled by the rock, it is not there at all.
        var deaf = new Clearing(Rocky, new(30, 22), new(30, 36));
        deaf.Dog.Hear(c.People[0].Feet, 13f);
        Assert.Null(deaf.Dog.Mind.Heard);
    }

    [Fact]
    public void WithEnoughNoise_ItGoesToSee_AndThenForgets()
    {
        var c = new Clearing(Open, new(12, 12), new(12, 0));
        Vector3 at = c.Ground(new(30, 14));
        for (int k = 0; k < 8 && c.Dog.Mind.Mood != StalkerMood.Search; k++)
        {
            c.Dog.Hear(at, 40f);
            c.Run(0.4f);
        }
        Assert.Equal(StalkerMood.Search, c.Dog.Mind.Mood);
        float nearest = float.MaxValue;
        c.Run(40f, () => c.Dog.Mind.Mood == StalkerMood.Patrol, () => nearest = MathF.Min(nearest, Vector3.Distance(c.Dog.Feet, at)));
        Assert.True(nearest < 9f, $"it came within {nearest} m");
        Assert.Equal(StalkerMood.Patrol, c.Dog.Mind.Mood);
    }

    [Fact]
    public void LosingYou_ItLooksWhereItSawYouLast_ThenGoesBackToItsRounds()
    {
        Clearing c = Facing(Rocky, new(30, 22), new(24, 32));
        Assert.True(c.SecondsToBeSure() < 12f);
        Vector3 last = c.People[0].Feet;
        c.People[0] = new StalkerPrey(c.Ground(new(56, 4)), default);
        c.Run(Tuning.LosesAfter - 0.2f);
        Assert.Equal(StalkerMood.Sure, c.Dog.Mind.Mood); // not at once
        float nearest = float.MaxValue, from = c.Time;
        int lost = 0;
        c.Dog.Mind.Lost += _ => lost++;
        c.People[0] = new StalkerPrey(c.Ground(new(2, 58)), default);
        c.Run(3f, () => c.Dog.Mind.Mood == StalkerMood.Search);
        Assert.True(c.Dog.Mind.LastSeen(0) is { } seen && Vector3.Distance(seen, last) < 0.1f);
        c.People[0] = default;
        c.Run(30f, () => c.Dog.Mind.Mood == StalkerMood.Patrol, () => nearest = MathF.Min(nearest, Vector3.Distance(c.Dog.Feet, last)));
        Assert.Equal(1, lost);
        Assert.True(nearest < 1.5f, $"{nearest} m from where it saw them");
        Assert.InRange(c.Time - from, 8f, 24f);
    }

    [Fact]
    public void ItsRounds_TakeItAllOver_AndMoreToWhatIsDetermined()
    {
        int visits = 0;
        var cells = new HashSet<(int, int)>();
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var c = new Clearing(Rocky, new(10, 10), new(20, 20), seed);
            bool there = false;
            c.Run(240f, each: () =>
            {
                cells.Add(((int)c.Dog.Feet.X / 10, (int)c.Dog.Feet.Z / 10));
                bool now = Vector2.Distance(new(c.Dog.Feet.X, c.Dog.Feet.Z), new(48, 48)) < 6f;
                if (now && !there) visits++;
                there = now;
            });
            Assert.Equal(0, c.Dog.Walk.StuckCount);
            Assert.True(c.Fastest <= Tuning.PatrolSpeed + 0.01f);
        }
        // 24 minutes: at least once every three it looks in at the lantern.
        Assert.True(visits >= 8, $"{visits} visits");
        Assert.True(cells.Count >= 24, $"{cells.Count} of 36 parts of the map, {visits} visits");
    }

    [Fact]
    public void TheSameSeed_DoesTheSame()
    {
        Vector3 End(ulong seed)
        {
            var c = new Clearing(Rocky, new(10, 10), new(20, 20), seed);
            c.People.Add(new StalkerPrey(c.Ground(new(26, 40)), default));
            c.Run(60f);
            return c.Dog.Feet;
        }
        Assert.Equal(End(5), End(5));
        Assert.NotEqual(End(5), End(6));
    }

    [Fact]
    public void ItTakesInAll_InAFractionOfAStep()
    {
        LevelData forest = LevelData.Forest(MiasmaSettings.Default);
        var senses = new StalkerSenses(new SightLines(forest.World), forest.NewSimulation(MiasmaSettings.Default), Tuning);
        Vector3 eye = new(forest.Entrance.X, forest.World.Terrain.SampleHeight(forest.Entrance.X, forest.Entrance.Y) + 1f, forest.Entrance.Y);
        // The best of several goes: the other tests run at the same time.
        double each = double.MaxValue;
        for (int go = 0; go < 6; go++)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int k = 0; k < 100; k++) senses.Exposed(eye, eye + new Vector3(12f, -1f, k % 20));
            each = Math.Min(each, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / 100);
        }
        Assert.True(each < 0.25, $"{each:0.000} ms a look"); // three people, ten times a second
    }
}
