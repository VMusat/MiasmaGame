using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>The way in, the way out, or what has to be reached before leaving.</summary>
[Tool, GlobalClass]
public partial class PlacePiece : LevelPiece
{
    public enum What { Entrance, Exit, Errand }

    [Export] public What Is;
    /// <summary>How near counts as being there (exit only).</summary>
    [Export] public float Radius = 4f;

    protected override Color Tint => Is switch { What.Entrance => new(1f, 0.7f, 0.25f), What.Exit => new(0.45f, 0.9f, 0.45f), _ => new(1f, 0.85f, 0.35f) };
    protected override void Sketch() { Circle(Radius); Line(Vector3.Zero, Vector3.Up * 4f); }
}
