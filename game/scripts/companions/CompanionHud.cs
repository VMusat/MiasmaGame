using System.Collections.Generic;
using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Companions;

/// <summary>
/// Provisional interface of the companions: the order in force, what the keys do, and a mark on the ground where they
/// were sent. "No way there" when an order cannot be done. When one falls: who, where (at the edge of the screen if out of
/// sight) and how long is left, and how to help from close by.
/// </summary>
public partial class CompanionHud : CanvasLayer
{
    [Export] public CompanionGroup? Group;

    private static readonly Color Amber = new(1f, 0.85f, 0.4f);
    private const float Margin = 70f;
    private static readonly Color Alarm = new(1f, 0.45f, 0.4f);
    private readonly List<Label> _fallen = [];
    private Label _order = null!, _keys = null!, _help = null!, _news = null!, _people = null!;
    private double _newsLeft;
    private MeshInstance3D _mark = null!;
    private double _flash;
    private bool _refused;

    /// <summary>The text shown for the order (for tests).</summary>
    public string OrderText => _order.Text;

    /// <summary>The line about helping, empty when there is nobody to help (for tests).</summary>
    public string HelpText => _help.Visible ? _help.Text : "";

    /// <summary>The last news (who fell, who was lost), empty once gone (for tests).</summary>
    public string NewsText => _news.Visible ? _news.Text : "";

    /// <summary>Is the mark of "go there" on the ground?</summary>
    public bool MarkVisible => _mark.Visible;

    public override void _Ready()
    {
        Layer = 85;
        _order = NewLabel("Order", 20);
        _keys = NewLabel("Keys", 13);
        _keys.Text = "1 Close   2 Keep distance   3 Go there   4 Free";
        _keys.Modulate = new Color(1f, 1f, 1f, 0.6f);
        _people = NewLabel("People", 15);
        _people.VerticalAlignment = VerticalAlignment.Bottom;
        _help = NewLabel("Help", 22);
        _news = NewLabel("News", 26);
        _help.HorizontalAlignment = _news.HorizontalAlignment = HorizontalAlignment.Center;
        _help.Visible = _news.Visible = false;
        _mark = new MeshInstance3D
        {
            Name = "GoMark",
            Mesh = new TorusMesh { InnerRadius = 0.75f, OuterRadius = 0.9f, Rings = 32, RingSegments = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(Amber, 0.8f),
                DisableFog = true,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_mark);
        if (Group is null) return;
        Group.Ordered += OnOrdered;
        Group.StateChanged += OnStateChanged;
        Group.LostTheWay += OnLostTheWay;
        Group.QuirkFound += OnQuirkFound;
        Group.Warned += OnWarned;
        Group.Said += OnSaid;
        Group.PeopleChanged += ShowPeople;
        ShowPeople();
    }

    public override void _ExitTree()
    {
        if (Group is null) return;
        Group.Ordered -= OnOrdered;
        Group.StateChanged -= OnStateChanged;
        Group.LostTheWay -= OnLostTheWay;
        Group.QuirkFound -= OnQuirkFound;
        Group.Warned -= OnWarned;
        Group.Said -= OnSaid;
        Group.PeopleChanged -= ShowPeople;
    }

    private Label NewLabel(string name, int size)
    {
        var label = new Label { Name = name, HorizontalAlignment = HorizontalAlignment.Right };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 4);
        AddChild(label);
        return label;
    }

    private void OnLostTheWay(CompanionBrain who) => Say($"{who.DisplayName}: I see no way across", Amber);

    private void OnSaid(CompanionBrain who, string what)
    {
        _said.Clear(); // this cannot wait
        Say($"{who.DisplayName}: {what}", Amber);
    }

    private void OnQuirkFound(CompanionBrain who) => Say($"{who.DisplayName}: {CompanionSheet.Describe(who.Sheet.Quirk)}", Colors.White);

