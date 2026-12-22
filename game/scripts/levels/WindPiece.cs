using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>A wind with a cycle of its own.</summary>
[Tool, GlobalClass]
public partial class WindPiece : LevelPiece
{
    [Export] public WindKind Kind = WindKind.Tide;
    [Export] public float Radius = 12f;
    [Export] public float Strength = 5f;
    [Export] public float Period = 14f;
    [Export(PropertyHint.Range, "0,1")] public float Phase;
    /// <summary>Degrees on the map (0 = +X, 90 = +Z) for tides and gusts. A swirl only takes its sign.</summary>
    [Export] public float Direction;
    /// <summary>To the end of a current or a burst (x, z).</summary>
    [Export] public Vector2 Reach;
    /// <summary>Rocks and walls stop it.</summary>
    [Export] public bool Sheltered;

    protected override Color Tint => new(1f, 0.6f, 0.2f);
    protected override void Sketch()
    {
        if (Reach != Vector2.Zero)
        {
            Band(Radius, Reach);
            Arrow(Vector2.Zero, Reach);
            return;
        }
        Circle(Radius);
        Vector2 way = Vector2.Right.Rotated(Mathf.DegToRad(Direction)) * Radius * 0.6f;
        if (Kind is WindKind.Tide or WindKind.Gust) Arrow(-way, way);
        else
        {
            for (int k = 0; k < 6; k++)
            {
                Vector2 out_ = Vector2.Right.Rotated(k * Mathf.Tau / 6f) * Radius;
                if (Kind == WindKind.Swirl) Arrow(out_ * 0.6f, out_.Rotated(Direction < 0f ? -0.8f : 0.8f) * 0.6f);
                else if (Kind == WindKind.Chimney) Arrow(out_ * 0.8f, out_ * 0.4f);
                else Arrow(out_ * 0.4f, out_ * 0.8f);
            }
        }
    }

    public WindNode ToData() =>
        new(Name, At, Radius, Kind, Strength, Period, Phase, System.MathF.Round(Mathf.DegToRad(Direction), 4), End(Reach), Sheltered);
    public static WindPiece From(WindNode d) => new()
    {
        Kind = d.Kind, Radius = d.Radius, Strength = d.Strength, Period = d.Period, Phase = d.Phase,
        Direction = Mathf.RadToDeg(d.Direction), Reach = LevelScene.Reach(d.Center, d.To), Sheltered = d.Sheltered,
    };
}
