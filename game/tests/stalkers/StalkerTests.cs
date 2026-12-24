using System;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.Stalkers;
using MiasmaGame.Survival;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Tests.Stalkers;

/// <summary>The dog in the whole game (Milestone 7): what it sees is what is there, it gets about, and it notices the player.</summary>
[TestSuite]
public class StalkerTests
{
    private static async Task<(ISceneRunner Runner, Forest Forest, StalkerPack Pack)> Clearing(string level = "clearing")
    {
        Forest.Chosen = level;
        try
        {
            var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
            await runner.SimulateFrames(3);
            var forest = (Forest)runner.Scene();
            forest.Player.ReadDeviceInput = false;
            return (runner, forest, forest.GetNode<StalkerPack>("Stalkers"));
        }
        finally
        {
            Forest.Chosen = null;
        }
    }

    private static Vector3 On(Forest forest, float x, float z) => new(x, forest.World.Terrain.SampleHeight(x, z) + 0.05f, z);

    [TestCase, RequireGodotRuntime]
    public async Task WhatHidesInItsMind_IsWhatHidesInTheGame()
    {
        var (runner, forest, _) = await Clearing();
        using var __ = runner;
        var lines = new SightLines(forest.World);
        PhysicsDirectSpaceState3D space = forest.GetWorld3D().DirectSpaceState;
        var random = new DeterministicRandom(5);
        int differ = 0, blocked = 0;
        const int all = 600;
        for (int k = 0; k < all; k++)
        {
            Vector3 from = On(forest, random.Range(4f, 56f), random.Range(6f, 54f)) + Vector3.Up;
            float turn = random.Range(0f, Mathf.Tau), far = random.Range(4f, 22f);
            Vector3 to = from + new Vector3(Mathf.Cos(turn) * far, 0f, Mathf.Sin(turn) * far);
            if (to.X is < 3f or > 57f || to.Z is < 3f or > 57f) continue;
            to = On(forest, to.X, to.Z) + Vector3.Up * random.Range(0.3f, 1.6f);
            // From inside a rock the game sees out: not a place to look from.
            using var inside = new PhysicsPointQueryParameters3D { Position = from, CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees };
            if (space.IntersectPoint(inside).Count > 0) continue;
            using var ray = PhysicsRayQueryParameters3D.Create(from, to, PhysicsLayers.World | PhysicsLayers.Trees);
            bool open = space.IntersectRay(ray).Count == 0;
            if (!open) blocked++;
            if (open != lines.Clear(from.ToNumerics(), to.ToNumerics())) differ++;
        }
        CheckExtra.Above(60f, blocked, "lines with something in the way");
        CheckExtra.Below(all * 0.02f, differ, "lines on which the two disagree");
    }

    [TestCase("clearing"), TestCase("river"), RequireGodotRuntime]
    public async Task ItDoesItsRounds_OnItsFeet_AndGetsStuckNowhere(string level)
    {
        var (runner, forest, pack) = await Clearing(level);
        if (level == "river") pack.Bring(new NVector2(44.5f, 68f), 0f); // two of them there
        using var _ = runner;
        Check.Equal(level == "river" ? 2 : 1, pack.Dogs.Count);
        StalkerBody dog = pack.Dogs[0];
        // Nobody to distract it.
        foreach (CompanionBrain member in forest.GetNode<CompanionGroup>("Companions").Members) (member.Active, member.Gone) = (false, true);
        pack.Player = null;
        float walked = 0f, highest = 0f;
        Vector3 before = dog.GlobalPosition;
        for (int k = 0; k < 120; k++)
        {
            await runner.SimulateFrames(20);
            Vector3 at = dog.GlobalPosition;
            walked += at.DistanceTo(before);
            before = at;
            highest = Mathf.Max(highest, Mathf.Abs(at.Y - forest.World.Terrain.SampleHeight(at.X, at.Z)));
        }
        CheckExtra.Above(40f, walked, "metres walked in 40 s");
        CheckExtra.Below(1f, highest, "metres off the ground");
        foreach (StalkerBody each in pack.Dogs) Check.Equal(0, each.Self.Walk.StuckCount);
    }

