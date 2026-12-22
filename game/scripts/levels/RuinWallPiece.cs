using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>What is left of a wall: holds the miasma back, breaks the wind and splits the level.</summary>
[Tool, GlobalClass]
public partial class RuinWallPiece : LevelPiece
{
    /// <summary>To its other end (x, z).</summary>
    [Export] public Vector2 Reach = new(8f, 0f);
    [Export] public float Height = 3f;
    /// <summary>0 = as built, 1 = some of it down to the ground.</summary>
    [Export(PropertyHint.Range, "0,1")] public float Decay = 0.4f;
    [Export] public float Thickness = 1.2f;

    protected override Color Tint => new(0.95f, 0.85f, 0.65f);
    protected override void Sketch()
    {
        Vector3 up = Vector3.Up * Height, end = Flat(Reach);
        Line(Vector3.Zero, end);
        Line(up, end + up);
        Line(Vector3.Zero, up);
        Line(end, end + up);
    }

    public RuinWall ToData() => new(Name, At, End(Reach) ?? At, Height, Decay, Thickness);
    public static RuinWallPiece From(RuinWall d) => new() { Reach = LevelScene.Reach(d.From, d.To), Height = d.Height, Decay = d.Decay, Thickness = d.Thickness };
}
