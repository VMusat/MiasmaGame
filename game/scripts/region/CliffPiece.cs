using Godot;
using MiasmaGame.Levels;
using MiasmaGame.World;

namespace MiasmaGame.Regions;

/// <summary>A cliff nobody gets up: closes what is not a way. Painted after everything else and right up to the passes, never inside.</summary>
[Tool, GlobalClass]
public partial class CliffPiece : LevelPiece
{
    /// <summary>To the other end of a band (x, z); zero for a disc.</summary>
    [Export] public Vector2 Reach;
    [Export] public float HalfWidth = 12f;
    [Export] public float Slope = 5f;
    /// <summary>Over the region's base height.</summary>
    [Export] public float Height = 9f;

    protected override Color Tint => new(0.9f, 0.35f, 0.3f);
    protected override void Sketch() { Band(HalfWidth, Reach); Band(HalfWidth + Slope, Reach); }

    public LandForm ToData() => new(Name, At, HalfWidth, Slope, Height, End(Reach));
    public static CliffPiece From(LandForm d) => new() { HalfWidth = d.HalfWidth, Slope = d.Slope, Height = d.Height, Reach = LevelScene.Reach(d.From, d.To) };
}
