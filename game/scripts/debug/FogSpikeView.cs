using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;

namespace MiasmaGame.DebugTools;

/// <summary>
/// EXPERIMENT (Milestone 3, risk S4/S10): draws the miasma as volumetric fog in one of several ways, to compare cost
/// and look. Not game code: the chosen variant is rewritten cleanly afterwards. Chosen by environment variables, so
/// scripts/perf.ps1 and scripts/capture.ps1 can switch it without editing scenes:
/// <list type="bullet">
/// <item>MIASMA_FOG: A (no volumetric fog), B (3D density texture), C (fog shader reading 2D textures). Empty: <see cref="DefaultVariant"/>.</item>
/// <item>MIASMA_FOG_SIZE, MIASMA_FOG_DEPTH: froxel buffer (default 64, 64). MIASMA_FOG_LENGTH: fog distance in m (64).</item>
/// <item>MIASMA_FOG_LAYERS: vertical texels of variant B (32). MIASMA_FOG_MIST: "x,z,radius,thickness" releases a mist at start.</item>
/// </list>
/// Prints one FOG line on exit: variant, settings, CPU upload ms and GPU ms per frame (p50/p95).
/// </summary>
public partial class FogSpikeView : Node3D
{
    [Export] public MiasmaSystem? Miasma;
    [Export] public MiasmaLayerView? Layer;
    [Export] public WorldEnvironment? World;
    /// <summary>Variant when MIASMA_FOG is not set; empty = do nothing (the perf run's baseline).</summary>
    [Export] public string DefaultVariant = "";

    // The box the fog lives in: the whole map, from below the lowest ground to above the highest haze.
    private const float BoxBottom = 0f, BoxTop = 30f;
    // High layer (✦ vault: up to 8–15 m among trees, lower in clearings).
    private const float HighOpen = 3f, HighForest = 10f, HighLagPerStep = 0.03f;
    private const int HighBlurRadius = 4;

    private string _variant = "";
    private int _layers = 32;
    private MiasmaGrid? _grid;
    private float[] _high = [], _target = [], _scratch = [];
    private byte[] _thicknessBytes = [], _highBytes = [];
    private Image? _thicknessImage, _highImage;
    private ImageTexture? _thicknessTexture, _highTexture;
    private readonly Godot.Collections.Array<Image> _slices = [];
    private byte[][] _sliceBytes = [];
    private ImageTexture3D? _texture3D;
    private int _steps;

    private readonly List<double> _uploadMs = [];
    private readonly List<double> _gpuMs = [];
    private Rid _viewport;

    public override void _Ready()
    {
        string fromEnv = OS.GetEnvironment("MIASMA_FOG").Trim().ToUpperInvariant();
        _variant = fromEnv.Length > 0 ? fromEnv : DefaultVariant.ToUpperInvariant();
        if (_variant.Length == 0 || World?.Environment is null || Miasma is null) return;

        int size = EnvInt("MIASMA_FOG_SIZE", 64), depth = EnvInt("MIASMA_FOG_DEPTH", 64);
        _layers = EnvInt("MIASMA_FOG_LAYERS", 32);
        Godot.Environment env = World.Environment;
        env.VolumetricFogEnabled = _variant != "A";
        env.VolumetricFogDensity = 0f; // only the miasma's volume adds fog
        env.VolumetricFogLength = EnvInt("MIASMA_FOG_LENGTH", 64);
        env.VolumetricFogAlbedo = new Color(0.8f, 0.82f, 0.86f);
        env.VolumetricFogAmbientInject = 0.6f;
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(size, depth);

        if (Layer is not null && _variant != "A") Layer.Visible = false;
        _viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(_viewport, true);
        Performance.AddCustomMonitor("miasma/fog_upload_ms", Callable.From(() => _uploadMs.Count > 0 ? _uploadMs[^1] : 0.0));
        Performance.AddCustomMonitor("miasma/fog_gpu_ms", Callable.From(() => _gpuMs.Count > 0 ? _gpuMs[^1] : 0.0));
        Miasma.Stepped += OnStepped;
        GD.Print($"FOG start variant={_variant} size={size} depth={depth} length={env.VolumetricFogLength} layers={_layers}");
    }

