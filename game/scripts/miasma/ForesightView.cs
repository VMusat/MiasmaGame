using System;
using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>
/// Read, as seen (Valentin, 2026-12-22): keep concentrating without drawing and the miasma to come appears over the one
/// there is. The simulation runs ahead in the background (<see cref="Foresight"/>) from the moment one concentrates, so it
/// is ready when it is asked for.
/// </summary>
public partial class ForesightView : Node3D
{
    // Seconds of game it looks ahead: the 8 s shown and what passes while one holds.
    private const float Farthest = 16f;
    private const double UploadEvery = 0.08;

    [Export] public MiasmaSystem? Miasma;
    [Export] public Node3D? Reader;

    private Foresight? _foresight;
    private MeshInstance3D? _mesh;
    private ShaderMaterial _material = null!;
    private Image _aheadImage = null!, _presentImage = null!;
    private ImageTexture _aheadTexture = null!, _presentTexture = null!;
    private float[] _ahead = [];
    private byte[] _bytes = [];
    private float _strength;
    private double _sinceUpload;

    /// <summary>Seconds of game ahead that it shows; 0 = nothing.</summary>
    public float Seconds { get; set; }

    /// <summary>How visible it is now (0..1).</summary>
    public float Strength => _strength;

    /// <summary>The miasma it is showing (m per cell).</summary>
    public float[] Shown => _ahead;

    /// <summary>The step of the simulation it is showing.</summary>
    public double ShownStep { get; private set; }

    /// <summary>Begins to work out what is to come.</summary>
    public void Prepare()
    {
        if (Miasma?.Simulation is not { } sim) return;
        _foresight ??= new Foresight(sim, (int)(Farthest / MiasmaSystem.StepInterval / Foresight.Every));
        Miasma.Foresee(_foresight);
        _sinceUpload = UploadEvery;
    }

    public override void _ExitTree()
    {
        _foresight?.Dispose();
        _foresight = null;
    }

    public override void _Process(double delta)
    {
        float real = (float)(delta / Mathf.Max(Engine.TimeScale, 0.01));
        if (Seconds <= 0f && _strength <= 0f) return;
        bool known = Seconds > 0f && Refresh(real);
        _strength = Mathf.MoveToward(_strength, known ? 1f : 0f, real * (known ? 2.5f : 5f));
        if (_mesh is null) return;
        _mesh.Visible = _strength > 0f;
        _material.SetShaderParameter(StrengthUniform, _strength);
        if (Reader is not null) _material.SetShaderParameter(ReaderUniform, Reader.GlobalPosition);
    }

    private static readonly StringName StrengthUniform = "strength", ReaderUniform = "reader";

    private bool Refresh(float real)
    {
        if (Miasma?.Simulation is not { } sim || _foresight is null) return false;
        _sinceUpload += real;
        if (_sinceUpload < UploadEvery) return _mesh?.Visible ?? false;
        _sinceUpload = 0;
        if (_mesh is null) Build(sim.Grid);
        double step = Math.Min(sim.StepCount + Seconds / MiasmaSystem.StepInterval, _foresight.KnownUntil);
        if (step <= sim.StepCount || !_foresight.Look(step, _ahead)) return false;
        ShownStep = step;
        Upload(_aheadImage, _aheadTexture, _ahead);
        Upload(_presentImage, _presentTexture, sim.Density);
        return true;
    }

    private void Upload(Image image, ImageTexture texture, float[] values)
    {
        int n = Miasma!.Simulation!.Grid.Size;
        Buffer.BlockCopy(values, 0, _bytes, 0, _bytes.Length);
        image.SetData(n, n, false, Image.Format.Rf, _bytes);
        texture.Update(image);
    }

    private void Build(MiasmaGrid grid)
    {
        int n = grid.Size;
        _ahead = new float[n * n];
        _bytes = new byte[n * n * sizeof(float)];
        var ground = new byte[_bytes.Length];
        Buffer.BlockCopy(grid.Ground, 0, ground, 0, ground.Length);
        _aheadImage = Image.CreateEmpty(n, n, false, Image.Format.Rf);
        _presentImage = Image.CreateEmpty(n, n, false, Image.Format.Rf);
        _aheadTexture = ImageTexture.CreateFromImage(_aheadImage);
        _presentTexture = ImageTexture.CreateFromImage(_presentImage);
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/miasma_ahead.gdshader"), RenderPriority = 3 };
        _material.SetShaderParameter("ground_height", ImageTexture.CreateFromImage(Image.CreateFromData(n, n, false, Image.Format.Rf, ground)));
        _material.SetShaderParameter("ahead", _aheadTexture);
        _material.SetShaderParameter("present", _presentTexture);
        _material.SetShaderParameter("grid_size", (float)n);
        _mesh = new MeshInstance3D
        {
            Name = "Ahead",
            Mesh = new PlaneMesh { Size = new Vector2(n - 1, n - 1), SubdivideWidth = n - 2, SubdivideDepth = n - 2 },
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 20f,
            Position = new Vector3(n * 0.5f, 0f, n * 0.5f),
            Visible = false,
        };
        AddChild(_mesh);
    }
}