    [TestCase, RequireGodotRuntime]
    public async Task ItNoticesThePlayerInFront_ShowsWhy_AndLooksWhereItSawThem()
    {
        var (runner, forest, pack) = await Clearing();
        using var _ = runner;
        StalkerBody dog = pack.Dogs[0];
        StalkerMind mind = dog.Self.Mind;
        foreach (CompanionBrain member in forest.GetNode<CompanionGroup>("Companions").Members) (member.Active, member.Gone) = (false, true);
        var map = forest.GetNode<MiasmaMapView>("MiasmaMap");
        map.Cycle();
        Check.Equal(MiasmaMapView.Mode.Stalkers, map.Current);
        forest.Player.Teleport(On(forest, 22f, 26f));
        dog.Place(On(forest, 32f, 25f), StalkerWalk.YawOf(new NVector2(-1f, 0f)));
        await Until(runner, 500, () => mind.Mood == StalkerMood.Sure);
        Check.Equal(StalkerMood.Sure, mind.Mood);
        await runner.SimulateFrames(10);
        Check.True(forest.GetNode<StalkerView>("StalkerView").Text.Contains("you 100%"), forest.GetNode<StalkerView>("StalkerView").Text);
        // Gone to the other side of the wood.
        forest.Player.Teleport(On(forest, 7f, 52f));
        await Until(runner, 300, () => mind.Mood == StalkerMood.Search);
        Check.Equal(StalkerMood.Search, mind.Mood);
        await Until(runner, 400, () => dog.GlobalPosition.DistanceTo(On(forest, 22f, 26f)) < 2f);
        CheckExtra.Below(2f, dog.GlobalPosition.DistanceTo(On(forest, 22f, 26f)), "from where it saw them last (m)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Called_ItComes_ButNeverNear_AlsoWhereThereWasNone()
    {
        using var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(3);
        var forest = (Forest)runner.Scene();
        var pack = forest.GetNode<StalkerPack>("Stalkers");
        Check.Equal(0, pack.Dogs.Count);
        for (int k = 0; k < 2; k++)
        {
            StalkerBody? dog = pack.Call();
            Check.NotNull(dog);
            Check.Equal(1, pack.Dogs.Count);
            foreach (StalkerPrey prey in pack.People)
                CheckExtra.Above(StalkerPack.NeverNearer, dog!.GlobalPosition.DistanceTo(prey.Feet.ToGodot()), "from the nearest person (m)");
            await runner.SimulateFrames(30);
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task ItLeapsAndBites_AfterWarning_AndOnlyTakesLife()
    {
        var (runner, forest, pack) = await Clearing();
        using var _ = runner;
        StalkerBody dog = pack.Dogs[0];
        var health = forest.GetNode<PlayerHealth>("Health");
        var meter = forest.GetNode<DissolutionMeter>("Dissolution");
        foreach (CompanionBrain member in forest.GetNode<CompanionGroup>("Companions").Members) (member.Active, member.Gone) = (false, true);
        float warned = -1f, bitten = -1f, highest = 0f;
        static float Now() => Engine.GetPhysicsFrames() / (float)Engine.PhysicsTicksPerSecond;
        dog.Self.Mind.Hunt.Growled += leaps => warned = leaps ? Now() : warned;
        pack.Bitten += who => bitten = bitten < 0f ? Now() : bitten;
        forest.Player.Teleport(On(forest, 24f, 25f));
        dog.Place(On(forest, 32f, 25f), StalkerWalk.YawOf(new NVector2(-1f, 0f)));
        for (int k = 0; k < 900 && bitten < 0f; k++)
        {
            await runner.SimulateFrames(1);
            highest = Mathf.Max(highest, dog.GlobalPosition.Y - forest.World.Terrain.SampleHeight(dog.GlobalPosition.X, dog.GlobalPosition.Z));
        }
        CheckExtra.Above(0f, bitten, "it bites who does nothing (s)");
        CheckExtra.Above(0.55f, bitten - warned, "from the growl to the bite (s)");
        CheckExtra.Above(0.3f, highest, "off the ground in the leap (m)");
        CheckExtra.Below(1.6f, highest, "off the ground in the leap (m)");
        Check.Equal(75f, health.State.Current);
        CheckExtra.Below(0.01f, meter.State.Value, "dissolution");
        // The end of it: both start again, well apart.
        health.Hurt(75f, dog.GlobalPosition);
        Check.True(meter.Ending, "with no life left it ends");
        bool back = false;
        meter.CameBack += () => back = true;
        for (int k = 0; k < 900 && !back; k++) await runner.SimulateFrames(1);
        Check.True(back, "it comes back");
        CheckExtra.Above(StalkerPack.NeverNearer, dog.GlobalPosition.DistanceTo(forest.Player.GlobalPosition), "the dog, from who comes back (m)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task WithItAbout_TheTimidRun_TheOthersCome_AndWhoIsSentGoes()
    {
        var (runner, forest, pack) = await Clearing();
        using var _ = runner;
        var group = forest.GetNode<CompanionGroup>("Companions");
        group.Cast(0, new CompanionSheet("Timid", CompanionTrade.None, CompanionStats.Plain with { Combat = CombatAttitude.Flees }));
        group.Cast(1, new CompanionSheet("Brave", CompanionTrade.None, CompanionStats.Plain with { Combat = CombatAttitude.Protects }));
        CompanionBrain timid = group.Members[0], brave = group.Members[1];
        forest.Player.Teleport(On(forest, 20f, 26f));
        timid.PlaceAt(On(forest, 21f, 28f));
        brave.PlaceAt(On(forest, 14f, 26f));
        pack.Dogs[0].Place(On(forest, 33f, 26f), StalkerWalk.YawOf(new NVector2(-1f, 0f)));
        // The danger alone, with the dog kept in its place.
        pack.SetPhysicsProcess(false);
        NVector2 dog = new(30f, 27f);
        for (int k = 0; k < 40; k++)
        {
            group.Danger(On(forest, dog.X, dog.Y));
            await runner.SimulateFrames(5);
        }
        Check.True(timid.Fleeing && brave.Alarmed && !brave.Fleeing, "each one its own way");
        CheckExtra.Above(13f, NVector2.Distance(timid.Position2D, dog), "the timid one, from the dog (m)");
        CheckExtra.Below(3.5f, NVector2.Distance(brave.Position2D, group.LeaderPosition), "the brave one, from the player (m)");
        // Sent up the ledge, both go.
        Check.True(group.SendTo(On(forest, 12f, 20f)), "they can get there");
        for (int k = 0; k < 60; k++)
        {
            group.Danger(On(forest, dog.X, dog.Y));
            await runner.SimulateFrames(5);
        }
        foreach (CompanionBrain member in group.Members) CheckExtra.Below(3f, NVector2.Distance(member.Position2D, new NVector2(12f, 20f)), $"{member.DisplayName}, from where they were sent (m)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task WhenItLeaps_TheWatchfulStepAside_AndSomeFreeze()
    {
        var (runner, forest, pack) = await Clearing();
        using var _ = runner;
        var group = forest.GetNode<CompanionGroup>("Companions");
        group.Cast(0, new CompanionSheet("Watchful", CompanionTrade.None, CompanionStats.Plain with { Awareness = 1f }));
        group.Cast(1, new CompanionSheet("Fearful", CompanionTrade.None, CompanionStats.Plain with { Combat = CombatAttitude.Freezes }));
        pack.SetPhysicsProcess(false);
        int froze = 0, times = 0;
        group.Said += (who, what) => froze += what == "I can't move!" ? 1 : 0;
        forest.Player.Teleport(On(forest, 20f, 26f));
        CompanionBrain watchful = group.Members[0], fearful = group.Members[1];
        float least = float.MaxValue;
        for (int go = 0; go < 6; go++)
        {
            watchful.PlaceAt(On(forest, 24f, 24f));
            fearful.PlaceAt(On(forest, 12f, 26f));
            // Longer than it takes them to be done with the last one.
            await runner.SimulateFrames(30);
            NVector2 a = watchful.Position2D, b = fearful.Position2D, way = new(0f, 1f);
            ulong from = Engine.GetPhysicsFrames();
            while (Engine.GetPhysicsFrames() - from < 36)
            {
                group.Strike(new StrikeLine(a - 4f * way, way, a));
                group.Strike(new StrikeLine(b - 4f * way, way, b));
                await runner.SimulateFrames(1);
            }
            least = Mathf.Min(least, Mathf.Abs(watchful.Position2D.X - a.X));
            if (NVector2.Distance(fearful.Position2D, b) < 0.4f) times++;
        }
        CheckExtra.Above(0.8f, least, "metres aside, the watchful one, at least");
        Check.True(times is > 0 and < 6 && froze > 0, $"the fearful one froze {times} of 6 times and said so {froze}");
    }

    private static async Task Until(ISceneRunner runner, int frames, Func<bool> done)
    {
        for (int k = 0; k < frames && !done(); k += 5) await runner.SimulateFrames(5);
    }
}
