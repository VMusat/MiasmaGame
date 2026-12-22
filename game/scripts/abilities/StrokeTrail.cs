using System.Collections.Generic;
using Godot;

namespace MiasmaGame.Abilities;

/// <summary>What becomes of a stroke once drawn.</summary>
public enum StrokeFate
{
    /// <summary>Still being drawn.</summary>
    Drawing,
    /// <summary>It cuts: the blow runs along it.</summary>
    Struck,
    /// <summary>A good stroke with no miasma under it: it passes and comes undone in the air.</summary>
    Empty,
    /// <summary>No ability has that shape: it breaks.</summary>
    Broken,
}

/// <summary>
/// The stroke as a ribbon of light on the miasma it touches, seen by whoever draws it: iridescent while drawn, then it
/// strikes, comes undone or breaks (Valentin, 2026-12-22: a stroke with nothing under it and one that is not an ability
/// must look different). Runs on real time, since concentrating slows the game.
/// </summary>
public partial class StrokeTrail : MeshInstance3D
{
    // Half its width, in shares of its distance to the camera: the same on screen wherever it lies.
    private const float HalfWidth = 0.018f;
    private const float Nearest = 2f, Farthest = 30f;
    private const float FadeSeconds = 0.9f;

    private readonly List<(Vector3 Eye, Vector3 Way, float Far)> _points = [];
    private readonly ArrayMesh _mesh = new();
    private ShaderMaterial _material = null!, _through = null!;
    private float _age;

    /// <summary>Its two ends in the world.</summary>
    public (Vector3 From, Vector3 To) Ends { get; private set; }

    /// <summary>What it is doing now.</summary>
    public StrokeFate Fate { get; private set; }

    public override void _Ready()
    {
        Name = "StrokeTrail";
        TopLevel = true;
        CastShadow = ShadowCastingSetting.Off;
        Mesh = _mesh;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/stroke_trail.gdshader"), RenderPriority = 10 };
        // Whoever draws always sees it: what a trunk hides shows through, fainter.
        _through = new ShaderMaterial { Shader = new Shader { Code = _material.Shader.Code.Replace("render_mode ", "render_mode depth_test_disabled, ") }, RenderPriority = 10 };
        _through.SetShaderParameter("strength", 0.4f);
        _material.SetShaderParameter("strength", 0.7f);
        _material.NextPass = _through;
        MaterialOverride = _material;
        CustomAabb = new Aabb(new Vector3(-500f, -500f, -500f), new Vector3(1000f, 1000f, 1000f));
        Visible = false;
    }

    /// <summary>Forgets the last one and starts another.</summary>
    public void Begin()
    {
        _points.Clear();
        _mesh.ClearSurfaces();
        SetFate(StrokeFate.Drawing);
    }

    /// <summary>One more point: seen from where, towards where, and how far what it touched is.</summary>
    public void Add(Vector3 eye, Vector3 touched)
    {
        float far = eye.DistanceTo(touched);
        if (far < 1e-3f) return;
        _points.Add((eye, (touched - eye) / far, Mathf.Clamp(far, Nearest, Farthest)));
        Build();
    }

    /// <summary>The stroke is finished, and this is what became of it.</summary>
    public void Finish(StrokeFate fate)
    {
        if (Fate == StrokeFate.Drawing) SetFate(fate);
    }

    private void SetFate(StrokeFate fate)
    {
        Fate = fate;
        _age = 0f;
        Visible = _points.Count > 1;
        Tell("state", (int)fate);
        Tell("age", 0f);
    }

    private void Tell(StringName name, Variant value)
    {
        _material.SetShaderParameter(name, value);
        _through.SetShaderParameter(name, value);
    }

    public override void _Process(double delta)
    {
        if (!Visible || Fate == StrokeFate.Drawing) return;
        _age += (float)(delta / Mathf.Max(Engine.TimeScale, 0.01));
        Tell("age", _age);
        if (_age > FadeSeconds) Visible = false;
    }

    private void Build()
    {
        int n = _points.Count;
        if (n < 2) return;
        // It lies all at one distance, the middle of what it touched: a trunk or a gap on the way does not fold it.
        var far = new float[n];
        for (int k = 0; k < n; k++) far[k] = _points[k].Far;
        System.Array.Sort(far);
        float depth = far[n / 2] * 0.97f, half = HalfWidth * depth;
        var at = new Vector3[n];
        var along = new float[n];
        for (int k = 0; k < n; k++)
        {
            at[k] = _points[k].Eye + _points[k].Way * depth;
            along[k] = k == 0 ? 0f : along[k - 1] + at[k].DistanceTo(at[k - 1]);
        }
        Ends = (at[0], at[n - 1]);
        float length = Mathf.Max(along[n - 1], 1e-3f);
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int k = 0; k + 1 < n; k++)
        {
            Vector3 a = at[k], b = at[k + 1];
            Vector3 sideA = Side(at[Mathf.Max(k - 1, 0)], b, _points[k].Way) * half, sideB = Side(a, at[Mathf.Min(k + 2, n - 1)], _points[k + 1].Way) * half;
            float ua = along[k] / length, ub = along[k + 1] / length;
            // About a dozen pieces, each with its own number: no randomness needed.
            float piece = Mathf.PosMod(Mathf.Sin((Mathf.Floor(ua * 12f) + 1f) * 12.9898f) * 43758.547f, 1f);
            foreach ((Vector3 p, float u, float v) in new[] { (a - sideA, ua, 0f), (a + sideA, ua, 1f), (b + sideB, ub, 1f), (a - sideA, ua, 0f), (b + sideB, ub, 1f), (b - sideB, ub, 0f) })
            {
                tool.SetUV(new Vector2(u, v));
                tool.SetUV2(new Vector2(piece, 0f));
                tool.AddVertex(p);
            }
        }
        _mesh.ClearSurfaces();
        tool.Commit(_mesh);
        Visible = true;
    }

    private static Vector3 Side(Vector3 a, Vector3 b, Vector3 view)
    {
        Vector3 side = (b - a).Cross(view);
        return side.LengthSquared() > 1e-10f ? side.Normalized() : Vector3.Up;
    }
}
