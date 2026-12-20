using System;

namespace MobilitySpike.Runner;

/// <summary>
/// Marks a method as an integration test. The method may be void, return Task,
/// and may optionally take a single <see cref="Godot.SceneTree"/> parameter.
/// The declaring class needs a public parameterless constructor.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class GodotTestAttribute : Attribute
{
    /// <summary>Per-test timeout in seconds (wall clock). Default 10.</summary>
    public double TimeoutSeconds { get; set; } = 10.0;
}
