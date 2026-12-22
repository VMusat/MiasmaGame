using System;
using System.Collections.Generic;
using Godot;
using MiasmaGame.Simulation.Bodies;

namespace MiasmaGame.Characters;

/// <summary>Things carried that tell people apart from afar.</summary>
[Flags]
public enum BodyExtras
{
    None = 0,
    Pack = 1,
    Satchel = 2,
    Quiver = 4,
    Hat = 8,
    Hood = 16,
}

/// <summary>
/// Builds the provisional body (Milestone 6, block B): rigid low poly pieces joined by small spheres, in one mesh, each
/// piece tied to one bone. One mesh keeps the outlines, frost and scars working as they did with the capsule. The
/// vertex colour is each piece's own; the clothes take the character's; UV and UV2.x keep the standing position for the
/// marks shader, so scars stay in place on a moving arm.
/// </summary>
public sealed class BodyMesh
{
    // Alpha 1: dyed with the character's colour (body.gdshader).
    private static readonly Color Cloth = Colors.White, Joint = new(0.36f, 0.34f, 0.33f, 0f), Dark = new(0.16f, 0.15f, 0.16f, 0f),
        Skin = new(0.8f, 0.62f, 0.5f, 0f), Leather = new(0.44f, 0.35f, 0.28f, 0f);

    private readonly List<Vector3> _points = [], _normals = [];
    private readonly List<Color> _colors = [];
    private readonly List<Vector2> _uv = [], _uv2 = [];
    private readonly List<int> _bones = [];
    private readonly List<float> _weights = [];
    private readonly BodyShape _shape;
    private Bone _bone;
    private Vector3 _at;

    private BodyMesh(BodyShape shape) => _shape = shape;

