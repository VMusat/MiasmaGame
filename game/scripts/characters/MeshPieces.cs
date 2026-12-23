using System.Collections.Generic;
using Godot;

namespace MiasmaGame.Characters;

/// <summary>
/// Builds a provisional body by code: rigid low poly pieces in one mesh, each tied to one bone. The vertex colour is
/// each piece's own; UV and UV2.x keep the standing position, for the marks shader.
/// </summary>
public sealed class MeshPieces
{
    private readonly List<Vector3> _points = [], _normals = [];
    private readonly List<Color> _colors = [];
    private readonly List<Vector2> _uv = [], _uv2 = [];
    private readonly List<int> _bones = [];
    private readonly List<float> _weights = [];
    private int _bone;
    private Vector3 _at;

    /// <summary>What comes next hangs from this bone, whose joint is there in the standing body.</summary>
    public void On(int bone, Vector3 joint) => (_bone, _at) = (bone, joint);

    public ArrayMesh ToMesh()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = _uv2.ToArray();
        arrays[(int)Mesh.ArrayType.Bones] = _bones.ToArray();
        arrays[(int)Mesh.ArrayType.Weights] = _weights.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>A prism of eight sides between two points; its ends are ovals of the given half sizes.</summary>
    public void Tube(Vector3 top, Vector3 bottom, Vector2 topSize, Vector2 bottomSize, Color color)
    {
        const int sides = 8;
        Vector3 axis = (top - bottom).Normalized();
        Vector3 right = Mathf.Abs(axis.Y) > 0.6f ? Vector3.Right : Vector3.Up;
        right = (right - axis * right.Dot(axis)).Normalized();
        Vector3 back = right.Cross(axis);
        Vector3 Ring(Vector3 centre, Vector2 size, int i)
        {
            float a = (i + 0.5f) / sides * Mathf.Tau;
            return centre + right * (Mathf.Cos(a) * size.X) + back * (Mathf.Sin(a) * size.Y);
        }
        Vector3 middle = (top + bottom) * 0.5f;
        for (int i = 0; i < sides; i++)
        {
            Vector3 a = Ring(top, topSize, i), b = Ring(top, topSize, i + 1), c = Ring(bottom, bottomSize, i + 1), d = Ring(bottom, bottomSize, i);
            Face(middle, color, a, b, c);
            Face(middle, color, a, c, d);
            Face(middle, color, top, b, a);
            Face(middle, color, bottom, d, c);
        }
    }

    public void Ball(Vector3 centre, float radius, Color color)
    {
        const int around = 8, up = 5;
        Vector3 Point(int i, int j)
        {
            float a = i * Mathf.Tau / around, b = Mathf.Pi * (j / (float)up - 0.5f);
            return centre + new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b)) * radius;
        }
        for (int i = 0; i < around; i++)
        {
            for (int j = 0; j < up; j++)
            {
                if (j < up - 1) Face(centre, color, Point(i, j), Point(i, j + 1), Point(i + 1, j + 1));
                if (j > 0) Face(centre, color, Point(i, j), Point(i + 1, j + 1), Point(i + 1, j));
            }
        }
    }

    public void Box(Vector3 centre, Vector3 size, Color color)
    {
        Vector3 h = size * 0.5f;
        for (int axis = 0; axis < 3; axis++)
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3 n = Vector3.Zero, u = Vector3.Zero, v = Vector3.Zero;
                n[axis] = sign * h[axis];
                u[(axis + 1) % 3] = h[(axis + 1) % 3];
                v[(axis + 2) % 3] = h[(axis + 2) % 3];
                Face(centre, color, centre + n - u - v, centre + n + u - v, centre + n + u + v);
                Face(centre, color, centre + n - u - v, centre + n + u + v, centre + n - u + v);
            }
        }
    }

    /// <summary>A flat triangle turned away from the piece's middle, whatever order its corners come in.</summary>
    private void Face(Vector3 middle, Color color, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 normal = (c - a).Cross(b - a); // Godot: clockwise is the front
        if (normal.LengthSquared() < 1e-14f) return;
        normal = normal.Normalized();
        if (normal.Dot((a + b + c) / 3f - middle) < 0f)
        {
            normal = -normal;
            (b, c) = (c, b);
        }
        Corner(a, normal, color);
        Corner(b, normal, color);
        Corner(c, normal, color);
    }

    private void Corner(Vector3 local, Vector3 normal, Color color)
    {
        Vector3 p = _at + local;
        _points.Add(p);
        _normals.Add(normal);
        _colors.Add(color);
        _uv.Add(new Vector2(p.X, p.Y));
        _uv2.Add(new Vector2(p.Z, 0f));
        _bones.AddRange([_bone, 0, 0, 0]);
        _weights.AddRange([1f, 0f, 0f, 0f]);
    }
}
