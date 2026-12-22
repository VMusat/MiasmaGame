using System.Text;
using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Miasma;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Debug overlay toggled with the toggle_debug action (F1): frame rate, frame time, the character's speed, state,
/// step-ups and climbs, position, and the camera's distance and shoulder. Lets Valentin report what happens with data.
/// </summary>
public partial class DebugHud : CanvasLayer
{
    private static readonly StringName ActionToggle = "toggle_debug";

    [Export] public MobilityCharacter? Character;
    [Export] public ThirdPersonCamera? CameraRig;
    [Export] public MiasmaSystem? Miasma;
    /// <summary>Seconds between text updates (the text itself allocates, so not every frame).</summary>
    [Export] public float RefreshSeconds = 0.1f;

    private Label _label = null!;
    private readonly StringBuilder _text = new(256);
    private double _sinceRefresh;
    private double _worstFrameMs;

    /// <summary>The text currently shown (for tests).</summary>
    public string Text => _label.Text;

    public override void _Ready()
    {
        Layer = 100;
        _label = new Label
        {
            Name = "Text",
            Position = new Vector2(12f, 10f),
        };
        _label.AddThemeColorOverride("font_color", Colors.White);
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 4);
        _label.AddThemeFontSizeOverride("font_size", 16);
        AddChild(_label);
        Visible = false;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionToggle)) Visible = !Visible;
    }

    public override void _Process(double delta)
    {
        double frameMs = delta * 1000.0;
        if (frameMs > _worstFrameMs) _worstFrameMs = frameMs;
        _sinceRefresh += delta;
        if (!Visible || _sinceRefresh < RefreshSeconds) return;
        _sinceRefresh = 0;
        Refresh(frameMs);
        _worstFrameMs = 0;
    }

    /// <summary>Rebuilds the text now.</summary>
    public void Refresh(double frameMs)
    {
        _text.Clear();
        _text.Append($"FPS {Engine.GetFramesPerSecond():0}   frame {frameMs:0.0} ms (worst {_worstFrameMs:0.0})\n");
        if (Character is not null)
        {
            Vector3 v = Character.Velocity;
            float speed = new Vector2(v.X, v.Z).Length();
            Vector3 p = Character.GlobalPosition;
            _text.Append($"Speed {speed:0.0} m/s   vertical {v.Y:0.0} m/s   {Character.State}\n");
            _text.Append($"Step-ups {Character.StepUpCount}   climbs {Character.ClimbCount}   tick {Character.LastTickMicroseconds:0} us\n");
            _text.Append($"Position {p.X:0.0}, {p.Y:0.00}, {p.Z:0.0}\n");
        }
        if (CameraRig is not null)
        {
            _text.Append($"Camera [{CameraRig.Tuning.Name}]  {CameraRig.CurrentDistance:0.0} m (zoom {CameraRig.ZoomDistance:0.0} m, head {CameraRig.HeadDistance:0.0} m)   " +
                         $"{(CameraRig.Side > 0 ? "right" : "left")} shoulder   swing {CameraRig.SwingDegrees:0}°   slide {CameraRig.Slide:0.0} m");
            if (CameraRig.PlayerLooking) _text.Append("   MOUSE");
            if (CameraRig.HeadOccluded) _text.Append("   HIDDEN");
            _text.Append('\n');
        }
        if (Miasma?.Simulation is { } sim)
        {
            float here = Character is null ? 0f : Miasma.DensityAt(Character.GlobalPosition);
            _text.Append($"Miasma {sim.Mass():0} m³  max {sim.MaxDensity():0.00} m  here {here:0.00} m   " +
                         $"step {Miasma.StepMilliseconds:0.00} ms   time ×{Miasma.TimeScale:0}\n");
        }
        _text.Append("F1 hide   F2 camera candidate   Q shoulder   Wheel zoom   Shift run   Ctrl steady   Esc free mouse\n" +
                     "Hold F concentrate, then draw a straight line with the left button: Cut\n" +
                     "F3 miasma map   F4 miasma time   F6 release miasma   F7 reset miasma   F8 miasma layer   F9 other companions   F10 next level");
        _label.Text = _text.ToString();
    }
}
