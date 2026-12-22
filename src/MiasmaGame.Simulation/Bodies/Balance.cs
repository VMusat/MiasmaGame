namespace MiasmaGame.Simulation.Bodies;

/// <summary>
/// Keeping upright on something narrow (Valentin, 2026-12-22): a rule of the game, not of the animation. The body is a
/// pole standing on its foot: the further it leans, the faster it goes; every step pushes it a little; the player leans
/// against it, or slows down and steadies. Steady never falls; walking has to be corrected; running is a gamble.
/// No chance in it: the pushes depend on the distance walked.
/// </summary>
public sealed class Balance
{
    /// <summary>How fast a lean grows by itself (1/s²), walking.</summary>
    public float Topple { get; set; } = 2.2f;
    /// <summary>Added at full running speed.</summary>
    public float ToppleRunning { get; set; } = 4f;
    public float Damping { get; set; } = 2.2f;
    /// <summary>Push of the steps: walking, and added at full running speed.</summary>
    public float Steps { get; set; } = 0.9f;
    public float StepsRunning { get; set; } = 1.2f;
    /// <summary>What leaning against it does.</summary>
    public float Counter { get; set; } = 3f;
    /// <summary>1 for most; more for clumsy feet.</summary>
    public float Clumsiness { get; set; } = 1f;

    private float _rate, _walked;

    /// <summary>-1..1: towards one side or the other. At ±1 it is lost.</summary>
    public float Lean { get; private set; }
    public bool Lost => MathF.Abs(Lean) >= 1f;

    /// <param name="speed">Along the support (m/s).</param>
    /// <param name="counter">-1..1, the way the player leans.</param>
    /// <param name="steady">Taking care: comes back upright, slowly, and no step disturbs it.</param>
    public void Update(float dt, float speed, float counter, bool steady)
    {
        if (Lost) return;
        speed = MathF.Abs(speed);
        _walked += speed * dt;
        float pull;
        if (steady || speed < 0.4f && counter == 0f)
        {
            float k = steady ? 14f : 5f;
            pull = -k * Lean - 2f * MathF.Sqrt(k) * _rate;
        }
        else
        {
            float run = Math.Clamp((speed - 4.2f) / 2.4f, 0f, 1f), moving = Math.Clamp(speed / 2.5f, 0f, 1f);
            float step = 0.65f * MathF.Sin(_walked * 0.9f + 0.7f) + 0.5f * MathF.Sin(_walked * 2.61f);
            pull = (Topple + ToppleRunning * run) * Clumsiness * Lean
                + (Steps + StepsRunning * run) * moving * Clumsiness * step
                + Counter * Math.Clamp(counter, -1f, 1f)
                - Damping * _rate;
        }
        _rate += pull * dt;
        Lean = Math.Clamp(Lean + _rate * dt, -1f, 1f);
    }

    /// <summary>On firm ground again: straightens up at once, without swinging.</summary>
    public void Relax(float dt)
    {
        _rate = 0f;
        Lean *= MathF.Exp(-6f * dt);
        if (MathF.Abs(Lean) < 1e-3f) Lean = 0f;
    }

    public void Reset() => Lean = _rate = 0f;
}