    public override void _ExitTree()
    {
        if (_variant.Length == 0) return;
        if (Miasma is not null) Miasma.Stepped -= OnStepped;
        Performance.RemoveCustomMonitor("miasma/fog_upload_ms");
        Performance.RemoveCustomMonitor("miasma/fog_gpu_ms");
        GD.Print($"FOG variant={_variant} upload_ms_p50={Percentile(_uploadMs, 0.5):0.000} upload_ms_p95={Percentile(_uploadMs, 0.95):0.000} " +
                 $"gpu_ms_p50={Percentile(_gpuMs, 0.5):0.00} gpu_ms_p95={Percentile(_gpuMs, 0.95):0.00} frames={_gpuMs.Count}");
    }

    public override void _Process(double delta)
    {
        if (_variant.Length == 0) return;
        double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
        if (gpu > 0) _gpuMs.Add(gpu);
    }

    private void OnStepped()
    {
        MiasmaSimulation? sim = Miasma?.Simulation;
        if (sim is null || _variant == "A") return;
        if (_grid is null) Build(sim);
        var watch = Stopwatch.StartNew();
        UpdateHigh(sim);
        if (_variant == "B")
        {
            if (_steps++ % 2 == 0) Upload3D(sim);
        }
        else
        {
            Buffer.BlockCopy(sim.Density, 0, _thicknessBytes, 0, _thicknessBytes.Length);
            _thicknessImage!.SetData(_grid!.Size, _grid.Size, false, Image.Format.Rf, _thicknessBytes);
            _thicknessTexture!.Update(_thicknessImage);
            Buffer.BlockCopy(_high, 0, _highBytes, 0, _highBytes.Length);
            _highImage!.SetData(_grid.Size, _grid.Size, false, Image.Format.Rf, _highBytes);
            _highTexture!.Update(_highImage);
        }
        _uploadMs.Add(watch.Elapsed.TotalMilliseconds);
    }

    private void Build(MiasmaSimulation sim)
    {
        _grid = sim.Grid;
        int n = _grid.Size;
        _high = new float[n * n];
        _target = new float[n * n];
        _scratch = new float[n * n];
        for (int i = 0; i < _high.Length; i++) _high[i] = _grid.Ground[i] + sim.Density[i];

        string mist = OS.GetEnvironment("MIASMA_FOG_MIST");
        if (mist.Length > 0)
        {
            string[] p = mist.Split(',');
            sim.Release(new System.Numerics.Vector2(float.Parse(p[0]), float.Parse(p[1])), float.Parse(p[2]), float.Parse(p[3]));
        }

        var box = new FogVolume
        {
            Name = "MiasmaFog",
            Shape = RenderingServer.FogVolumeShape.Box,
            Size = new Vector3(n, BoxTop - BoxBottom, n),
            Position = new Vector3(n * 0.5f, (BoxTop + BoxBottom) * 0.5f, n * 0.5f),
        };
        if (_variant == "B")
        {
            // Slices along world z; each image is world x (width) by height (rows, bottom first).
            _sliceBytes = new byte[n][];
            for (int z = 0; z < n; z++)
            {
                _sliceBytes[z] = new byte[n * _layers];
                _slices.Add(Image.CreateFromData(n, _layers, false, Image.Format.R8, _sliceBytes[z]));
            }
            _texture3D = new ImageTexture3D();
            _texture3D.Create(Image.Format.R8, n, _layers, n, false, _slices);
            box.Material = new FogMaterial { DensityTexture = _texture3D, Density = 1.6f, Albedo = new Color(0.74f, 0.76f, 0.8f) };
        }
        else
        {
            var groundBytes = new byte[n * n * sizeof(float)];
            Buffer.BlockCopy(_grid.Ground, 0, groundBytes, 0, groundBytes.Length);
            var ground = ImageTexture.CreateFromImage(Image.CreateFromData(n, n, false, Image.Format.Rf, groundBytes));
            _thicknessBytes = new byte[groundBytes.Length];
            _highBytes = new byte[groundBytes.Length];
            _thicknessImage = Image.CreateEmpty(n, n, false, Image.Format.Rf);
            _thicknessTexture = ImageTexture.CreateFromImage(_thicknessImage);
            _highImage = Image.CreateEmpty(n, n, false, Image.Format.Rf);
            _highTexture = ImageTexture.CreateFromImage(_highImage);
            var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/miasma_fog.gdshader") };
            material.SetShaderParameter("ground_height", ground);
            material.SetShaderParameter("thickness", _thicknessTexture);
            material.SetShaderParameter("high_top", _highTexture);
            material.SetShaderParameter("grid_size", (float)n);
            box.Material = material;
        }
        AddChild(box);
    }

