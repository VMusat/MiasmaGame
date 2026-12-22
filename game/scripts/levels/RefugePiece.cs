using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>Where a group can wait. In the order of the way everybody can take, except the lookouts.</summary>
[Tool, GlobalClass]
public partial class RefugePiece : LevelPiece
{
    [Export] public float Radius = 2.5f;
    /// <summary>A high place aside, to see the miasma move and choose.</summary>
    [Export] public bool Lookout;

    protected override Color Tint => Lookout ? new(0.5f, 0.95f, 1f) : new(1f, 0.9f, 0.6f);
    protected override void Sketch() => Circle(Radius);

    public Refuge ToData() => new(Name, At, Radius, Lookout);
    public static RefugePiece From(Refuge d) => new() { Radius = d.Radius, Lookout = d.Lookout };
}
