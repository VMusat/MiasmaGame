using System.Collections.Generic;
using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Miasma;
using MiasmaGame.WorldView;

namespace MiasmaGame.Abilities;

/// <summary>
/// Concentration, the core mechanic of the miasma abilities (Valentin, 2026-12-21). Holding the concentrate action (F)
/// spends a little aspect power, slows time and frees the mouse; the camera drifts gently towards the cursor, so the
/// player feels pulled towards the stroke. One stroke, drawn with the left button, is one ability chosen by its shape,
/// and it ends the concentration; another one needs a short rest (cooldown). A straight line is <b>Cut</b>: the stroke
/// is laid on the ground and the miasma is torn away to both sides. Magic and combat will reuse this with their own
/// keys, costs and strokes.
/// </summary>
public partial class Concentration : CanvasLayer
{
    private static readonly StringName ActionConcentrate = "concentrate";

    [Export] public MiasmaSystem? Miasma;
    [Export] public ThirdPersonCamera? CameraRig;
    [Export] public Node3D? Player;
    [Export] public AspectPower? Power;

    /// <summary>Game speed while concentrating (1 = normal).</summary>
    [Export] public float SlowTimeScale = 0.25f;
    /// <summary>Real seconds after a concentration before another can start.</summary>
    [Export] public float CooldownSeconds = 3f;
    /// <summary>Aspect power spent to start concentrating.</summary>
    [Export] public float BeginCost = 5f;

    [ExportGroup("Camera drift")]
    /// <summary>Fastest the camera turns towards the cursor (radians per real second), with the cursor at the edge.</summary>
    [Export] public float DriftYawSpeed = 0.35f;
    [Export] public float DriftPitchSpeed = 0.15f;
    /// <summary>Share of the screen around the centre where the cursor does not move the camera.</summary>
    [Export] public float DriftDeadZone = 0.15f;

    [ExportGroup("Cut")]
    /// <summary>Aspect power a Cut costs.</summary>
    [Export] public float CutCost = 15f;
    /// <summary>Half the width of the corridor a Cut opens (m).</summary>
    [Export] public float CutHalfWidth = 3.5f;
    /// <summary>Speed (m/s of miasma time) at which the Cut keeps pushing after its first impact.</summary>
    [Export] public float CutSpeed = 9f;
    /// <summary>How many times harder the first instant hits.</summary>
    [Export] public float CutBurst = 3f;
    /// <summary>How torn and erratic the corridor is (0 = a clean strip, 1 = very ragged).</summary>
    [Export] public float CutTurbulence = 0.8f;
    /// <summary>Seconds of game the Cut keeps pushing.</summary>
    [Export] public float CutSeconds = 2f;
    /// <summary>Longest Cut (m); a longer stroke is shortened from its end.</summary>
    [Export] public float MaxCutLength = 18f;
    /// <summary>Farthest from the player a Cut may start (m).</summary>
    [Export] public float MaxCutRange = 25f;

    private readonly List<Vector2> _stroke = [];
    private bool _drawing;
    private bool _hasStrokeStart;
    private Vector3 _strokeStart;
    private ColorRect _tint = null!;
    private Line2D _line = null!;
    private Label _label = null!;
    private double _messageTime;
    private double _cooldown;

    /// <summary>True while the player is concentrating.</summary>
    public bool Active { get; private set; }

    /// <summary>Real seconds left before the player can concentrate again.</summary>
    public double CooldownLeft => _cooldown;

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
        // Real time: concentration slows the game, not its own timers.
        double real = delta / Mathf.Max(Engine.TimeScale, 0.01);
        if (!Active && _cooldown > 0) _cooldown = Mathf.Max(0.0, _cooldown - real);
        if (_messageTime > 0)
        {
            _messageTime -= real;
            if (_messageTime <= 0 && !Active) _label.Text = "";
        }
        if (Active) DriftCamera((float)real);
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

