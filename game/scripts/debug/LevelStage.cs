using System.Globalization;
using System.Linq;
using Godot;
using MiasmaGame.WorldView;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures of a level (MIASMA_LEVEL), not used in play: a few fixed views, one after another. STAGE_VIEWS: places to
/// look from and at, "x,y,z>x,y,z;..." with heights over the level's base; STAGE_EACH: seconds in each.
/// </summary>
public partial class LevelStage : Camera3D
{
    private Forest _forest = null!;
    private (Vector3 From, Vector3 To)[] _views = [];
    private double _time;
    private float _each = 2f;

    public override void _Ready()
    {
        _forest = GetParent().GetNode<Forest>("Forest");
        Current = true;
        Far = 300f;
        Fov = 65f;
        float size = _forest.World.Layout.Cells, half = size / 2f;
        System.Numerics.Vector2 way = _forest.Level.Entrance;
        _views =
        [
            (new Vector3(way.X - 3f, 2.6f, way.Y + 1.5f), new Vector3(half, 0f, half)),
            (new Vector3(half, 40f, size + 14f), new Vector3(half, -4f, half - 4f)),
            (new Vector3(half * 0.55f, 6f, half * 1.5f), new Vector3(half, -1f, half)),
        ];
        if (OS.GetEnvironment("STAGE_VIEWS") is { Length: > 0 } views)
            _views = [.. views.Split(';').Select(v => (Point(v.Split('>')[0]), Point(v.Split('>')[1])))];
        if (OS.GetEnvironment("STAGE_EACH") is { Length: > 0 } each) _each = float.Parse(each, CultureInfo.InvariantCulture);
        foreach (string path in new[] { "CompanionHud", "DebugHud", "LevelRun", "StaminaBar", "HealthBar", "AspectPower", "DissolutionOverlay" }) _forest.GetNode<CanvasLayer>(path).Visible = false;
    }

    private static Vector3 Point(string text)
    {
        float[] v = [.. text.Split(',').Select(t => float.Parse(t, CultureInfo.InvariantCulture))];
        return new Vector3(v[0], v[1], v[2]);
    }

    public override void _Process(double delta)
    {
        Current = true;
        (Vector3 from, Vector3 to) = _views[(int)(_time / _each) % _views.Length];
        _time += delta;
        // From high up the mist of the distance would hide everything.
        _forest.GetNode<WorldEnvironment>("WorldEnvironment").Environment.FogEnabled = from.Y < 20f;
        Vector3 up = Vector3.Up * _forest.World.Layout.BaseHeight;
        LookAtFromPosition(from + up, to + up);
    }
}
