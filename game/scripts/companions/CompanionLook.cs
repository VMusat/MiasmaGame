using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation;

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
    [Export] public BodyRig? Rig;

    private const float NodSeconds = 0.35f, FallSeconds = 0.7f, LostSeconds = 2.5f, LyingHeight = 0.13f;
    private static readonly StringName Frost = "frost", Scars = "scars", Gone = "gone", Tint = "tint";

    private Transform3D _bodyBase;
    private ShaderMaterial? _marks;
    private ShaderMaterial? _material;
    private float _nod, _fallen, _gone;

    /// <summary>0 standing, 1 lying (for tests).</summary>
    public float Fallen => _fallen;

    public override void _Ready()
    {
        if (Body is null || Brain is null) return;
        _bodyBase = Body.Transform;
        if (Body.GetSurfaceOverrideMaterial(0) is ShaderMaterial material)
        {
            _material = material;
            // A companion right in front of the camera must not hide the way.
            material.SetShaderParameter("fade_near", 0.6f);
            material.SetShaderParameter("fade_far", 2.4f);
            Material last = material;
            while (last.NextPass is not null) last = last.NextPass;
            _marks = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/companion_marks.gdshader") };
            last.NextPass = _marks;
            Dress();
        }
        Brain.Heard += OnHeard;
        Brain.Changed += Dress;
    }

    /// <summary>
    /// The body of its trade, and its own colour (also for the outline seen through things): who is who has to be
    /// clear from afar.
    /// </summary>
    private void Dress()
    {
        if (_material is null) return;
        CompanionSheet sheet = Brain!.Sheet;
        var (height, build, extras) = sheet.Trade switch
        {
            CompanionTrade.Hunter => (1.77f, 0.92f, BodyExtras.Quiver | BodyExtras.Hood),
            CompanionTrade.Peddler => (1.7f, 1.2f, BodyExtras.Pack | BodyExtras.Hat),
            CompanionTrade.Healer => (1.7f, 0.95f, BodyExtras.Satchel | BodyExtras.Hood),
            CompanionTrade.Woodcutter => (1.89f, 1.22f, BodyExtras.None),
            CompanionTrade.Pilgrim => (1.72f, 0.97f, BodyExtras.Hat | BodyExtras.Satchel),
            _ => (1.6f, 0.86f, BodyExtras.None),
        };
        Rig?.Shape(height * (0.98f + sheet.Seed % 5 * 0.01f), build, extras);
        _material.SetShaderParameter(Tint, Brain.Color);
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
        Brain.Changed -= Dress;
    }

    private void OnHeard() => _nod = NodSeconds;

    public override void _Process(double delta)
    {
        if (Body is null || Condition is null) return;
        float dt = (float)delta;
        var fate = Condition.Fate;
        bool lost = fate.State == CompanionState.Lost;
        _nod = Mathf.Max(0f, _nod - dt);
        _fallen = Mathf.MoveToward(_fallen, fate.IsDown || lost ? 1f : 0f, dt / FallSeconds);
        _gone = lost ? Mathf.Min(1f, _gone + dt / LostSeconds) : 0f;

        // Falls on its back: everything turns about the feet. Lost: it rises a little as it fades.
        float angle = Mathf.SmoothStep(0f, 1f, _fallen) * Mathf.Pi * 0.5f;
        float up = LyingHeight * Mathf.Sin(angle) + 0.6f * _gone;
        var pose = new Transform3D(new Basis(Vector3.Right, angle), new Vector3(0f, up, 0f));
        Body.Transform = pose * _bodyBase;
        _material?.SetShaderParameter(Gone, _gone);
        Body.Visible = _gone < 1f;
        if (Rig is not null)
        {
            Rig.Limp = fate.IsDown || lost;
            Rig.Nod = _nod / NodSeconds;
        }
        _marks?.SetShaderParameter(Frost, fate.IsDown || lost ? 1f : fate.Dissolution.Value);
        _marks?.SetShaderParameter(Scars, fate.Scars);
        _marks?.SetShaderParameter(Gone, _gone);
    }
}
