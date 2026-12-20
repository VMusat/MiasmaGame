using System.Numerics;

namespace MiasmaGame.World;

/// <summary>A standing tree trunk (a vertical column for now).</summary>
/// <param name="Base">Centre of the trunk's bottom, slightly below the ground.</param>
public readonly record struct TreeTrunk(Vector3 Base, float Radius, float Height);

/// <summary>Kind of obstacle, so the game knows how to build it and tests know what to expect.</summary>
public enum ObstacleKind
{
    /// <summary>A rock block (box). <see cref="Obstacle.Size"/> is its full size; it may be tilted.</summary>
    Rock,
    /// <summary>A wedge ramp rising along its local -Z. <see cref="Obstacle.Size"/> = width, height, length.</summary>
    Ramp,
    /// <summary>A fallen or leaning log: a cylinder from <see cref="Obstacle.Start"/> to <see cref="Obstacle.End"/>.</summary>
    Log,
}

/// <summary>
/// A solid obstacle for mobility: rocks, ramps and logs. All positions are in world metres.
/// </summary>
/// <param name="Name">Stable name, used by tests to find a specific obstacle.</param>
/// <param name="Center">Centre of the shape (rock and ramp: centre of the bounding box).</param>
/// <param name="Size">Rock: full size. Ramp: width (X), height (Y), length (Z).</param>
/// <param name="YawDegrees">Rotation around the vertical axis.</param>
/// <param name="PitchDegrees">Rock tilt around its local X axis (a sloped top).</param>
/// <param name="Start">Log: centre of one end.</param>
/// <param name="End">Log: centre of the other end.</param>
/// <param name="Radius">Log radius.</param>
/// <param name="GroundHeight">Height of the ground the obstacle stands on (for "height above ground").</param>
public readonly record struct Obstacle(
    string Name,
    ObstacleKind Kind,
    Vector3 Center,
    Vector3 Size,
    float YawDegrees,
    float PitchDegrees,
    Vector3 Start,
    Vector3 End,
    float Radius,
    float GroundHeight)
{
    /// <summary>
    /// A rock block standing on the ground. A tilted rock (<paramref name="pitch"/>) is seated so that its higher
    /// bottom edge touches the ground and the other is buried: a rotated box would otherwise lift one edge and
    /// leave an overhang underneath.
    /// </summary>
    public static Obstacle Rock(string name, Vector3 groundCenter, Vector3 size, float yaw = 0f, float pitch = 0f)
    {
        float centerAboveGround = -HighestBottomCorner(size, pitch);
        return new(name, ObstacleKind.Rock, groundCenter + new Vector3(0f, centerAboveGround, 0f), size, yaw, pitch,
            default, default, 0f, groundCenter.Y);
    }

    /// <summary>Height, relative to the centre, of the highest bottom corner after tilting around local X
    /// (Godot's convention: y' = y cos a − z sin a).</summary>
    private static float HighestBottomCorner(Vector3 size, float pitchDegrees)
    {
        float a = pitchDegrees * (MathF.PI / 180f);
        float y = -size.Y * 0.5f, z = size.Z * 0.5f;
        return MathF.Max(y * MathF.Cos(a) - z * MathF.Sin(a), y * MathF.Cos(a) + z * MathF.Sin(a));
    }

    /// <summary>Height, relative to the centre, of the highest top corner after tilting.</summary>
    private static float HighestTopCorner(Vector3 size, float pitchDegrees)
    {
        float a = pitchDegrees * (MathF.PI / 180f);
        float y = size.Y * 0.5f, z = size.Z * 0.5f;
        return MathF.Max(y * MathF.Cos(a) - z * MathF.Sin(a), y * MathF.Cos(a) + z * MathF.Sin(a));
    }

    public static Obstacle Ramp(string name, Vector3 groundCenter, float width, float height, float length, float yaw = 0f) =>
        new(name, ObstacleKind.Ramp, groundCenter + new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, length),
            yaw, 0f, default, default, 0f, groundCenter.Y);

    public static Obstacle Log(string name, Vector3 start, Vector3 end, float radius, float groundHeight) =>
        new(name, ObstacleKind.Log, (start + end) * 0.5f, default, 0f, 0f, start, end, radius, groundHeight);

    /// <summary>Highest point above the ground it stands on.</summary>
    public float HeightAboveGround => Kind switch
    {
        ObstacleKind.Log => MathF.Max(Start.Y, End.Y) + Radius - GroundHeight,
        ObstacleKind.Rock => Center.Y + HighestTopCorner(Size, PitchDegrees) - GroundHeight,
        _ => Size.Y,
    };

    /// <summary>Ramp angle in degrees.</summary>
    public float RampDegrees => Kind == ObstacleKind.Ramp ? MathF.Atan2(Size.Y, Size.Z) * (180f / MathF.PI) : 0f;

    /// <summary>
    /// Horizontal distance from a point (X, Z) to the obstacle's footprint seen from above; 0 inside it.
    /// Tilt is ignored (it only makes the footprint slightly smaller).
    /// </summary>
    public float DistanceToFootprint(Vector2 point)
    {
        if (Kind == ObstacleKind.Log)
        {
            Vector2 a = new(Start.X, Start.Z), b = new(End.X, End.Z);
            Vector2 ab = b - a;
            float t = ab.LengthSquared() > 1e-9f ? Math.Clamp(Vector2.Dot(point - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
            return MathF.Max(0f, Vector2.Distance(point, a + ab * t) - Radius);
        }

        // Rock or ramp: rotated rectangle.
        float yaw = YawDegrees * (MathF.PI / 180f);
        Vector2 d = point - new Vector2(Center.X, Center.Z);
        float cos = MathF.Cos(yaw), sin = MathF.Sin(yaw);
        // Godot's yaw rotates +X towards -Z; undo it to get local coordinates.
        float localX = d.X * cos - d.Y * sin;
        float localZ = d.X * sin + d.Y * cos;
        float dx = MathF.Max(0f, MathF.Abs(localX) - Size.X * 0.5f);
        float dz = MathF.Max(0f, MathF.Abs(localZ) - Size.Z * 0.5f);
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
