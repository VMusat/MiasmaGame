using Godot;

namespace MiasmaGame.Companions;

/// <summary>
/// How a companion looks: its colour (also behind trunks, where the player's silhouette is grey), the nod when it hears
/// an order, frost as it dissolves, falling over, the scars, and fading away when it is lost. Must come after
/// FogSilhouette in the scene, which makes the body's material its own.
/// </summary>
public partial class CompanionLook : Node
{
    [Export] public CompanionBrain? Brain;
    [Export] public CompanionCondition? Condition;
    [Export] public MeshInstance3D? Body;
    [Export] public MeshInstance3D? Visor;

    private const float NodSeconds = 0.35f, FallSeconds = 0.7f, LostSeconds = 2.5f, LyingHeight = 0.35f;
    private static readonly StringName Frost = "frost", Scars = "scars", Gone = "gone";

    private Transform3D _bodyBase, _visorBase;
    private ShaderMaterial? _marks;
    private StandardMaterial3D? _material;
    private float _nod, _fallen, _gone;

    /// <summary>0 standing, 1 lying (for tests).</summary>
    public float Fallen => _fallen;

    public override void _Ready()
    {
        if (Body is null || Visor is null || Brain is null) return;
        _bodyBase = Body.Transform;
        _visorBase = Visor.Transform;
        if (Body.GetSurfaceOverrideMaterial(0) is StandardMaterial3D material)
        {
            _material = material;
            FadeNearCamera(material);
            Material last = material;
            while (last.NextPass is not null) last = last.NextPass;
            _marks = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/companion_marks.gdshader") };
            last.NextPass = _marks;
            Recolour();
        }
        if (Visor.GetSurfaceOverrideMaterial(0)?.Duplicate() is StandardMaterial3D visor)
        {
            FadeNearCamera(visor);
            Visor.SetSurfaceOverrideMaterial(0, visor);
        }
        Brain.Heard += OnHeard;
        Brain.Changed += Recolour;
    }

    /// <summary>The body and the outline seen through things, in its own colour.</summary>
    private void Recolour()
    {
        if (_material is null) return;
        _material.AlbedoColor = Brain!.Color;
        for (Material? pass = _material; pass is not null; pass = pass.NextPass)
        {
            if (pass is not ShaderMaterial { Shader.ResourcePath: "res://shaders/occluded_silhouette.gdshader" } silhouette) continue;
            silhouette.SetShaderParameter("silhouette_color", new Color(Brain.Color.Lerp(Colors.White, 0.25f), 0.5f));
        }
        _marks?.SetShaderParameter("seed", Brain.Sheet.Seed % 97 * 7.3f);
    }

    public override void _ExitTree()
    {
        if (Brain is null) return;
        Brain.Heard -= OnHeard;
        Brain.Changed -= Recolour;
    }

    private void OnHeard() => _nod = NodSeconds;

    /// <summary>A companion right in front of the camera must not hide the way.</summary>
    private static void FadeNearCamera(StandardMaterial3D material)
    {
        material.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
        material.DistanceFadeMinDistance = 0.6f;
        material.DistanceFadeMaxDistance = 2.4f;
    }

    public override void _Process(double delta)
    {
        if (Body is null || Visor is null || Condition is null) return;
        float dt = (float)delta;
        var fate = Condition.Fate;
        bool lost = fate.State == Simulation.CompanionState.Lost;
        _nod = Mathf.Max(0f, _nod - dt);
        _fallen = Mathf.MoveToward(_fallen, fate.IsDown || lost ? 1f : 0f, dt / FallSeconds);
        _gone = lost ? Mathf.Min(1f, _gone + dt / LostSeconds) : 0f;

        // Falls on its back: everything turns about the feet. Lost: it rises a little as it fades.
        float angle = Mathf.SmoothStep(0f, 1f, _fallen) * Mathf.Pi * 0.5f;
        float up = LyingHeight * Mathf.Sin(angle) + 0.14f * Mathf.Sin(_nod / NodSeconds * Mathf.Pi) + 0.6f * _gone;
        var pose = new Transform3D(new Basis(Vector3.Right, angle), new Vector3(0f, up, 0f));
        Body.Transform = pose * _bodyBase;
        Visor.Transform = pose * _visorBase;
        Body.Transparency = Visor.Transparency = _gone;
        Body.Visible = Visor.Visible = _gone < 1f;
        _marks?.SetShaderParameter(Frost, fate.IsDown || lost ? 1f : fate.Dissolution.Value);
        _marks?.SetShaderParameter(Scars, fate.Scars);
        _marks?.SetShaderParameter(Gone, _gone);
    }
}
