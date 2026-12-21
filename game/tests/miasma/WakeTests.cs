using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Miasma;
using MiasmaGame.Tests.Mobility;

namespace MiasmaGame.Tests.MiasmaTests;

/// <summary>
/// The wake the player leaves walking through the miasma (Milestone 3). Valentin (2026-12-21): slight, ~1 m, closes
/// right behind, does not protect; only visual (a physical push in the slow miasma opened almost nothing where the
/// player was and kept draining the trail for seconds). FogWalk.tscn walks through a forest pocket.
/// </summary>
[TestSuite]
public class WakeTests
{
    private const string Walk = "res://scenes/debug/FogWalk.tscn";

    [TestCase, RequireGodotRuntime]
    public async Task Wake_OpensWhereThePlayerIsAndClosesBehind()
    {
        using var runner = ISceneRunner.Load(Walk, true);
        var fog = runner.Scene().GetNode<MiasmaFogView>("Forest/MiasmaFog");
        var player = runner.Scene().GetNode<CharacterBody3D>("Forest/Player");
        await runner.SimulateFrames(120);
        Vector3 earlier = player.GlobalPosition;
        await runner.SimulateFrames(30);
        CheckExtra.Above(0.3f, fog.WakeOpenNear(earlier), "wake where the player was 0.5 s ago (still closing)");
        await runner.SimulateFrames(45); // 1.25 s after
        CheckExtra.Above(0.9f, fog.WakeOpenNear(player.GlobalPosition), "wake where the player walks");
        CheckExtra.Below(0.05f, fog.WakeOpenNear(earlier), "wake where the player was 1.25 s ago (closed in ~1 s)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Wake_LeavesTheSimulationUntouched()
    {
        ulong Hash(ISceneRunner runner) => runner.Scene().GetNode<MiasmaSystem>("Forest/Miasma").Simulation!.Hash();
        ulong withWake, withoutWake;
        using (var runner = ISceneRunner.Load(Walk, true))
        {
            await runner.SimulateFrames(240);
            withWake = Hash(runner);
        }
        using (var runner = ISceneRunner.Load(Walk, true))
        {
            runner.Scene().GetNode<MiasmaFogView>("Forest/MiasmaFog").Walker = null;
            await runner.SimulateFrames(240);
            withoutWake = Hash(runner);
        }
        Check.Equal(withoutWake, withWake);
    }

    [TestCase, RequireGodotRuntime]
    public async Task StandingStill_LeavesNoWake()
    {
        using var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
        await runner.SimulateFrames(120);
        var fog = runner.Scene().GetNode<MiasmaFogView>("MiasmaFog");
        var player = runner.Scene().GetNode<CharacterBody3D>("Player");
        CheckExtra.Below(0.01f, fog.WakeOpenNear(player.GlobalPosition), "wake of a player standing still");
    }
}
