using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>Shapes the land: hollow, bed, ridge or knoll. Later ones in the tree are painted over earlier ones.</summary>
[Tool, GlobalClass]
public partial class LandFormPiece : LevelPiece
{
    /// <summary>To the other end of a band (x, z); zero for a disc.</summary>
    [Export] public Vector2 Reach;
    [Export] public float HalfWidth = 4f;
    /// <summary>Width of the slope around it: narrower than its height is a cliff.</summary>
    [Export] public float Slope = 4f;
    /// <summary>Over the level's base height; under 0 it is a hollow.</summary>
    [Export] public float Height = 2f;

    protected override Color Tint => new(0.75f, 0.6f, 0.35f);
    protected override void Sketch() { Band(HalfWidth, Reach); Band(HalfWidth + Slope, Reach); }

    public LandForm ToData() => new(Name, At, HalfWidth, Slope, Height, End(Reach));
    public static LandFormPiece From(LandForm d) => new() { HalfWidth = d.HalfWidth, Slope = d.Slope, Height = d.Height, Reach = LevelScene.Reach(d.From, d.To) };
}
