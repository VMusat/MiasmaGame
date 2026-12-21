using System.Collections.Generic;
using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Miasma;
using MiasmaGame.WorldView;

namespace MiasmaGame.Abilities;

/// <summary>
/// Concentration, the core mechanic of the miasma abilities (Valentin, 2026-12-21): while the concentrate action (F)
/// is held, time slows and the mouse is free; a stroke drawn with the left button is an ability, chosen by its shape.
/// A straight line is <b>Cut</b>: the stroke is projected onto the ground and the miasma is pushed away to both sides
/// of it. Magic and combat will reuse this with their own keys and strokes.
/// </summary>
public partial class Concentration : CanvasLayer
{
    private static readonly StringName ActionConcentrate = "concentrate";

    [Export] public MiasmaSystem? Miasma;
    [Export] public ThirdPersonCamera? CameraRig;
    [Export] public Node3D? Player;

    /// <summary>Game speed while concentrating (1 = normal).</summary>
    [Export] public float SlowTimeScale = 0.25f;

    [ExportGroup("Cut")]
    /// <summary>Half the width of the corridor a Cut opens (m).</summary>
    [Export] public float CutHalfWidth = 3f;
    /// <summary>Speed (m/s of miasma time) at which the Cut pushes the miasma aside.</summary>
    [Export] public float CutSpeed = 8f;
    /// <summary>Seconds of game the Cut keeps pushing.</summary>
    [Export] public float CutSeconds = 2f;
    /// <summary>Longest Cut (m); a longer stroke is shortened from its end.</summary>
    [Export] public float MaxCutLength = 18f;
    /// <summary>Farthest from the player a Cut may start or end (m).</summary>
    [Export] public float MaxCutRange = 25f;

    private readonly List<Vector2> _stroke = [];
    private bool _drawing;
    private ColorRect _tint = null!;
    private Line2D _line = null!;
    private Label _label = null!;
    private double _messageTime;

    /// <summary>True while the player holds the concentrate action.</summary>
    public bool Active { get; private set; }

    /// <summary>What the last finished stroke was recognised as.</summary>
    public StrokeKind LastStroke { get; private set; }

    /// <summary>World segment of the last Cut.</summary>
    public (Vector3 From, Vector3 To) LastCut { get; private set; }

    public override void _Ready()
    {
        Layer = 80;
        _tint = new ColorRect { Name = "Tint", Color = new Color(0.55f, 0.65f, 0.9f, 0.12f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _tint.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _line = new Line2D { Name = "Stroke", Width = 4f, DefaultColor = new Color(0.95f, 0.95f, 1f, 0.9f) };
        _label = new Label { Name = "Message", Position = new Vector2(12f, 0f) };
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 4);
        _label.AddThemeFontSizeOverride("font_size", 18);
        AddChild(_tint);
        AddChild(_line);
        AddChild(_label);
        _tint.Visible = false;
    }

    public override void _ExitTree()
    {
        if (Active) End();
    }

    public override void _Process(double delta)
    {
        if (_messageTime <= 0) return;
        // Unscaled time: the message must not linger four times longer while time is slow.
        _messageTime -= delta / Mathf.Max(Engine.TimeScale, 0.01);
        if (_messageTime <= 0 && !Active) _label.Text = "";
    }

    public override void _Input(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionConcentrate)) Begin();
        else if (@event.IsActionReleased(ActionConcentrate)) End();
        if (!Active) return;

        // While concentrating the mouse draws; the camera must not see these events.
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            if (button.Pressed) StartStroke(button.Position);
            else if (_drawing) FinishStroke();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventMouseMotion motion)
        {
            if (_drawing) AddPoint(motion.Position);
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Starts concentrating: time slows and the mouse is freed to draw.</summary>
    public void Begin()
    {
        if (Active) return;
        Active = true;
        Engine.TimeScale = SlowTimeScale;
        Input.MouseMode = Input.MouseModeEnum.Confined;
        _tint.Visible = true;
        _label.Position = new Vector2(12f, GetViewport().GetVisibleRect().Size.Y - 40f);
        _label.Text = "Concentrating: draw a straight line to Cut";
    }

    /// <summary>Stops concentrating; an unfinished stroke is dropped.</summary>
    public void End()
    {
        if (!Active) return;
        Active = false;
        Engine.TimeScale = 1.0;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        _tint.Visible = false;
        _drawing = false;
        _stroke.Clear();
        _line.ClearPoints();
        if (_messageTime <= 0) _label.Text = "";
    }

    private void StartStroke(Vector2 at)
    {
        _drawing = true;
        _stroke.Clear();
        _line.ClearPoints();
        AddPoint(at);
    }

    private void AddPoint(Vector2 at)
    {
        if (_stroke.Count > 0 && _stroke[^1].DistanceSquaredTo(at) < 9f) return;
        _stroke.Add(at);
        _line.AddPoint(at);
    }

    private void FinishStroke()
    {
        _drawing = false;
        ApplyStroke(_stroke);
        _stroke.Clear();
        _line.ClearPoints();
    }

    /// <summary>Recognises a finished stroke (screen points) and performs its ability. Returns what it was.</summary>
    public StrokeKind ApplyStroke(IReadOnlyList<Vector2> points)
    {
        LastStroke = StrokeRecognizer.Recognize(points);
        if (LastStroke == StrokeKind.Line && TryCut(points[0], points[^1])) Say("Cut");
        else
        {
            LastStroke = StrokeKind.None;
            Say("...");
        }
        return LastStroke;
    }

    private void Say(string text)
    {
        _label.Text = text;
        _messageTime = 1.2;
    }

    private bool TryCut(Vector2 screenFrom, Vector2 screenTo)
    {
        if (Miasma is null || !GroundUnder(screenFrom, out Vector3 from) || !GroundUnder(screenTo, out Vector3 to)) return false;
        Vector3 along = to - from;
        along.Y = 0f;
        float length = along.Length();
        if (length < 1f) return false;
        if (length > MaxCutLength) to = from + along / length * MaxCutLength;
        if (Player is not null)
        {
            Vector3 p = Player.GlobalPosition;
            if (new Vector2(from.X - p.X, from.Z - p.Z).Length() > MaxCutRange) return false;
        }
        Miasma.StartCut(from, to, CutHalfWidth, CutSpeed, CutSeconds);
        LastCut = (from, to);
        return true;
    }

    /// <summary>The point of the ground (terrain, rocks) under a screen position, seen from the game camera.</summary>
    private bool GroundUnder(Vector2 screen, out Vector3 point)
    {
        point = default;
        Camera3D? camera = CameraRig?.Camera ?? GetViewport().GetCamera3D();
        if (camera is null) return false;
        Vector3 origin = camera.ProjectRayOrigin(screen), direction = camera.ProjectRayNormal(screen);
        var query = PhysicsRayQueryParameters3D.Create(origin, origin + direction * 200f, PhysicsLayers.World);
        var hit = camera.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0)
        {
            point = (Vector3)hit["position"];
            return true;
        }
        // Looking above the horizon: no ground there.
        return false;
    }
}
