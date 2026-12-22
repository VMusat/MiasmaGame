using System;
using Godot;

namespace MiasmaGame.Abilities;

/// <summary>
/// The way a Cut would open, laid on the ground while the stroke is drawn, with its real length and width: what is shown
/// is what is done. Red if there is not enough aspect power for it.
/// </summary>
public partial class CutFootprint : MeshInstance3D
{
    private const int Across = 6;
    private const float Step = 0.6f, Over = 0.12f;
    private static readonly Color Can = new(0.78f, 0.9f, 1f), Cannot = new(1f, 0.25f, 0.2f);

    private readonly ArrayMesh _mesh = new();
    private ShaderMaterial _material = null!;

    public override void _Ready()
    {
        Name = "CutFootprint";
        TopLevel = true;
        CastShadow = ShadowCastingSetting.Off;
        Mesh = _mesh;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/cut_footprint.gdshader"), RenderPriority = 5 };
        MaterialOverride = _material;
        CustomAabb = new Aabb(new Vector3(-500f, -500f, -500f), new Vector3(1000f, 1000f, 1000f));
        Visible = false;
    }

    public void Show(Vector2 from, Vector2 to, float halfWidth, bool affordable, Func<Vector2, float> ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        float length = from.DistanceTo(to);
        if (length < 0.5f)
        {
            Visible = false;
            return;
        }
        Vector2 way = (to - from) / length, side = way.Orthogonal();
        int rows = Mathf.CeilToInt(length / Step);
        var points = new Vector3[(rows + 1) * (Across + 1)];
        var uv = new Vector2[points.Length];
        var uv2 = new Vector2[points.Length];
        for (int r = 0; r <= rows; r++)
        {
            for (int c = 0; c <= Across; c++)
            {
                float along = length * r / rows, share = (float)c / Across;
                Vector2 p = from + way * along + side * ((share - 0.5f) * 2f * halfWidth);
                int i = r * (Across + 1) + c;
                points[i] = new Vector3(p.X, ground(p) + Over, p.Y);
                uv[i] = new Vector2(along, share);
                uv2[i] = new Vector2(length, 0f);
            }
        }
        var indices = new int[rows * Across * 6];
        int n = 0;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < Across; c++)
            {
                int a = r * (Across + 1) + c, b = a + Across + 1;
                foreach (int i in (ReadOnlySpan<int>)[a, a + 1, b, a + 1, b + 1, b]) indices[n++] = i;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        _mesh.ClearSurfaces();
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        _material.SetShaderParameter("color", affordable ? Can : Cannot);
        Visible = true;
    }
}
