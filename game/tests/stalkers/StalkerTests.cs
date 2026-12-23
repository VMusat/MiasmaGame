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
using MiasmaGame.Tests.Mobility;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Tests.Stalkers;

/// <summary>The dog in the whole game (Milestone 7): what it sees is what is there, it gets about, and it notices the player.</summary>
[TestSuite]
public class StalkerTests
{
    private static async Task<(ISceneRunner Runner, Forest Forest, StalkerPack Pack)> Clearing()
    {
        Forest.Chosen = "clearing";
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

    [TestCase, RequireGodotRuntime]
    public async Task ItDoesItsRounds_OnItsFeet_AndGetsStuckNowhere()
    {
        var (runner, forest, pack) = await Clearing();
        using var _ = runner;
        Check.Equal(1, pack.Dogs.Count);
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
        Check.Equal(0, dog.Self.Walk.StuckCount);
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

    private static async Task Until(ISceneRunner runner, int frames, Func<bool> done)
    {
        for (int k = 0; k < frames && !done(); k += 5) await runner.SimulateFrames(5);
    }
}
