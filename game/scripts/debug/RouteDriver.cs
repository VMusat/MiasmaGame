using System.Collections.Generic;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Drives the Forest's player along a real walkable path (WalkabilityMap) through a list of stops, cell by cell,
/// optionally turning the camera. For captures (Movie Maker) and performance runs; not used in play.
/// </summary>
public partial class RouteDriver : Node
{
    [Export] public Vector2[] Stops = [new(28, 96), new(100, 100), new(88, 80), new(40, 38), new(58, 104)];
    [Export] public bool Sprint = true;
    /// <summary>Camera turn speed in radians per second (0 = leave the camera alone).</summary>
    [Export] public float CameraTurnSpeed;
    [Export] public float CameraPitchDegrees = -17f;
    /// <summary>Show the F1 debug overlay during the tour (for captures).</summary>
    [Export] public bool ShowHud;
    /// <summary>Camera candidate to use (index in CameraTuning.Candidates), or -1 to keep the default.
    /// Can also be given on the command line after "--": camera=N.</summary>
    [Export] public int CameraCandidate = -1;
    /// <summary>Start at the first stop instead of walking there from wherever the player is.</summary>
    [Export] public bool StartAtFirstStop;
    /// <summary>Fixed camera yaw in degrees at start (NaN = leave it).</summary>
    [Export] public float CameraYawDegrees = float.NaN;

    private Forest _forest = null!;
    private readonly List<Vector2> _path = new();
    private int _index;

    /// <summary>True once the last stop is reached.</summary>
    public bool Finished { get; private set; }

    /// <summary>Share of the path walked (0..1).</summary>
    public float Progress => _path.Count < 2 ? 0f : (float)_index / (_path.Count - 1);

    public override void _Ready()
    {
        _forest = GetParent().GetNode<Forest>("Forest");
        if (_forest.Objective.Length > 0)
        {
            // In a level: through the middle of it, and back round.
            System.Numerics.Vector2 a = _forest.Level.Entrance, b = _forest.Level.Exit, m = _forest.Level.Errand ?? (a + b) / 2f;
            Stops = [new(a.X, a.Y), new(m.X, m.Y), new(b.X, b.Y), new(m.X, m.Y * 1.5f), new(a.X, a.Y), new(m.X, m.Y * 0.5f), new(b.X, b.Y)];
        }
        var map = new WalkabilityMap(_forest.World, characterRadius: 0.6f);
        for (int s = 0; s + 1 < Stops.Length; s++)
        {
            foreach (NVector2 p in map.FindPath(new NVector2(Stops[s].X, Stops[s].Y), new NVector2(Stops[s + 1].X, Stops[s + 1].Y)))
            {
                _path.Add(new Vector2(p.X, p.Y));
            }
        }
        _forest.CameraRig.Pitch = Mathf.DegToRad(CameraPitchDegrees);
        if (!float.IsNaN(CameraYawDegrees)) _forest.CameraRig.Yaw = Mathf.DegToRad(CameraYawDegrees);
        if (StartAtFirstStop && Stops.Length > 0)
        {
            Vector2 s0 = Stops[0];
            _forest.Player.Teleport(new Vector3(s0.X, _forest.World.Terrain.SampleHeight(s0.X, s0.Y) + 0.05f, s0.Y));
            _forest.GetNodeOrNull<CompanionGroup>("Companions")?.GatherAroundLeader();
        }
        _forest.GetNode<CanvasLayer>("DebugHud").Visible = ShowHud;
        // Also from the environment: with --write-movie, Godot did not pass the user arguments after "--" (2026-12-20).
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("camera=", System.StringComparison.Ordinal) && int.TryParse(arg["camera=".Length..], out int c)) CameraCandidate = c;
        }
        if (int.TryParse(OS.GetEnvironment("MIASMA_CAMERA"), out int fromEnv)) CameraCandidate = fromEnv;
        if (CameraCandidate >= 0 && CameraCandidate < CameraRig.CameraTuning.Candidates.Length)
        {
            _forest.CameraRig.Tuning = CameraRig.CameraTuning.Candidates[CameraCandidate];
        }
        GD.Print($"RouteDriver: camera candidate {CameraCandidate}, tuning {_forest.CameraRig.Tuning.Name}, path {_path.Count} points");
    }

    public override void _PhysicsProcess(double delta)
    {
        MobilityCharacter player = _forest.Player;
        player.ReadDeviceInput = false;
        _forest.CameraRig.Yaw += CameraTurnSpeed * (float)delta;
        if (_path.Count == 0) return;

        var here = new Vector2(player.GlobalPosition.X, player.GlobalPosition.Z);
        while (_index < _path.Count - 1 && here.DistanceTo(_path[_index]) < 0.7f) _index++;
        if (_index >= _path.Count - 1 && here.DistanceTo(_path[^1]) < 0.7f)
        {
            Finished = true;
            player.Command = default;
            return;
        }
        Vector2 dir = (_path[_index] - here).Normalized();
        player.Command = new CharacterCommand { Move = new Vector3(dir.X, 0f, dir.Y), Sprint = Sprint };
    }
}
