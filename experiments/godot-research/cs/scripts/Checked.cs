using Godot;

namespace ResearchCs;

[Tool]
public partial class Checked : Node3D
{
    [Export] public Node3D? Required { get; set; }

    public override string[] _GetConfigurationWarnings() =>
        Required is null ? new[] { "Required must be assigned." } : System.Array.Empty<string>();
}
