using Godot;
using MiasmaGame.Simulation.Bodies;

namespace MiasmaGame.Characters;

public enum FootingEvent
{
    None,
    /// <summary>Balance lost: over it goes, towards <see cref="Footing.Outward"/>.</summary>
    Fell,
    /// <summary>Asked to climb down over the edge.</summary>
    Lower,
}

/// <summary>
/// Weight near a drop (Valentin, 2026-12-22): an edge stops whoever walks into it, half over it, until the key is let
/// go and pressed again; running into one skids and leans much further; on a log one keeps balance. Changes where the
/// character wants to go; the character itself does the moving.
/// </summary>
public sealed class Footing(MotionProbe probe)
{
    /// <summary>How far from the edge it stops: the toes stick out.</summary>
    private const float StopShort = 0.2f;

    private readonly EdgeSense _sense = new(probe);
    private bool _atEdge, _released, _wasSteady, _passing;
    private float _edgeLean, _commit;

    public Balance Balance { get; } = new();
    public float Drop { get => _sense.Drop; set => _sense.Drop = value; }
    public float CarefulSpeed { get; set; } = 2f;
    /// <summary>Of the usual speed, on something narrow without taking care.</summary>
    public float NarrowSpeed { get; set; } = 0.75f;
    public float SkidDeceleration { get; set; } = 20f;
    public float FastFrom { get; set; } = 5.2f;
    /// <summary>Leaning over an edge after skidding: how fast it goes on while still pushing (1/s).</summary>
    public float EdgeFall { get; set; } = 0.42f;

    /// <summary>On a log or the like, a drop on both sides.</summary>
    public bool Narrow { get; private set; }
    /// <summary>Stopped at an edge.</summary>
    public bool AtEdge => _atEdge;
    public bool Skidding { get; private set; }
    /// <summary>Towards the drop it stands at, or has just lost its balance to.</summary>
    public Vector3 Outward { get; private set; }
    /// <summary>How far over it leans and where to, horizontal, length 0..1.</summary>
    public Vector3 Lean { get; private set; }
    /// <summary>Speed it came with, before the skid.</summary>
    public float CameWith { get; private set; }

    /// <summary>A hand on a trunk or a rock: nobody falls holding on (set every tick before <see cref="Guide"/>).</summary>
    public bool Held { get; set; }

    public void Reset()
    {
        Balance.Reset();
        Narrow = Skidding = _atEdge = _released = _passing = false;
        _edgeLean = _commit = 0f;
        Lean = Vector3.Zero;
    }

    /// <summary>Something else (a companion's nerves) decides that it falls, and where to.</summary>
    public void FaceDrop(Vector3 outward) => Outward = outward;

    /// <summary>The edge in a direction, for hands to reach down from; false if the ground goes on.</summary>
    public bool FindEdge(Vector3 feet, Vector3 direction, float within, out Vector3 edge)
        => _sense.Distance(feet, direction, within, 0.3f, out edge) < within - 0.01f;

    /// <summary>The edge itself in the direction it falls, for the hands.</summary>
    public Vector3 EdgePoint(Vector3 feet)
    {
        _sense.Distance(feet, Outward, 0.9f, 0.25f, out Vector3 last);
        return last;
    }

    /// <param name="wish">Direction and amount asked for, 0..1.</param>
    /// <param name="desired">Speed asked for; changed here.</param>
    /// <param name="horizontal">Speed it has; cut short when braking.</param>
    public FootingEvent Guide(Vector3 feet, Vector3 wish, bool steady, float dt, ref Vector3 desired, ref Vector3 horizontal)
    {
        if (steady) desired = desired.LimitLength(CarefulSpeed);
        _sense.Look(feet);
        bool pressedSteady = steady && !_wasSteady;
        _wasSteady = steady;
        Narrow = _sense.Narrow;
        if (Narrow)
        {
            LeaveEdge();
            return OnNarrow(feet, wish, steady, dt, ref desired, ref horizontal);
        }
        Balance.Relax(dt);
        FootingEvent happened = AtDrop(feet, wish, steady, pressedSteady, dt, ref desired, ref horizontal);
        if (happened != FootingEvent.Fell) Lean = _atEdge ? Outward * _edgeLean : _sense.Side * Balance.Lean;
        return happened;
    }

