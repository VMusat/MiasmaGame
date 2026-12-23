using System.Globalization;
using System.Numerics;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The dog's chase, leap and bite, against simulated people (Milestone 7, step 5).</summary>
public class StalkerHuntTests(ITestOutputHelper output)
{
    private static readonly StalkerTuning Tuning = new();
    private const int Games = 20;

    /// <summary>What the games on one level share: working it out once.</summary>
    private sealed class Ground
    {
        public Ground(LevelData level)
        {
            Level = level;
            People = new WalkSurfaces(level.World, new WalkabilityMap(level.World, characterRadius: 0.4f));
            Dogs = StalkerWalk.SurfacesOf(level.World);
            Lines = new SightLines(level.World);
            Miasma = level.NewSimulation(MiasmaSettings.Default with { AmbientWind = 0f });
        }

        public LevelData Level { get; }
        public WalkSurfaces People { get; }
        public WalkSurfaces Dogs { get; }
        public SightLines Lines { get; }
        public MiasmaSimulation Miasma { get; }

        public HuntGame Game(Vector2 dog, Vector2 faces, ulong seed) => new(Level, People, Dogs, Lines, Miasma, Tuning, dog, faces, seed);
    }

    private static readonly Lazy<Ground> Plain = new(() => new Ground(LevelTests.Plain(120)));
    private static readonly Lazy<Ground> Clearing = new(() => new Ground(LevelData.FromJson(File.ReadAllText(Path.Combine(LevelFilesTests.Folder(), "clearing.json"))) with { Zones = [], Springs = [] }));

    /// <summary>Somebody somewhere, and the dog facing them some 14 m away with nothing in between.</summary>
    private static (Vector2 Person, Vector2 Dog) Somewhere(Ground g, DeterministicRandom random)
    {
        float size = g.Level.Land.Size;
        for (; ; )
        {
            var person = new Vector2(random.Range(0.2f, 0.8f), random.Range(0.2f, 0.8f)) * size;
            float turn = random.Range(0f, MathF.Tau), far = random.Range(12f, 16f);
            Vector2 dog = person + far * new Vector2(MathF.Cos(turn), MathF.Sin(turn));
            if (dog.X < 5f || dog.Y < 5f || dog.X > size - 5f || dog.Y > size - 5f) continue;
            if (!Walkable(g.People, person) || !Walkable(g.Dogs, dog)) continue;
            Vector3 eye = new(dog.X, g.Level.World.Terrain.SampleHeight(dog.X, dog.Y) + 1f, dog.Y), chest = new(person.X, g.Level.World.Terrain.SampleHeight(person.X, person.Y) + 1f, person.Y);
            if (g.Lines.Clear(eye, chest)) return (person, dog);
        }
    }

    private static bool Walkable(WalkSurfaces s, Vector2 p)
    {
        var (x, z) = MiasmaGrid.CellOf(p);
        return s.Map.IsWalkable(x, z);
    }

