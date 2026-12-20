using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

namespace GdUnitProbe;

[TestSuite]
public class SampleTests
{
    [TestCase]
    public void PureLogic() => AssertThat(1 + 1).IsEqual(2);

    [TestCase]
    [RequireGodotRuntime]
    public void SceneLoads()
    {
        var packed = ResourceLoader.Load<PackedScene>("res://Scenes/Sample.tscn");
        AssertThat(packed).IsNotNull();
        var root = packed.Instantiate<Node3D>();
        AssertThat(root.GetNodeOrNull<MeshInstance3D>("Box")).IsNotNull();
        AssertThat(root.GetNode<Label>("Label").Text).IsEqual("Hello");
        root.Free();
    }

#if FAIL
    [TestCase]
    [RequireGodotRuntime]
    public void IntentionalFail() => AssertThat(root_is_null()).IsEqual(3);
    static int root_is_null() => 2;
#endif
}
