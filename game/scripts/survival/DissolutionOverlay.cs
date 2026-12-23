using Godot;
using MiasmaGame.Abilities;

namespace MiasmaGame.Survival;

/// <summary>
/// How the player knows the miasma is getting to them (Valentin, 2026-12-21): frost and drained colour creeping in
/// from the screen's edges as dissolution grows (shaders/dissolution_overlay.gdshader), and a provisional bar over
/// the aspect bar, to be removed once the world's own warnings work. Level 2 (losing track of time): both bars
/// flicker and now and then show false values. At assimilation the screen goes grey and says so.
/// </summary>
public partial class DissolutionOverlay : CanvasLayer
{
    [Export] public DissolutionMeter? Meter;
    [Export] public AspectPower? Power;
    /// <summary>How unreliable the interface gets at level 2 and beyond (0..1).</summary>
    [Export] public float Unreliability = 0.6f;

    private ColorRect _effect = null!;
    private ShaderMaterial _material = null!;
    private ProgressBar _bar = null!;
    private Label _label = null!, _end = null!;
    private readonly RandomNumberGenerator _random = new() { Seed = 11 };
    private double _untilNextLie;
    private float _shown;
    private static readonly StringName Amount = "amount", Fade = "fade";

    /// <summary>The amount the screen effect shows (0..1), for tests.</summary>
    public float EffectAmount { get; private set; }

    /// <summary>True while the dissolution bar shows a false value.</summary>
    public bool Lying { get; private set; }

    public override void _Ready()
    {
        Layer = 80; // under the HUD bars (aspect 85)
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/dissolution_overlay.gdshader") };
        _effect = new ColorRect { Name = "Effect", Material = _material, MouseFilter = Control.MouseFilterEnum.Ignore };
        _effect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_effect);

        _bar = new ProgressBar { Name = "Bar", MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false };
        _bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.82f, 0.86f, 0.92f) });
        _bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.1f, 0.1f, 0.15f, 0.7f) });
        _label = new Label { Name = "Label", Text = "Dissolution" };
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 4);
        _end = new Label { Name = "End", Text = "Assimilated", HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
        _end.AddThemeFontSizeOverride("font_size", 48);
        _end.AddThemeColorOverride("font_color", new Color(0.92f, 0.94f, 0.98f));
        AddChild(_bar);
        AddChild(_label);
        AddChild(_end);
    }

    public override void _Process(double delta)
    {
        if (Meter is null) return;
        float value = Meter.State.Value;
        EffectAmount = Meter.Ending ? 1f : value;
        _material.SetShaderParameter(Amount, EffectAmount);
        _material.SetShaderParameter(Fade, Meter.EndFade);
        _end.Visible = Meter.Ending && Meter.EndFade > 0.5f;
        if (_end.Visible) _end.Text = Meter.EndText;

        float unreliability = Meter.State.Level >= 2 && !Meter.Ending ? Unreliability : 0f;
        if (Power is not null) Power.Unreliability = unreliability;
        _untilNextLie -= delta;
        if (_untilNextLie <= 0)
        {
            _untilNextLie = _random.RandfRange(0.3f, 1.2f);
            Lying = unreliability > 0f && _random.Randf() < unreliability;
            _shown = Lying ? Mathf.Clamp(value + _random.RandfRange(-0.3f, 0.3f), 0f, 1f) : value;
            float alpha = Lying && _random.Randf() < 0.5f ? 0.35f : 1f;
            _bar.Modulate = _label.Modulate = new Color(1f, 1f, 1f, alpha);
        }
        float shown = Lying ? _shown : value;
        _bar.Value = shown;
        _label.Text = Meter.State.Inside ? $"Dissolution {shown * 100f:0}%  (inside)" : $"Dissolution {shown * 100f:0}%";

        Vector2 screen = GetViewport().GetVisibleRect().Size;
        _bar.Position = new Vector2(16f, screen.Y - 84f);
        _bar.Size = new Vector2(220f, 14f);
        _label.Position = new Vector2(16f, screen.Y - 108f);
        _end.Position = new Vector2(0f, screen.Y * 0.42f);
        _end.Size = new Vector2(screen.X, 60f);
    }
}