    /// <summary>Bites in all, and games out of <see cref="Games"/> of forty seconds in which they were bitten once at most. Nobody is ever bitten without warning.</summary>
    private (int Away, int Bites) Play(Ground g, PreyStyle style, float seconds = 40f)
    {
        int escaped = 0, away = 0, bites = 0, leaps = 0, feints = 0, lost = 0, tired = 0;
        float first = 0f, warning = float.PositiveInfinity;
        for (ulong seed = 1; seed <= Games; seed++)
        {
            (Vector2 person, Vector2 dog) = Somewhere(g, new DeterministicRandom(seed * 7919));
            HuntGame game = g.Game(dog, person, seed);
            game.Add(style, person);
            game.Dog.Mind.Lost += _ => lost++;
            game.Dog.Mind.GaveUp += _ => tired++;
            game.Run(12f, () => game.Dog.Mind.Mood == StalkerMood.Sure);
            float from = game.Time;
            game.Run(seconds, () => game.People[0].Life.Empty);
            if (game.Bitten.Count == 0) escaped++;
            if (game.Bitten.Count <= 1) away++;
            bites += game.Bitten.Count;
            leaps += game.Dog.Mind.Hunt.Leaps;
            feints += game.Dog.Mind.Hunt.Feints;
            first += (game.Bitten.Count > 0 ? game.Bitten[0].At : game.Time) - from;
            warning = MathF.Min(warning, game.LeastWarning);
        }
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"GAMES {g.Level.Name} {style}: unbitten {escaped}/{Games}, away {away}, {bites / (float)Games:0.0} bites and {leaps / (float)Games:0.0} leaps and {feints / (float)Games:0.0} feints a game, first bite {first / Games:0.0} s, lost {lost}, gave up {tired}, least warning {warning:0.00} s"));
        Assert.True(warning >= Tuning.Warns - 0.02f, $"bitten {warning} s after the growl");
        Assert.True(feints <= 0.5f * leaps + 5, $"{feints} warnings of nothing for {leaps} leaps");
        return (away, bites);
    }

    [Fact]
    public void RunningStraight_InTheOpen_DoesNotSaveYou()
    {
        // A burst of breath at the growl makes a leap fall short now and then, but only puts it off.
        (int away, int bites) = Play(Plain.Value, PreyStyle.Straight);
        Assert.True(away <= 6 && bites >= 2 * Games, $"{away} away, {bites} bites");
    }

    [Fact]
    public void Dodging_SavesYouMostly() => Assert.True(Play(Clearing.Value, PreyStyle.Dodger).Away >= 14);

    [Fact]
    public void Climbing_SavesYouMostly() => Assert.True(Play(Clearing.Value, PreyStyle.Climber).Away >= 14);

    [Fact]
    public void Hiding_SavesYouMostly() => Assert.True(Play(Clearing.Value, PreyStyle.Hider).Away >= 12);

    [Fact]
    public void Apart_YouAreTheOneItBites()
    {
        int First(float apart)
        {
            int you = 0;
            for (ulong seed = 1; seed <= Games; seed++)
            {
                var random = new DeterministicRandom(seed * 104729);
                Vector2 middle = new(60f, 60f), dog = middle + new Vector2(random.Range(-4f, 4f), 13f);
                HuntGame game = Plain.Value.Game(dog, middle, seed);
                float side = seed % 2 == 0 ? 1f : -1f;
                game.Add(PreyStyle.Stands, middle + new Vector2(side * apart, 0f));
                game.Add(PreyStyle.Stands, middle + new Vector2(side * -1f, random.Range(-1f, 1f)));
                game.Add(PreyStyle.Stands, middle + new Vector2(0f, -1.5f));
                game.Run(25f, () => game.Bitten.Count > 0);
                Assert.NotEmpty(game.Bitten);
                if (game.Bitten[0].Who == 0) you++;
            }
            return you;
        }
        int together = First(1.2f), apart = First(9f);
        output.WriteLine($"GAMES first bite for you: together {together}/{Games}, apart {apart}/{Games}");
        Assert.True(apart >= 16 && together <= 12, $"together {together}, apart {apart}");
    }

    [Fact]
    public void ItDoesNotKeepChangingItsMind()
    {
        HuntGame game = Plain.Value.Game(new(60, 40), new(60, 60), 3);
        game.Add(PreyStyle.Dodger, new(56, 54));
        game.Add(PreyStyle.Dodger, new(64, 54));
        int turns = 0;
        game.Dog.Mind.Turned += _ => turns++;
        game.Run(40f);
        Assert.True(turns <= 10, $"{turns} times in 40 s");
    }

    [Fact]
    public void UpOnARock_ItCannotBite_WaitsForAWhile_AndGoes()
    {
        Ground g = Clearing.Value;
        RockBlock ledge = g.Level.Land.Rocks.First(r => r.Name == "ledge");
        HuntGame game = g.Game(ledge.At + new Vector2(-2f, 12f), ledge.At, 2);
        HuntGame.Person p = game.Add(PreyStyle.Stands, ledge.At);
        p.Feet = game.Ground(ledge.At) with { Y = game.Ground(ledge.At).Y + ledge.Size.Y };
        float below = 0f, longest = 0f, stay = 0f;
        int gone = 0;
        bool near = false;
        game.Run(180f, each: () =>
        {
            float gap = Vector2.Distance(new(game.Dog.Feet.X, game.Dog.Feet.Z), p.Flat);
            if (game.Dog.Mind.Hunt.Act == StalkerAct.Below) below += HuntGame.Dt;
            if (gap < 9f) near = true;
            if (near) longest = MathF.Max(longest, stay += HuntGame.Dt);
            if (gap <= 16f) return;
            if (near) gone++;
            (near, stay) = (false, 0f);
        });
        output.WriteLine(FormattableString.Invariant($"GAMES on a rock for 180 s: {below:0} s waiting below, went {gone} times, stayed {longest:0} s at most"));
        Assert.Empty(game.Bitten);
        Assert.True(below > 3f, $"{below} s below");
        Assert.True(gone >= 1 && longest < 60f, $"went {gone} times, {longest} s at most");
    }

    [Fact]
    public void TheSameSeed_IsTheSameHunt()
    {
        string End()
        {
            HuntGame game = Clearing.Value.Game(new(30, 25), new(20, 25), 9);
            game.Add(PreyStyle.Dodger, new(18, 26));
            game.Run(30f);
            return FormattableString.Invariant($"{game.Dog.Feet} {game.People[0].Feet} {game.Bitten.Count} {game.Dog.Mind.Hunt.Leaps}");
        }
        Assert.Equal(End(), End());
    }
}
