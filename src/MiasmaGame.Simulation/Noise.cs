namespace MiasmaGame.Simulation;

/// <summary>
/// Smooth deterministic value noise in −1..1 from integer hashing (no randomness, no state): the same inputs always
/// give the same value, on any run.
/// </summary>
public static class Noise
{
    /// <summary>2D value noise at (x, y) for a seed, smoothly interpolated between integer lattice points.</summary>
    public static float Value(float x, float y, int seed)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = Smooth(x - x0), fy = Smooth(y - y0);
        float a = Lattice(x0, y0, 0, seed), b = Lattice(x0 + 1, y0, 0, seed);
        float c = Lattice(x0, y0 + 1, 0, seed), d = Lattice(x0 + 1, y0 + 1, 0, seed);
        return Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
    }

    /// <summary>3D value noise at (x, y, z) for a seed.</summary>
    public static float Value(float x, float y, float z, int seed)
    {
        int z0 = (int)MathF.Floor(z);
        float fz = Smooth(z - z0);
        return Lerp(Plane(x, y, z0, seed), Plane(x, y, z0 + 1, seed), fz);
    }

    private static float Plane(float x, float y, int z, int seed)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = Smooth(x - x0), fy = Smooth(y - y0);
        float a = Lattice(x0, y0, z, seed), b = Lattice(x0 + 1, y0, z, seed);
        float c = Lattice(x0, y0 + 1, z, seed), d = Lattice(x0 + 1, y0 + 1, z, seed);
        return Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
    }

    private static float Lattice(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B1u;
            h ^= (uint)x * 0x85EBCA77u;
            h = (h << 13) | (h >> 19);
            h ^= (uint)y * 0xC2B2AE3Du;
            h = (h << 11) | (h >> 21);
            h ^= (uint)z * 0x27D4EB2Fu;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / (float)0x7FFFFF - 1f;
        }
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
