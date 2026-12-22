using System;
using System.Collections.Generic;
using Godot;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Levels;

/// <summary>
/// A piece of a level placed by hand in its scene (Milestone 5). It only holds values: <see cref="LevelScene"/> gathers
/// them into the data the simulation and the game build from. In the editor it draws its own outline on the map.
/// </summary>
[Tool]
public abstract partial class LevelPiece : Node3D
{
    private const double RedrawEvery = 0.2;

    private MeshInstance3D? _outline;
    private double _sinceDrawn = RedrawEvery;
    private readonly List<Vector3> _lines = [];
    private Vector3[] _drawn = [];

    /// <summary>Where it is on the map, in millimetres: what the file of the level holds.</summary>
    public NVector2 At => Round(new NVector2(Position.X, Position.Z));

    /// <summary>The far end of a piece that goes from one place to another.</summary>
    protected NVector2? End(Vector2 reach) => reach == Vector2.Zero ? null : Round(new NVector2(Position.X + reach.X, Position.Z + reach.Y));

    public static NVector2 Round(NVector2 p) => new(MathF.Round(p.X, 3), MathF.Round(p.Y, 3));

    protected virtual Color Tint => Colors.White;

    /// <summary>Its outline, with <see cref="Line"/>, <see cref="Circle"/> and <see cref="Arrow"/>, around its own place.</summary>
    protected abstract void Sketch();

    public override void _Process(double delta)
    {
        if (!Engine.IsEditorHint())
        {
            SetProcess(false);
            return;
        }
        _sinceDrawn += delta;
        if (_sinceDrawn < RedrawEvery) return;
        _sinceDrawn = 0;
        _lines.Clear();
        Sketch();
        if (_lines.Count > 0 && !_drawn.AsSpan().SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_lines))) Draw();
    }

    private void Draw()
    {
        _drawn = [.. _lines];
        if (_outline is null || !IsInstanceValid(_outline))
        {
            // Not owned by the scene: never saved with it.
            _outline = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = false };
            AddChild(_outline, false, InternalMode.Back);
        }
        var mesh = new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Tint, NoDepthTest = true,
        });
        foreach (Vector3 p in _drawn) mesh.SurfaceAddVertex(p);
        mesh.SurfaceEnd();
        _outline.Mesh = mesh;
    }

    protected void Line(Vector3 a, Vector3 b)
    {
        _lines.Add(a);
        _lines.Add(b);
    }

    protected void Circle(float radius, Vector2 around = default, float height = 0f)
    {
        const int sides = 32;
        for (int k = 0; k < sides; k++) Line(On(k), On(k + 1));
        Vector3 On(int k) => new(around.X + radius * Mathf.Cos(Mathf.Tau * k / sides), height, around.Y + radius * Mathf.Sin(Mathf.Tau * k / sides));
    }

    protected void Arrow(Vector2 from, Vector2 to)
    {
        Vector2 back = (from - to).Normalized() * Mathf.Min(1.5f, from.DistanceTo(to) * 0.4f);
        Line(Flat(from), Flat(to));
        Line(Flat(to), Flat(to + back.Rotated(0.45f)));
        Line(Flat(to), Flat(to + back.Rotated(-0.45f)));
    }

    /// <summary>A disc, or a band with rounded ends.</summary>
    protected void Band(float halfWidth, Vector2 reach)
    {
        Circle(halfWidth);
        if (reach == Vector2.Zero) return;
        Circle(halfWidth, reach);
        Vector2 side = reach.Orthogonal().Normalized() * halfWidth;
        Line(Flat(side), Flat(reach + side));
        Line(Flat(-side), Flat(reach - side));
    }

    protected static Vector3 Flat(Vector2 p) => new(p.X, 0f, p.Y);
}
