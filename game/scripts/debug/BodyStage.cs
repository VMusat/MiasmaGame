using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures (Movie Maker), not used in play: the player's body seen close from the side, doing one thing after
/// another over the real course, <see cref="SceneSeconds"/> each. BODY_SCENES="4,8" plays only those.
/// </summary>
public partial class BodyStage : Node
{
    public const double SceneSeconds = 1.6;

    private MobilityCharacter _player = null!;
    private Forest _forest = null!;
    private readonly Camera3D _camera = new() { Fov = 34f };
    private double _time;
    private int _scene = -1;
    private int _tick;
    private int[] _play = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20];
    private BodyRig _rig = null!;

    public override void _Ready()
    {
        ProcessPhysicsPriority = -5;
        _forest = GetParent().GetNode<Forest>("Forest");
        _player = _forest.GetNode<MobilityCharacter>("Player");
        _player.ReadDeviceInput = false;
        _rig = _player.GetNode<BodyRig>("Visual/Rig");
        string only = OS.GetEnvironment("BODY_SCENES");
        if (only.Length > 0) _play = System.Array.ConvertAll(only.Split(','), int.Parse);
        foreach (CompanionBrain brain in _forest.GetNode<CompanionGroup>("Companions").Members) brain.Active = false;
        AddChild(_camera);
        _camera.MakeCurrent();
    }

    /// <summary>South of an obstacle, looking north at it.</summary>
    private Vector3 Before(string name, float metres)
    {
        Obstacle o = _forest.World.Obstacle(name);
        float z = o.Center.Z + (o.Kind == ObstacleKind.Log ? o.Radius : o.Size.Z * 0.5f) + metres;
        return new Vector3(o.Center.X, _forest.World.Terrain.SampleHeight(o.Center.X, z) + 0.02f, z);
    }

    private Vector3 Start(int scene)
    {
        if (scene is 6 or 14)
        {
            Obstacle log = _forest.World.Obstacle("log_bridge");
            System.Numerics.Vector3 p = System.Numerics.Vector3.Lerp(log.Start, log.End, 0.3f);
            return new Vector3(p.X, p.Y + log.Radius + 0.02f, p.Z);
        }
        return scene switch
        {
            0 or 1 or 2 or 8 or 9 or 10 => Before("ledge_1.2", 14f),
            15 => new Vector3(94.6f, _forest.World.Obstacle("drop_platform").Center.Y + 1.52f, 23.5f),
            16 => new Vector3(98.4f, _forest.World.Obstacle("drop_platform").Center.Y + 1.52f, 23.5f),
            11 => new Vector3(94f, _forest.World.Obstacle("drop_platform").Center.Y + 1.52f, 19.6f),
            3 => Before("ledge_0.4", 3f),
            4 => Before("ledge_1.7", 1.6f),
            17 or 18 => new Vector3(scene == 17 ? 93.4f : 95.4f, _forest.World.Obstacle("drop_platform").Center.Y + 1.52f, 23.5f),
            19 => Before("ledge_0.4", 5f),
            20 => BesideATrunk(),
            12 or 13 => Before("ledge_2.2", 1.2f),
            5 => Before("ramp_35", 1.5f),
            _ => Before("ledge_1.2", 6f),
        };
    }

    /// <summary>South of a lone thick trunk, so that walking north passes it on the right hand.</summary>
    private Vector3 BesideATrunk()
    {
        TreeTrunk best = _forest.World.Trees[0];
        foreach (TreeTrunk tree in _forest.World.Trees)
        {
            if (tree.Radius < best.Radius || System.Numerics.Vector3.Distance(tree.Base, new(60f, 4f, 40f)) > 40f) continue;
            best = tree;
        }
        float x = best.Base.X - best.Radius - 0.45f, z = best.Base.Z + 3f;
        return new Vector3(x, _forest.World.Terrain.SampleHeight(x, z) + 0.02f, z);
    }

    public override void _PhysicsProcess(double delta)
    {
        int scene = _play[(int)(_time / SceneSeconds) % _play.Length];
        _time += delta;
        if (scene != _scene)
        {
            // 13 goes on where 12 ends: the pull-up takes longer than one scene.
            if (scene == 13 && _scene == 12)
            {
                _scene = scene;
                return;
            }
            _scene = scene;
            _tick = 0;
            _player.Teleport(Start(scene));
        }
        _tick++;
        bool busy = _tick is >= 14 and <= 78;
        _rig.Reaching = busy && scene == 9 ? _player.GlobalPosition + new Vector3(3f - 6f * (_tick - 14) / 64f, 1.5f, -6f) : null;
        _rig.Helping = busy && scene == 10 ? _player.GlobalPosition + new Vector3(0f, 0f, -0.7f) : null;
        Vector3 ahead = scene is 6 or 14 ? Vector3.Right : scene is 15 or 16 or 17 or 18 ? Vector3.Left : Vector3.Forward;
        _player.Command = scene switch
        {
            0 or 9 or 10 => new CharacterCommand { Look = ahead },
            8 => new CharacterCommand { Move = _tick < 48 ? ahead : -ahead },
            // 6 with care, 14 without (it falls), 15 an edge climbed down, 16 run into.
            6 => new CharacterCommand { Move = ahead, Steady = true },
            14 => new CharacterCommand { Move = ahead + (_tick > 30 ? new Vector3(0f, 0f, 0.7f) : Vector3.Zero) },
            15 => new CharacterCommand { Move = _tick is > 40 and < 44 ? default : ahead, Steady = _tick >= 44 },
            // 17 a 3 m drop walking, 18 running and jumping, 19 running into a step, 20 past a trunk.
            17 => new CharacterCommand { Move = _tick is > 8 and < 12 or > 40 ? default : ahead },
            18 => new CharacterCommand { Move = ahead, Sprint = true, JumpPressed = _tick == 14 },
            16 or 2 or 19 => new CharacterCommand { Move = ahead, Sprint = true },
            4 or 12 or 13 => new CharacterCommand { Move = ahead * (_tick < 170 ? 1f : 0f), JumpPressed = _tick == 12 },
            7 => new CharacterCommand { Move = ahead, Sprint = true, JumpPressed = _tick == 30 },
            _ => new CharacterCommand { Move = ahead * (_tick > 6 ? 1f : 0f) },
        };
    }

    public override void _Process(double delta)
    {
        Vector3 at = _player.GetGlobalTransformInterpolated().Origin + new Vector3(0f, 0.9f, 0f);
        Vector3 from = _scene is 6 or 14 or 15 or 16 or 17 or 18 ? new Vector3(1.6f, 0.7f, 5f) : new Vector3(_scene == 20 ? -5f : 5f, 0.7f, -1.6f);
        _camera.LookAtFromPosition(at + from, at);
    }
}
