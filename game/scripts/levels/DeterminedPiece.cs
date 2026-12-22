using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>A place that holds against the miasma: an old lantern, a cairn, the way in.</summary>
[Tool, GlobalClass]
public partial class DeterminedPiece : LevelPiece
{
    public enum Mark { None, Cairn, Lantern, StandingStone }

    [Export] public Vector2 Reach;
    [Export] public float Radius = 5f;
    [Export(PropertyHint.Range, "0,1")] public float Value = 0.9f;
    /// <summary>What stands there to show it.</summary>
    [Export] public Mark Shows = Mark.Cairn;

    protected override Color Tint => new(0.35f, 0.65f, 1f);
    protected override void Sketch() => Band(Radius, Reach);

    public DeterminedPlace ToData() => new(Name, At, Radius, Value, End(Reach));
    public static DeterminedPiece From(DeterminedPlace d) => new()
    {
        Radius = d.Radius, Value = d.Value, Reach = LevelScene.Reach(d.From, d.To),
        Shows = ((string)d.Name) switch
        {
            "entrance" or "exit" => Mark.None,
            var n when n.Contains("lantern") => Mark.Lantern,
            var n when n.Contains("stone") => Mark.StandingStone,
            _ => Mark.Cairn,
        },
    };
}
