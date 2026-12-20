using Godot;

namespace ResearchCs;

/// <summary>A data resource that can be written by hand in a .tres.</summary>
[GlobalClass]
public partial class TuningResource : Resource
{
    [Export] public float MoveSpeed { get; set; } = 5f;
    [Export(PropertyHint.Range, "0,10,0.1")] public float Gravity { get; set; } = 9.8f;
    [Export] public string Label { get; set; } = "";
}
