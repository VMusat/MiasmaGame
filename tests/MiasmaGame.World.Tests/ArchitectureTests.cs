namespace MiasmaGame.World.Tests;

/// <summary>The world data is pure C#, shared by the game and the simulation: it must never depend on Godot.</summary>
public class ArchitectureTests
{
    [Fact]
    public void WorldLibrary_DoesNotReferenceGodot()
    {
        var references = typeof(WorldGenerator).Assembly.GetReferencedAssemblies()
            .Select(r => r.Name ?? string.Empty)
            .Where(n => n.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(references);
    }
}
