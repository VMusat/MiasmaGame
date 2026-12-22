using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Simulation;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures (Movie Maker), not used in play: the player crosses the log over the hollow. The first companion
/// follows; the second, a pilgrim, cannot climb and waits on the rim. Then the first is sent back to the middle of the log.
/// </summary>
public partial class LogWalk : Node
{
    private CompanionGroup _group = null!;
    private MobilityCharacter _player = null!;
    private Obstacle _bridge;
    private readonly Camera3D _camera = new() { Fov = 60f };
    private double _time;
    private bool _sent;

    public override void _Ready()
    {
        var forest = GetParent().GetNode<Forest>("Forest");
        _group = forest.GetNode<CompanionGroup>("Companions");
        _player = forest.GetNode<MobilityCharacter>("Player");
        _bridge = forest.World.Obstacle("log_bridge");
        _player.ReadDeviceInput = false;
        _player.Teleport(OnLog(0.03f));
        _group.Cast(1, new CompanionSheet("Anselm", CompanionTrade.Pilgrim, CompanionRoster.Typical(CompanionTrade.Pilgrim), CompanionQuirk.Steady, Look: 1));
        for (int m = 0; m < 2; m++) _group.Members[m].PlaceAt(_group.OnGround(new NVector2(_bridge.Start.X - 3f - m, _bridge.Start.Z + m * 2f - 1f)));
        AddChild(_camera);
        _camera.MakeCurrent();
    }

    private Vector3 OnLog(float share)
    {
        System.Numerics.Vector3 p = System.Numerics.Vector3.Lerp(_bridge.Start, _bridge.End, share);
        return new Vector3(p.X, p.Y + _bridge.Radius + 0.03f, p.Z);
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += delta;
        Vector3 at = _player.GlobalPosition;
        _player.Command = new CharacterCommand { Move = at.X < OnLog(0.55f).X ? Vector3.Right : Vector3.Zero, Steady = true };
        _camera.LookAtFromPosition(at + new Vector3(-9f, 4.5f, 10f), at + new Vector3(-4f, 0f, 0f));
        if (_time < 8.0 || _sent) return;
        _sent = true;
        _group.SendTo(OnLog(0.35f));
    }
}
