using Godot;
using MiasmaGame.Levels;
using MiasmaGame.Simulation;

namespace MiasmaGame.Regions;

/// <summary>The camp, the crossroads, a height or an outpost.</summary>
[Tool, GlobalClass]
public partial class RegionPlacePiece : LevelPiece
{
    [Export] public RegionPlaceKind Is;
    [Export] public float Radius = 6f;

    protected override Color Tint => new(1f, 0.8f, 0.35f);
    protected override void Sketch() { Circle(Radius); Line(Vector3.Zero, Vector3.Up * 6f); }

    public RegionPlace ToData() => new(Name, Is, At, Radius);
    public static RegionPlacePiece From(RegionPlace d) => new() { Is = d.Kind, Radius = d.Radius };
}
