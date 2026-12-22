using Godot;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;

namespace MiasmaGame.Companions;

/// <summary>
/// The miasma on a companion: feeds its <see cref="CompanionFate"/> (core) every physics tick with the miasma where it
/// stands, stops its mind while it is down, and makes it look for a way out when it is dissolving (unless told to stay
/// close). The group tells it when the player is helping.
/// </summary>
public partial class CompanionCondition : Node
{
    [Export] public CompanionBrain? Brain;

    private CompanionGroup? _group;

    public CompanionFate Fate { get; private set; } = new();

    /// <summary>The miasma's thickness where it is (m), at the last tick.</summary>
    public float Thickness { get; private set; }

    /// <summary>Set by the group while the player holds the rescue key next to it.</summary>
    public bool Helped { get; set; }

    public void Join(CompanionGroup group)
    {
        _group = group;
        CompanionTuning t = group.Tuning;
        Fate = new CompanionFate(new CompanionFateSettings(t.RescueSeconds, t.AssimilationSeconds, t.HelpSeconds, t.HelpThickness, t.RescuedAt));
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_group?.Miasma is null || Brain?.Body is null) return;
        CompanionState before = Fate.State;
        MiasmaContact contact = _group.Miasma.ContactAt(Brain.Body.GlobalPosition);
        Thickness = contact.Thickness;
        Fate.Update(contact.Thickness, contact.FeetAboveGround, (float)delta, Helped);
        Brain.Active = Fate.State == CompanionState.Standing;
        UpdateWantsOut();
        if (Fate.State != before) _group.OnStateChanged(this, before);
    }

    /// <summary>
    /// Past a point it leaves by itself and stays out until it has recovered a bit, or the player is getting far.
    /// </summary>
    private void UpdateWantsOut()
    {
        Dissolution d = Fate.Dissolution;
        CompanionTuning t = _group!.Tuning;
        if (!Brain!.Active || Brain.Order == CompanionOrder.Close) Brain.WantsOut = false;
        else if (d.Inside && d.Value >= t.LeavesAt) Brain.WantsOut = true;
        else if (d.Value < t.LeavesAt * 0.6f) Brain.WantsOut = false;
        else if (!d.Inside && System.Numerics.Vector2.Distance(Brain.Position2D, _group.LeaderPosition) > 10f) Brain.WantsOut = false;
    }
}
