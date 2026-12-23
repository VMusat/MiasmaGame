using Godot;
using MiasmaGame.Companions;
using MiasmaGame.Survival;
using MiasmaGame.WorldView;

namespace MiasmaGame.DebugTools;

/// <summary>For captures, not used in play: wounds from both sides, a companion's too, and the end of the go.</summary>
public partial class HealthStage : Node
{
    private Forest _forest = null!;
    private double _time;
    private int _done;

    public override void _Ready() => _forest = GetParent().GetNode<Forest>("Forest");

    public override void _PhysicsProcess(double delta)
    {
        _time += delta;
        if (_done >= 4 || _time < 1.0 + _done * 1.3) return;
        var health = _forest.GetNode<PlayerHealth>("Health");
        Vector3 side = _forest.CameraRig.GlobalBasis.X * (_done % 2 == 0 ? -1f : 1f);
        health.Hurt(25f, _forest.Player.GlobalPosition + side);
        if (_done == 1) _forest.GetNode<CompanionGroup>("Companions").Conditions[0].Fate.Health.Hurt(40f);
        _done++;
    }
}
