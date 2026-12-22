using Godot;
using MiasmaGame.Companions;
using MiasmaGame.Simulation;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures (Movie Maker), not used in play: in the clearing, one companion dissolves and recovers while the other
/// falls, scars and disappears, with short times. At the end the first is sent to a point ahead.
/// </summary>
public partial class CompanionStages : Node
{
    private CompanionGroup _group = null!;
    private double _time;

    public override void _Ready()
    {
        var forest = GetParent().GetNode<Forest>("Forest");
        _group = forest.GetNode<CompanionGroup>("Companions");
        _group.Tuning = new CompanionTuning { RescueSeconds = 2f, AssimilationSeconds = 5f };
        foreach (CompanionCondition condition in _group.Conditions) condition.Join(_group);
        forest.CameraRig.Yaw = 0f;
        forest.CameraRig.Pitch = Mathf.DegToRad(-14f);
        NVector2 player = _group.LeaderPosition;
        _group.Give(CompanionOrder.Close);
        _group.Members[0].PlaceAt(_group.OnGround(player + new NVector2(0.9f, -2.2f)));
        _group.Members[1].PlaceAt(_group.OnGround(player + new NVector2(2.6f, -1.6f)));
        _group.Conditions[0].Fate.Dissolution.Set(0.8f);
        _group.Conditions[1].Fate.Dissolution.Set(1f);
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += delta;
        if (_time < 9.0)
        {
            _group.Members[0].Active = false; // kept where the camera sees it
            _group.Conditions[0].Fate.Dissolution.Set(0.8f - 0.08f * (float)_time);
        }
        else if (_group.Order != CompanionOrder.GoThere)
        {
            _group.SendTo(_group.OnGround(_group.LeaderPosition + new NVector2(3f, -8f)));
        }
        // The clearing has no miasma, so nothing would dissolve it: pushed over the edge once.
        if (_group.Conditions[1].Fate.State == CompanionState.Standing) _group.Conditions[1].Fate.Update(3f, 0f, 0.5f);
    }
}
