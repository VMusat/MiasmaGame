using System.Collections.Generic;
using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Survival;
using MiasmaGame.WorldView;

namespace MiasmaGame.Abilities;

/// <summary>
/// Concentration, the core mechanic of the miasma abilities (Valentin, 2026-12-21). Holding the concentrate action (F)
/// slows time and frees the mouse, and costs aspect power for as long as it is held (starting is free); if it cannot
/// start (no power, or still resting) a red flash and a brief stumble say so; the camera drifts gently towards the cursor, so the
/// player feels pulled towards the stroke. One stroke, drawn with the left button, is one ability chosen by its shape,
/// and it ends the concentration; another one needs a short rest (cooldown). A straight line is <b>Cut</b>: it lands on
/// the miasma one sees (<see cref="StrokeAim"/>) and tears it away to both sides: ahead if upright, across if level. Magic and combat will reuse this with their own
/// keys, costs and strokes.
/// </summary>
public partial class Concentration : CanvasLayer
{
    private static readonly StringName ActionConcentrate = "concentrate";

    [Export] public MiasmaSystem? Miasma;
    /// <summary>The fog as drawn: strokes touch what the eye sees of it.</summary>
    [Export] public MiasmaFogView? Fog;
    /// <summary>The world's sound, muffled while concentrating.</summary>
    [Export] public MiasmaAmbience? Ambience;
    /// <summary>Real seconds holding without drawing until the miasma to come appears (Read).</summary>
    [Export] public float ReadAfter = 1.2f;
    /// <summary>How far ahead Read sees when it appears and at most (s of game), and the real seconds it takes to get there.</summary>
    [Export] public float ReadNear = 2f;
    [Export] public float ReadFar = 8f;
    [Export] public float ReadGrows = 4f;
    [Export] public ThirdPersonCamera? CameraRig;
    [Export] public Node3D? Player;
    [Export] public AspectPower? Power;

    /// <summary>Game speed while concentrating (1 = normal).</summary>
    [Export] public float SlowTimeScale = 0.25f;
    /// <summary>Real seconds after a concentration before another can start.</summary>
    [Export] public float CooldownSeconds = 3f;
    /// <summary>Aspect power spent per real second while concentrating (starting is free; holding is not).</summary>
    [Export] public float HoldCostPerSecond = 4f;

    [ExportGroup("Failure")]
    /// <summary>Real seconds of the red flash when concentrating fails (no power, or still resting).</summary>
    [Export] public float FailFlashSeconds = 0.45f;
    /// <summary>Game speed during the short stumble of a failed concentration.</summary>
    [Export] public float FailTimeScale = 0.6f;

    [ExportGroup("Camera drift")]
    /// <summary>Fastest the camera turns towards the cursor (radians per real second), with the cursor at the edge.</summary>
    [Export] public float DriftYawSpeed = 0.35f;
    [Export] public float DriftPitchSpeed = 0.15f;
    /// <summary>Share of the screen around the centre where the cursor does not move the camera.</summary>
    [Export] public float DriftDeadZone = 0.15f;

    [ExportGroup("Cut")]
    /// <summary>Aspect power every Cut costs, plus <see cref="CutCostPerMetre"/> for each metre of its length.</summary>
    [Export] public float CutBaseCost = 4f;
    /// <summary>Aspect power per metre of Cut (longer cuts cost more).</summary>
    [Export] public float CutCostPerMetre = 0.6f;
    /// <summary>Half the width of the corridor a Cut opens (m).</summary>
    [Export] public float CutHalfWidth = 3.5f;
    /// <summary>Speed (m/s of miasma time) at which the Cut keeps pushing after its first impact.</summary>
    [Export] public float CutSpeed = 18f;
    /// <summary>How many times harder the first instant hits.</summary>
    [Export] public float CutBurst = 10f;
    /// <summary>How torn and erratic the corridor is (0 = a clean strip, 1 = very ragged).</summary>
    [Export] public float CutTurbulence = 0.8f;
    /// <summary>
    /// Seconds of game a Cut holds the way open; it stays open a few more by itself, fewer the thicker the miasma. With 3.5,
    /// a 3.5 m wall is open for about 8 s (Valentin, 2026-12-22).
    /// </summary>
    [Export] public float CutSeconds = 3.5f;
    /// <summary>Power of the Montaraz over the miasma (1 = at the start): Cuts last longer. Progression will raise it.</summary>
    [Export] public float Montaraz = 1f;
    /// <summary>Longest Cut (m).</summary>
    [Export] public float MaxCutLength = 18f;
    /// <summary>Farthest from the player a stroke touches (m).</summary>
    [Export] public float MaxCutRange = 25f;

