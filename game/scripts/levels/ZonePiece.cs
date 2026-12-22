using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>Miasma already there at the start.</summary>
[Tool, GlobalClass]
public partial class ZonePiece : LevelPiece
{
    [Export] public float Radius = 8f;
    [Export] public float Thickness = 2f;
    /// <summary>Growth per second that keeps it alive.</summary>
    [Export] public float Refill;

    protected override Color Tint => new(0.8f, 0.8f, 1f);
    protected override void Sketch() => Circle(Radius);

    public MiasmaZone ToData() => new(Name, At, Radius, Thickness, Refill);
    public static ZonePiece From(MiasmaZone d) => new() { Radius = d.Radius, Thickness = d.Thickness, Refill = d.Refill };
}