    private FootingEvent OnNarrow(Vector3 feet, Vector3 wish, bool steady, float dt, ref Vector3 desired, ref Vector3 horizontal)
    {
        Vector3 side = _sense.Side, along = Vector3.Up.Cross(side);
        float aside = wish.Dot(side), ahead = wish.Dot(along);
        // Looking a little to one side is not leaning.
        float counter = Mathf.Sign(aside) * Mathf.Clamp((Mathf.Abs(aside) - 0.36f) / 0.34f, 0f, 1f);
        Balance.Update(dt, horizontal.Dot(along), counter, steady || Held);
        Lean = side * Balance.Lean;
        if (Balance.Lost)
        {
            Outward = side * Mathf.Sign(Balance.Lean);
            return FootingEvent.Fell;
        }
        // Along it, and back to its middle.
        float left = _sense.Distance(feet, -side, 0.6f, 0.3f, out _), right = _sense.Distance(feet, side, 0.6f, 0.3f, out _);
        float back = Mathf.Clamp((right - left) * 2f, -0.8f, 0.8f);
        float speed = desired.Length();
        float wanted = Mathf.Abs(ahead) < 0.25f || speed < 1e-3f ? 0f : ahead * speed / Mathf.Max(wish.Length(), 1e-3f) * (steady ? 1f : NarrowSpeed);
        desired = along * wanted + side * back;
        // Sideways speed is lost at once: it is keeping its feet on it.
        horizontal = along * horizontal.Dot(along) + side * back;
        return FootingEvent.None;
    }

    private FootingEvent AtDrop(Vector3 feet, Vector3 wish, bool steady, bool pressedSteady, float dt, ref Vector3 desired, ref Vector3 horizontal)
    {
        float speed = horizontal.Length();
        Skidding = false;
        if (!_sense.Near)
        {
            _passing = false;
            LeaveEdge();
            if (speed < FastFrom) return FootingEvent.None;
            // Running: sees it coming a couple of steps ahead.
            Vector3 way = horizontal / speed;
            float ahead = _sense.Distance(feet, way, Mathf.Min(1.8f, speed * speed / (2f * SkidDeceleration) + 0.45f), _sense.Drop, out _);
            Brake(way, ahead, ref desired, ref horizontal, SkidDeceleration);
            return FootingEvent.None;
        }
        if (_passing) return FootingEvent.None;

        Outward = _sense.Outward == Vector3.Zero ? (wish == Vector3.Zero ? Outward : wish.Normalized()) : _sense.Outward;
        float distance = _sense.Distance(feet, Outward, 0.7f, _sense.Drop, out _);
        Brake(Outward, distance, ref desired, ref horizontal, CameWith > 0f ? SkidDeceleration : 30f);
        float towards = wish.Dot(Outward);
        if (distance > StopShort + 0.12f || !_atEdge && towards < 0.3f)
        {
            if (distance > StopShort + 0.2f && speed < FastFrom)
            {
                float came = CameWith;
                LeaveEdge();
                if (towards > 0.3f) CameWith = came; // still sliding towards it
            }
            return FootingEvent.None;
        }
        if (!_atEdge)
        {
            _atEdge = true;
            _released = false;
            _commit = 0f;
            _edgeLean = CameWith > 0f ? 0.65f : 0.15f;
        }
        bool pushing = towards > 0.45f;
        if (wish.LengthSquared() < 0.04f) _released = true;

        if (pushing && !steady && !Held && CameWith > 0f && !_released) _edgeLean += EdgeFall * dt;
        else if (pushing) _edgeLean = Mathf.MoveToward(_edgeLean, 0.4f, 1.5f * dt);
        else
        {
            _edgeLean = Mathf.MoveToward(_edgeLean, 0f, (steady || towards < -0.2f ? 2.5f : 0.9f) * dt);
            if (_edgeLean < 0.25f) CameWith = 0f;
        }
        if (_edgeLean >= 1f)
        {
            Lean = Outward;
            return FootingEvent.Fell;
        }
        if (!pushing || !_released && !pressedSteady)
        {
            _commit = 0f;
            return FootingEvent.None;
        }
        if (steady) return FootingEvent.Lower;
        // A moment over the drop, so that a tap is not a jump.
        if ((_commit += dt) > 0.15f) Pass();
        return FootingEvent.None;
    }

    /// <summary>Goes over the edge on purpose: nothing stops it until it is on firm ground again.</summary>
    public void Pass()
    {
        LeaveEdge();
        _passing = true;
    }

    private void LeaveEdge()
    {
        _atEdge = _released = false;
        _edgeLean = _commit = 0f;
        CameWith = 0f;
    }

    /// <summary>No faster towards the edge than it can still stop before it.</summary>
    private void Brake(Vector3 way, float distance, ref Vector3 desired, ref Vector3 horizontal, float deceleration)
    {
        float most = Mathf.Sqrt(2f * deceleration * Mathf.Max(0f, distance - StopShort));
        float going = horizontal.Dot(way);
        if (going > most)
        {
            if (going > FastFrom) CameWith = Mathf.Max(CameWith, going);
            Skidding = CameWith > 0f;
            horizontal -= way * (going - most);
        }
        float asked = desired.Dot(way);
        if (asked > most) desired -= way * (asked - most);
    }
}
