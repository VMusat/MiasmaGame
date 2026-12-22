using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>A crack the miasma goes down, or the foot of a chimney it goes up.</summary>
[Tool, GlobalClass]
public partial class SinkPiece : LevelPiece
{
    [Export] public float Radius = 7f;
    /// <summary>Share of what is there it takes each second, at its centre.</summary>
    [Export] public float Rate = 0.5f;
    [Export] public bool Rises;
    [Export] public float Period;
    [Export(PropertyHint.Range, "0,1")] public float Phase;
    /// <summary>Share of the period its wave lasts.</summary>
    [Export(PropertyHint.Range, "0.05,0.5")] public float Share = 0.5f;

    protected override Color Tint => Rises ? new(0.6f, 0.4f, 1f) : new(0.25f, 0.25f, 0.3f);
    protected override void Sketch()
    {
        Circle(Radius);
        for (int k = 0; k < 4; k++) Arrow(Vector2.Right.Rotated(k * Mathf.Pi / 2f) * Radius, Vector2.Right.Rotated(k * Mathf.Pi / 2f) * Radius * 0.4f);
    }

    public MiasmaSink ToData() => new(Name, At, Radius, Rate, Rises, Period, Phase, Share);
    public static SinkPiece From(MiasmaSink d) => new() { Radius = d.Radius, Rate = d.Rate, Rises = d.Rises, Period = d.Period, Phase = d.Phase, Share = d.Share };
}
