using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.DebugTools;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Tests.CompanionsTests;

/// <summary>The companions in the forest (Milestone 6): they follow without copying, obey and mind the miasma.</summary>
[TestSuite]
public class CompanionTests
{
    private const string ForestScene = "res://scenes/world/Forest.tscn";
    private const string Escort = "res://scenes/debug/EscortWalk.tscn";
    private static readonly NVector2 Pocket = new(76f, 51.5f);

    private static float Distance(CompanionBrain member, CompanionGroup group) =>
        NVector2.Distance(member.Position2D, group.LeaderPosition);

    /// <summary>Mean distance from each point of a trail to the nearest point of another.</summary>
    private static float Apart(List<NVector2> trail, List<NVector2> other) =>
        trail.Average(p => other.Min(q => NVector2.Distance(p, q)));

    [TestCase(CompanionOrder.Free), TestCase(CompanionOrder.KeepDistance), TestCase(CompanionOrder.Close), RequireGodotRuntime]
    public async Task OnALongWalkTheyKeepUp_EachInItsOwnWay(CompanionOrder order)
    {
        using var runner = ISceneRunner.Load(Escort, true);
        await runner.SimulateFrames(2);
        var forest = runner.Scene().GetNode<Forest>("Forest");
        var group = forest.GetNode<CompanionGroup>("Companions").Plain();
        var route = runner.Scene().GetNode<RouteDriver>("Route");
        // Only how they move: the route crosses miasma, and nobody must fall on the way.
        forest.GetNode("Dissolution").ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (CompanionCondition condition in group.Conditions) condition.ProcessMode = Node.ProcessModeEnum.Disabled;
        group.Give(order);
        var body = (MobilityCharacter)group.Members[0].Body!;
        var trails = new List<NVector2>[] { [], [], [] };
        float far = 0f, longestFar = 0f, worstTrunk = float.MaxValue;
        long lastTick = body.TickCount;
        for (int k = 0; k < 900 && !route.Finished; k++)
        {
            await runner.SimulateFrames(6);
            float seconds = (body.TickCount - lastTick) / 60f;
            lastTick = body.TickCount;
            far = group.Members.Any(m => Distance(m, group) > 15f) ? far + seconds : 0f;
            longestFar = Mathf.Max(longestFar, far);
            trails[2].Add(group.LeaderPosition);
            for (int m = 0; m < 2; m++)
            {
                NVector2 at = group.Members[m].Position2D;
                trails[m].Add(at);
                foreach (var tree in forest.World.Trees)
                {
                    worstTrunk = Mathf.Min(worstTrunk, NVector2.Distance(at, new NVector2(tree.Base.X, tree.Base.Z)) - tree.Radius);
                }
            }
        }
        Check.True(route.Finished, $"the player never finished the route ({route.Progress:P0})");
        CheckExtra.Below(5f, longestFar, "longest time (s) with a companion more than 15 m behind");
        CheckExtra.Above(0.25f, worstTrunk, "closest a companion's centre came to a trunk (m; its radius is 0.35)");
        string stuck = string.Join(", ", group.Members.Select(m => m.StuckCount));
        GD.Print($"Escort {order}: apart {Apart(trails[0], trails[2]):0.0} and {Apart(trails[1], trails[2]):0.0} m from the player's trail, "
            + $"{Apart(trails[0], trails[1]):0.0} m from each other; stuck {stuck}; far {longestFar:0.0} s; trunk {worstTrunk:0.00} m");
        Check.True(group.Members.All(m => m.StuckCount <= 2), $"times stuck: {stuck}");
        float different = order == CompanionOrder.Close ? 0.5f : 0.8f;
        CheckExtra.Above(different, Apart(trails[0], trails[2]), "how far the first walks from the player's trail (m)");
        CheckExtra.Above(different, Apart(trails[1], trails[2]), "how far the second walks from the player's trail (m)");
        CheckExtra.Above(different, Apart(trails[0], trails[1]), "how far they walk from each other's trail (m)");
        await runner.SimulateFrames(240);
        foreach (CompanionBrain m in group.Members) CheckExtra.Below(9f, Distance(m, group), $"{m.DisplayName}'s distance 4 s after arriving (m)");
    }

    [TestCase(1ul), TestCase(4ul), TestCase(9ul), RequireGodotRuntime]
    public async Task WhoeverTurnsUp_WalkingNobodyIsLeftBehind(ulong chance)
    {
        using var runner = ISceneRunner.Load(Escort, true);
        await runner.SimulateFrames(2);
        var forest = runner.Scene().GetNode<Forest>("Forest");
        var group = forest.GetNode<CompanionGroup>("Companions");
        var route = runner.Scene().GetNode<RouteDriver>("Route");
        forest.GetNode("Dissolution").ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (CompanionCondition condition in group.Conditions) condition.ProcessMode = Node.ProcessModeEnum.Disabled;
        group.CastByChance(chance);
        group.Give(CompanionOrder.Close);
        var body = group.Members[0].Body!;
        float far = 0f, longestFar = 0f;
        long lastTick = body.TickCount;
        for (int k = 0; k < 900 && !route.Finished; k++)
        {
            await runner.SimulateFrames(6);
            float seconds = (body.TickCount - lastTick) / 60f;
            lastTick = body.TickCount;
            far = group.Members.Any(m => Distance(m, group) > 15f) ? far + seconds : 0f;
            longestFar = Mathf.Max(longestFar, far);
        }
        string who = string.Join(", ", group.Members.Select(m => $"{m.Sheet.Trade} {m.Sheet.Quirk} stuck {m.StuckCount}"));
        GD.Print($"Escort by chance {chance}: {who}; far {longestFar:0.0} s");
        Check.True(route.Finished, "the player never finished the route");
        CheckExtra.Below(6f, longestFar, $"{who}: longest time (s) more than 15 m behind");
        Check.True(group.Members.All(m => m.StuckCount <= 2), who);
    }

