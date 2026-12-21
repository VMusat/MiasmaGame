using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.Characters;
using MiasmaGame.Survival;
using MiasmaGame.Tests.Mobility;

namespace MiasmaGame.Tests.SurvivalTests;

/// <summary>Dissolution in the forest (Milestone 3): rises in a pocket, falls outside, warns, lies at level 2, ends.</summary>
[TestSuite]
public class DissolutionTests
{
    private const string Forest = "res://scenes/world/Forest.tscn";
    private static readonly Vector3 PocketMiddle = new(76f, 4.1f, 51.5f);

    private static async Task<(ISceneRunner Runner, DissolutionMeter Meter, MobilityCharacter Player)> Load()
    {
        var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(4);
        return (runner, runner.Scene().GetNode<DissolutionMeter>("Dissolution"), runner.Scene().GetNode<MobilityCharacter>("Player"));
    }

    [TestCase, RequireGodotRuntime]
    public async Task InAPocketItRises_OutsideItFalls()
    {
        var (runner, meter, player) = await Load();
        using var _ = runner;
        Check.True(!meter.State.Inside && meter.State.Value == 0f, "dissolution at start in the clearing");

        player.Teleport(PocketMiddle);
        await runner.SimulateFrames(180);
        Check.True(meter.State.Inside, "not inside in the middle of a pocket");
        CheckExtra.Above(0.1f, meter.State.Value, "dissolution after 3 s in the pocket");
        float peak = meter.State.Value;

        player.Teleport(meter.RespawnPoint);
        await runner.SimulateFrames(180);
        Check.True(!meter.State.Inside, "still inside in the clearing");
        CheckExtra.Below(peak - 0.05f, meter.State.Value, "dissolution 3 s after leaving");
    }

    [TestCase, RequireGodotRuntime]
    public async Task AtTheTop_TheScreenGoesGreyAndThePlayerComesBackInTheClearing()
    {
        var (runner, meter, player) = await Load();
        using var _ = runner;
        var overlay = runner.Scene().GetNode<DissolutionOverlay>("DissolutionOverlay");
        var sim = runner.Scene().GetNode<Miasma.MiasmaSystem>("Miasma").Simulation!;
        bool readInput = player.ReadDeviceInput;
        player.Teleport(PocketMiddle);
        await runner.SimulateFrames(2);
        double books = sim.Mass() - sim.NetChange;
        meter.State.Set(0.98f);
        await runner.SimulateFrames(120);
        Check.True(meter.Ending, "not ending after reaching the top");
        CheckExtra.Above(0.5f, meter.EndFade, "grey screen during the end");
        Check.Equal(1f, overlay.EffectAmount);
        Check.True(overlay.GetNode<Label>("End").Visible, "no \"Assimilated\" during the end");
        Check.True(!player.ReadDeviceInput, "the player still has control during the end");

        await runner.SimulateFrames(240);
        Check.True(!meter.Ending, "the end never finished");
        Check.Equal(1, meter.Assimilations);
        CheckExtra.Below(1f, player.GlobalPosition.DistanceTo(meter.RespawnPoint), "distance to the clearing after coming back (m)");
        CheckExtra.Below(0.02f, meter.State.Value, "dissolution after coming back");
        Check.Equal(readInput, player.ReadDeviceInput);
        Check.True(!overlay.GetNode<Label>("End").Visible, "\"Assimilated\" still shown after coming back");
        // The miasma stays as it was: no reset, its books unchanged (only its own rules moved the amount).
        double error = System.Math.Abs(sim.Mass() - sim.NetChange - books) / books;
        CheckExtra.Below(1e-4f, (float)error, "relative change of the miasma's books across the end");
    }

    [TestCase, RequireGodotRuntime]
    public async Task TheWarningGrows_AndAtLevelTwoTheInterfaceLies()
    {
        var (runner, meter, _) = await Load();
        using var r = runner;
        var overlay = runner.Scene().GetNode<DissolutionOverlay>("DissolutionOverlay");
        var power = runner.Scene().GetNode<AspectPower>("AspectPower");
        var ambience = runner.Scene().GetNode<MiasmaAmbience>("Ambience");
        await runner.SimulateFrames(10);
        Check.Equal(0f, overlay.EffectAmount);
        Check.Equal(0f, ambience.WhisperLevel);
        float clearCutoff = ambience.Cutoff;

        meter.State.Set(0.15f); // below level 1: no whispers yet
        await runner.SimulateFrames(10);
        Check.Equal(0f, ambience.WhisperLevel);

        meter.State.Set(0.3f); // level 1: echoes, no lies
        await runner.SimulateFrames(60);
        CheckExtra.Near(meter.State.Value, overlay.EffectAmount, 0.01f, "screen effect follows the dissolution");
        CheckExtra.Above(0f, ambience.WhisperLevel, "whispers at level 1");
        CheckExtra.Below(clearCutoff * 0.8f, ambience.Cutoff, "muffled sound at level 1 (Hz)");
        Check.Equal(0f, power.Unreliability);

        meter.State.Set(0.6f); // level 2: losing track of time
        bool lied = false;
        for (int k = 0; k < 30 && !lied; k++)
        {
            await runner.SimulateFrames(10);
            lied = overlay.Lying || power.Lying;
        }
        Check.Equal(2, meter.State.Level);
        CheckExtra.Above(0f, power.Unreliability, "aspect bar unreliability at level 2");
        Check.True(lied, "in 5 s at level 2 no bar ever lied");
    }
}
