using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

namespace MiasmaGame.Tests;

/// <summary>
/// Checks every scene under res://scenes for problems the editor would flag,
/// so they are caught by the headless test run instead of by eye.
/// </summary>
[TestSuite]
public class SceneSanityTests
{
    private const string ScenesRoot = "res://scenes";

    [TestCase]
    [RequireGodotRuntime]
    public void AllScenes_LoadAndInstantiate()
    {
        var scenes = FindScenes(ScenesRoot);
        AssertThat(scenes.Count).IsGreater(0);

        foreach (var path in scenes)
        {
            var packed = ResourceLoader.Load<PackedScene>(path);
            AssertThat(packed).OverrideFailureMessage($"Cannot load {path}").IsNotNull();

            var root = packed.Instantiate();
            AssertThat(root).OverrideFailureMessage($"Cannot instantiate {path}").IsNotNull();
            root.Free();
        }
    }

    /// <summary>
    /// The editor warns when a light or camera is scaled (scale does not change a light's visual size).
    /// Hand-written transforms with rounded rotation values cause this, so keep their basis orthonormal.
    /// </summary>
    [TestCase]
    [RequireGodotRuntime]
    public void LightsAndCameras_HaveUnitScale()
    {
        foreach (var path in FindScenes(ScenesRoot))
        {
            var root = ResourceLoader.Load<PackedScene>(path).Instantiate();
            try
            {
                foreach (var node in AllNodes(root))
                {
                    if (node is Light3D or Camera3D)
                    {
                        var scale = ((Node3D)node).Transform.Basis.Scale;
                        AssertThat(scale.IsEqualApprox(Vector3.One))
                            .OverrideFailureMessage($"{path}: node '{node.Name}' has scale {scale}, expected (1, 1, 1)")
                            .IsTrue();
                    }
                }
            }
            finally
            {
                root.Free();
            }
        }
    }

    private static List<string> FindScenes(string directory)
    {
        var result = new List<string>();
        foreach (var file in DirAccess.GetFilesAt(directory))
        {
            if (file.EndsWith(".tscn", StringComparison.Ordinal))
            {
                result.Add($"{directory}/{file}");
            }
        }

        foreach (var subdirectory in DirAccess.GetDirectoriesAt(directory))
        {
            result.AddRange(FindScenes($"{directory}/{subdirectory}"));
        }

        return result;
    }

    private static IEnumerable<Node> AllNodes(Node root)
    {
        yield return root;
        foreach (var child in root.GetChildren())
        {
            foreach (var node in AllNodes(child))
            {
                yield return node;
            }
        }
    }
}
