using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Levels;

/// <summary>A block of rock, seated on the ground. Climbed if it is no taller than 1.9 m.</summary>
[Tool, GlobalClass]
public partial class RockPiece : LevelPiece
{
    [Export] public Vector3 Size = new(3f, 2f, 3f);
    /// <summary>Degrees around the vertical.</summary>
    [Export] public float Yaw;

    protected override Color Tint => new(0.8f, 0.8f, 0.85f);
    protected override void Sketch()
    {
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(Yaw));
        Vector3 C(int k) => basis * new Vector3(Size.X * (k is 1 or 2 ? 0.5f : -0.5f), 0f, Size.Z * (k is 2 or 3 ? 0.5f : -0.5f));
        for (int k = 0; k < 4; k++)
        {
            Line(C(k), C((k + 1) % 4));
            Line(C(k) + Vector3.Up * Size.Y, C((k + 1) % 4) + Vector3.Up * Size.Y);
            Line(C(k), C(k) + Vector3.Up * Size.Y);
        }
    }

    public RockBlock ToData() => new(Name, At, new System.Numerics.Vector3(Size.X, Size.Y, Size.Z), Yaw);
    public static RockPiece From(RockBlock d) => new() { Size = new Vector3(d.Size.X, d.Size.Y, d.Size.Z), Yaw = d.Yaw };
}
