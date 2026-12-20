using System.Numerics;

namespace MiasmaGame.World;

/// <summary>
/// Where the hand-placed features of the Milestone 1 test forest are (128 × 128 m). X grows east, Z grows south,
/// heights in metres. Everything not listed here is forest.
/// </summary>
public sealed record WorldLayout
{
    /// <summary>Seed for noise, scattered logs and trees.</summary>
    public ulong Seed { get; init; } = 20261220;

    /// <summary>Cells per side (the terrain is Cells × Cells metres with 1 m cells).</summary>
    public int Cells { get; init; } = 128;

    /// <summary>Height of flat ground (clearing, obstacle course).</summary>
    public float BaseHeight { get; init; } = 4f;

    /// <summary>Amplitude of the gentle noise relief.</summary>
    public float NoiseAmplitude { get; init; } = 0.6f;

    // ---- Clearing: flat, no trees. The player starts here.
    public Vector2 ClearingCenter { get; init; } = new(28f, 96f);
    public float ClearingRadius { get; init; } = 12.5f;

    // ---- Hollow: a bowl where miasma will pool in Milestone 2.
    public Vector2 HollowCenter { get; init; } = new(88f, 80f);
    public float HollowRadius { get; init; } = 16f;
    public float HollowDepth { get; init; } = 3f;

    // ---- Hill: walkable slopes (up to ~35 deg).
    public Vector2 HillCenter { get; init; } = new(60f, 108f);
    public float HillRadius { get; init; } = 16f;
    public float HillHeight { get; init; } = 7f;

    // ---- Escarpment: a plateau to the east behind a face steeper than 45 deg (not walkable).
    public float EscarpmentFaceStartX { get; init; } = 113f;
    public float EscarpmentFaceWidth { get; init; } = 3.5f;
    public float EscarpmentHeight { get; init; } = 5f;
    public float EscarpmentStartZ { get; init; } = 56f;

    // ---- Obstacle course: flat ground with rocks, ramps, logs and drops.
    public Vector2 CourseMin { get; init; } = new(6f, 6f);
    public Vector2 CourseMax { get; init; } = new(106f, 42f);

    /// <summary>Number of fallen logs scattered in the forest.</summary>
    public int ScatteredLogs { get; init; } = 6;

    // ---- Trees.
    public float TreeMinRadius { get; init; } = 0.2f;
    public float TreeMaxRadius { get; init; } = 0.8f;
    public float TreeMinHeight { get; init; } = 6f;
    public float TreeMaxHeight { get; init; } = 20f;
    /// <summary>Smallest free gap between two trunks in the densest forest (the character is 0.7 m wide).</summary>
    public float TreeMinGap { get; init; } = 1.2f;
    /// <summary>Trunk placement attempts (more = denser forest).</summary>
    public int TreeAttempts { get; init; } = 20000;

    public float Size => Cells;

    public bool InCourse(Vector2 p, float margin = 0f) =>
        p.X >= CourseMin.X - margin && p.X <= CourseMax.X + margin && p.Y >= CourseMin.Y - margin && p.Y <= CourseMax.Y + margin;
}
