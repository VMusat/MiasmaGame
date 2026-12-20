using System.Diagnostics;
using Godot;

namespace ResearchCs;

public partial class FogBench : Node3D
{
    private const int W = 64, H = 64, D = 16;
    private readonly byte[][] _slices = new byte[D][];
    private readonly Godot.Collections.Array<Image> _images = new();
    private ImageTexture3D _tex = new();
    private FogVolume _fog = null!;
    private WorldEnvironment _env = null!;
    private int _phase, _frame;
    private ulong _t0;
    private readonly string[] _names = { "no fog", "fog, static tex", "fog, update every frame", "fog, update every 4 frames" };
    private int _runFrames = 240;

    public override void _Ready()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        for (int z = 0; z < D; z++) { _slices[z] = new byte[W * H]; _images.Add(Image.CreateFromData(W, H, false, Image.Format.R8, _slices[z])); }
        _tex.Create(Image.Format.R8, W, H, D, false, _images);
        var env = new Godot.Environment { VolumetricFogEnabled = false, VolumetricFogDensity = 0.0f, VolumetricFogAlbedo = new Color(0.8f, 0.9f, 0.8f) };
        _env = new WorldEnvironment { Environment = env }; AddChild(_env);
        _fog = new FogVolume { Size = new Vector3(40, 8, 40), Material = new FogMaterial { DensityTexture = _tex, Density = 1.0f } };
        AddChild(_fog);
        AddChild(new Camera3D { Position = new Vector3(0, 3, 12) });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0) });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(40, 40) } });
        StartPhase();
    }

    private void StartPhase()
    {
        _env.Environment.VolumetricFogEnabled = _phase > 0;
        _frame = 0; _t0 = Time.GetTicksUsec();
    }

    public override void _Process(double delta)
    {
        bool update = _phase == 2 || (_phase == 3 && _frame % 4 == 0);
        if (update)
        {
            for (int z = 0; z < D; z++)
            {
                var s = _slices[z];
                for (int i = 0; i < s.Length; i++) s[i] = (byte)(i * 3 + _frame + z);
                _images[z].SetData(W, H, false, Image.Format.R8, s);
            }
            _tex.Update(_images);
        }
        if (++_frame < _runFrames) return;
        double ms = (Time.GetTicksUsec() - _t0) / 1000.0 / _runFrames;
        GD.Print($"RESULT {_names[_phase]}: {ms:F2} ms/frame ({1000.0 / ms:F0} fps)");
        if (++_phase >= _names.Length) { GetTree().Quit(); return; }
        StartPhase();
    }
}
