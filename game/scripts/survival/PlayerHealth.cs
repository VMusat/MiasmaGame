using System;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Survival;

/// <summary>
/// The player's life (Milestone 7): rests at the level's refuges, and with none left ends as when assimilated, back at the
/// entrance (<see cref="DissolutionMeter.End"/>). Debug key health_hurt (F11): a wound of <see cref="TestWound"/>.
/// </summary>
public partial class PlayerHealth : Node
{
    private static readonly StringName ActionHurt = "health_hurt";

    [Export] public DissolutionMeter? Meter;
    [Export] public MobilityCharacter? Player;
    [Export] public float RestRate = 2f;
    [Export] public float TestWound = 25f;

    private LevelData? _level;

    public Health State { get; private set; } = new();

    /// <summary>Times it ran out.</summary>
    public int Deaths { get; private set; }

    /// <summary>A wound: how much, and where it came from (world).</summary>
    public event Action<float, Vector3>? Wounded;

    public override void _Ready()
    {
        State = new Health(new HealthSettings(RestRate: RestRate));
        if (Meter is not null) Meter.CameBack += State.Reset;
    }

    public override void _ExitTree()
    {
        if (Meter is not null) Meter.CameBack -= State.Reset;
    }

    /// <summary>The level whose refuges give rest.</summary>
    public void Start(LevelData level) => _level = level;

    /// <summary>At a refuge?</summary>
    public static bool Resting(LevelData? level, Vector3 at)
    {
        if (level is null) return false;
        foreach (Refuge refuge in level.Refuges)
        {
            if (NVector2.Distance(refuge.At, new NVector2(at.X, at.Z)) < refuge.Radius) return true;
        }
        return false;
    }

    public void Hurt(float amount, Vector3 from)
    {
        if (Meter is null or { Ending: true } || Player is null || State.Hurt(amount) <= 0f) return;
        Wounded?.Invoke(amount, from);
        if (!State.Empty) return;
        Deaths++;
        Meter.End("You fell");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Player is not null) State.Update((float)delta, Resting(_level, Player.GlobalPosition));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionHurt) && Player is not null) Hurt(TestWound, Player.GlobalPosition + Player.FacingDirection);
    }
}
