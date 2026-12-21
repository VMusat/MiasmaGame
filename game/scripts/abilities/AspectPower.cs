using Godot;
using MiasmaGame.Miasma;

namespace MiasmaGame.Abilities;

/// <summary>
/// Aspect power (Valentin, 2026-12-21): what the soul's aspect gives to concentrate against the miasma. It does not
/// come back with time: each expedition carries a limited amount, refilled only in specific places (camps, certain
/// clearings) or with certain items and substances. For now the safe place is the clearing: where determination is
/// high under the player, it refills. Shown as a bar at the bottom left.
/// </summary>
public partial class AspectPower : CanvasLayer
{
    [Export] public float Max = 100f;
    /// <summary>Refill per second while standing in a safe place.</summary>
    [Export] public float RefillPerSecond = 15f;
    /// <summary>Determination under the player (0..1) from which a place counts as safe.</summary>
    [Export] public float SafeDetermination = 0.8f;
    [Export] public MiasmaSystem? Miasma;
    [Export] public Node3D? Player;

    private ProgressBar _bar = null!;
    private Label _label = null!;

    public float Current { get; private set; }

    /// <summary>True while the player stands where it refills.</summary>
    public bool InSafePlace { get; private set; }

    public override void _Ready()
    {
        Layer = 85;
        Current = Max;
        _bar = new ProgressBar { Name = "Bar", MinValue = 0, MaxValue = Max, ShowPercentage = false, CustomMinimumSize = new Vector2(220f, 14f) };
        var fill = new StyleBoxFlat { BgColor = new Color(0.75f, 0.7f, 0.95f) };
        var back = new StyleBoxFlat { BgColor = new Color(0.1f, 0.1f, 0.15f, 0.7f) };
        _bar.AddThemeStyleboxOverride("fill", fill);
        _bar.AddThemeStyleboxOverride("background", back);
        _label = new Label { Name = "Label", Text = "Aspect" };
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 4);
        AddChild(_bar);
        AddChild(_label);
        Refresh();
    }

    /// <summary>Spends power if there is enough. Returns false (and spends nothing) otherwise.</summary>
    public bool TrySpend(float amount)
    {
        if (Current < amount) return false;
        Current -= amount;
        Refresh();
        return true;
    }

    public void Refill(float amount)
    {
        Current = Mathf.Min(Max, Current + amount);
        Refresh();
    }

    public override void _Process(double delta)
    {
        InSafePlace = IsSafeHere();
        if (InSafePlace && Current < Max) Refill(RefillPerSecond * (float)delta);
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        _bar.Position = new Vector2(16f, screen.Y - 30f);
        _bar.Size = new Vector2(220f, 14f);
        _label.Position = new Vector2(16f, screen.Y - 54f);
    }

    private bool IsSafeHere()
    {
        var sim = Miasma?.Simulation;
        if (sim is null || Player is null) return false;
        Vector3 p = Player.GlobalPosition;
        var (x, z) = Simulation.MiasmaGrid.CellOf(new System.Numerics.Vector2(p.X, p.Z));
        return sim.Grid.Contains(x, z) && sim.Grid.Determination[sim.Grid.Index(x, z)] >= SafeDetermination;
    }

    private void Refresh()
    {
        if (_bar is null) return;
        _bar.Value = Current;
        _label.Text = InSafePlace ? $"Aspect {Current:0}/{Max:0}  (refilling)" : $"Aspect {Current:0}/{Max:0}";
    }
}
