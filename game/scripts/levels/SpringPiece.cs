using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>Miasma comes out of the ground here, up to a level. With a period it comes in waves.</summary>
[Tool, GlobalClass]
public partial class SpringPiece : LevelPiece
{
    [Export] public float Radius = 7f;
    /// <summary>Thickness it fills to (m).</summary>
    [Export] public float Level = 3f;
    [Export] public float Rate = 0.2f;
    /// <summary>Seconds of miasma time (about three times slower than the game's); 0 = steady.</summary>
    [Export] public float Period;
    [Export(PropertyHint.Range, "0,1")] public float Phase;
    /// <summary>Share of the period its wave lasts.</summary>
    [Export(PropertyHint.Range, "0.05,0.5")] public float Share = 0.5f;

    protected override Color Tint => new(1f, 0.35f, 0.35f);
    protected override void Sketch() { Circle(Radius); Circle(Radius * 0.3f); }

    public MiasmaSpring ToData() => new(Name, At, Radius, Level, Rate, Period, Phase, Share);
    public static SpringPiece From(MiasmaSpring d) => new() { Radius = d.Radius, Level = d.Level, Rate = d.Rate, Period = d.Period, Phase = d.Phase, Share = d.Share };
}
