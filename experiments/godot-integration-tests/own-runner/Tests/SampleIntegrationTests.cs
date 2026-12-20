using System.Threading.Tasks;
using Godot;
using GodotTestRunner;

namespace OwnRunnerProbe;

public class SampleIntegrationTests
{
    [GodotTest]
    public void SceneLoadsAndHasChildren()
    {
        var packed = ResourceLoader.Load<PackedScene>("res://Scenes/Sample.tscn");
        Check.NotNull(packed, "Scene not found");
        var root = packed.Instantiate<Node3D>();
        Check.NotNull(root.GetNodeOrNull<MeshInstance3D>("Box"));
        Check.Equal("Hello", root.GetNode<Label>("Label").Text);
        root.Free();
    }

    [GodotTest]
    public async Task ProcessRunsForSeveralFrames(SceneTree tree)
    {
        var node = new CounterNode();
        tree.Root.AddChild(node);
        for (int i = 0; i < 5; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Check.True(node.Frames >= 4, $"Expected >= 4 frames, got {node.Frames}");
        node.QueueFree();
    }

#if FAIL
    [GodotTest]
    public void IntentionalFailure() => Check.Equal(3, 2);
#endif
}

public partial class CounterNode : Node
{
    public int Frames;
    public override void _Process(double delta) => Frames++;
}
