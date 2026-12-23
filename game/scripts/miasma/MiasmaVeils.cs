using System;
using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>
/// The veils of the harmful miasma (shaders/miasma_veils.gdshader; Valentin, 2026-12-23: with the volumetric fog alone it
/// looked like smoke): thin sheets, one inside another, over the whole map, lifted by the graphics card to the miasma's
/// surface. It also keeps the state textures (thickness and velocity, the last two steps) that the fog and the sheets
/// share, so both swell together. Only visual.
/// </summary>
public partial class MiasmaVeils : MultiMeshInstance3D
{
    private const string ShaderPath = "res://shaders/miasma_veils.gdshader";
    private const int NoiseSize = 256;
    private static readonly StringName Before = "state_before", Now = "state_now", BlendUniform = "state_blend", WalkerUniform = "walker", FocusUniform = "focus";

    private readonly Image[] _images = new Image[2];
    private readonly ImageTexture[] _textures = new ImageTexture[2];
    private float[] _state = [];
    private byte[] _bytes = [];
    private int _latest;
    private double _sinceStep;
    private ShaderMaterial _material = null!, _fog = null!;

    /// <summary>Tileable noise: red = soft billows, green = ridges.</summary>
    public ImageTexture Noise { get; private set; } = null!;

    public ShaderMaterial Material => _material;

    public void Build(MiasmaSimulation sim, Texture2D ground, ShaderMaterial fog, MiasmaLook look)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(look);
        int n = sim.Grid.Size;
        _fog = fog;
        _state = new float[4 * n * n];
        _bytes = new byte[_state.Length * sizeof(float)];
        for (int k = 0; k < 2; k++)
        {
            _images[k] = Image.CreateEmpty(n, n, false, Image.Format.Rgbaf);
            _textures[k] = ImageTexture.CreateFromImage(_images[k]);
        }
        Noise = MakeNoise();
        _material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        foreach (ShaderMaterial m in new[] { _material, _fog })
        {
            m.SetShaderParameter("grid_size", (float)n);
            m.SetShaderParameter("flow_noise", Noise);
        }
        _material.SetShaderParameter("ground_height", ground);

        int sheets = Math.Max(look.VeilSheets, 1), quads = n * 2;
        var plane = new PlaneMesh { Size = new Vector2(n, n), SubdivideWidth = quads - 1, SubdivideDepth = quads - 1, Material = _material };
        // From the innermost to the outermost: drawn in that order, right when seen from outside.
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = plane, InstanceCount = sheets };
        for (int k = 0; k < sheets; k++)
        {
            Multimesh.SetInstanceTransform(k, new Transform3D(Basis.Identity, new Vector3(n * 0.5f, 0f, n * 0.5f)));
            Multimesh.SetInstanceCustomData(k, new Color(sheets == 1 ? 1f : (float)k / (sheets - 1), 0f, 0f));
        }
        CastShadow = ShadowCastingSetting.Off;
        CustomAabb = new Aabb(new Vector3(0f, -5f, 0f), new Vector3(n, 45f, n));
        Upload(sim);
        Upload(sim);
    }

    /// <summary>After each step of the simulation.</summary>
    public void Upload(MiasmaSimulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int n = sim.Grid.Size;
        // In game time, whatever the miasma's own pace.
        float clock = sim.Settings.Dt / MiasmaSystem.StepInterval;
        float[] density = sim.Density, east = sim.FluxEast, south = sim.FluxSouth;
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float d = density[i], vx = 0f, vz = 0f;
                if (d >= 0.05f && x > 0 && z > 0)
                {
                    float share = clock / (2f * d);
                    vx = Math.Clamp((east[i - 1] + east[i]) * share, -4f, 4f);
                    vz = Math.Clamp((south[i - n] + south[i]) * share, -4f, 4f);
                }
                _state[4 * i] = d;
                _state[4 * i + 1] = vx;
                _state[4 * i + 2] = vz;
            }
        }
        Buffer.BlockCopy(_state, 0, _bytes, 0, _bytes.Length);
        _latest = 1 - _latest;
        _images[_latest].SetData(n, n, false, Image.Format.Rgbaf, _bytes);
        _textures[_latest].Update(_images[_latest]);
        _sinceStep = 0;
        foreach (ShaderMaterial m in new[] { _material, _fog })
        {
            m.SetShaderParameter(Now, _textures[_latest]);
            m.SetShaderParameter(Before, _textures[1 - _latest]);
        }
    }

    public void Advance(double delta, Vector3 walker, float focus)
    {
        _sinceStep += delta;
        float blend = Mathf.Clamp((float)(_sinceStep / MiasmaSystem.StepInterval), 0f, 1f);
        _material.SetShaderParameter(BlendUniform, blend);
        _fog.SetShaderParameter(BlendUniform, blend);
        _material.SetShaderParameter(WalkerUniform, walker);
        _material.SetShaderParameter(FocusUniform, focus);
    }

    private static ImageTexture MakeNoise()
    {
        using var billows = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Seed = 5, Frequency = 4f / NoiseSize, FractalType = FastNoiseLite.FractalTypeEnum.Fbm, FractalOctaves = 4 };
        using var threads = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Seed = 9, Frequency = 3f / NoiseSize, FractalType = FastNoiseLite.FractalTypeEnum.Ridged, FractalOctaves = 3 };
        byte[] r = billows.GetSeamlessImage(NoiseSize, NoiseSize).GetData(), g = threads.GetSeamlessImage(NoiseSize, NoiseSize).GetData();
        var both = new byte[2 * r.Length];
        for (int i = 0; i < r.Length; i++) (both[2 * i], both[2 * i + 1]) = (r[i], g[i]);
        Image image = Image.CreateFromData(NoiseSize, NoiseSize, false, Image.Format.Rg8, both);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
