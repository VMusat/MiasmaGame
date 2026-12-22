namespace MiasmaGame.Simulation.Bodies;

public enum WeightAction
{
    None,
    /// <summary>A landing that bends the knees and costs a moment.</summary>
    Heavy,
    /// <summary>A hard landing: down on the hands, then up again.</summary>
    Hands,
    /// <summary>A hard landing with speed: rolls over and keeps going.</summary>
    Roll,
    /// <summary>Running, a foot caught on something.</summary>
    Stumble,
    /// <summary>Running down something steep, the feet go ahead.</summary>
    Slip,
}

/// <summary>
/// What the body's weight does to its movement (Valentin, 2026-12-22): landings, stumbles, slips. Always for a reason
/// the player can see and avoid, never by chance; walking, only high falls count. No damage.
/// </summary>
public sealed class Weight
{
    /// <summary>Metres fallen: below this nothing happens (a jump is 1.2).</summary>
    public float HeavyFrom { get; set; } = 1.5f;
    public float HardFrom { get; set; } = 2.4f;
    /// <summary>Landing hard at least this fast, it rolls.</summary>
    public float RollSpeed { get; set; } = 3.8f;
    /// <summary>Running at least this fast, steps this high trip it.</summary>
    public float StumbleSpeed { get; set; } = 5.6f;
    public float StumbleRise { get; set; } = 0.22f;
    /// <summary>Running down at least this steep for a while, it slips.</summary>
    public float SlipDegrees { get; set; } = 30f;
    public float SlipAfter { get; set; } = 0.6f;
    /// <summary>Seconds between one stumble or slip and the next.</summary>
    public float Respite { get; set; } = 5f;

    private float _time, _length, _respite, _steep;

    public WeightAction Action { get; private set; }
    /// <summary>0..1 through it.</summary>
    public float Progress => Action == WeightAction.None ? 0f : Math.Clamp(_time / _length, 0f, 1f);
    /// <summary>Of each kind so far.</summary>
    public int[] Counts { get; } = new int[6];

    /// <summary>What is left of the speed asked for.</summary>
    public float Pace => Action switch
    {
        WeightAction.Heavy => 0.45f + 0.55f * Progress,
        WeightAction.Hands => Progress < 0.6f ? 0.05f : (Progress - 0.6f) / 0.4f,
        WeightAction.Stumble => 0.5f + 0.4f * Progress,
        _ => 1f,
    };

    /// <summary>It goes where it was going, whatever is asked for.</summary>
    public bool Committed => Action is WeightAction.Roll or WeightAction.Slip;
    /// <summary>Cannot jump yet.</summary>
    public bool Down => Action == WeightAction.Hands && Progress < 0.6f || Action == WeightAction.Roll && Progress < 0.85f;

    public void Reset()
    {
        Action = WeightAction.None;
        _respite = _steep = 0f;
    }

    private void Begin(WeightAction action, float seconds)
    {
        Action = action;
        _time = 0f;
        _length = seconds;
        Counts[(int)action]++;
    }

    public void Landed(float fallen, float speed)
    {
        if (fallen >= HardFrom) Begin(speed >= RollSpeed ? WeightAction.Roll : WeightAction.Hands, speed >= RollSpeed ? 0.65f : 0.95f);
        else if (fallen >= HeavyFrom) Begin(WeightAction.Heavy, 0.35f);
    }

    /// <summary>A step up that much, at that speed.</summary>
    public void Stepped(float rise, float speed)
    {
        if (Action != WeightAction.None || _respite > 0f || rise < StumbleRise || speed < StumbleSpeed) return;
        Begin(WeightAction.Stumble, 0.55f);
        _respite = Respite;
    }

    /// <param name="downhill">Degrees it is going down (negative = up).</param>
    public void Update(float dt, float downhill, float speed)
    {
        _respite = MathF.Max(0f, _respite - dt);
        if (Action != WeightAction.None)
        {
            _time += dt;
            if (_time >= _length) Action = WeightAction.None;
        }
        _steep = downhill >= SlipDegrees && speed >= StumbleSpeed ? _steep + dt : 0f;
        if (_steep < SlipAfter || Action != WeightAction.None || _respite > 0f) return;
        Begin(WeightAction.Slip, 0.8f);
        _respite = Respite;
        _steep = 0f;
    }

    /// <summary>Walking up something steep takes longer.</summary>
    public static float Uphill(float downhill) => 1f - 0.3f * Math.Clamp((-downhill - 18f) / 27f, 0f, 1f);
}