    public static ArrayMesh Build(BodyShape shape, BodyExtras extras)
    {
        var b = new BodyMesh(shape);
        b.Pieces(extras);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = b._points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = b._normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = b._colors.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = b._uv.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = b._uv2.ToArray();
        arrays[(int)Mesh.ArrayType.Bones] = b._bones.ToArray();
        arrays[(int)Mesh.ArrayType.Weights] = b._weights.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private void Pieces(BodyExtras extras)
    {
        BodyShape s = _shape;
        float k = s.Height / 1.8f, w = k * s.Build;

        On(Bone.Pelvis);
        Tube(new(0f, 0.1f * k, 0f), new(0f, -0.07f * k, 0f), new(0.13f * w, 0.1f * w), new(0.155f * w, 0.115f * w), Leather);

        On(Bone.Chest);
        Ball(Vector3.Zero, 0.1f * w, Joint);
        Tube(new(0f, 0.27f * k, 0f), new(0f, 0.01f, 0f), new(0.19f * w, 0.125f * w), new(0.135f * w, 0.1f * w), Cloth);
        Tube(new(0f, 0.46f * k, 0f), new(0f, 0.27f * k, 0f), new(0.12f * w, 0.085f * w), new(0.19f * w, 0.125f * w), Cloth);
        Tube(new(0f, 0.52f * k, 0f), new(0f, 0.44f * k, 0f), new(0.05f * k, 0.05f * k), new(0.055f * k, 0.055f * k), Joint);

        On(Bone.Head);
        Tube(new(0f, 0.25f * k, 0.01f), new(0f, 0.12f * k, -0.005f), new(0.075f * k, 0.085f * k), new(0.095f * k, 0.115f * k), Skin);
        Tube(new(0f, 0.12f * k, -0.005f), new(0f, 0.01f * k, -0.01f), new(0.095f * k, 0.115f * k), new(0.055f * k, 0.075f * k), Skin);
        Box(new(0f, 0.135f * k, -0.105f * k), new(0.13f * k, 0.035f * k, 0.03f * k), Dark); // eyes
        Box(new(0f, 0.095f * k, -0.12f * k), new(0.03f * k, 0.045f * k, 0.035f * k), Skin); // nose

        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? -1f : 1f;
            On(Bone.UpperArmL + 3 * side);
            Ball(Vector3.Zero, 0.068f * w, Joint);
            Tube(new(0f, -0.02f, 0f), new(0f, -s.UpperArm + 0.02f, 0f), Vector2.One * 0.06f * w, Vector2.One * 0.044f * w, Cloth);
            On(Bone.ForearmL + 3 * side);
            Ball(Vector3.Zero, 0.046f * w, Joint);
            Tube(new(0f, -0.02f, 0f), new(0f, -s.Forearm + 0.015f, 0f), Vector2.One * 0.046f * w, Vector2.One * 0.034f * w, Cloth);
            On(Bone.HandL + 3 * side);
            Ball(Vector3.Zero, 0.034f * w, Joint);
            Box(new(0f, -0.055f * k, 0f), new(0.035f * k, 0.095f * k, 0.075f * k), Skin);
            Box(new(-x * 0.012f * k, -0.045f * k, -0.045f * k), new(0.025f * k, 0.055f * k, 0.028f * k), Skin); // thumb

            On(Bone.ThighL + 3 * side);
            Ball(Vector3.Zero, 0.085f * w, Joint);
            Tube(new(0f, -0.02f, 0f), new(0f, -s.Thigh + 0.02f, 0f), Vector2.One * 0.086f * w, Vector2.One * 0.056f * w, Leather);
            On(Bone.ShinL + 3 * side);
            Ball(Vector3.Zero, 0.059f * w, Joint);
            Tube(new(0f, -0.02f, 0f), new(0f, -s.Shin * 0.45f, 0.008f), Vector2.One * 0.056f * w, Vector2.One * 0.06f * w, Leather);
            Tube(new(0f, -s.Shin * 0.45f, 0.008f), new(0f, -s.Shin + 0.015f, 0f), Vector2.One * 0.06f * w, Vector2.One * 0.04f * w, Leather);
            On(Bone.FootL + 3 * side);
            Ball(Vector3.Zero, 0.043f * w, Joint);
            Box(new(0f, -0.5f * s.AnkleHeight, 0.5f * (s.Heel - 0.05f * k)), new(0.085f * w, s.AnkleHeight, s.Heel + 0.05f * k), Dark);
            Box(new(0f, -0.68f * s.AnkleHeight, -0.5f * (s.Toe + 0.09f * k)), new(0.095f * w, 0.64f * s.AnkleHeight, s.Toe - 0.01f * k), Dark);
        }

        On(Bone.Chest);
        if (extras.HasFlag(BodyExtras.Pack))
        {
            Box(new(0f, 0.28f * k, 0.26f * k), new(0.36f * k, 0.5f * k, 0.26f * k), Leather);
            Tube(new(-0.24f * k, 0.57f * k, 0.25f * k), new(0.24f * k, 0.57f * k, 0.25f * k), Vector2.One * 0.075f * k, Vector2.One * 0.075f * k, Joint);
        }
        if (extras.HasFlag(BodyExtras.Quiver)) Tube(new(0.16f * k, 0.56f * k, 0.17f * k), new(-0.08f * k, 0.06f * k, 0.15f * k), Vector2.One * 0.055f * k, Vector2.One * 0.045f * k, Leather);
        if (extras.HasFlag(BodyExtras.Satchel)) Box(new(0.2f * w, -0.06f * k, 0.03f * k), new(0.09f * k, 0.2f * k, 0.24f * k), Leather);
        On(Bone.Head);
        if (extras.HasFlag(BodyExtras.Hat))
        {
            Tube(new(0f, 0.225f * k, 0f), new(0f, 0.195f * k, 0f), Vector2.One * 0.2f * k, Vector2.One * 0.23f * k, Leather);
            Tube(new(0f, 0.33f * k, 0f), new(0f, 0.22f * k, 0f), Vector2.One * 0.07f * k, Vector2.One * 0.12f * k, Leather);
        }
        if (extras.HasFlag(BodyExtras.Hood))
        {
            Tube(new(0f, 0.29f * k, 0.03f * k), new(0f, 0.16f * k, 0.03f * k), new(0.07f * k, 0.08f * k), new(0.118f * k, 0.125f * k), Cloth);
            Tube(new(0f, 0.16f * k, 0.045f * k), new(0f, -0.03f * k, 0.04f * k), new(0.118f * k, 0.11f * k), new(0.13f * k, 0.12f * k), Cloth);
        }
    }

    private void On(Bone bone)
    {
        _bone = bone;
        _at = _shape.Rest(bone).ToGodot();
    }

    /// <summary>A prism of eight sides between two points; its ends are ovals of the given half sizes.</summary>
    private void Tube(Vector3 top, Vector3 bottom, Vector2 topSize, Vector2 bottomSize, Color color)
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

    private void Ball(Vector3 centre, float radius, Color color)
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

    private void Box(Vector3 centre, Vector3 size, Color color)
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
        _bones.AddRange([(int)_bone, 0, 0, 0]);
        _weights.AddRange([1f, 0f, 0f, 0f]);
    }
}

public static class BodyConversions
{
    public static Vector3 ToGodot(this System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    public static System.Numerics.Vector3 ToNumerics(this Vector3 v) => new(v.X, v.Y, v.Z);
}