    private readonly List<Vector2> _stroke = [];
    private bool _drawing;
    private BodyRig? _rig;
    private readonly List<StrokeHit> _hits = [];
    private ColorRect _tint = null!;
    private Label _label = null!;
    private double _messageTime;
    private double _cooldown;
    private double _failTime;
    private ColorRect _failFlash = null!;

    /// <summary>Where the cursor is, for scenes that draw by themselves: the person's own mouse is left alone. Null in play.</summary>
    public Vector2? Cursor { get; set; }

    private Vector2 CursorAt => Cursor ?? GetViewport().GetMousePosition();

    /// <summary>True while the player is concentrating.</summary>
    public bool Active { get; private set; }

    /// <summary>Real seconds left before the player can concentrate again.</summary>
    public double CooldownLeft => _cooldown;

    /// <summary>What the last finished stroke was recognised as.</summary>
    public StrokeKind LastStroke { get; private set; }

    /// <summary>The stroke as it is seen in the world.</summary>
    public StrokeTrail Trail { get; } = new();

    /// <summary>The way the stroke being drawn would open, on the ground.</summary>
    public CutFootprint Footprint { get; } = new();

    /// <summary>The miasma to come (Read) and the way it is moving.</summary>
    public ForesightView Ahead { get; private set; } = null!;

    public FlowMotes Motes { get; private set; } = null!;

    /// <summary>What it sounds like.</summary>
    public AbilityVoice Voice { get; } = new();

    /// <summary>World segment of the last Cut.</summary>
    public (Vector3 From, Vector3 To) LastCut { get; private set; }

    /// <summary>The last Cut as it was worked out from its stroke.</summary>
    public CutPlan LastPlan { get; private set; }

    public override void _Ready()
    {
        Layer = 80;
        _rig = Player?.GetNodeOrNull<BodyRig>("Visual/Rig");
        _tint = new ColorRect { Name = "Tint", Color = new Color(0.55f, 0.65f, 0.9f, 0.12f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _tint.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _label = new Label { Name = "Message", Position = new Vector2(12f, 0f) };
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 4);
        _label.AddThemeFontSizeOverride("font_size", 18);
        _failFlash = new ColorRect { Name = "FailFlash", MouseFilter = Control.MouseFilterEnum.Ignore, Material = new ShaderMaterial { Shader = new Shader { Code = FailFlashShader } } };
        _failFlash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_tint);
        AddChild(_failFlash);
        AddChild(Trail);
        AddChild(Footprint);
        Ahead = new ForesightView { Name = "Ahead", Miasma = Miasma, Reader = Player };
        Motes = new FlowMotes { Name = "FlowMotes", Miasma = Miasma, Reader = Player };
        AddChild(Ahead);
        AddChild(Voice);
        AddChild(Motes);
        AddChild(_label);
        _tint.Visible = false;
        _failFlash.Visible = false;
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
        if (Active && Broken() is { } why)
        {
            End();
            Fail(why);
        }
        if (Active)
        {
            UpdateRead((float)real);
            DriftCamera((float)real);
            PointAtStroke();
            if (_drawing) UpdatePreview((float)real);
            // Holding the concentration costs: when the power runs out, it breaks.
            if (Power is not null && !Power.TrySpend(HoldCostPerSecond * (float)real))
            {
                End();
                Fail("Aspect power exhausted");
            }
        }
        if (_failTime > 0)
        {
            _failTime -= real;
            float t = (float)Mathf.Clamp(_failTime / FailFlashSeconds, 0.0, 1.0);
            ((ShaderMaterial)_failFlash.Material).SetShaderParameter(StrengthUniform, t);
            if (_failTime <= 0)
            {
                _failFlash.Visible = false;
                if (!Active) Engine.TimeScale = 1.0;
            }
        }
    }

