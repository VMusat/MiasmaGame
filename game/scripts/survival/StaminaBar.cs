using Godot;
using MiasmaGame.Characters;

namespace MiasmaGame.Survival;

/// <summary>Provisional stamina bar, over the other two. Red while out of breath, and a blink when an effort needs more.</summary>
public partial class StaminaBar : CanvasLayer
{
    [Export] public MobilityCharacter? Player;

    private static readonly Color Fresh = new(0.62f, 0.78f, 0.42f), Winded = new(0.85f, 0.35f, 0.25f);
    private ProgressBar _bar = null!;
    private Label _label = null!;
    private StyleBoxFlat _fill = null!;

    public override void _Ready()
    {
        Layer = 85;
        _bar = new ProgressBar { Name = "Bar", MaxValue = 1.0, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(220f, 14f) };
        _fill = new StyleBoxFlat { BgColor = Fresh };
        _bar.AddThemeStyleboxOverride("fill", _fill);
        _bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.1f, 0.1f, 0.15f, 0.7f) });
        _label = new Label { Name = "Label", Text = "Stamina" };
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 4);
        AddChild(_bar);
        AddChild(_label);
    }

    public override void _Process(double delta)
    {
        if (Player is null) return;
        var stamina = Player.Stamina;
        _bar.Value = stamina.Share;
        // Hanging without enough to pull up counts as out of breath: the player has to know.
        bool short_ = stamina.Winded || Player.State == MobilityState.Hanging && Player.Hold.Phase != HoldPhase.Pulling && !stamina.Has(Player.PullStamina);
        _fill.BgColor = short_ ? Winded : Fresh;
        _label.Text = short_ ? "Stamina: out of breath" : "Stamina";
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        _bar.Position = new Vector2(16f, screen.Y - 138f);
        _bar.Size = new Vector2(220f, 14f);
        _label.Position = new Vector2(16f, screen.Y - 162f);
    }
}
