using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame;

/// <summary>
/// Root of the placeholder main scene. Shows on screen that the game is wired to the simulation core.
/// </summary>
public partial class Main : Node3D
{
    /// <summary>Text shown in the top-left corner.</summary>
    public static string InfoText => $"MiasmaGame - prototype\n{SimulationInfo.Describe()}";

    public override void _Ready()
    {
        GetNode<Label>("Hud/InfoLabel").Text = InfoText;
    }
}
