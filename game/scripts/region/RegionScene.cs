using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using MiasmaGame.Levels;
using MiasmaGame.Simulation;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Regions;

/// <summary>
/// A region as it is edited (Milestone 8): the root of game/scenes/regions/*.tscn, with a piece per thing, as in
/// <see cref="LevelScene"/>. The scene is the original; scripts/levels.ps1 -Export writes it to levels/regions/*.json.
/// </summary>
[Tool, GlobalClass]
public partial class RegionScene : Node3D
{
    [Export] public string Title = "";
    [Export] public int Seed = 1;
    /// <summary>Metres per side.</summary>
    [Export] public int Size = 384;
    [Export] public float BaseHeight = 6f;
    [Export] public float Roughness = 0.5f;
    [Export(PropertyHint.Range, "0,1")] public float Wood = 0.6f;

    /// <summary>Editor only: builds the whole region to see it (a second or so). Untick and tick to refresh.</summary>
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

    /// <summary>The folder with the levels' files, next to the game's.</summary>
    public static string DataFolder => Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "levels"));

    public static LevelData Level(string id) => LevelData.FromJson(File.ReadAllText(Path.Combine(DataFolder, id + ".json")));

    public RegionData ToData() => new()
    {
        Name = Title,
        Wood = new LevelLand
        {
            Seed = (ulong)Seed, Size = Size, BaseHeight = BaseHeight, Roughness = Roughness, Wood = Wood,
            Forms = [.. All<LandFormPiece>().Select(p => p.ToData())],
            Stands = [.. All<TreeStandPiece>().Select(p => p.ToData())],
            Rocks = [.. All<RockPiece>().Select(p => p.ToData())],
            Logs = [.. All<LogPiece>().Select(p => p.ToData())],
            Walls = [.. All<RuinWallPiece>().Select(p => p.ToData())],
            Steps = [.. All<RuinStepsPiece>().Select(p => p.ToData())],
        },
        Cliffs = [.. All<CliffPiece>().Select(p => p.ToData())],
        Passes = [.. All<PassPiece>().Select(p => p.ToData())],
        Places = [.. All<RegionPlacePiece>().Select(p => p.ToData())],
    };

    private IEnumerable<T> All<T>() where T : LevelPiece => FindChildren("*", nameof(Node3D), true, false).OfType<T>();

    /// <summary>A scene for data written elsewhere.</summary>
    public static RegionScene FromData(RegionData region)
    {
        ArgumentNullException.ThrowIfNull(region);
        LevelLand wood = region.Wood;
        var root = new RegionScene
        {
            Name = region.Name.Replace(" ", ""), Title = region.Name, Seed = (int)wood.Seed, Size = wood.Size,
            BaseHeight = wood.BaseHeight, Roughness = wood.Roughness, Wood = wood.Wood,
        };
        void Group(string name, IEnumerable<(string Name, NVector2 At, LevelPiece Piece)> pieces)
        {
            var all = pieces.ToList();
            if (all.Count == 0) return;
            var group = new Node3D { Name = name };
            root.AddChild(group);
            group.Owner = root;
            foreach ((string called, NVector2 at, LevelPiece piece) in all)
            {
                piece.Name = called;
                piece.Position = new Vector3(at.X, wood.BaseHeight, at.Y);
                group.AddChild(piece);
                piece.Owner = root;
            }
        }
        Group("Places", region.Places.Select(d => (d.Name, d.At, (LevelPiece)RegionPlacePiece.From(d))));
        Group("Passes", region.Passes.Select(d => (d.Name, d.At, (LevelPiece)PassPiece.From(d))));
        Group("Cliffs", region.Cliffs.Select(d => (d.Name, d.From, (LevelPiece)CliffPiece.From(d))));
        Group("Land", wood.Forms.Select(d => (d.Name, d.From, (LevelPiece)LandFormPiece.From(d))));
        Group("Trees", wood.Stands.Select(d => (d.Name, d.From, (LevelPiece)TreeStandPiece.From(d))));
        Group("Rocks", wood.Rocks.Select(d => (d.Name, d.At, (LevelPiece)RockPiece.From(d))));
        Group("Logs", wood.Logs.Select(d => (d.Name, d.From, (LevelPiece)LogPiece.From(d))));
        Group("Ruins", wood.Walls.Select(d => (d.Name, d.From, (LevelPiece)RuinWallPiece.From(d)))
            .Concat(wood.Steps.Select(d => (d.Name, d.Foot, (LevelPiece)RuinStepsPiece.From(d)))));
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
            _preview = WorldBuilder.Nodes(ToData().Build(Level).World);
            AddChild(_preview, false, InternalMode.Back);
        }
        catch (Exception wrong) when (wrong is InvalidOperationException or IOException)
        {
            GD.PushWarning(wrong.Message);
        }
    }
}
