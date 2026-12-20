using System.Reflection;

namespace MiasmaGame.Simulation;

/// <summary>
/// Basic information about the simulation core.
/// Used by the game to show that it is wired to the core library.
/// </summary>
public static class SimulationInfo
{
    /// <summary>Human-readable name of the core library.</summary>
    public const string Name = "Miasma Simulation Core";

    /// <summary>Version of the core library (from the project's Version property).</summary>
    public static string Version { get; } =
        typeof(SimulationInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>One-line description, e.g. "Miasma Simulation Core v0.1.0".</summary>
    public static string Describe() => $"{Name} v{Version}";
}
