using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.Tests.WorldTests;

namespace MiasmaGame.Tests.CharactersTests;

/// <summary>High ledges: jump, hang, and up slowly for stamina; or let go.</summary>
[TestSuite]
public class HangingTests
{
    private const float Ground = 4f;
    private static CharacterCommand North(bool jump = false) => new() { Move = Vector3.Forward, JumpPressed = jump };

    private static async Task<WorldRig> At22()
    {
        var ledge = WorldRig.Data.Obstacle("ledge_2.2");
        return await WorldRig.Create(new Vector3(ledge.Center.X, Ground + 0.02f, ledge.Center.Z + ledge.Size.Z * 0.5f + 1.2f));
    }

    [TestCase, RequireGodotRuntime]
    public async Task A22LedgeIsPulledUpSlowly_AndCostsStamina()
    {
        using var rig = await At22();
        int hanging = 0;
        float lowest = 1f;
        await rig.Ticks(260, i => i < 200 ? North(i == 12) : default, _ =>
        {
            if (rig.Character.State == MobilityState.Hanging) hanging++;
            lowest = Mathf.Min(lowest, rig.Character.Stamina.Share);
        });
        Check.Equal(1, rig.Character.PullCount, "pull-ups");
        CheckExtra.Near(Ground + 2.2f, rig.Feet.Y, 0.03f, "height on the ledge");
        Check.True(hanging is > 120 and < 220, $"it took {hanging / 60f:0.0} s");
        CheckExtra.Below(0.75f, lowest, "stamina left at the lowest");
        Check.True(rig.Character.IsOnFloor(), "not standing on it");
    }

    [TestCase, RequireGodotRuntime]
    public async Task WithoutStaminaItHangs_ThenSlips()
    {
        using var rig = await At22();
        rig.Character.Stamina.Spend(rig.Character.Stamina.Max * 0.85f);
        int hanging = 0;
        await rig.Ticks(330, i => i < 200 ? North(i == 12) : default, _ => { if (rig.Character.State == MobilityState.Hanging) hanging++; });
        Check.True(hanging > 60, "it never hung");
        Check.Equal(0, rig.Character.PullCount, "pull-ups without stamina");
        CheckExtra.Near(Ground, rig.Feet.Y, 0.03f, "height after slipping");
    }

    [TestCase, RequireGodotRuntime]
    public async Task LettingGoOfTheKeysItHoldsOn_AndBackLetsGo()
    {
        using var rig = await At22();
        await rig.Ticks(90, i => i < 30 ? North(i == 12) : default);
        Check.Equal(MobilityState.Hanging, rig.Character.State);
        CheckExtra.Near(Ground + 2.2f - rig.Character.Hold.Reach, rig.Feet.Y, 0.03f, "feet while hanging");
        await rig.Ticks(60, i => i < 5 ? new CharacterCommand { Move = Vector3.Back } : default);
        Check.Equal(MobilityState.Grounded, rig.Character.State);
        CheckExtra.Near(Ground, rig.Feet.Y, 0.03f, "height after letting go");
    }

    [TestCase, RequireGodotRuntime]
    public async Task RunningUsesStaminaUp_AndItComesBack()
    {
        using var rig = await MobilityRig.Create(WorldRig.Tree, Lane.Flat, new Vector3(0f, 0.02f, 0f), c => c.RunStamina = 80f);
        float Speed() => new Vector2(rig.Character.Velocity.X, rig.Character.Velocity.Z).Length();
        CharacterCommand Run(int i) => new() { Move = i / 60 % 2 == 0 ? Vector3.Back : Vector3.Forward, Sprint = true };
        await rig.Ticks(200, Run);
        Check.True(rig.Character.Stamina.Winded, "still has breath after a long run");
        CheckExtra.Below(rig.Character.MoveSpeed + 0.1f, Speed(), "speed out of breath");
        await rig.Ticks(200, _ => default);
        Check.True(!rig.Character.Stamina.Winded, "never gets its breath back");
        float top = 0f;
        await rig.Ticks(40, Run, _ => top = Mathf.Max(top, Speed()));
        CheckExtra.Above(rig.Character.RunSpeed - 0.5f, top, "speed once rested");
    }
}
