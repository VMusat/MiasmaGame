using Godot;
using MiasmaGame.Miasma;
using MiasmaGame.WorldView;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Experiment (Milestone 8, step 0): a pass seen from a height at 110 m, and the way down into it (MIASMA_LEVEL).
/// FAR_BODY=0 leaves the miasma as it was before; FAR_FOG is the density of the air's own fog.
/// </summary>
public partial class FarStage : Camera3D
{
    private Forest _forest = null!;
    private double _time;

    public override void _Ready()
    {
        _forest = GetParent().GetNode<Forest>("Forest");
        _forest.Player.ReadDeviceInput = false;
        foreach (Node child in _forest.GetChildren()) if (child is CanvasLayer layer) layer.Visible = false;
        Current = true;
        Far = 400f;
        Fov = 65f;
        // A height is only worth it with the slope before it bare: the trees hide more than the fog.
        foreach (Node node in _forest.GetNode("Dressing").GetChildren())
        {
            if (node is not MultiMeshInstance3D { Multimesh: { } trees }) continue;
            for (int k = 0; k < trees.InstanceCount; k++) if (trees.GetInstanceTransform(k).Origin.X < 1f) trees.SetInstanceTransform(k, new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.001f), new Vector3(0f, -50f, 0f)));
        }
    }

    public override void _Process(double delta)
    {
        if (_time == 0 && OS.GetEnvironment("FAR_FOG") is { Length: > 0 } fog) _forest.GetNode<WorldEnvironment>("WorldEnvironment").Environment.FogDensity = float.Parse(fog, System.Globalization.CultureInfo.InvariantCulture);
        _time += delta;
        if (OS.GetEnvironment("FAR_BODY") is { Length: > 0 } body) _forest.GetNode<MiasmaFogView>("MiasmaFog").Veils?.Material.SetShaderParameter("far_body", float.Parse(body, System.Globalization.CultureInfo.InvariantCulture));
        int size = _forest.World.Layout.Cells;
        float t = Mathf.SmoothStep(5f, 17f, (float)_time), middle = size / 2f;
        Vector3 from = new(-32f, 21f, middle - 4f), to = new(14f, _forest.World.Terrain.SampleHeight(14f, middle) + 2.2f, middle);
        Vector3 at = from.Lerp(to, t);
        at.Y = Mathf.Lerp(from.Y, to.Y, Mathf.Sqrt(t));
        LookAtFromPosition(at, new Vector3(size * 0.55f, 6f, middle));
    }
}
