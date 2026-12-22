using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>A place with its own density of trees.</summary>
[Tool, GlobalClass]
public partial class TreeStandPiece : LevelPiece
{
    [Export] public Vector2 Reach;
    [Export] public float HalfWidth = 5f;
    [Export] public float Fade = 2f;
    /// <summary>0 = none, 1 = the densest forest.</summary>
    [Export(PropertyHint.Range, "0,1")] public float Density;

    protected override Color Tint => new(0.3f, 0.7f, 0.3f);
    protected override void Sketch() => Band(HalfWidth, Reach);

    public TreeStand ToData() => new(Name, At, HalfWidth, Fade, Density, End(Reach));
    public static TreeStandPiece From(TreeStand d) => new() { HalfWidth = d.HalfWidth, Fade = d.Fade, Density = d.Density, Reach = LevelScene.Reach(d.From, d.To) };
}
