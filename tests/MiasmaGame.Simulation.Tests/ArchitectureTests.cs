namespace MiasmaGame.Simulation.Tests;

/// <summary>
/// Guards the rule from CLAUDE.md: the simulation core is pure C# and never depends on Godot,
/// so it can be tested with <c>dotnet test</c> without opening the engine.
/// </summary>
[Trait("Category", TestCategories.Architecture)]
public class ArchitectureTests
{
    [Fact]
    public void SimulationCore_DoesNotReferenceGodot()
    {
        var core = typeof(SimulationInfo).Assembly;

        var godotReferences = core.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Empty(godotReferences);
    }
}
