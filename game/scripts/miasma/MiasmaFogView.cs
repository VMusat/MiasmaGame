using System;
using System.Diagnostics;
using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>
/// The miasma as volumetric fog (Milestone 3; chosen in experiments/fog-volume/REPORT.md, variant C): one
/// <see cref="FogVolume"/> box over the whole map whose fog shader (shaders/miasma_fog.gdshader) works out the
/// density of each froxel from three float textures: ground height, base-layer thickness and the high ambient
/// layer's top (<see cref="AmbientLayer"/>). Thickness is uploaded every simulation step (20 Hz, 64 KB), the high
/// layer and the frost it leaves (global shader texture miasma_frost, read by shaders/miasma_frost.gdshader) every
/// second step. Needs Environment.VolumetricFogEnabled (Forward+ only).
/// miasma_layer (F8) swaps it for the provisional layer of Milestone 2, for debugging.
/// </summary>
public partial class MiasmaFogView : Node3D
{
    private static readonly StringName ActionLayer = "miasma_layer";
    private const string ShaderPath = "res://shaders/miasma_fog.gdshader";
    // The box: the whole map, from under the lowest ground to over the highest haze (ground 1.3–10.9 m, haze ≤ 20 m over the base).
    private const float BoxBottom = 0f, BoxTop = 36f;

    [Export] public MiasmaSystem? Miasma;
    /// <summary>The provisional layer, shown instead of the fog with F8.</summary>
    [Export] public MiasmaLayerView? ProvisionalLayer;
    [Export] public MiasmaLook Look = new();
    [Export] public WorldEnvironment? World;
    /// <summary>Who leaves a (visual) wake in the fog when walking: the player.</summary>
    [Export] public CharacterBody3D? Walker;

    private FogVolume? _volume;
    private ShaderMaterial? _material;
    private AmbientLayer? _ambient;

    /// <summary>The sheets and the tongues that give the fog its detail, once built.</summary>
    public MiasmaVeils? Veils { get; private set; }
    public MiasmaTongues? Tongues { get; private set; }
    public HarmfulTongueView? Claws { get; private set; }

    private static readonly StringName FrostGlobal = "miasma_frost";
    private Image? _thicknessImage, _highImage, _frostImage;
    private ImageTexture? _thicknessTexture, _highTexture, _frostTexture;
    private byte[] _bytes = [], _frostBytes = [];
    private float[] _frostPairs = [];
    private int _steps;
    private double _sinceLookApplied;

    /// <summary>The fog box, once built (for tests).</summary>
    public FogVolume? Volume => _volume;

    /// <summary>The high ambient layer, once built (for tests).</summary>
    public AmbientLayer? Ambient => _ambient;

    /// <summary>CPU time (ms) of the last update.</summary>
    public double UploadMilliseconds { get; private set; }

    public override void _Ready()
    {
        if (ProvisionalLayer is not null) ProvisionalLayer.Visible = !Visible;
        if (Miasma is not null)
        {
            Miasma.Stepped += OnStepped;
            Miasma.CutStarted += OnCut;
        }
        if (Performance.HasCustomMonitor("miasma/fog_upload_ms")) Performance.RemoveCustomMonitor("miasma/fog_upload_ms");
        Performance.AddCustomMonitor("miasma/fog_upload_ms", Callable.From(() => UploadMilliseconds));
        ApplyEnvironment();
    }

