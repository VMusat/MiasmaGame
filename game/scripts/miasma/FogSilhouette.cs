using Godot;
using MiasmaGame.Simulation;
using NVector3 = System.Numerics.Vector3;

namespace MiasmaGame.Miasma;

/// <summary>
/// Keeps the character readable inside the miasma (Milestone 3): adds a pass to the body's material
/// (shaders/fog_silhouette.gdshader) that the volumetric fog does not cover, and sets its strength every frame from
/// how many metres of the base layer lie between the camera and the character's chest.
/// </summary>
public partial class FogSilhouette : Node
{
    [Export] public MiasmaSystem? Miasma;
    /// <summary>The body mesh whose material gets the outline pass (its last pass).</summary>
    [Export] public MeshInstance3D? Body;
    /// <summary>Metres of miasma at which the outline starts showing, and at which it is full.</summary>
    [Export] public float ShowFrom = 0.5f;
    [Export] public float FullAt = 3f;
    /// <summary>Height (m) of the point looked at over the character's feet.</summary>
    [Export] public float ChestHeight = 1.2f;

    private ShaderMaterial? _outline;
    private static readonly StringName Visibility = "visibility";

    /// <summary>Current strength of the outline (0..1), for tests.</summary>
    public float Current { get; private set; }

    public override void _Ready()
    {
        if (Body?.GetSurfaceOverrideMaterial(0) is not Material shared) return;
        // Our own copy: the scene's material is shared by every load of Player.tscn, and its pass chain must not grow.
        var material = (Material)shared.Duplicate(true);
        Body.SetSurfaceOverrideMaterial(0, material);
        _outline = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/fog_silhouette.gdshader"), RenderPriority = 2 };
        Material last = material;
        while (last.NextPass is not null) last = last.NextPass;
        last.NextPass = _outline;
    }

    public override void _Process(double delta)
    {
        MiasmaSimulation? sim = Miasma?.Simulation;
        Camera3D? camera = GetViewport().GetCamera3D();
        if (_outline is null || sim is null || camera is null || Body is null) return;
        Vector3 from = camera.GlobalPosition;
        Vector3 to = Body.GetParentNode3D().GlobalPosition + Vector3.Up * ChestHeight;
        float metres = sim.MetresInside(new NVector3(from.X, from.Y, from.Z), new NVector3(to.X, to.Y, to.Z));
        Current = Mathf.SmoothStep(ShowFrom, FullAt, metres);
        _outline.SetShaderParameter(Visibility, Current);
    }
}
