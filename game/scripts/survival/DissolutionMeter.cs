using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;

namespace MiasmaGame.Survival;

/// <summary>
/// The player's dissolution (Milestone 3): every physics tick feeds <see cref="Dissolution"/> (core) with the base
/// layer where the player stands. At 1 the player is assimilated: the screen fades to grey, "Assimilated", and the
/// player comes back at <see cref="RespawnPoint"/> (the clearing) with the meter reset; the miasma stays as it was
/// (Valentin, 2026-12-21). Seconds to assimilation in each kind of miasma are editable in the inspector.
/// </summary>
public partial class DissolutionMeter : Node
{
    [Export] public MiasmaSystem? Miasma;
    [Export] public MobilityCharacter? Player;
    /// <summary>Seconds fully inside to be assimilated: mist (≤ 0.3 m), fog (~1 m), heart (≥ 3 m); and to recover outside.</summary>
    [Export] public float MistSeconds = 30f;
    [Export] public float FogSeconds = 6f;
    [Export] public float HeartSeconds = 2f;
    [Export] public float RecoverySeconds = 40f;
    /// <summary>The end: fade to grey, hold, fade back (seconds).</summary>
    [Export] public float EndFadeSeconds = 1.5f;
    [Export] public float EndHoldSeconds = 1f;

    /// <summary>Where the player comes back after being assimilated (set by the level: the clearing).</summary>
    public Vector3 RespawnPoint { get; set; }

    public Dissolution State { get; private set; } = new();

    /// <summary>Times the player has been assimilated.</summary>
    public int Assimilations { get; private set; }

    /// <summary>What the screen says at the end.</summary>
    public string EndText { get; private set; } = "";

    /// <summary>True from the end (assimilated, or out of life) until the player is back and the screen clear.</summary>
    public bool Ending { get; private set; }

    /// <summary>How grey the screen is during the end (0..1).</summary>
    public float EndFade { get; private set; }

    /// <summary>Raised when the player is put back at <see cref="RespawnPoint"/>.</summary>
    public event System.Action? CameBack;

    private double _endTime;
    private bool _respawned, _readInputBefore;

    public override void _Ready()
    {
        State = new Dissolution(new DissolutionSettings(
            MistRate: 1f / MistSeconds, FogRate: 1f / FogSeconds, HeartRate: 1f / HeartSeconds, RecoveryRate: 1f / RecoverySeconds));
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Ending)
        {
            AdvanceEnd(delta);
            return;
        }
        if (Miasma?.Simulation is null || Player is null) return;
        MiasmaContact contact = Miasma.ContactAt(Player.GlobalPosition);
        State.Update(contact.Thickness, contact.FeetAboveGround, (float)delta);
        if (!State.Assimilated) return;
        Assimilations++;
        End("Assimilated");
        GD.Print($"Dissolution: assimilated ({Assimilations})");
    }

    /// <summary>The go ends here, whatever the reason: grey, and back at the entrance.</summary>
    public void End(string what)
    {
        if (Ending || Player is null) return;
        Ending = true;
        EndText = what;
        _endTime = 0;
        _respawned = false;
        _readInputBefore = Player.ReadDeviceInput;
        Player.ReadDeviceInput = false;
        Player.Command = default;
    }

    private void AdvanceEnd(double delta)
    {
        _endTime += delta;
        double fade = EndFadeSeconds, hold = EndHoldSeconds;
        if (_endTime < fade) EndFade = (float)(_endTime / fade);
        else if (_endTime < fade + hold) EndFade = 1f;
        else EndFade = 1f - (float)Mathf.Min(1.0, (_endTime - fade - hold) / fade);

        if (!_respawned && _endTime >= fade + hold * 0.5)
        {
            _respawned = true;
            Player!.Teleport(RespawnPoint);
            State.Reset();
            CameBack?.Invoke();
        }
        if (_endTime >= fade * 2 + hold)
        {
            Ending = false;
            EndFade = 0f;
            Player!.ReadDeviceInput = _readInputBefore;
        }
    }
}
