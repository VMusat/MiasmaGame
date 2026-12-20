namespace MiasmaGame.Tests.Mobility;

/// <summary>One test feature of the obstacle course. Each lane is built along +Z, starting at <see cref="TestCourse.FeatureZ"/>.</summary>
public enum Lane
{
    Flat,
    Slope20,
    Slope35,
    Slope45,
    Slope55,
    Step20,
    Step30,
    Step40,
    Step50,
    Ledge100,
    Ledge130,
    Ledge150,
    Ledge180,
    Ledge200,
    LowCeiling,
    Wall,
    VCorner,
    Stairs,
    DropToStep,
    StepUnderCeiling,
    TrimeshStairs,
    HeightmapHill,
}
