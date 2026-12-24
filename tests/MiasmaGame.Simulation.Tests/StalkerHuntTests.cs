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
    private static readonly Lazy<Ground> Clearing = new(() => Of("clearing")), River = new(() => Of("river"));

    private static Ground Of(string level) => new(LevelData.FromJson(File.ReadAllText(Path.Combine(LevelFilesTests.Folder(), level + ".json"))) with { Zones = [], Springs = [] });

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
    private (int Away, int Bites) Play(Ground g, PreyStyle style, float seconds = 40f, bool pair = false)
    {
        int escaped = 0, away = 0, bites = 0, leaps = 0, feints = 0, lost = 0, tired = 0;
        int[] kinds = new int[3], hits = new int[3];
        float first = 0f, warning = float.PositiveInfinity;
        for (ulong seed = 1; seed <= Games; seed++)
        {
            (Vector2 person, Vector2 dog) = Somewhere(g, new DeterministicRandom(seed * 7919));
            HuntGame game = g.Game(dog, person, seed);
            if (pair) game.Bring(dog + new Vector2(2f, 2f), person, seed + 100);
            // Who stands up to it steps aside at once or a little late, as people do.
            game.Add(style, person).Reflex = style == PreyStyle.Faces ? 0.22f + 0.2f * (seed - 1) / (Games - 1) : HuntGame.Reflex;
            foreach (HuntGame.Hound h in game.Hounds)
            {
                StalkerHunt hunt = h.Self.Mind.Hunt;
                hunt.Bit += who =>
                {
                    kinds[(int)hunt.Kind]++;
                    if (who >= 0) hits[(int)hunt.Kind]++;
                };
            }
            game.Dog.Mind.Lost += _ => lost++;
            game.Dog.Mind.GaveUp += _ => tired++;
            game.Run(12f, () => game.Dog.Mind.Mood == StalkerMood.Sure);
            float from = game.Time;
            game.Run(seconds, () => game.People[0].Life.Empty);
            if (game.Bitten.Count == 0) escaped++;
            if (game.Bitten.Count <= 1) away++;
            bites += game.Bitten.Count;
            leaps += game.Hounds.Sum(h => h.Self.Mind.Hunt.Leaps);
            feints += game.Hounds.Sum(h => h.Self.Mind.Hunt.Feints);
            first += (game.Bitten.Count > 0 ? game.Bitten[0].At : game.Time) - from;
            warning = MathF.Min(warning, game.LeastWarning);
        }
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"GAMES {(pair ? "PAIR " : "")}{g.Level.Name} {style}: unbitten {escaped}/{Games}, away {away}, {bites / (float)Games:0.0} bites and {leaps / (float)Games:0.0} leaps and {feints / (float)Games:0.0} feints a game, first bite {first / Games:0.0} s, lost {lost}, gave up {tired}, least warning {warning:0.00} s, bites of leaps {hits[0]}/{kinds[0]}, rushes {hits[1]}/{kinds[1]}, flanks {hits[2]}/{kinds[2]}"));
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
    public void FacingIt_AndSteppingAsideInTime_SavesYou() => Assert.True(Play(Plain.Value, PreyStyle.Faces).Away >= 10);

    [Fact]
    public void Climbing_SavesYouMostly() => Assert.True(Play(Clearing.Value, PreyStyle.Climber).Away >= 14);

    [Fact]
    public void ClimbingInTheRiver_SavesYouMostly() => Assert.True(Play(River.Value, PreyStyle.Climber).Away >= 14);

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
                game.Run(40f, () => game.Bitten.Count > 0);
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
    public void WhoStandsUpToIt_IsGoneRoundFirst_WhoRunsIsAttackedAtOnce()
    {
        (float Circled, float First, int Kinds) Meet(PreyStyle style)
        {
            float circled = 0f, first = 0f;
            var kinds = new HashSet<StalkerAttack>();
            for (ulong seed = 1; seed <= 10; seed++)
            {
                HuntGame game = Plain.Value.Game(new(60, 73), new(60, 60), seed);
                game.Add(style, new(60, 60));
                game.Run(12f, () => game.Dog.Mind.Mood == StalkerMood.Sure);
                float from = game.Time;
                StalkerHunt hunt = game.Dog.Mind.Hunt;
                game.Run(20f, () => hunt.Attacking, () => circled += hunt.Act == StalkerAct.Circle ? HuntGame.Dt : 0f);
                first += game.Time - from;
                game.Run(30f, () => game.People[0].Life.Empty, () =>
                {
                    if (hunt.Attacking) kinds.Add(hunt.Kind);
                });
            }
            return (circled / 10f, first / 10f, kinds.Count);
        }
        var faces = Meet(PreyStyle.Faces);
        var runs = Meet(PreyStyle.Straight);
        output.WriteLine(FormattableString.Invariant($"GAMES before its first attack: {faces.Circled:0.0} s going round who faces it (attack at {faces.First:0.0} s), {runs.Circled:0.0} s who runs (at {runs.First:0.0} s)"));
        Assert.True(faces.Circled > 1.5f && runs.Circled < 0.3f, $"{faces} {runs}");
        Assert.Equal((3, 2), (faces.Kinds, runs.Kinds)); // all three; whoever runs is not gone round
    }

    [Fact]
    public void APair_TakesTurns_AndKeepsToBothSides()
    {
        int attacks = 0, turns = 0, both = 0, leapt = 0;
        float opposite = 0f, nearest = float.PositiveInfinity;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            HuntGame game = Plain.Value.Game(new(60, 73), new(60, 60), seed);
            game.Bring(new(63, 74), new(60, 60), seed + 100);
            HuntGame.Person p = game.Add(PreyStyle.Stands, new(60, 60));
            foreach (HuntGame.Hound h in game.Hounds) h.Self.Mind.Hunt.Leapt += _ => leapt++;
            Vector2 Side(int k) => Vector2.Normalize(new Vector2(game.Hounds[k].Feet.X, game.Hounds[k].Feet.Z) - p.Flat);
            int last = -1;
            var was = new bool[2];
            game.Run(60f, each: () =>
            {
                p.Life = new Health();
                StalkerHunt[] hunts = [.. game.Hounds.Select(h => h.Self.Mind.Hunt)];
                for (int k = 0; k < 2; k++)
                {
                    if (hunts[k].Attacking && !was[k])
                    {
                        attacks++;
                        if (last != k) turns++;
                        last = k;
                        Vector2 a = Side(0), b = Side(1);
                        opposite += MathF.Acos(Math.Clamp(Vector2.Dot(a, b), -1f, 1f)) * 180f / MathF.PI;
                    }
                    was[k] = hunts[k].Attacking;
                }
                if (was[0] && was[1]) both++;
                nearest = MathF.Min(nearest, Vector3.Distance(game.Hounds[0].Feet, game.Hounds[1].Feet));
            });
        }
        output.WriteLine(FormattableString.Invariant($"GAMES a pair, 10 min: {attacks} attacks, {turns} by the other one than the last, {both} steps with both at once, {leapt} leaps; {opposite / attacks:0} degrees between them as one attacks, {nearest:0.0} m at the nearest"));
        Assert.Equal(0, both);
        Assert.True(attacks > 60 && turns >= 0.8f * attacks, $"{turns} of {attacks}");
        Assert.True(opposite / attacks > 95f, $"{opposite / attacks} degrees");
    }

    [Theory]
    [InlineData(PreyStyle.Faces)]
    [InlineData(PreyStyle.Straight)]
    [InlineData(PreyStyle.Dodger)]
    [InlineData(PreyStyle.Hider)]
    [InlineData(PreyStyle.Climber)]
    internal void APair_AgainstEachOfThem(PreyStyle style)
    {
        int away = Play(Clearing.Value, style, pair: true).Away;
        Assert.True(style != PreyStyle.Climber || away >= 14, $"{away}"); // up on a rock one is as safe from two as from one
    }

    [Fact]
    public void WhenItHasBitten_ItGoesOffThem_AlsoByARock()
    {
        Ground g = Clearing.Value;
        RockBlock rock = g.Level.Land.Rocks.First(r => r.Name == "low");
        float longest = 0f;
        for (ulong seed = 1; seed <= 6; seed++)
        {
            float turn = seed * MathF.Tau / 6f;
            Vector2 by = rock.At + 1.9f * new Vector2(MathF.Cos(turn), MathF.Sin(turn));
            HuntGame game = g.Game(by + new Vector2(0f, 12f), by, seed);
            HuntGame.Person p = game.Add(PreyStyle.Stands, by);
            float on = 0f;
            game.Run(40f, each: () =>
            {
                p.Life = new Health();
                on = Vector2.Distance(new(game.Dog.Feet.X, game.Dog.Feet.Z), p.Flat) < 1.5f && !game.Dog.Mind.Hunt.Committed ? on + HuntGame.Dt : 0f;
                longest = MathF.Max(longest, on);
            });
        }
        output.WriteLine(FormattableString.Invariant($"GAMES by a rock: stays on them {longest:0.0} s at most after a bite"));
        Assert.True(longest < 2f, $"{longest} s");
    }

    [Fact]
    public void RoundsOfTheRiver_InAPair_WithoutGettingStuckOrFarApart()
    {
        int stuck = 0;
        float far = 0f, time = 0f, still = 0f;
        var cells = new HashSet<(int, int)>();
        for (ulong seed = 1; seed <= 4; seed++)
        {
            HuntGame game = River.Value.Game(new(42, 68), new(42, 50), seed);
            game.Bring(new(44.5f, 68), new(42, 50), seed + 100);
            Vector3 from = game.Dog.Feet;
            float since = 0f;
            game.Run(240f, each: () =>
            {
                Vector3 a = game.Hounds[0].Feet, b = game.Hounds[1].Feet;
                time += HuntGame.Dt;
                if (Vector3.Distance(a, b) > 16f) far += HuntGame.Dt;
                cells.Add(((int)a.X / 12, (int)a.Z / 12));
                since = Vector3.Distance(a, from) > 0.5f ? 0f : since + HuntGame.Dt;
                if (since == 0f) from = a;
                still = MathF.Max(still, since);
            });
            stuck += game.Hounds.Sum(h => h.Self.Walk.StuckCount);
        }
        output.WriteLine(FormattableString.Invariant($"GAMES rounds of the river, 16 min: stuck {stuck} times, {still:0} s in one place at most, over 16 m apart {100f * far / time:0} % of the time, {cells.Count} of 49 parts"));
        Assert.True(stuck <= 8 && still < 12f, $"stuck {stuck}, {still} s in one place");
        Assert.True(far < 0.15f * time && cells.Count >= 10, $"apart {far / time}, {cells.Count} parts");
    }

    [Fact]
    public void Companions_StepAside_EachInItsOwnWay()
    {
        float Bitten(CompanionTrade? trade)
        {
            int bites = 0, attacks = 0;
            for (ulong seed = 1; seed <= Games; seed++)
            {
                HuntGame game = Plain.Value.Game(new(60, 73), new(60, 60), seed);
                HuntGame.Person p = game.Add(trade is null ? PreyStyle.Stands : PreyStyle.Companion, new(60, 60));
                if (trade is { } t)
                {
                    CompanionStats stats = CompanionRoster.Typical(t);
                    (p.Dodge, p.Runs) = (new CompanionDodge(stats, seed), stats.Run);
                }
                game.Run(40f, each: () => p.Life = new Health());
                bites += game.Bitten.Count;
                attacks += game.Dog.Mind.Hunt.Leaps;
            }
            return bites / (float)attacks;
        }
        float nobody = Bitten(null);
        var each = Enum.GetValues<CompanionTrade>().Where(t => t != CompanionTrade.None).ToDictionary(t => t, t => Bitten(t));
        output.WriteLine($"GAMES bitten in each attack: standing {nobody:0.00}, " + string.Join(", ", each.Select(e => FormattableString.Invariant($"{e.Key} {e.Value:0.00} (reacts in {new CompanionDodge(CompanionRoster.Typical(e.Key), 1).ReactsIn:0.00})"))));
        Assert.True(each[CompanionTrade.Hunter] < 0.35f, "the watchful get away");
        Assert.True(each[CompanionTrade.Hunter] < each[CompanionTrade.Peddler], "sooner than the clumsy");
        Assert.True(each.Values.All(v => v < nobody), "all of them better than not trying");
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
