using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Miasma;
using MiasmaGame.WorldView;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures (Movie Maker), not used in play: the player in front of a wall of miasma, seen by the game's camera, and
/// a forward Cut into it after <see cref="CutAt"/> seconds. CUT_STAGE: forest or hollow; CUT_HALF, CUT_SPEED: the Cut.
/// </summary>
public partial class CutStage : Node
{
    [Export] public float CutAt = 5f;

    private MobilityCharacter _player = null!;
    private MiasmaSystem _miasma = null!;
    private Vector3 _dir;
    private double _time;
    private bool _cut;

    public override void _Ready()
    {
        var forest = GetParent().GetNode<Forest>("Forest");
        _player = forest.GetNode<MobilityCharacter>("Player");
        _miasma = forest.GetNode<MiasmaSystem>("Miasma");
        _player.ReadDeviceInput = false;
        bool hollow = OS.GetEnvironment("CUT_STAGE") == "hollow";
        Vector2 at = hollow ? new(79.5f, 67.5f) : new(64.5f, 52.5f), to = hollow ? new(88f, 80f) : new(76.5f, 52.5f);
        _dir = new Vector3(to.X - at.X, 0f, to.Y - at.Y).Normalized();
        _player.Teleport(new Vector3(at.X, forest.World.Terrain.SampleHeight(at.X, at.Y) + 0.05f, at.Y));
        var camera = forest.GetNode<ThirdPersonCamera>("CameraRig");
        camera.Yaw = Mathf.Atan2(-_dir.X, -_dir.Z);
        camera.Pitch = Mathf.DegToRad(-5f);
        foreach (string path in new[] { "Companions", "CompanionHud", "DebugHud" })
        {
            if (forest.GetNodeOrNull(path) is CanvasLayer layer) layer.Visible = false;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += delta;
        if (_cut || _time < CutAt) return;
        _cut = true;
        float half = Read("CUT_HALF", 3.5f), speed = Read("CUT_SPEED", 9f);
        Vector3 from = _player.GlobalPosition;
        while (_miasma.DensityAt(from) < 0.3f && from.DistanceTo(_player.GlobalPosition) < 20f) from += _dir * 0.5f;
        GD.Print($"CUT from {from} ({from.DistanceTo(_player.GlobalPosition):0.0} m away), half {half}, speed {speed}");
        _miasma.StartCut(from - _dir, from + _dir * 13f, half, speed, 2f, 3f, 0.8f);
    }

    private static float Read(string name, float otherwise) => OS.GetEnvironment(name) is { Length: > 0 } text
        ? float.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : otherwise;
}
