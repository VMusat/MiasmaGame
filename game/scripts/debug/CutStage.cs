using System.Collections.Generic;
using System.Globalization;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.WorldView;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures and films (scripts/film.ps1), not used in play: a player who stands in front of the miasma, concentrates,
/// draws a stroke as a hand would and, after a Cut, walks into the way it opened. Seen by the game's own camera.
/// CUT_STAGE: forest, hollow, clear (no miasma), wall, wall2; CUT_STROKE: up, level, slant, scribble, read (none: only Read); CUT_WAIT: real seconds concentrating before
/// drawing; CUT_WALK: 0 to stay.
/// </summary>
public partial class CutStage : Node
{
    [Export] public float StartAt = 3f;

    private MobilityCharacter _player = null!;
    private Concentration _concentration = null!;
    private Vector3 _dir;
    private double _time, _real;
    private int _state;
    private string _stroke = "up";
    private float _wait;
    private bool _walks;

    public override void _Ready()
    {
        var forest = GetParent().GetNode<Forest>("Forest");
        _player = forest.GetNode<MobilityCharacter>("Player");
        _concentration = forest.GetNode<Concentration>("Concentration");
        _player.ReadDeviceInput = false;
        _stroke = Read("CUT_STROKE", "up");
        _wait = float.Parse(Read("CUT_WAIT", "0.6"), CultureInfo.InvariantCulture);
        _walks = Read("CUT_WALK", "1") != "0";
        (Vector2 at, Vector2 to) = Read("CUT_STAGE", "forest") switch
        {
            "hollow" => (new Vector2(79.5f, 67.5f), new Vector2(88f, 80f)),
            "wall" => Before(MiasmaGame.Simulation.MiasmaWall.ForPrototype(forest.World)[0]),
            "wall2" => Before(MiasmaGame.Simulation.MiasmaWall.ForPrototype(forest.World)[1]),
            "clear" => (new Vector2(28.5f, 96.5f), new Vector2(40f, 96.5f)),
            _ => (new Vector2(64.5f, 52.5f), new Vector2(76.5f, 52.5f)),
        };
        _dir = new Vector3(to.X - at.X, 0f, to.Y - at.Y).Normalized();
        _player.Teleport(new Vector3(at.X, forest.World.Terrain.SampleHeight(at.X, at.Y) + 0.05f, at.Y));
        var camera = forest.GetNode<ThirdPersonCamera>("CameraRig");
        camera.Yaw = Mathf.Atan2(-_dir.X, -_dir.Z);
        camera.Pitch = Mathf.DegToRad(-6f);
        foreach (string path in new[] { "CompanionHud", "DebugHud" }) forest.GetNode<CanvasLayer>(path).Visible = false;
        forest.GetNode<Node3D>("Companions").Visible = false;
        _concentration.Cursor = GetViewport().GetVisibleRect().Size * 0.5f;
    }

    public override void _Process(double delta)
    {
        _time += delta;
        _real += delta / Engine.TimeScale;
        Vector2 size = GetViewport().GetVisibleRect().Size;
        switch (_state)
        {
            case 0 when _time > StartAt:
                _concentration.Begin();
                Next();
                break;
            case 1:
                _concentration.Cursor = (size * 0.5f).Lerp(_stroke == "read" ? size * 0.5f : Path(0f) * size, Mathf.Min(1f, (float)_real / Mathf.Max(_wait, 0.01f)));
                if (_real < _wait) break;
                if (_stroke == "read")
                {
                    _concentration.End();
                    _state = 9;
                    break;
                }
                _concentration.StartStroke(Path(0f) * size);
                Next();
                break;
            case 2:
                float t = Mathf.Min(1f, (float)_real / 0.55f);
                _concentration.Cursor = Path(Mathf.SmoothStep(0f, 1f, t)) * size;
                _concentration.DrawTo(_concentration.Cursor.Value);
                if (t < 1f) break;
                _concentration.FinishStroke();
                GD.Print($"STROKE {_concentration.LastStroke} {_concentration.LastPlan}");
                Next();
                break;
            case 3 when _walks && _real > 1f && _concentration.LastStroke == StrokeKind.Line:
                _player.Command = new CharacterCommand { Move = _real < 6f ? (_concentration.LastCut.To - _player.GlobalPosition) with { Y = 0f } / 20f : Vector3.Zero };
                if (_real < 6f) _player.Command.Move = _player.Command.Move.Normalized();
                break;
        }
    }

    // Nine metres in front of the middle of a wall, looking at it.
    private static (Vector2 At, Vector2 To) Before(MiasmaGame.Simulation.MiasmaWall wall)
    {
        System.Numerics.Vector2 m = (wall.From + wall.To) / 2f, line = System.Numerics.Vector2.Normalize(wall.To - wall.From);
        var middle = new Vector2(m.X, m.Y);
        var across = new Vector2(line.Y, -line.X);
        if (across.X < 0f) across = -across;
        return (middle - across * 9f, middle);
    }

    private void Next()
    {
        _state++;
        _real = 0;
    }

    // The stroke, in shares of the screen, with the slight bow of a hand.
    private Vector2 Path(float t)
    {
        float bow = 0.012f * Mathf.Sin(t * Mathf.Pi);
        return _stroke switch
        {
            "level" => new Vector2(0.3f + 0.45f * t, 0.45f + bow),
            "slant" => new Vector2(0.42f + 0.2f * t, 0.6f - 0.34f * t),
            "scribble" => new Vector2(0.55f + 0.09f * Mathf.Cos(3.6f * t), 0.42f - 0.16f * Mathf.Sin(3.6f * t)),
            _ => new Vector2(0.57f + bow, 0.25f + 0.36f * t),
        };
    }

    private static string Read(string name, string otherwise) => OS.GetEnvironment(name) is { Length: > 0 } text ? text : otherwise;
}
