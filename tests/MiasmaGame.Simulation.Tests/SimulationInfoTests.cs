namespace MiasmaGame.Simulation.Tests;

public class SimulationInfoTests
{
    [Fact]
    public void Version_IsSemanticVersion()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+$", SimulationInfo.Version);
    }

    [Fact]
    public void Describe_IncludesNameAndVersion()
    {
        string text = SimulationInfo.Describe();

        Assert.Contains(SimulationInfo.Name, text);
        Assert.Contains(SimulationInfo.Version, text);
    }
}