    /// <summary>The high layer's top: base top + a height that grows with how much miasma there is and with the forest, smoothed and lagged.</summary>
    private void UpdateHigh(MiasmaSimulation sim)
    {
        MiasmaGrid g = _grid!;
        int n = g.Size;
        for (int i = 0; i < _target.Length; i++)
        {
            float t = sim.Density[i];
            float cover = Mathf.SmoothStep(0.05f, 1f, t);
            _target[i] = cover * Mathf.Lerp(HighOpen, HighForest, g.Forest[i]);
        }
        BoxBlur(_target, _scratch, n, HighBlurRadius);
        for (int i = 0; i < _high.Length; i++)
        {
            float top = g.Ground[i] + sim.Density[i];
            float goal = top + _target[i];
            _high[i] = Mathf.Max(top, _high[i] + (goal - _high[i]) * HighLagPerStep);
        }
    }

    private static void BoxBlur(float[] values, float[] scratch, int n, int r)
    {
        float inv = 1f / (2 * r + 1);
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += values[z * n + Math.Clamp(x + k, 0, n - 1)];
                scratch[z * n + x] = sum * inv;
            }
        }
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += scratch[Math.Clamp(z + k, 0, n - 1) * n + x];
                values[z * n + x] = sum * inv;
            }
        }
    }

    private void Upload3D(MiasmaSimulation sim)
    {
        MiasmaGrid g = _grid!;
        int n = g.Size;
        float cell = (BoxTop - BoxBottom) / _layers;
        for (int z = 0; z < n; z++)
        {
            byte[] slice = _sliceBytes[z];
            for (int x = 0; x < n; x++)
            {
                int i = g.Index(x, z);
                float ground = g.Ground[i], top = ground + sim.Density[i], high = _high[i];
                bool present = sim.Density[i] > 0.02f;
                for (int k = 0; k < _layers; k++)
                {
                    float lo = BoxBottom + k * cell, hi = lo + cell;
                    float baseShare = present ? Math.Max(0f, Math.Min(hi, top) - Math.Max(lo, ground)) / cell : 0f;
                    float hazeShare = Math.Max(0f, Math.Min(hi, high) - Math.Max(lo, top)) / cell * 0.04f;
                    slice[k * n + x] = (byte)Math.Clamp((baseShare + hazeShare) * 255f, 0f, 255f);
                }
            }
            _slices[z].SetData(n, _layers, false, Image.Format.R8, slice);
        }
        _texture3D!.Update(_slices);
    }

    private static int EnvInt(string name, int fallback) =>
        int.TryParse(OS.GetEnvironment(name), out int value) ? value : fallback;

    private static double Percentile(List<double> values, double p)
    {
        if (values.Count == 0) return 0;
        var sorted = new List<double>(values);
        sorted.Sort();
        return sorted[Math.Min(sorted.Count - 1, (int)(p * sorted.Count))];
    }
}
