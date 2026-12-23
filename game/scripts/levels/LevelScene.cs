using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Levels;

/// <summary>
/// A level as it is edited (Milestone 5): the root of game/scenes/levels/*.tscn, with a <see cref="LevelPiece"/> per
/// thing. The scene is the original; the data for the simulation, the workshop and the game comes out of
/// <see cref="ToData"/>, and scripts/levels.ps1 -Export writes it to levels/*.json.
/// </summary>
[Tool, GlobalClass]
public partial class LevelScene : Node3D
{
    [Export] public string Title = "";
    /// <summary>What the player is told to do.</summary>
    [Export] public string Objective = "Reach the far side";
    [Export] public int Seed = 1;
    [Export] public int Size = 72;
    [Export] public float BaseHeight = 6f;
    [Export] public float Roughness = 0.25f;
    [Export(PropertyHint.Range, "0,1")] public float Wood = 0.6f;
    /// <summary>Seconds of miasma time it runs before the player comes in.</summary>
    [Export] public float Settle = 40f;
    /// <summary>How many times faster than in the test forest its miasma flows, blows and closes.</summary>
    [Export(PropertyHint.Range, "0.5,2.5")] public float Pace = 1f;
    /// <summary>How eager the miasma is to reach for who lingers by its edge. 0 = it does not.</summary>
    [Export(PropertyHint.Range, "0,2")] public float Tongues;
    [ExportGroup("Hour")]
    /// <summary>Height of the sun (degrees) and where it comes from.</summary>
    [Export] public float SunHeight = 16f;
    [Export] public float SunFrom = 60f;
    [Export] public Color SunColor = new(1f, 0.86f, 0.7f);
    [Export] public float SunEnergy = 1f;
    [Export] public Color Sky = new(0.36f, 0.42f, 0.5f);
    [Export] public Color Horizon = new(0.6f, 0.62f, 0.64f);
    [ExportGroup("")]
    /// <summary>At the errand one of the companions waits to be fetched.</summary>
    [Export] public bool SomebodyWaits;

    /// <summary>Editor only: builds the land, the trees and the ruins to see them. Untick and tick to refresh.</summary>
    [Export]
    public bool ShowLand
    {
        get => _showLand;
        set
        {
            _showLand = value;
            if (Engine.IsEditorHint() && IsInsideTree()) Preview();
        }
    }

    private bool _showLand;
    private Node3D? _preview;

    public static Vector2 Reach(NVector2 from, NVector2? to) => to is { } t ? new Vector2(t.X - from.X, t.Y - from.Y) : Vector2.Zero;

    /// <summary>The level its pieces describe.</summary>
    public LevelData ToData()
    {
        PlacePiece? Place(PlacePiece.What what) => All<PlacePiece>().FirstOrDefault(p => p.Is == what);
        PlacePiece? entrance = Place(PlacePiece.What.Entrance), exit = Place(PlacePiece.What.Exit), errand = Place(PlacePiece.What.Errand);
        if (entrance is null || exit is null) throw new InvalidOperationException($"{Name}: a level needs an entrance and an exit.");
        return new LevelData
        {
            Name = Title,
            Land = new LevelLand
            {
                Seed = (ulong)Seed, Size = Size, BaseHeight = BaseHeight, Roughness = Roughness, Wood = Wood,
                Forms = [.. All<LandFormPiece>().Select(p => p.ToData())],
                Stands = [.. All<TreeStandPiece>().Select(p => p.ToData())],
                Rocks = [.. All<RockPiece>().Select(p => p.ToData())],
                Logs = [.. All<LogPiece>().Select(p => p.ToData())],
                Walls = [.. All<RuinWallPiece>().Select(p => p.ToData())],
                Steps = [.. All<RuinStepsPiece>().Select(p => p.ToData())],
            },
            Zones = [.. All<ZonePiece>().Select(p => p.ToData())],
            Springs = [.. All<SpringPiece>().Select(p => p.ToData())],
            Sinks = [.. All<SinkPiece>().Select(p => p.ToData())],
            Winds = [.. All<WindPiece>().Select(p => p.ToData())],
            Determined = [.. All<DeterminedPiece>().Select(p => p.ToData())],
            Refuges = [.. All<RefugePiece>().Select(p => p.ToData())],
            Entrance = entrance.At,
            Exit = exit.At,
            ExitRadius = exit.Radius,
            Errand = errand?.At,
            Settle = Settle,
            Pace = Pace,
            Tongues = Tongues,
            Stalkers = [.. All<StalkerPiece>().Select(p => p.ToData())],
        };
    }