    /// <summary>Starts concentrating, if the rest is over and there is aspect power. Returns whether it started.</summary>
    public bool Begin()
    {
        if (Active) return true;
        PlaceLabel();
        if (_cooldown > 0)
        {
            Say($"Recovering focus... {_cooldown:0.0} s");
            return false;
        }
        if (Power is not null && !Power.TrySpend(BeginCost))
        {
            Say("Not enough aspect power");
            return false;
        }
        Active = true;
        Engine.TimeScale = SlowTimeScale;
        Input.MouseMode = Input.MouseModeEnum.Confined;
        Input.WarpMouse(GetViewport().GetVisibleRect().Size * 0.5f);
        _tint.Visible = true;
        _label.Text = "Concentrating: draw a straight line to Cut";
        return true;
    }

    /// <summary>Stops concentrating (the rest before the next one starts); an unfinished stroke is dropped.</summary>
    public void End()
    {
        if (!Active) return;
        Active = false;
        _cooldown = CooldownSeconds;
        Engine.TimeScale = 1.0;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        _tint.Visible = false;
        _drawing = false;
        _hasStrokeStart = false;
        _stroke.Clear();
        _line.ClearPoints();
        if (_messageTime <= 0) _label.Text = "";
    }

    private void DriftCamera(float realDelta)
    {
        if (CameraRig is null) return;
        Vector2 size = GetViewport().GetVisibleRect().Size;
        Vector2 offset = (GetViewport().GetMousePosition() - size * 0.5f) / (size * 0.5f);
        float yaw = DeadZone(offset.X), pitch = DeadZone(offset.Y);
        CameraRig.Drift(-yaw * DriftYawSpeed * realDelta, -pitch * DriftPitchSpeed * realDelta);
    }

    private float DeadZone(float v)
    {
        float a = Mathf.Abs(v);
        return a <= DriftDeadZone ? 0f : Mathf.Sign(v) * Mathf.Min(1f, (a - DriftDeadZone) / (1f - DriftDeadZone));
    }

    private void StartStroke(Vector2 at)
    {
        _drawing = true;
        _stroke.Clear();
        _line.ClearPoints();
        // Where the stroke starts on the ground, now: the camera keeps drifting while drawing.
        _hasStrokeStart = GroundUnder(at, out _strokeStart);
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
    }

    /// <summary>
    /// Recognises a finished stroke (screen points) and performs its ability; either way the concentration ends.
    /// Returns what it was.
    /// </summary>
    public StrokeKind ApplyStroke(IReadOnlyList<Vector2> points)
    {
        LastStroke = StrokeRecognizer.Recognize(points);
        if (LastStroke == StrokeKind.Line)
        {
            string? failure = TryCut(points[0], points[^1]);
            if (failure is null) Say("Cut");
            else
            {
                LastStroke = StrokeKind.None;
                Say(failure);
            }
        }
        else Say("...");
        End();
        return LastStroke;
    }

    private void PlaceLabel() => _label.Position = new Vector2(12f, GetViewport().GetVisibleRect().Size.Y - 90f);

    private void Say(string text)
    {
        PlaceLabel();
        _label.Text = text;
        _messageTime = 1.5;
    }

    /// <summary>Performs a Cut between two screen points. Returns null if it happened, or why it did not.</summary>
    private string? TryCut(Vector2 screenFrom, Vector2 screenTo)
    {
        if (Miasma is null) return "...";
        Vector3 from = _strokeStart;
        if (!_hasStrokeStart && !GroundUnder(screenFrom, out from)) return "No ground there";
        if (!GroundUnder(screenTo, out Vector3 to)) return "No ground there";
        Vector3 along = to - from;
        along.Y = 0f;
        float length = along.Length();
        if (length < 1f) return "Too short";
        if (length > MaxCutLength) to = from + along / length * MaxCutLength;
        if (Player is not null)
        {
            Vector3 p = Player.GlobalPosition;
            if (new Vector2(from.X - p.X, from.Z - p.Z).Length() > MaxCutRange) return "Too far";
        }
        if (Power is not null && !Power.TrySpend(CutCost)) return "Not enough aspect power";
        Miasma.StartCut(from, to, CutHalfWidth, CutSpeed, CutSeconds, CutBurst, CutTurbulence);
        LastCut = (from, to);
        _hasStrokeStart = false;
        return null;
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
        if (hit.Count == 0) return false; // looking above the horizon: no ground there
        point = (Vector3)hit["position"];
        return true;
    }
}
