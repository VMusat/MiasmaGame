using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.Tests.WorldTests;
using MiasmaGame.World;

namespace MiasmaGame.Tests.CharactersTests;

/// <summary>Edges and logs in the real world (Valentin, 2026-12-22): what stops, what warns, and every way out of it.</summary>
[TestSuite]
public class EdgeTests
{
    private const float Ground = 4f, Tower = Ground + 3f;
    /// <summary>The western edge of the tower, 3 m deep: x = 93.</summary>
    private const float EdgeX = 93f;
    private static readonly Vector3 West = Vector3.Left, East = Vector3.Right;

    private static CharacterCommand Go(Vector3 way, bool sprint = false, bool steady = false, bool jump = false)
        => new() { Move = way, Sprint = sprint, Steady = steady, JumpPressed = jump };

    private static async Task<WorldRig> OnTower(float x = 95f) => await WorldRig.Create(new Vector3(x, Tower + 0.02f, 23.5f));

    [TestCase, RequireGodotRuntime]
    public async Task WalkingIntoAnEdge_Stops_AndBackIsBack()
    {
        using var rig = await OnTower();
        await rig.Ticks(120, _ => Go(West));
        CheckExtra.Near(Tower, rig.Feet.Y, 0.03f, "height at the edge");
        CheckExtra.Near(EdgeX + 0.2f, rig.Feet.X, 0.08f, "where it stopped");
        Check.True(rig.Character.Footing.AtEdge, "not at the edge");
        CheckExtra.Above(0.3f, rig.Character.Footing.Lean.Dot(West), "lean over it");
        await rig.Ticks(40, _ => Go(East));
        CheckExtra.Above(EdgeX + 1f, rig.Feet.X, "x after turning back");
        Check.True(rig.Character.FallCount == 0 && !rig.Character.Footing.AtEdge, "still at the edge");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Jumping_IsNeverHeldBack()
    {
        using var rig = await OnTower(96.5f);
        float farthest = 99f;
        // Jumps in the middle of the skid.
        bool jumped = false;
        await rig.Ticks(110, _ =>
        {
            bool now = !jumped && rig.Character.Footing.Skidding && rig.Feet.X < EdgeX + 0.8f;
            jumped |= now;
            return Go(West, sprint: true, jump: now);
        }, _ => farthest = Mathf.Min(farthest, rig.Feet.X));
        Check.True(jumped, "it never skidded");
        CheckExtra.Below(EdgeX - 4f, farthest, "how far the jump took it (x)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task RunningIntoIt_FallsIfNothingIsDone_AndCatchesTheEdge()
    {
        using var rig = await OnTower(98f);
        int leaning = 0;
        await rig.Ticks(150, _ => Go(West, sprint: true), _ => { if (rig.Character.Footing.AtEdge) leaning++; });
        Check.True(leaning > 36, $"only {leaning / 60f:0.00} s of warning");
        Check.Equal(1, rig.Character.FallCount, "falls");
        Check.Equal(MobilityState.Hanging, rig.Character.State);
        CheckExtra.Near(Tower - rig.Character.Hold.Reach, rig.Feet.Y, 0.05f, "feet while hanging");
        // W is up even with the camera looking away from the wall.
        await rig.Ticks(200, i => i < 5 ? new CharacterCommand { Climb = 0f } : new CharacterCommand { Move = i < 60 ? West : default, Climb = i < 60 ? 1f : 0f });
        CheckExtra.Near(Tower, rig.Feet.Y, 0.03f, "height after pulling up");
    }

    [TestCase(false), TestCase(true), RequireGodotRuntime]
    public async Task RunningIntoIt_IsSavedBySteadyingOrTurningBack(bool steady)
    {
        using var rig = await OnTower(98f);
        int at = 0;
        await rig.Ticks(200, _ => at < 20 ? Go(West, sprint: true) : at < 80 ? steady ? new CharacterCommand { Steady = true } : Go(East) : default,
            _ => { if (at > 0 || rig.Character.Footing.AtEdge) at++; });
        Check.True(at > 80, "it never reached the edge");
        Check.Equal(0, rig.Character.FallCount, "falls");
        CheckExtra.Near(Tower, rig.Feet.Y, 0.03f, "height");
    }

    [TestCase, RequireGodotRuntime]
    public async Task ClimbingDown_HangsAndDropsFromLower()
    {
        using var rig = await OnTower();
        await rig.Ticks(90, _ => Go(West));
        await rig.Ticks(100, _ => Go(West, steady: true));
        Check.Equal(MobilityState.Hanging, rig.Character.State);
        Check.Equal(0, rig.Character.FallCount, "falls");
        CheckExtra.Near(Tower - rig.Character.Hold.Reach, rig.Feet.Y, 0.05f, "feet while hanging");
        await rig.Ticks(60, i => new CharacterCommand { Climb = i is > 3 and < 10 ? -1f : 0f });
        CheckExtra.Near(Ground, rig.Feet.Y, 0.05f, "height after letting go");
        Check.Equal(MobilityState.Grounded, rig.Character.State);
    }

    // ---------------------------------------------------------------- The log over the hollow

    /// <summary>From the west rim along the log. <paramref name="play"/>: the lean seen → sideways key (-1..1).</summary>
    private static async Task<(float X, MobilityCharacter Character, float Lowest, WorldRig Rig)> CrossTheLog(Func<float, float> play, bool sprint = false, bool steady = false, float seconds = 24f)
    {
        Obstacle log = WorldRig.Obstacle("log_bridge");
        System.Numerics.Vector3 from = System.Numerics.Vector3.Lerp(log.Start, log.End, 0.03f);
        var rig = await WorldRig.Create(new Vector3(from.X, from.Y + log.Radius + 0.03f, from.Z));
        float lowest = 0f;
        await rig.Ticks((int)(seconds * 60f), _ =>
        {
            if (rig.Feet.X > log.End.X - 1.5f || rig.Character.FallCount > 0) return default;
            float key = play(rig.Character.Footing.Lean.Z);
            return Go((East + new Vector3(0f, 0f, key)).Normalized(), sprint, steady);
        }, _ => lowest = Mathf.Max(lowest, from.Y + log.Radius - rig.Feet.Y));
        return (rig.Feet.X - (log.End.X - 1.5f), rig.Character, lowest, rig);
    }

    [TestCase, RequireGodotRuntime]
    public async Task TheLog_WithCare_IsAlwaysCrossed()
    {
        var (x, character, lowest, rig) = await CrossTheLog(_ => 0f, steady: true);
        using (rig)
        {
            Check.Equal(0, character.FallCount, "falls");
            CheckExtra.Above(-0.1f, x, "metres past the far end");
            CheckExtra.Below(0.6f, lowest, "how far under its top it went");
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task TheLog_Walking_IsCrossedLeaningAgainstTheFall()
    {
        var seen = new Queue<float>();
        for (int k = 0; k < 15; k++) seen.Enqueue(0f); // a quarter of a second late
        float key = 0f;
        int presses = 0;
        var (x, character, _, rig) = await CrossTheLog(lean =>
        {
            seen.Enqueue(lean);
            float now = seen.Dequeue();
            if (key == 0f && Mathf.Abs(now) > 0.25f)
            {
                key = -Mathf.Sign(now);
                presses++;
            }
            else if (key != 0f && now * -key < 0.2f) key = 0f;
            return key;
        }, seconds: 14f);
        using (rig)
        {
            GD.Print($"Log: walked across with {presses} corrections");
            Check.Equal(0, character.FallCount, "falls");
            CheckExtra.Above(-0.1f, x, "metres past the far end");
            Check.True(presses is > 0 and < 14, $"{presses} corrections");
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task TheLog_WithoutCorrecting_FallsAndHoldsOn_ThenClimbsBack()
    {
        var (_, character, _, rig) = await CrossTheLog(_ => 0f, seconds: 11f);
        using (rig)
        {
            Check.Equal(1, character.FallCount, "falls");
            Check.Equal(1, character.CaughtCount, "times it caught the log");
            await rig.Ticks(240, i => new CharacterCommand { Climb = i is > 3 and < 30 ? 1f : 0f });
            Obstacle log = WorldRig.Obstacle("log_bridge");
            float top = Mathf.Lerp(log.Start.Y, log.End.Y, (rig.Feet.X - log.Start.X) / (log.End.X - log.Start.X)) + log.Radius;
            if (character.PullCount == 1) CheckExtra.Near(top, rig.Feet.Y, 0.1f, "height back on the log");
            else CheckExtra.Below(top - 2f, rig.Feet.Y, "height after its hands slipped");
        }
    }
}
