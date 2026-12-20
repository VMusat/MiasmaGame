namespace MiasmaGame.World;

/// <summary>
/// Terrain heights on a square grid of vertices. Vertex (ix, iz) is at world position (ix * CellSize, height, iz * CellSize),
/// so the terrain covers X and Z from 0 to <see cref="Size"/>. Heights are stored row by row: index = iz * Resolution + ix
/// (the same order Godot's HeightMapShape3D expects).
/// </summary>
public sealed class Heightfield
{
    public Heightfield(int resolution, float cellSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(resolution, 2);
        Resolution = resolution;
        CellSize = cellSize;
        Heights = new float[resolution * resolution];
    }

    /// <summary>Vertices per side (cells per side + 1).</summary>
    public int Resolution { get; }

    /// <summary>Distance between vertices, in metres.</summary>
    public float CellSize { get; }

    /// <summary>Side length in metres.</summary>
    public float Size => (Resolution - 1) * CellSize;

    /// <summary>Heights in metres, row by row (Z), then X.</summary>
    public float[] Heights { get; }

    public float this[int ix, int iz]
    {
        get => Heights[iz * Resolution + ix];
        set => Heights[iz * Resolution + ix] = value;
    }

    /// <summary>World X or Z of a vertex index.</summary>
    public float Coordinate(int index) => index * CellSize;

    /// <summary>Height at a world position, bilinearly interpolated and clamped to the terrain edges.</summary>
    public float SampleHeight(float x, float z)
    {
        float fx = Math.Clamp(x / CellSize, 0f, Resolution - 1.0001f);
        float fz = Math.Clamp(z / CellSize, 0f, Resolution - 1.0001f);
        int ix = (int)fx, iz = (int)fz;
        float tx = fx - ix, tz = fz - iz;
        float h00 = this[ix, iz], h10 = this[ix + 1, iz], h01 = this[ix, iz + 1], h11 = this[ix + 1, iz + 1];
        return (h00 * (1 - tx) + h10 * tx) * (1 - tz) + (h01 * (1 - tx) + h11 * tx) * tz;
    }

    /// <summary>Steepest slope of the cell whose lower corner is vertex (ix, iz), in degrees.</summary>
    public float CellSlopeDegrees(int ix, int iz)
    {
        float h00 = this[ix, iz], h10 = this[ix + 1, iz], h01 = this[ix, iz + 1], h11 = this[ix + 1, iz + 1];
        float gx = Math.Max(Math.Abs(h10 - h00), Math.Abs(h11 - h01)) / CellSize;
        float gz = Math.Max(Math.Abs(h01 - h00), Math.Abs(h11 - h10)) / CellSize;
        return MathF.Atan(MathF.Sqrt(gx * gx + gz * gz)) * (180f / MathF.PI);
    }
}
