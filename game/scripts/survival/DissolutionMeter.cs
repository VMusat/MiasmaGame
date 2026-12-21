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
    [Export] public float MistSeconds = 90f;
    [Export] public float FogSeconds = 25f;
    [Export] public float HeartSeconds = 5f;
    [Export] public float RecoverySeconds = 40f;
    /// <summary>The end: fade to grey, hold, fade back (seconds).</summary>
    [Export] public float EndFadeSeconds = 1.5f;
    [Export] public float EndHoldSeconds = 1f;

    /// <summary>Where the player comes back after being assimilated (set by the level: the clearing).</summary>
    public Vector3 RespawnPoint { get; set; }

    public Dissolution State { get; private set; } = new();

    /// <summary>Times the player has been assimilated.</summary>
    public int Assimilations { get; private set; }

    /// <summary>True from assimilation until the player is back and the screen clear.</summary>
    public bool Ending { get; private set; }

    /// <summary>How grey the screen is during the end (0..1).</summary>
    public float EndFade { get; private set; }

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
        MiasmaSimulation? sim = Miasma?.Simulation;
        if (sim is null || Player is null) return;
        Vector3 p = Player.GlobalPosition;
        var (x, z) = MiasmaGrid.CellOf(new System.Numerics.Vector2(p.X, p.Z));
        if (sim.Grid.Contains(x, z))
        {
            int i = sim.Grid.Index(x, z);
            State.Update(sim.Density[i], p.Y - sim.Grid.Ground[i], (float)delta);
        }
        else
        {
            State.Update(0f, 0f, (float)delta); // off the grid there is no miasma: it recovers
        }
        if (State.Assimilated) BeginEnd();
    }

    private void BeginEnd()
    {
        Ending = true;
        Assimilations++;
        _endTime = 0;
        _respawned = false;
        _readInputBefore = Player!.ReadDeviceInput;
        Player.ReadDeviceInput = false;
        Player.Command = default;
        GD.Print($"Dissolution: assimilated ({Assimilations})");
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
        }
        if (_endTime >= fade * 2 + hold)
        {
            Ending = false;
            EndFade = 0f;
            Player!.ReadDeviceInput = _readInputBefore;
        }
    }
}
