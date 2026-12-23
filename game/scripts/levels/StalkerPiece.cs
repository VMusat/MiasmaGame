using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Levels;

/// <summary>A two-headed dog is here when the level starts, and does its rounds from here.</summary>
[Tool, GlobalClass]
public partial class StalkerPiece : LevelPiece
{
    /// <summary>Degrees it faces: 0 towards -Z, 90 towards -X.</summary>
    [Export] public float Yaw;

    protected override Color Tint => new(0.9f, 0.1f, 0.5f);
    protected override void Sketch()
    {
        Circle(0.7f);
        float yaw = Mathf.DegToRad(Yaw);
        Arrow(Vector2.Zero, new Vector2(-Mathf.Sin(yaw), -Mathf.Cos(yaw)) * 3f);
    }

    public StalkerStart ToData() => new(Name, At, Yaw);
    public static StalkerPiece From(StalkerStart d) => new() { Yaw = d.Yaw };
}