    // A red glow at the screen's edges, fading with `strength`.
    private const string FailFlashShader = @"shader_type canvas_item;
uniform float strength = 0.0;
void fragment() {
    vec2 d = abs(UV - vec2(0.5)) * 2.0;
    float edge = smoothstep(0.55, 1.0, max(d.x, d.y));
    COLOR = vec4(0.85, 0.05, 0.05, edge * 0.75 * strength);
}";

    /// <summary>
    /// A failed concentration: a red flash at the edges and a brief stumble of time, so the player stops trying to
    /// draw and moves the camera instead. The mouse stays with the camera.
    /// </summary>
    private void Fail(string why)
    {
        Say(why);
        _failTime = FailFlashSeconds;
        _failFlash.Visible = true;
        ((ShaderMaterial)_failFlash.Material).SetShaderParameter(StrengthUniform, 1f);
        if (!Active) Engine.TimeScale = FailTimeScale;
    }

    /// <summary>True during the red flash of a failed concentration.</summary>
    public bool Failing => _failTime > 0;

    public override void _Input(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionConcentrate)) Begin();
        else if (@event.IsActionReleased(ActionConcentrate)) End();
        if (!Active) return;

        // While concentrating the mouse draws; the camera must not see these events.
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            if (button.Pressed) StartStroke(button.Position);
            else FinishStroke();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventMouseMotion motion)
        {
            DrawTo(motion.Position);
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
            Fail($"Recovering focus... {_cooldown:0.0} s");
            return false;
        }
        if (Power is not null && Power.Current < HoldCostPerSecond * 0.25f)
        {
            Fail("Not enough aspect power");
            return false;
        }
        Active = true;
        _held = Voice.Held = 0f;
        if (Fog is not null) Fog.Focused = true;
        Motes.Showing = true;
        Voice.Focused = true;
        Voice.Begin();
        if (Ambience is not null) Ambience.Muffled = true;
        if (_rig is not null) _rig.Focusing = true;
        Ahead.Prepare();
        if (Body is not null) Body.Command.Absorbed = true;
        Engine.TimeScale = SlowTimeScale;
        if (Cursor is null)
        {
            Input.MouseMode = Input.MouseModeEnum.Confined;
            Input.WarpMouse(GetViewport().GetVisibleRect().Size * 0.5f);
        }
        _tint.Visible = true;
        _label.Text = "Draw a line to Cut, or wait to Read";
        return true;
    }

    /// <summary>Stops concentrating (the rest before the next one starts); an unfinished stroke is dropped.</summary>
    public void End()
    {
        if (!Active) return;
        Active = false;
        _cooldown = CooldownSeconds;
        Engine.TimeScale = 1.0;
        if (Cursor is null) Input.MouseMode = Input.MouseModeEnum.Captured;
        _tint.Visible = false;
        _drawing = false;
        LowerArm();
        HidePreview();
        if (Fog is not null) Fog.Focused = false;
        Motes.Showing = false;
        Voice.Focused = false;
        if (Ambience is not null) Ambience.Muffled = false;
        Ahead.Seconds = 0f;
        if (Body is not null) Body.Command.Absorbed = false;
        _stroke.Clear();
        _hits.Clear();
        // Let go half way: it comes undone.
        Trail.Finish(StrokeFate.Empty);
        if (_messageTime <= 0) _label.Text = "";
    }

    private MobilityCharacter? Body => _rig?.Character;

    private float _held;

    /// <summary>Holding without drawing: the miasma to come, further ahead the longer one holds. Drawing puts it away.</summary>
    private void UpdateRead(float real)
    {
        if (Body is not null) Body.Command.Absorbed = true;
        Voice.Held += real;
        if (_drawing)
        {
            _held = 0f;
            Ahead.Seconds = 0f;
            return;
        }
        _held += real;
        if (_held < ReadAfter) return;
        Ahead.Seconds = Mathf.Lerp(ReadNear, ReadFar, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, (_held - ReadAfter) / ReadGrows)));
        _label.Text = $"Reading: in {Ahead.Seconds:0} s";
        PlaceLabel();
    }

    /// <summary>Why it cannot go on concentrating, or null: running, jumping, falling and climbing take the mind away.</summary>
    private string? Broken()
    {
        if (Body is not { } body) return null;
        bool runs = body.Command.Sprint && body.Command.Move.LengthSquared() > 0.01f;
        bool flies = body.State == MobilityState.Airborne && Mathf.Abs(body.Velocity.Y) > 1.5f;
        return runs || flies || body.State == MobilityState.Climbing ? "Focus broken" : null;
    }

    /// <summary>The character holds a hand out towards the cursor and, standing still, turns that way.</summary>
    private void PointAtStroke()
    {
        if (_rig is null || (CameraRig?.Camera ?? GetViewport().GetCamera3D()) is not { } camera) return;
        Vector2 cursor = CursorAt;
        Vector3 at = camera.ProjectRayOrigin(cursor) + camera.ProjectRayNormal(cursor) * 9f;
        // The hand goes up to the fog only to draw; until then it is one's own head that is listened to.
        _rig.Reaching = _drawing ? at : null;
        if (_rig.Character is { } character) character.Command.Look = at - character.GlobalPosition;
    }

    private void LowerArm()
    {
        if (_rig is null) return;
        _rig.Reaching = null;
        _rig.Focusing = false;
        if (_rig.Character is { } character) character.Command.Look = Vector3.Zero;
    }

    private void DriftCamera(float realDelta)
    {
        if (CameraRig is null) return;
        Vector2 size = GetViewport().GetVisibleRect().Size;
        Vector2 offset = (CursorAt - size * 0.5f) / (size * 0.5f);
        float yaw = DeadZone(offset.X), pitch = DeadZone(offset.Y);
        CameraRig.Drift(-yaw * DriftYawSpeed * realDelta, -pitch * DriftPitchSpeed * realDelta);
    }

    private float DeadZone(float v)
    {
        float a = Mathf.Abs(v);
        return a <= DriftDeadZone ? 0f : Mathf.Sign(v) * Mathf.Min(1f, (a - DriftDeadZone) / (1f - DriftDeadZone));
    }

    /// <summary>Puts the pen down.</summary>
    public void StartStroke(Vector2 at)
    {
        // Hanging by the hands one can read, but not cut.
        if (!Active || Body?.State == MobilityState.Hanging) return;
        _drawing = true;
        _stroke.Clear();
        _hits.Clear();
        _strokeTime = 0f;
        Trail.Begin();
        AddPoint(at);
    }

    /// <summary>Goes on with the stroke, if the pen is down.</summary>
    public void DrawTo(Vector2 at)
    {
        if (_drawing) AddPoint(at);
    }

    private void AddPoint(Vector2 at)
    {
        if (_stroke.Count > 0 && _stroke[^1].DistanceSquaredTo(at) < 9f) return;
        if (_stroke.Count > 0) Voice.Drawn(_stroke[^1].DistanceTo(at) / GetViewport().GetVisibleRect().Size.Y);
        _stroke.Add(at);
        // What it touches, now: the camera keeps drifting while drawing.
        if (Touch(at) is not { } hit) return;
        _hits.Add(hit);
        if (Camera is { } camera) Trail.Add(camera.GlobalPosition, new Vector3(hit.At.X, hit.At.Y, hit.At.Z));
    }

    /// <summary>Lifts the pen: the stroke does what it is.</summary>
    public void FinishStroke()
    {
        if (!_drawing) return;
        _drawing = false;
        ApplyStroke(_stroke);
    }

    /// <summary>
    /// Recognises a finished stroke (screen points) and performs its ability; either way the concentration ends.
    /// Returns what it was.
    /// </summary>
    public StrokeKind ApplyStroke(IReadOnlyList<Vector2> points)
    {
        System.Numerics.Vector2[] shares = OnScreen(points);
        LastStroke = StrokeShapes.Recognize(shares, _strokeTime);
        if (Cursor is null && _stroke.Count > 0) StrokeRecorder.Keep(LastStroke, _strokeTime, shares);
        if (LastStroke == StrokeKind.Line)
        {
            string? failure = TryCut(points);
            if (failure is null)
            {
                Trail.Finish(LastPlan.Empty ? StrokeFate.Empty : StrokeFate.Struck);
                Strike();
                Say(LastPlan.Empty ? "Cut: nothing there" : "Cut");
            }
            else
            {
                Trail.Finish(StrokeFate.Broken);
                Snap();
                LastStroke = StrokeKind.None;
                Say(failure);
            }
        }
        else if (LastStroke == StrokeKind.None)
        {
            Snap();
            Trail.Finish(StrokeFate.Broken);
            Say("The stroke breaks");
        }
        else
        {
            // Known shapes whose abilities come later: nothing happens and nothing is spent.
            Trail.Finish(StrokeFate.Empty);
            Say($"{LastStroke}: not learnt yet");
        }
        End();
        return LastStroke;
    }

    private void PlaceLabel() => _label.Position = new Vector2(GetViewport().GetVisibleRect().Size.X * 0.5f - _label.Size.X * 0.5f, GetViewport().GetVisibleRect().Size.Y - 70f);

    private void Say(string text)
    {
        PlaceLabel();
        _label.Text = text;
        _messageTime = 1.5;
    }

    private CutStrength _struck = new();

    /// <summary>The body and the sound of a Cut, whether it bites or finds nothing.</summary>
    private void Strike()
    {
        (Vector3 from, Vector3 to) = Trail.Ends;
        _rig?.Slash(from, to, LastPlan.Empty ? 1.6f : 1f);
        Vector3 middle = (LastCut.From + LastCut.To) * 0.5f + Vector3.Up;
        if (LastPlan.Empty)
        {
            Voice.Miss((from + to) * 0.5f);
            return;
        }
        Voice.Cut(LastCut.From + Vector3.Up);
        // Once it lets go, a 3.5 m wall takes about 4 s to close and a thicker one less: a warning two seconds before.
        float tail = 4.15f * Mathf.Pow(3.5f / Mathf.Max(LastPlan.Thickness, 2.7f), 1.3f);
        Voice.WarnIn(_struck.Hold + tail - 2f, middle);
    }

    private void Snap()
    {
        Voice.Snap();
        _rig?.Flinch(Trail.Ends.To);
    }

    /// <summary>Performs the Cut of a straight stroke. Returns null if it happened, or why it did not.</summary>
    private string? TryCut(IReadOnlyList<Vector2> points)
    {
        if (Miasma is null) return "...";
        // Drawn by hand, its points were touched as they were drawn; otherwise (tests) all of them now.
        if (_hits.Count < 2)
        {
            _hits.Clear();
            foreach (Vector2 point in points)
            {
                if (Touch(point) is { } hit) _hits.Add(hit);
            }
        }
        if (PlanCut(points) is not { } plan) return "Too short";
        if (Power is not null && !Power.TrySpend(CutCost(plan.Length))) return "Not enough aspect power";
        Vector3 from = OnGround(plan.From), to = OnGround(plan.To);
        _struck = Miasma.StartCut(from, to, new CutStrength(CutHalfWidth, CutSpeed, CutBurst, CutTurbulence, CutSeconds), Montaraz);
        LastCut = (from, to);
        LastPlan = plan;
        return null;
    }

    private float _strokeTime, _sincePreview;

    /// <summary>Screen points in shares of its height, as <see cref="StrokeShapes"/> reads them.</summary>
    private System.Numerics.Vector2[] OnScreen(IReadOnlyList<Vector2> points)
    {
        float height = GetViewport().GetVisibleRect().Size.Y;
        var shares = new System.Numerics.Vector2[points.Count];
        for (int k = 0; k < shares.Length; k++) shares[k] = new(points[k].X / height, points[k].Y / height);
        return shares;
    }

    /// <summary>While drawing: the way it would open and what it would cost, or nothing if it is not a Cut (yet).</summary>
    private void UpdatePreview(float real)
    {
        _strokeTime += real;
        _sincePreview += real;
        if (_sincePreview < 0.04f) return;
        _sincePreview = 0f;
        if (StrokeShapes.Recognize(OnScreen(_stroke), _strokeTime) != StrokeKind.Line || PlanCut(_stroke) is not { } plan)
        {
            HidePreview();
            return;
        }
        float cost = CutCost(plan.Length);
        Vector2 from = new(plan.From.X, plan.From.Y), to = new(plan.To.X, plan.To.Y);
        Footprint.Show(from, to, new CutStrength(CutHalfWidth).ClearHalf, Power is null || Power.Current >= cost, p => GroundHeight(new Vector3(p.X, 0f, p.Y)));
        if (Power is not null) Power.Preview = cost;
        _label.Text = plan.Empty ? $"Cut  ({cost:0} aspect)  no miasma there" : $"Cut  ({cost:0} aspect)";
        PlaceLabel();
    }

    private void HidePreview()
    {
        Footprint.Visible = false;
        if (Power is not null) Power.Preview = 0f;
    }

    private CutShape Shape => new(MaxCutRange, Longest: MaxCutLength);

    private StrokeAim? Aim => Miasma?.Simulation is { } sim && Fog?.Ambient is { } haze ? new StrokeAim(sim, haze.Top, Fog.Look.ToSight(), Shape) : null;

    private Camera3D? Camera => CameraRig?.Camera ?? GetViewport().GetCamera3D();

    /// <summary>The Cut these screen points would make, from what they touched.</summary>
    private CutPlan? PlanCut(IReadOnlyList<Vector2> points)
    {
        if (Aim is not { } aim || Camera is not { } camera || points.Count < 2) return null;
        Vector2 stroke = (points[^1] - points[0]) / GetViewport().GetVisibleRect().Size.Y;
        Vector3 ahead = -camera.GlobalBasis.Z, eye = camera.GlobalPosition, player = Player?.GlobalPosition ?? eye;
        return aim.Plan(_hits, new(stroke.X, stroke.Y), new(ahead.X, ahead.Z), new(eye.X, eye.Z), new(player.X, player.Z));
    }

    /// <summary>What a point of the screen touches: the miasma one sees there, or the ground or rock behind it. Trunks do not stop it.</summary>
    private StrokeHit? Touch(Vector2 screen)
    {
        if (Aim is not { } aim || Camera is not { } camera) return null;
        Vector3 origin = camera.ProjectRayOrigin(screen), direction = camera.ProjectRayNormal(screen);
        _ray ??= new PhysicsRayQueryParameters3D { CollisionMask = PhysicsLayers.World };
        _ray.From = origin;
        _ray.To = origin + direction * 80f;
        using var hit = camera.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        float solid = hit.Count > 0 ? origin.DistanceTo((Vector3)hit[HitPosition]) : float.MaxValue;
        return aim.Touch(origin.ToNumerics(), direction.ToNumerics(), (Player?.GlobalPosition ?? origin).ToNumerics(), solid);
    }

    private static readonly Variant HitPosition = "position";
    private static readonly StringName StrengthUniform = "strength";
    private PhysicsRayQueryParameters3D? _ray;

    private Vector3 OnGround(System.Numerics.Vector2 at)
    {
        var p = new Vector3(at.X, 0f, at.Y);
        return p with { Y = GroundHeight(p) };
    }

    /// <summary>Aspect power a Cut of this length (m) costs.</summary>
    public float CutCost(float length) => CutBaseCost + CutCostPerMetre * length;

    private float GroundHeight(Vector3 at)
    {
        var sim = Miasma?.Simulation;
        if (sim is null) return at.Y;
        var (x, z) = Simulation.MiasmaGrid.CellOf(new System.Numerics.Vector2(at.X, at.Z));
        x = Mathf.Clamp(x, 0, sim.Grid.Size - 1);
        z = Mathf.Clamp(z, 0, sim.Grid.Size - 1);
        return sim.Grid.Ground[sim.Grid.Index(x, z)];
    }
}
