using System;
using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>
/// Provisional 3D view of the miasma, toggled with miasma_layer (F8): a 128 × 128 vertex grid over the terrain whose
/// shader (shaders/miasma_layer.gdshader) lifts each vertex to ground + thickness, read from two float textures.
/// Only the thickness texture is uploaded per step (64 KB). Placeholder art until Milestone 3's volumetric fog.
/// </summary>
public partial class MiasmaLayerView : Node3D
{
    private static readonly StringName ActionLayer = "miasma_layer";
    private const string ShaderPath = "res://shaders/miasma_layer.gdshader";

    [Export] public MiasmaSystem? Miasma;
    /// <summary>Shown at start.</summary>
    [Export] public bool ShowAtStart = true;

    private MeshInstance3D? _mesh;
    private ShaderMaterial? _material;
    private Image? _thicknessImage;
    private ImageTexture? _thicknessTexture;
    private byte[] _bytes = [];

    public override void _Ready()
    {
        Visible = ShowAtStart;
        if (Miasma is not null) Miasma.Stepped += OnStepped;
    }

    public override void _ExitTree()
    {
        if (Miasma is not null) Miasma.Stepped -= OnStepped;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionLayer)) Toggle();
    }

    public void Toggle()
    {
        Visible = !Visible;
        if (Visible) Refresh();
    }

    /// <summary>The mesh drawing the layer, once built (for tests).</summary>
    public MeshInstance3D? Mesh => _mesh;

    private void OnStepped()
    {
        if (Visible) Refresh();
    }

    /// <summary>Uploads the current thickness (building the mesh the first time).</summary>
    public void Refresh()
    {
        MiasmaSimulation? sim = Miasma?.Simulation;
        if (sim is null) return;
        if (_mesh is null) Build(sim.Grid);
        Buffer.BlockCopy(sim.Density, 0, _bytes, 0, _bytes.Length);
        _thicknessImage!.SetData(sim.Grid.Size, sim.Grid.Size, false, Image.Format.Rf, _bytes);
        _thicknessTexture!.Update(_thicknessImage);
    }

    private void Build(MiasmaGrid grid)
    {
        int n = grid.Size;
        _bytes = new byte[n * n * sizeof(float)];

        var groundBytes = new byte[_bytes.Length];
        Buffer.BlockCopy(grid.Ground, 0, groundBytes, 0, groundBytes.Length);
        var groundTexture = ImageTexture.CreateFromImage(Image.CreateFromData(n, n, false, Image.Format.Rf, groundBytes));

        _thicknessImage = Image.CreateEmpty(n, n, false, Image.Format.Rf);
        _thicknessTexture = ImageTexture.CreateFromImage(_thicknessImage);

        _material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        _material.SetShaderParameter("ground_height", groundTexture);
        _material.SetShaderParameter("thickness", _thicknessTexture);
        _material.SetShaderParameter("grid_size", (float)n);

        // One vertex per cell centre: a plane of n - 1 quads per side, 1 m apart, centred on the grid.
        var plane = new PlaneMesh { Size = new Vector2(n - 1, n - 1), SubdivideWidth = n - 2, SubdivideDepth = n - 2 };
        _mesh = new MeshInstance3D
        {
            Name = "Layer",
            Mesh = plane,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The vertices move up in the shader: give culling room for the thickest piles.
            ExtraCullMargin = 20f,
            Position = new Vector3(n * 0.5f, 0f, n * 0.5f),
        };
        AddChild(_mesh);
    }
}
