using MiasmaGame.World;

namespace MiasmaGame.Simulation.Tests;

/// <summary>The Milestone 1 forest and its miasma grid, built once for all tests.</summary>
internal static class TestWorld
{
    private static readonly Lazy<WorldData> LazyWorld = new(() => WorldGenerator.Generate(new WorldLayout()));
    private static readonly Lazy<MiasmaGrid> LazyGrid = new(() => MiasmaGrid.FromWorld(World, MiasmaSettings.Default));

    public static WorldData World => LazyWorld.Value;

    public static MiasmaGrid Grid => LazyGrid.Value;
}
