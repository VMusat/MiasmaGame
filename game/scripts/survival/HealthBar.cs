using Godot;
using MiasmaGame.Companions;

namespace MiasmaGame.Survival;

/// <summary>
/// Provisional life bar, over the other three: what was just lost stays a moment in pale, and the screen's edges redden on
/// the side the wound came from. Under it, the life of the companions, only of those who have lost some.
/// </summary>
public partial class HealthBar : CanvasLayer
{
    [Export] public PlayerHealth? Health;
    [Export] public CompanionGroup? Group;

    private static readonly Color Life = new(0.78f, 0.24f, 0.24f), Low = new(1f, 0.32f, 0.22f), Lost = new(0.95f, 0.85f, 0.75f);
    private const float Width = 220f;
    private ColorRect _back = null!, _lost = null!, _fill = null!;
    private Label _label = null!, _others = null!;
    private TextureRect _left = null!, _right = null!;
    private float _behind = 1f, _flash, _side;

    /// <summary>What it says of the companions, for tests.</summary>
    public string OthersText => _others.Text;

    public override void _Ready()
    {
        Layer = 85;
        _left = Edge(true);
        _right = Edge(false);
        _back = Bar(new Color(0.1f, 0.1f, 0.15f, 0.7f));
        _lost = Bar(Lost);
        _fill = Bar(Life);
        _label = Text("Label");
        _others = Text("Others");
        _others.AddThemeFontSizeOverride("font_size", 14);
        if (Health is not null) Health.Wounded += OnWounded;
    }

    public override void _ExitTree()
    {
        if (Health is not null) Health.Wounded -= OnWounded;
    }

    private void OnWounded(float amount, Vector3 from)
    {
        _flash = 1f;
        _side = GetViewport().GetCamera3D() is { } camera && Health?.Player is { } player
            ? Mathf.Clamp(camera.GlobalBasis.X.Dot((from - player.GlobalPosition).Normalized()), -1f, 1f) : 0f;
    }

    private ColorRect Bar(Color color)
    {
        var bar = new ColorRect { Color = color, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(bar);
        return bar;
    }

    private Label Text(string name)
    {
        var label = new Label { Name = name };
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 4);
        AddChild(label);
        return label;
    }

    private TextureRect Edge(bool left)
    {
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.7f, 0.05f, 0.03f, left ? 0.75f : 0f));
        gradient.SetColor(1, new Color(0.7f, 0.05f, 0.03f, left ? 0f : 0.75f));
        var edge = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = gradient, Width = 64, Height = 4 },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(edge);
        return edge;
    }

    public override void _Process(double delta)
    {
        if (Health is null) return;
        float share = Health.State.Share;
        if (share >= _behind) _behind = share;
        else if (Health.State.SinceHurt > 0.5f) _behind = Mathf.MoveToward(_behind, share, (float)delta * 0.6f);
        _flash = Mathf.MoveToward(_flash, 0f, (float)delta * 1.6f);
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        var at = new Vector2(16f, screen.Y - 192f);
        (_back.Position, _back.Size) = (at, new Vector2(Width, 14f));
        (_lost.Position, _lost.Size) = (at, new Vector2(Width * _behind, 14f));
        (_fill.Position, _fill.Size) = (at, new Vector2(Width * share, 14f));
        _fill.Color = share <= 0.3f ? Low : Life;
        _label.Text = $"Health {Mathf.CeilToInt(Health.State.Current)}";
        _label.Position = at - new Vector2(0f, 24f);
        (_left.Position, _left.Size) = (Vector2.Zero, new Vector2(screen.X * 0.22f, screen.Y));
        (_right.Position, _right.Size) = (new Vector2(screen.X * 0.78f, 0f), new Vector2(screen.X * 0.22f, screen.Y));
        _left.Modulate = new Color(1f, 1f, 1f, _flash * Mathf.Clamp(0.6f - _side, 0f, 1f));
        _right.Modulate = new Color(1f, 1f, 1f, _flash * Mathf.Clamp(0.6f + _side, 0f, 1f));

        string others = "";
        if (Group is not null)
        {
            foreach (CompanionCondition who in Group.Conditions)
            {
                if (who.Fate.Health.Share < 0.995f && who.Brain is { Gone: false }) others += $"{who.Brain.DisplayName} {Mathf.CeilToInt(who.Fate.Health.Current)}   ";
            }
        }
        if (_others.Text != others) _others.Text = others;
        _others.Position = at - new Vector2(0f, 46f);
    }
}
