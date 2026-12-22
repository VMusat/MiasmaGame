using Godot;
using MiasmaGame.Characters;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Companions;

public enum HelpKind
{
    None,
    /// <summary>Hanging from an edge or a log: give a hand up.</summary>
    PullUp,
    /// <summary>Below something it cannot climb: haul it up from the top.</summary>
    Haul,
    /// <summary>Sees no way across a log: take it over.</summary>
    Lead,
}

/// <summary>
/// The rescue key next to somebody on their feet (Valentin, 2026-12-22). Finds who could use a hand and what for, counts
/// how long the key is held, and does it. The fallen come first and are not dealt with here.
/// </summary>
public sealed class CompanionHelp(CompanionGroup group)
{
    private const float PullReach = 1.9f, HaulUpTo = 2.6f, HaulFrom = 0.45f, CallReach = 7f, LeadReach = 2.2f;

    private float _held;

    public HelpKind Kind { get; private set; }
    public CompanionBrain? Who { get; private set; }
    /// <summary>0..1.</summary>
    public float Progress { get; private set; }
    /// <summary>Hauling: it is still on its way to the foot of the wall.</summary>
    public bool Coming { get; private set; }
    /// <summary>Where the player's hands go.</summary>
    public Vector3? HandsAt { get; private set; }

    private static float Seconds(HelpKind kind) => kind switch { HelpKind.PullUp => 0.7f, HelpKind.Haul => 0.5f, _ => 0.4f };

    public void Update(float dt, bool busy, bool held)
    {
        HelpKind before = Kind;
        CompanionBrain? whoBefore = Who;
        Kind = HelpKind.None;
        Who = null;
        HandsAt = null;
        Coming = false;
        MobilityCharacter? leader = group.Leader;
        Vector3 edge = default, outward = default, foot = default;
        if (!busy && leader is { State: MobilityState.Grounded })
        {
            float nearest = float.MaxValue;
            foreach (CompanionBrain m in group.Members)
            {
                if (!m.Active || m.Gone || m.Body is null) continue;
                HelpKind kind = Need(leader, m, out Vector3 e, out Vector3 o, out Vector3 f, out float distance);
                // Somebody hanging cannot wait.
                float urgency = distance + (kind == HelpKind.PullUp ? 0f : 100f);
                if (kind == HelpKind.None || urgency >= nearest) continue;
                nearest = urgency;
                (Kind, Who, edge, outward, foot) = (kind, m, e, o, f);
            }
        }
        if (Kind != before || Who != whoBefore || !held) _held = 0f;
        Progress = 0f;
        if (Who is null || !held) return;
        if (Kind is HelpKind.PullUp or HelpKind.Haul) HandsAt = edge;
        if (Kind == HelpKind.Haul && FlatDistance(Who.Body!.GlobalPosition, foot) > 0.9f)
        {
            Coming = true;
            Who.Call(foot);
            return;
        }
        _held += dt;
        Progress = Mathf.Min(1f, _held / Seconds(Kind));
        if (Progress < 1f) return;
        _held = 0f;
        switch (Kind)
        {
            case HelpKind.PullUp: Who.Body!.PullFromAbove(); break;
            case HelpKind.Haul: Who.Body!.HaulUp(edge - outward * 0.55f, edge, outward); break;
            case HelpKind.Lead: Who.BeLed(true); break;
        }
    }

    private HelpKind Need(MobilityCharacter leader, CompanionBrain who, out Vector3 edge, out Vector3 outward, out Vector3 foot, out float distance)
    {
        Vector3 me = leader.GlobalPosition, it = who.Body!.GlobalPosition;
        edge = outward = foot = default;
        distance = FlatDistance(me, it);
        if (who.Body.State == MobilityState.Hanging)
        {
            edge = who.Body.Hold.Edge;
            distance = FlatDistance(me, edge);
            return who.Body.Hold.Phase == HoldPhase.Holding && distance < PullReach && Mathf.Abs(me.Y - edge.Y) < 0.8f ? HelpKind.PullUp : HelpKind.None;
        }
        if (who.Body.State != MobilityState.Grounded) return HelpKind.None;
        float up = me.Y - it.Y;
        if (up is > HaulFrom and <= HaulUpTo && up > who.Stats.Climb - 0.05f && distance < CallReach && distance > 0.1f)
        {
            // From the edge nearest to it, if the player stands by one.
            outward = ((it - me) with { Y = 0f }).Normalized();
            if (leader.Footing.FindEdge(me, outward, 1.3f, out edge))
            {
                foot = edge + outward * 0.5f;
                foot.Y = it.Y;
                return HelpKind.Haul;
            }
        }
        return who.WouldBeLed && distance < LeadReach && Mathf.Abs(up) < 1f && group.LogNear(it, 5f) ? HelpKind.Lead : HelpKind.None;
    }

    private static float FlatDistance(Vector3 a, Vector3 b) => NVector2.Distance(new NVector2(a.X, a.Z), new NVector2(b.X, b.Z));
}
