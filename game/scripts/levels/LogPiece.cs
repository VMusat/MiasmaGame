using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>A fallen trunk, from its place to its reach.</summary>
[Tool, GlobalClass]
public partial class LogPiece : LevelPiece
{
    [Export] public Vector2 Reach = new(10f, 0f);
    [Export] public float Radius = 0.45f;
    /// <summary>Metres over the ground at its ends. Too high to climb onto without a stone at each end.</summary>
    [Export] public float Lift;

    protected override Color Tint => new(0.7f, 0.45f, 0.25f);
    protected override void Sketch() => Band(Radius, Reach);

    public FallenLog ToData() => new(Name, At, End(Reach) ?? At, Radius, Lift);
    public static LogPiece From(FallenLog d) => new() { Reach = LevelScene.Reach(d.From, d.To), Radius = d.Radius, Lift = d.Lift };
}
