using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>Old steps up to a tower, a rock or a wall. Its place is their foot.</summary>
[Tool, GlobalClass]
public partial class RuinStepsPiece : LevelPiece
{
    /// <summary>To their top (x, z).</summary>
    [Export] public Vector2 Reach = new(0f, -6f);
    [Export] public float Height = 3f;
    [Export] public float Width = 2.4f;

    protected override Color Tint => new(0.95f, 0.85f, 0.65f);
    protected override void Sketch()
    {
        Arrow(Vector2.Zero, Reach);
        Line(Vector3.Zero, Flat(Reach) + Vector3.Up * Height);
    }

    public RuinSteps ToData() => new(Name, At, End(Reach) ?? At, Height, Width);
    public static RuinStepsPiece From(RuinSteps d) => new() { Reach = LevelScene.Reach(d.Foot, d.Top), Height = d.Height, Width = d.Width };
}
