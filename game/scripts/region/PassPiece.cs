using Godot;
using MiasmaGame.Levels;
using MiasmaGame.Simulation;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Regions;

/// <summary>A level set in the region, by its north-west corner. It moves in whole metres.</summary>
[Tool, GlobalClass]
public partial class PassPiece : LevelPiece
{
    /// <summary>The level's file: levels/&lt;this&gt;.json.</summary>
    [Export] public string Level = "";
    /// <summary>The name that is shown on getting there.</summary>
    [Export] public string Title = "";
    /// <summary>Only for its outline here: the level says its real size.</summary>
    [Export] public float Outline = 84f;

    protected override Color Tint => new(0.7f, 0.6f, 1f);
    protected override void Sketch()
    {
        Vector2[] corners = [Vector2.Zero, new(Outline, 0f), new(Outline, Outline), new(0f, Outline)];
        for (int k = 0; k < 4; k++) Line(Flat(corners[k]), Flat(corners[(k + 1) % 4]));
    }

    public RegionPass ToData() => new(Title, Level, new NVector2(Mathf.Round(Position.X), Mathf.Round(Position.Z)));
    public static PassPiece From(RegionPass d) => new() { Level = d.Level, Title = d.Name };
}