    /// <summary>"The miasma is coming from the left": as the camera sees it.</summary>
    private void OnWarned(CompanionBrain who, System.Numerics.Vector2 from)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        Vector3 local = camera.GlobalBasis.Inverse() * new Vector3(from.X, 0f, from.Y);
        string where = Mathf.Abs(local.X) > Mathf.Abs(local.Z) ? (local.X > 0f ? "on the right" : "on the left") : local.Z > 0f ? "behind us" : "ahead";
        Say($"{who.DisplayName}: miasma coming, {where}!", Amber);
    }

    /// <summary>Things said wait for the one before; what happens to somebody (<see cref="OnStateChanged"/>) does not.</summary>
    private void Say(string text, Color color)
    {
        if (_said.Count < 4) _said.Enqueue((text, color));
    }

    private readonly Queue<(string Text, Color Color)> _said = [];

    /// <summary>Who they are, in a few words (for tests).</summary>
    public string PeopleText => _people.Text;

    /// <summary>One line each: name, trade and what stands out. Provisional: later the player will talk to them.</summary>
    private void ShowPeople()
    {
        var lines = new List<string>();
        foreach (CompanionBrain m in Group!.Members)
        {
            if (m.Sheet.Trade == CompanionTrade.None) continue;
            lines.Add($"{m.DisplayName} \u00b7 {m.Sheet.Trade} \u00b7 {string.Join(", ", m.Sheet.Words(m.QuirkKnown))}");
        }
        _people.Text = string.Join("\n", lines);
    }

    private void OnStateChanged(CompanionCondition who, CompanionState before)
    {
        string name = who.Brain!.DisplayName;
        (_news.Text, _news.Modulate) = who.Fate.State switch
        {
            CompanionState.Fallen => ($"{name} has fallen", Amber),
            CompanionState.Assimilating => ($"{name} is being assimilated", Alarm),
            CompanionState.Lost => ($"{name}: lost to the miasma", Alarm),
            _ => ($"{name} is up again", Colors.White),
        };
        _newsLeft = 3.5;
        _said.Clear();
    }

    /// <summary>Over each fallen one, or at the edge of the screen on its side: name and seconds left.</summary>
    private void ShowFallen(Vector2 screen)
    {
        while (_fallen.Count < Group!.Conditions.Count)
        {
            Label label = NewLabel($"Fallen{_fallen.Count}", 18);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Size = new Vector2(180f, 26f);
            _fallen.Add(label);
        }
        Camera3D? camera = GetViewport().GetCamera3D();
        for (int k = 0; k < _fallen.Count; k++)
        {
            CompanionCondition who = Group.Conditions[k];
            _fallen[k].Visible = who.Fate.IsDown && camera is not null;
            if (!_fallen[k].Visible) continue;
            bool late = who.Fate.State == CompanionState.Assimilating;
            _fallen[k].Text = $"{who.Brain!.DisplayName}  {Mathf.CeilToInt(who.Fate.SecondsLeft)} s";
            _fallen[k].Modulate = late ? Alarm : Amber;
            Vector3 local = camera!.GlobalTransform.AffineInverse() * (who.Brain.Body!.GlobalPosition + Vector3.Up * 1.1f);
            Vector2 at;
            if (local.Z < -0.1f) at = camera.UnprojectPosition(camera.GlobalTransform * local);
            else at = new Vector2(local.X < 0f ? 0f : screen.X, screen.Y * 0.6f); // behind: on its side
            // The lower limit wins in a window too small for both.
            at = new Vector2(Mathf.Max(Margin + 20f, Mathf.Min(at.X, screen.X - Margin - 20f)), Mathf.Max(Margin, Mathf.Min(at.Y, screen.Y - 2f * Margin)));
            _fallen[k].Position = at - new Vector2(90f, 26f);
        }
    }

    private void ShowHelp(Vector2 screen)
    {
        CompanionCondition? who = Group!.InReach;
        CompanionHelp help = Group.Help;
        _help.Visible = who is not null || help.Kind != HelpKind.None;
        _help.Position = new Vector2(screen.X * 0.5f - 250f, screen.Y * 0.68f);
        _help.Size = new Vector2(500f, 30f);
        if (who is null)
        {
            if (help.Who is not null) _help.Text = Offer(help);
            return;
        }
        string name = who.Brain!.DisplayName;
        if (!who.Fate.CanBeHelped(who.Thickness)) _help.Text = $"Clear the miasma to help {name}";
        else if (who.Fate.Help > 0f) _help.Text = $"Helping {name}  {who.Fate.Help * 100f:0}%";
        else _help.Text = $"Hold E to help {name}";
    }

    /// <summary>The help line (for tests).</summary>
    public string HelpLine => _help.Visible ? _help.Text : "";

    private static string Offer(CompanionHelp help)
    {
        string name = help.Who!.DisplayName;
        if (help.Coming) return $"{name} is coming...";
        string what = help.Kind switch
        {
            HelpKind.PullUp => $"pull {name} up",
            HelpKind.Haul => $"haul {name} up",
            _ => $"lead {name} across",
        };
        return help.Progress > 0f ? $"{char.ToUpper(what[0])}{what[1..]}  {help.Progress * 100f:0}%" : $"Hold E to {what}";
    }

    private void OnOrdered(CompanionOrder order, bool possible)
    {
        _refused = !possible;
        _flash = possible ? 0.6 : 2.0;
    }

    public override void _Process(double delta)
    {
        if (Group is null) return;
        _flash = Mathf.Max(0.0, _flash - delta);
        if (_flash <= 0) _refused = false;
        bool anyone = false;
        foreach (CompanionCondition who in Group.Conditions) anyone |= who.Fate.State != CompanionState.Lost;
        _order.Text = !anyone ? "No companions left" : _refused ? "No way there" : "Companions: " + Describe(Group.Order);
        _order.Modulate = _refused ? new Color(1f, 0.5f, 0.4f) : Colors.White.Lerp(Amber, (float)(_flash / 0.6));
        _mark.Visible = anyone && Group.Order == CompanionOrder.GoThere;
        if (_mark.Visible)
        {
            _mark.GlobalPosition = Group.OrderPoint + Vector3.Up * 0.1f;
            _mark.Scale = Vector3.One * (Group.OrderPointIsNarrow ? 0.5f : 1f);
        }

        Vector2 screen = GetViewport().GetVisibleRect().Size;
        _order.Position = new Vector2(screen.X - 516f, screen.Y - 62f);
        _keys.Position = new Vector2(screen.X - 516f, screen.Y - 32f);
        _people.Position = new Vector2(screen.X - 616f, screen.Y - 116f);
        _people.Size = new Vector2(600f, 48f);
        _order.Size = _keys.Size = new Vector2(500f, 24f);

        ShowFallen(screen);
        ShowHelp(screen);
        _newsLeft -= delta;
        if (_newsLeft <= 0 && _said.TryDequeue(out (string Text, Color Color) next))
        {
            (_news.Text, _news.Modulate) = next;
            _newsLeft = 3.0;
        }
        _news.Visible = _newsLeft > 0;
        _news.Position = new Vector2(screen.X * 0.5f - 300f, screen.Y * 0.16f);
        _news.Size = new Vector2(600f, 36f);
    }

    private static string Describe(CompanionOrder order) => order switch
    {
        CompanionOrder.Close => "close",
        CompanionOrder.KeepDistance => "keep distance",
        CompanionOrder.GoThere => "go there",
        _ => "free",
    };
}
