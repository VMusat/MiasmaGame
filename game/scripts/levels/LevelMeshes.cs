using System;
using System.Collections.Generic;
using Godot;

namespace MiasmaGame.Levels;

/// <summary>
/// The low-poly shapes of the levels, made by code (provisional art): weathered stone, worn steps, crooked trunks and
/// their branches. What is solid does not change: the collision stays the box, wedge or cylinder of the world's data.
/// </summary>
public static class LevelMeshes
{
    // Flat shaded: every triangle has its own points.
    private sealed class Shape
    {
        private readonly List<Vector3> _points = [], _normals = [];
        private readonly List<Color> _colors = [];

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color, Color? far = null)
        {
            Vector3 normal = (c - a).Cross(b - a).Normalized(); // Godot's front faces go clockwise
            _points.AddRange([a, b, c]);
            _normals.AddRange([normal, normal, normal]);
            _colors.AddRange([color, color, far ?? color]);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            Triangle(a, b, c, color);
            Triangle(a, c, d, color);
        }

        public ArrayMesh Done()
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }
    }

    /// <summary>A block worn by time: its faces are uneven and its corners blunt, never out of its box.</summary>
    /// <param name="courses">Laid stones: a groove every half metre. Otherwise a natural rock.</param>
    public static ArrayMesh Stone(Vector3 size, ulong seed, bool courses)
    {
        var random = new RandomNumberGenerator { Seed = seed };
        var shape = new Shape();
        int nx = Pieces(size.X), ny = courses ? Math.Max(2, Mathf.RoundToInt(size.Y / 0.55f)) : Pieces(size.Y), nz = Pieces(size.Z);
        float wear = Mathf.Min(0.16f, 0.12f * Mathf.Min(size.X, Mathf.Min(size.Y, size.Z)));
        var points = new Dictionary<(int, int, int), Vector3>();
        Vector3 At(int x, int y, int z)
        {
            if (points.TryGetValue((x, y, z), out Vector3 p)) return p;
            var share = new Vector3((float)x / nx - 0.5f, (float)y / ny - 0.5f, (float)z / nz - 0.5f);
            p = share * size;
            int edges = (x == 0 || x == nx ? 1 : 0) + (y == ny ? 1 : 0) + (z == 0 || z == nz ? 1 : 0);
            float inward = wear * (edges >= 2 ? random.RandfRange(0.6f, 1.6f) : random.RandfRange(0f, 0.7f));
            p -= new Vector3(Mathf.Sign(share.X) * (x == 0 || x == nx ? inward : 0f), y == ny ? inward : 0f, Mathf.Sign(share.Z) * (z == 0 || z == nz ? inward : 0f));
            if (y > 0 && y < ny) p.Y += random.RandfRange(-0.05f, 0.05f);
            return points[(x, y, z)] = p;
        }
        Color Shade(int row) => Tone(random, courses && row % 2 == 1 ? 0.88f : 1f);
        for (int y = 0; y < ny; y++)
        {
            for (int x = 0; x < nx; x++)
            {
                shape.Quad(At(x, y, 0), At(x, y + 1, 0), At(x + 1, y + 1, 0), At(x + 1, y, 0), Shade(x + y));
                shape.Quad(At(x + 1, y, nz), At(x + 1, y + 1, nz), At(x, y + 1, nz), At(x, y, nz), Shade(x + y));
            }
            for (int z = 0; z < nz; z++)
            {
                shape.Quad(At(0, y, z + 1), At(0, y + 1, z + 1), At(0, y + 1, z), At(0, y, z), Shade(z + y));
                shape.Quad(At(nx, y, z), At(nx, y + 1, z), At(nx, y + 1, z + 1), At(nx, y, z + 1), Shade(z + y));
            }
        }
        for (int x = 0; x < nx; x++)
        {
            for (int z = 0; z < nz; z++) shape.Quad(At(x, ny, z), At(x, ny, z + 1), At(x + 1, ny, z + 1), At(x + 1, ny, z), Shade(x + z) * new Color(0.88f, 1f, 0.85f)); // moss
        }
        return shape.Done();
    }

    private static int Pieces(float metres) => Math.Clamp(Mathf.RoundToInt(metres / 0.8f), 1, 8);

    private static Color Tone(RandomNumberGenerator random, float level)
    {
        float v = level * random.RandfRange(0.84f, 1f);
        return new Color(v, v, v);
    }

    /// <summary>Steps on a wedge that rises towards -Z, centred on its box. Their edges stay a little over the slope.</summary>
    public static ArrayMesh Steps(Vector3 size, ulong seed)
    {
        var random = new RandomNumberGenerator { Seed = seed };
        var shape = new Shape();
        int count = Math.Max(2, Mathf.RoundToInt(size.Y / 0.22f));
        float w = size.X / 2f, bottom = -size.Y / 2f - 0.5f;
        for (int k = 0; k < count; k++)
        {
            float z0 = size.Z / 2f - size.Z * k / count, z1 = size.Z / 2f - size.Z * (k + 1) / count;
            float before = -size.Y / 2f + size.Y * (k - 0.3f) / count, top = -size.Y / 2f + size.Y * (k + 0.7f) / count + random.RandfRange(-0.02f, 0.01f);
            Color c = Tone(random, 1f);
            shape.Quad(new(-w, top, z0), new(w, top, z0), new(w, top, z1), new(-w, top, z1), c);
            shape.Quad(new(-w, before - 0.1f, z0), new(w, before - 0.1f, z0), new(w, top, z0), new(-w, top, z0), c * new Color(0.75f, 0.75f, 0.75f));
            shape.Quad(new(-w, bottom, z1), new(-w, bottom, z0), new(-w, top, z0), new(-w, top, z1), c);
            shape.Quad(new(w, bottom, z0), new(w, bottom, z1), new(w, top, z1), new(w, top, z0), c);
        }
        shape.Quad(new(w, bottom, -size.Z / 2f), new(-w, bottom, -size.Z / 2f), new(-w, size.Y / 2f, -size.Z / 2f), new(w, size.Y / 2f, -size.Z / 2f), new Color(0.9f, 0.9f, 0.9f));
        return shape.Done();
    }

    /// <summary>
    /// A trunk one unit in radius and height, bent towards +X by so many of its radii at the top. It is straight up to a
    /// person's height, so it is where its collision is.
    /// </summary>
    public static ArrayMesh Trunk(float bend, ulong seed)
    {
        var random = new RandomNumberGenerator { Seed = seed };
        var shape = new Shape();
        const int rings = 9, sides = 7;
        var ring = new Vector3[rings + 1][];
        for (int k = 0; k <= rings; k++)
        {
            float up = (float)k / rings, girth = Mathf.Lerp(1f, 0.22f, up * up) + (k == 0 ? 0.35f : 0f);
            ring[k] = new Vector3[sides];
            float knot = k is 0 or 1 ? 0f : random.RandfRange(-0.5f, 0.5f);
            for (int s = 0; s < sides; s++)
            {
                float a = Mathf.Tau * s / sides + 0.25f * k;
                ring[k][s] = Axis(up, bend) + new Vector3(Mathf.Cos(a) * girth * random.RandfRange(0.88f, 1f), 0f, Mathf.Sin(a) * girth + knot);
            }
        }
        for (int k = 0; k < rings; k++)
        {
            for (int s = 0; s < sides; s++)
            {
                int n = (s + 1) % sides;
                shape.Quad(ring[k][n], ring[k + 1][n], ring[k + 1][s], ring[k][s], Tone(random, 1f));
            }
        }
        return shape.Done();
    }

    // Straight for the first quarter, then leaning more and more.
    private static Vector3 Axis(float up, float bend)
    {
        float s = Mathf.Max(0f, (up - 0.25f) / 0.75f);
        return new Vector3(bend * s * s, up, 0f);
    }

    /// <summary>The bare branches of <see cref="Trunk"/>, blown to the side it leans to. Red: how far out on the branch.</summary>
    /// <param name="slender">Height of the tree over its radius, to give them their length.</param>
    public static ArrayMesh Branches(float bend, float slender, ulong seed)
    {
        var random = new RandomNumberGenerator { Seed = seed };
        var shape = new Shape();
        const int count = 11;
        for (int k = 0; k < count; k++)
        {
            float up = Mathf.Lerp(0.42f, 1f, (k + random.Randf()) / count), angle = 2.4f * k + random.RandfRange(-0.4f, 0.4f);
            float length = random.RandfRange(4.5f, 8f) * (1.25f - 0.6f * up);
            var way = new Vector3(Mathf.Cos(angle) + 0.1f * bend, 0f, Mathf.Sin(angle)).Normalized();
            Vector3 from = Axis(up, bend), elbow = from + way * length * 0.5f + Vector3.Up * length * 0.12f / slender;
            Vector3 tip = elbow + way.Rotated(Vector3.Up, random.RandfRange(-0.6f, 0.6f)) * length * 0.55f + Vector3.Up * length * random.RandfRange(0.15f, 0.5f) / slender;
            Limb(shape, from, elbow, 0.2f, 0.12f, slender, 0f, 0.4f);
            Limb(shape, elbow, tip, 0.12f, 0.02f, slender, 0.4f, 1f);
            Vector3 twig = elbow + way.Rotated(Vector3.Up, random.Randf() < 0.5f ? 0.9f : -0.9f) * length * 0.35f + Vector3.Up * length * 0.2f / slender;
            Limb(shape, elbow, twig, 0.08f, 0.015f, slender, 0.4f, 0.9f);
        }
        return shape.Done();
    }

    private static void Limb(Shape shape, Vector3 from, Vector3 to, float thick, float thin, float slender, float out0, float out1)
    {
        Vector3 along = to - from, side = new Vector3(-along.Z, 0f, along.X).Normalized();
        Vector3[] around = [side, new(0f, 1f / slender, 0f), -side + new Vector3(0f, -0.6f / slender, 0f)];
        Color near = new(out0, 0f, 0f), far = new(out1, 0f, 0f);
        for (int k = 0; k < 3; k++)
        {
            Vector3 a = around[k], b = around[(k + 1) % 3];
            shape.Triangle(from + a * thick, from + b * thick, to + b * thin, near, far);
            shape.Triangle(from + a * thick, to + b * thin, to + a * thin, near, far);
        }
    }

    /// <summary>A crack in the ground, laid on it: jagged arms from a centre.</summary>
    public static ArrayMesh Crack(Func<float, float, float> ground, Vector2 center, float length, ulong seed)
    {
        var random = new RandomNumberGenerator { Seed = seed };
        var shape = new Shape();
        int arms = 7;
        for (int arm = 0; arm < arms; arm++)
        {
            float angle = Mathf.Tau * (arm + random.RandfRange(-0.25f, 0.25f)) / arms;
            Vector2 at = center;
            float width = length * random.RandfRange(0.02f, 0.05f);
            const int bits = 9;
            for (int k = 0; k < bits; k++)
            {
                angle += random.RandfRange(-0.8f, 0.8f);
                Vector2 next = at + Vector2.Right.Rotated(angle) * length * random.RandfRange(0.7f, 1.6f) / bits, side = (next - at).Orthogonal().Normalized();
                float after = width * (k == bits - 1 ? 0f : 0.78f);
                Vector3 On(Vector2 p) => new(p.X, ground(p.X, p.Y) + 0.04f, p.Y);
                shape.Quad(On(at - side * width), On(at + side * width), On(next + side * after), On(next - side * after), new Color(1f - (float)k / bits, 0f, 0f));
                (at, width) = (next, after);
            }
        }
        return shape.Done();
    }
}
