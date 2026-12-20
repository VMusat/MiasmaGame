using Godot;

namespace MiasmaGame.DebugTools;

/// <summary>
/// A camera that jumps between fixed viewpoints every <see cref="SecondsPerView"/> seconds, for visual checks
/// with scripts/capture.ps1 (Movie Maker). Not used in play.
/// </summary>
public partial class Viewpoints : Camera3D
{
    [Export] public Vector3[] Positions = [];
    [Export] public Vector3[] Targets = [];
    [Export] public float SecondsPerView = 1f;

    private double _time;
    private int _current = -1;

    public override void _Ready() => MakeCurrent();

    public override void _Process(double delta)
    {
        if (Positions.Length == 0) return;
        _time += delta;
        int view = (int)(_time / SecondsPerView) % Positions.Length;
        if (view == _current) return;
        _current = view;
        GlobalPosition = Positions[view];
        LookAt(Targets[Mathf.Min(view, Targets.Length - 1)], Vector3.Up);
    }
}
