namespace MiasmaGame.WorldView;

/// <summary>Physics layer bits, matching the names in project.godot ([layer_names]).</summary>
public static class PhysicsLayers
{
    public const uint World = 1u << 0;
    public const uint Characters = 1u << 1;
    public const uint Trees = 1u << 2;
}