    [TestCase, RequireGodotRuntime]
    public async Task KeysGiveOrders_AndEachOrderKeepsItsDistance()
    {
        using var runner = ISceneRunner.Load(ForestScene, true);
        await runner.SimulateFrames(4);
        var group = runner.Scene().GetNode<CompanionGroup>("Companions").Plain();
        var hud = runner.Scene().GetNode<CompanionHud>("CompanionHud");
        Check.Equal(2, group.Members.Count);
        Check.Equal(CompanionOrder.Free, group.Order);

        runner.SimulateKeyPressed(Key.Key2);
        await runner.SimulateFrames(200);
        Check.Equal(CompanionOrder.KeepDistance, group.Order);
        Check.Equal("Companions: keep distance", hud.OrderText);
        foreach (CompanionBrain m in group.Members) CheckExtra.Near(4.5f, Distance(m, group), 1.2f, $"{m.DisplayName} keeping distance (m)");

        runner.SimulateKeyPressed(Key.Key1);
        await runner.SimulateFrames(200);
        Check.Equal(CompanionOrder.Close, group.Order);
        foreach (CompanionBrain m in group.Members) CheckExtra.Near(1.8f, Distance(m, group), 0.8f, $"{m.DisplayName} close (m)");
        CheckExtra.Above(0.8f, NVector2.Distance(group.Members[0].Position2D, group.Members[1].Position2D), "between the two when close (m)");

        runner.SimulateKeyPressed(Key.Key3); // the camera looks somewhere: they go
        await runner.SimulateFrames(4);
        Check.Equal(CompanionOrder.GoThere, group.Order);
        Check.True(hud.MarkVisible, "no mark where they were sent");

        runner.SimulateKeyPressed(Key.Key4); // changing one's mind half way
        await runner.SimulateFrames(200);
        Check.Equal(CompanionOrder.Free, group.Order);
        Check.True(!hud.MarkVisible, "the mark stays after another order");
        foreach (CompanionBrain m in group.Members) CheckExtra.Below(10f, Distance(m, group), $"{m.DisplayName} free (m)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task SentSomewhere_TheyGoAndWaitThere_WhateverThePlayerDoes()
    {
        using var runner = ISceneRunner.Load(ForestScene, true);
        await runner.SimulateFrames(4);
        var group = runner.Scene().GetNode<CompanionGroup>("Companions").Plain();
        var player = runner.Scene().GetNode<MobilityCharacter>("Player");
        var target = new NVector2(34f, 88f);
        Check.True(group.SendTo(group.OnGround(target)), "it cannot be reached");
        await runner.SimulateFrames(330);
        player.Teleport(group.OnGround(new NVector2(20f, 104f)));
        await runner.SimulateFrames(120);
        foreach (CompanionBrain m in group.Members)
        {
            Check.True(m.Arrived, $"{m.DisplayName} has not arrived");
            CheckExtra.Below(2f, NVector2.Distance(m.Position2D, target), $"{m.DisplayName}'s distance to the point (m)");
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task SentWhereNobodyCanGo_ThePreviousOrderStands()
    {
        using var runner = ISceneRunner.Load(ForestScene, true);
        await runner.SimulateFrames(4);
        var group = runner.Scene().GetNode<CompanionGroup>("Companions").Plain();
        var hud = runner.Scene().GetNode<CompanionHud>("CompanionHud");
        group.Give(CompanionOrder.Close);
        Check.True(!group.SendTo(new Vector3(-20f, 0f, 60f)), "they were sent off the map");
        await runner.SimulateFrames(3);
        Check.Equal(CompanionOrder.Close, group.Order);
        Check.Equal("No way there", hud.OrderText);
    }

    [TestCase, RequireGodotRuntime]
    public async Task WithThePlayerInTheMiasma_FreeOnesWaitOutside_CloseOnesComeIn()
    {
        using var runner = ISceneRunner.Load(ForestScene, true);
        await runner.SimulateFrames(4);
        var group = runner.Scene().GetNode<CompanionGroup>("Companions").Plain();
        var player = runner.Scene().GetNode<MobilityCharacter>("Player");
        // The nearest clear places to the pocket's middle, then the player inside.
        player.Teleport(group.OnGround(Pocket));
        for (int m = 0; m < 2; m++)
        {
            Check.True(group.NearestClear(Pocket + new NVector2(m * 2f - 1f, 0f), out NVector2 edge), "no clear place near the pocket");
            group.Members[m].PlaceAt(group.OnGround(edge));
        }
        for (int k = 0; k < 5; k++)
        {
            await runner.SimulateFrames(60);
            foreach (CompanionBrain m in group.Members)
            {
                CheckExtra.Below(0.3f, group.ThicknessAt(m.Position2D), $"miasma where {m.DisplayName} walks while free (m)");
            }
        }
        group.Give(CompanionOrder.Close);
        await runner.SimulateFrames(300);
        foreach (CompanionBrain m in group.Members) CheckExtra.Below(3f, Distance(m, group), $"{m.DisplayName} close, inside the pocket (m)");
    }
}
