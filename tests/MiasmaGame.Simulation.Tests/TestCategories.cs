namespace MiasmaGame.Simulation.Tests;

/// <summary>
/// Trait values used to group tests, e.g. <c>[Trait("Category", TestCategories.Performance)]</c>.
/// Run a single group with: <c>dotnet test --solution MiasmaGame.sln --filter-trait "Category=Performance"</c>.
/// </summary>
public static class TestCategories
{
    /// <summary>Checks the per-step time budget of the simulation.</summary>
    public const string Performance = "Performance";

    /// <summary>Same state and same inputs must give the same result.</summary>
    public const string Determinism = "Determinism";

    /// <summary>Moving miasma must not create or destroy it.</summary>
    public const string Conservation = "Conservation";

    /// <summary>Rules about how the solution is structured.</summary>
    public const string Architecture = "Architecture";
}