    public override void _ExitTree()
    {
        if (Miasma is not null)
        {
            Miasma.Stepped -= OnStepped;
            Miasma.CutStarted -= OnCut;
        }
        if (Performance.HasCustomMonitor("miasma/fog_upload_ms")) Performance.RemoveCustomMonitor("miasma/fog_upload_ms");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionLayer)) Toggle();
    }

    /// <summary>Swaps the fog and the provisional layer.</summary>
    public void Toggle()
    {
        Visible = !Visible;
        if (ProvisionalLayer is not null)
        {
            ProvisionalLayer.Visible = !Visible;
            if (ProvisionalLayer.Visible) ProvisionalLayer.Refresh();
        }
        ApplyEnvironment();
    }

    private static readonly StringName CameraPosition = "camera_position";
    private static readonly StringName WakeUniform = "wake", TearLines = "tear_line", TearStates = "tear_state";
    private static readonly StringName FocusUniform = "focus";

    /// <summary>Somebody is concentrating: the harmful layer stands out and the haze steps back.</summary>
    public bool Focused { get; set; }

    /// <summary>How much more the sky lights the fog here: with a low sun the haze in the shade of the trees would be a black band.</summary>
    public float SkyShare { get; set; } = 1f;

    private float _focus;

    /// <summary>The tears of the last Cuts in the high haze.</summary>
    public MiasmaTears Tears { get; } = new();

    private void OnCut(Vector3 from, Vector3 to, CutStrength strength)
    {
        Tears.Start(from, to, strength, Look.TearCloseSeconds);
        _sharp = SharpSeconds;
    }

    // Godot blends each frame of fog with the ones before it, which steadies it but softens a sudden blow: for a moment
    // after a Cut it blends less.
    private const float Blend = 0.9f, BlendSharp = 0.55f, SharpSeconds = 0.7f;
    private float _sharp;

    private void UpdateSharpness(float delta)
    {
        if (_sharp <= 0f || World?.Environment is not { } env) return;
        _sharp = Mathf.Max(0f, _sharp - delta);
        env.VolumetricFogTemporalReprojectionAmount = Mathf.Lerp(Blend, BlendSharp, Mathf.Min(1f, _sharp / SharpSeconds * 2f));
    }

    private const int WakePoints = 8;
    // Seconds between trail points: 8 points cover ~0.6 s of walking (~3 m at walking speed).
    private const double WakeSpacing = 0.08;
    private const float WakeMinSpeed = 0.5f;
    private readonly Vector4[] _wake = new Vector4[WakePoints];
    private double _sinceWakePoint;
    private int _nextWake = 1;

    /// <summary>How open the wake is (0..1) within a metre of a point (for tests).</summary>
    public float WakeOpenNear(Vector3 point)
    {
        float open = 0f;
        foreach (Vector4 w in _wake)
        {
            if (new Vector2(w.X - point.X, w.Z - point.Z).Length() < 1f) open = Mathf.Max(open, w.W);
        }
        return open;
    }

    /// <summary>
    /// The trail: slot 0 follows the walker (open while it moves, closing when it stops); every
    /// <see cref="WakeSpacing"/> s of walking a point is left behind, and every point closes over
    /// <see cref="MiasmaLook.WakeCloseSeconds"/>.
    /// </summary>
    private void UpdateWake(double delta)
    {
        float close = (float)(delta / Mathf.Max(Look.WakeCloseSeconds, 0.05f));
        for (int i = 0; i < WakePoints; i++) _wake[i].W = Mathf.Max(0f, _wake[i].W - close);
        if (Walker is null) return;
        Vector3 p = Walker.GlobalPosition, v = Walker.Velocity;
        bool moving = new Vector2(v.X, v.Z).Length() >= WakeMinSpeed;
        _wake[0] = new Vector4(p.X, p.Y, p.Z, moving ? 1f : _wake[0].W);
        if (!moving) return;
        _sinceWakePoint += delta;
        if (_sinceWakePoint < WakeSpacing) return;
        _sinceWakePoint = 0;
        _wake[_nextWake] = new Vector4(p.X, p.Y, p.Z, 1f);
        _nextWake = _nextWake % (WakePoints - 1) + 1;
    }

    public override void _Process(double delta)
    {
        UpdateWake(delta);
        Tears.Advance((float)delta);
        UpdateSharpness((float)delta);
        _focus = Mathf.MoveToward(_focus, Focused ? 1f : 0f, (float)(delta / Mathf.Max(Engine.TimeScale, 0.01)) * 4f);
        if (_material is not null)
        {
            _material.SetShaderParameter(FocusUniform, _focus);
            _sinceLists += delta / Mathf.Max(Engine.TimeScale, 0.01);
            if (_sinceLists >= ListsEvery) SendLists(_material);
            Vector3 eye = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
            _material.SetShaderParameter(CameraPosition, eye);
            Veils!.Advance(delta, Walker?.GlobalPosition ?? new Vector3(0f, -100f, 0f), _focus);
            if (Visible) Tongues!.Advance((float)delta, Miasma!.Simulation!, eye);
            Claws!.Advance((float)delta, Miasma!);
        }
        _sinceLookApplied += delta;
        if (_sinceLookApplied < 1.0 || _material is null) return;
        _sinceLookApplied = 0;
        ApplyLook();
        if (Visible) ApplyEnvironment();
    }

    // Each list handed to the engine is a copy that .NET must clean up later, and the fog is too soft to show more.
    private const double ListsEvery = 1.0 / 60.0;
    private double _sinceLists = ListsEvery;

    private void SendLists(ShaderMaterial material)
    {
        _sinceLists = 0;
        using Variant lines = Tears.Lines, states = Tears.States, wake = _wake;
        material.SetShaderParameter(TearLines, lines);
        material.SetShaderParameter(TearStates, states);
        material.SetShaderParameter(WakeUniform, wake);
    }

    private void ApplyLook()
    {
        foreach (ShaderMaterial m in new[] { _material!, Veils!.Material, Tongues!.Material }) Look.ApplyTo(m);
    }

    private void ApplyEnvironment()
    {
        if (World?.Environment is not { } env) return;
        env.VolumetricFogEnabled = Visible;
        env.VolumetricFogDensity = 0f; // only the miasma adds fog
        env.VolumetricFogLength = Look.FogLength;
        env.VolumetricFogAmbientInject = Look.AmbientLight * SkyShare;
    }

    private void OnStepped()
    {
        MiasmaSimulation? sim = Miasma?.Simulation;
        if (sim is null) return;
        long start = Stopwatch.GetTimestamp();
        if (_volume is null) Build(sim);
        Upload(_thicknessImage!, _thicknessTexture!, sim.Density, sim.Grid.Size);
        if (Visible) Veils!.Upload(sim);
        if (_steps++ % 2 == 0)
        {
            _ambient!.Update(sim);
            Upload(_highImage!, _highTexture!, _ambient.Top, sim.Grid.Size);
            UploadFrost(sim.Grid.Size);
        }
        UploadMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private void Upload(Image image, ImageTexture texture, float[] values, int n)
    {
        Buffer.BlockCopy(values, 0, _bytes, 0, _bytes.Length);
        image.SetData(n, n, false, Image.Format.Rf, _bytes);
        texture.Update(image);
    }

    /// <summary>Frost amount and height, interleaved (RG), into the global texture the frost shader reads.</summary>
    private void UploadFrost(int n)
    {
        float[] frost = _ambient!.Frost, top = _ambient.FrostTop;
        for (int i = 0; i < frost.Length; i++)
        {
            _frostPairs[2 * i] = frost[i];
            _frostPairs[2 * i + 1] = top[i];
        }
        Buffer.BlockCopy(_frostPairs, 0, _frostBytes, 0, _frostBytes.Length);
        _frostImage!.SetData(n, n, false, Image.Format.Rgf, _frostBytes);
        _frostTexture!.Update(_frostImage);
    }

    private void Build(MiasmaSimulation sim)
    {
        MiasmaGrid grid = sim.Grid;
        int n = grid.Size;
        _bytes = new byte[n * n * sizeof(float)];
        _ambient = new AmbientLayer(grid, Look.ToAmbientSettings());
        _ambient.Reset(sim);

        var groundBytes = new byte[_bytes.Length];
        Buffer.BlockCopy(grid.Ground, 0, groundBytes, 0, groundBytes.Length);
        var ground = ImageTexture.CreateFromImage(Image.CreateFromData(n, n, false, Image.Format.Rf, groundBytes));
        _thicknessImage = Image.CreateEmpty(n, n, false, Image.Format.Rf);
        _thicknessTexture = ImageTexture.CreateFromImage(_thicknessImage);
        _highImage = Image.CreateEmpty(n, n, false, Image.Format.Rf);
        _highTexture = ImageTexture.CreateFromImage(_highImage);
        Upload(_highImage, _highTexture, _ambient.Top, n);
        _frostPairs = new float[2 * n * n];
        _frostBytes = new byte[_frostPairs.Length * sizeof(float)];
        _frostImage = Image.CreateEmpty(n, n, false, Image.Format.Rgf);
        _frostTexture = ImageTexture.CreateFromImage(_frostImage);
        UploadFrost(n);
        RenderingServer.GlobalShaderParameterSet(FrostGlobal, _frostTexture);

        _material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        _material.SetShaderParameter("ground_height", ground);
        _material.SetShaderParameter("thickness", _thicknessTexture);
        _material.SetShaderParameter("high_top", _highTexture);
        _material.SetShaderParameter("grid_size", (float)n);

        _volume = new FogVolume
        {
            Name = "Fog",
            Shape = RenderingServer.FogVolumeShape.Box,
            Size = new Vector3(n, BoxTop - BoxBottom, n),
            Position = new Vector3(n * 0.5f, (BoxTop + BoxBottom) * 0.5f, n * 0.5f),
            Material = _material,
        };
        AddChild(_volume);
        Veils = new MiasmaVeils { Name = "Veils" };
        Veils.Build(sim, ground, _material, Look);
        AddChild(Veils);
        Tongues = new MiasmaTongues { Name = "Tongues" };
        Tongues.Build(Look, Veils.Noise);
        AddChild(Tongues);
        Claws = new HarmfulTongueView { Name = "Claws" };
        Claws.Build(Veils.Material, Veils.Noise);
        AddChild(Claws);
        ApplyLook();
    }
}