    /// <summary>What is not in the data: words, light and marks, from the scene it takes the place of.</summary>
    public void LooksLike(LevelScene before)
    {
        ArgumentNullException.ThrowIfNull(before);
        (Objective, SomebodyWaits) = (before.Objective, before.SomebodyWaits);
        (SunHeight, SunFrom, SunColor, SunEnergy, Sky, Horizon) = (before.SunHeight, before.SunFrom, before.SunColor, before.SunEnergy, before.Sky, before.Horizon);
        Dictionary<string, DeterminedPiece.Mark> marks = before.Marks();
        foreach (DeterminedPiece piece in All<DeterminedPiece>())
        {
            if (marks.TryGetValue(piece.Name, out DeterminedPiece.Mark mark)) piece.Shows = mark;
        }
    }

    /// <summary>What stands at each determined place, by its name.</summary>
    public Dictionary<string, DeterminedPiece.Mark> Marks() => All<DeterminedPiece>().ToDictionary(p => (string)p.Name, p => p.Shows);

    /// <summary>The pieces of a kind, in the order of the tree.</summary>
    private IEnumerable<T> All<T>() where T : LevelPiece => FindChildren("*", nameof(Node3D), true, false).OfType<T>();

    /// <summary>A scene for data written elsewhere (to bring a level drawn in the workshop into the editor).</summary>
    public static LevelScene FromData(LevelData level)
    {
        ArgumentNullException.ThrowIfNull(level);
        LevelLand land = level.Land;
        var root = new LevelScene
        {
            Name = level.Name.Replace(" ", ""), Title = level.Name, Seed = (int)land.Seed, Size = land.Size, BaseHeight = land.BaseHeight,
            Roughness = land.Roughness, Wood = land.Wood, Settle = level.Settle, Pace = level.Pace, Tongues = level.Tongues,
        };
        void Group(string name, IEnumerable<(string Name, NVector2 At, LevelPiece Piece)> pieces)
        {
            var group = new Node3D { Name = name };
            foreach ((string called, NVector2 at, LevelPiece piece) in pieces)
            {
                piece.Name = called;
                piece.Position = new Vector3(at.X, land.BaseHeight, at.Y);
                group.AddChild(piece);
            }
            if (group.GetChildCount() == 0)
            {
                group.Free();
                return;
            }
            root.AddChild(group);
            group.Owner = root;
            foreach (Node piece in group.GetChildren()) piece.Owner = root;
        }
        var places = new List<(string, NVector2, LevelPiece)>
        {
            ("Entrance", level.Entrance, new PlacePiece { Is = PlacePiece.What.Entrance, Radius = 3f }),
            ("Exit", level.Exit, new PlacePiece { Is = PlacePiece.What.Exit, Radius = level.ExitRadius }),
        };
        if (level.Errand is { } errand) places.Add(("Errand", errand, new PlacePiece { Is = PlacePiece.What.Errand, Radius = 2f }));
        Group("Places", places);
        Group("Refuges", level.Refuges.Select(d => (d.Name, d.At, (LevelPiece)RefugePiece.From(d))));
        Group("Land", land.Forms.Select(d => (d.Name, d.From, (LevelPiece)LandFormPiece.From(d))));
        Group("Trees", land.Stands.Select(d => (d.Name, d.From, (LevelPiece)TreeStandPiece.From(d))));
        Group("Rocks", land.Rocks.Select(d => (d.Name, d.At, (LevelPiece)RockPiece.From(d))));
        Group("Logs", land.Logs.Select(d => (d.Name, d.From, (LevelPiece)LogPiece.From(d))));
        Group("Ruins", land.Walls.Select(d => (d.Name, d.From, (LevelPiece)RuinWallPiece.From(d)))
            .Concat(land.Steps.Select(d => (d.Name, d.Foot, (LevelPiece)RuinStepsPiece.From(d)))));
        Group("Zones", level.Zones.Select(d => (d.Name, d.Center, (LevelPiece)ZonePiece.From(d))));
        Group("Springs", level.Springs.Select(d => (d.Name, d.Center, (LevelPiece)SpringPiece.From(d))));
        Group("Sinks", level.Sinks.Select(d => (d.Name, d.Center, (LevelPiece)SinkPiece.From(d))));
        Group("Winds", level.Winds.Select(d => (d.Name, d.Center, (LevelPiece)WindPiece.From(d))));
        Group("Determination", level.Determined.Select(d => (d.Name, d.From, (LevelPiece)DeterminedPiece.From(d))));
        Group("Stalkers", level.Stalkers.Select(d => (d.Name, d.At, (LevelPiece)StalkerPiece.From(d))));
        return root;
    }

    public override void _Ready()
    {
        if (Engine.IsEditorHint() && ShowLand) Preview();
    }

    private void Preview()
    {
        _preview?.QueueFree();
        _preview = null;
        if (!ShowLand) return;
        try
        {
            _preview = WorldBuilder.Nodes(ToData().World);
            AddChild(_preview, false, InternalMode.Back);
        }
        catch (InvalidOperationException wrong)
        {
            GD.PushWarning(wrong.Message);
        }
    }
}
