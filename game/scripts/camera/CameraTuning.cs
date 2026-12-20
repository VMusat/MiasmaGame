namespace MiasmaGame.CameraRig;

/// <summary>
/// How the shoulder camera reacts to trunks between it and the character. Each strategy can be switched on alone or
/// combined (Valentin's proposal, 2026-12-20):
/// <list type="bullet">
/// <item><b>Lag</b>: ignore short occlusions (<see cref="OcclusionGrace"/>) and move in and out exponentially
/// (<see cref="PullInTime"/>, <see cref="PushOutTime"/>) instead of snapping.</item>
/// <item><b>Stay behind</b>: if the gap between the trunk and the character is too small for the camera, keep the
/// camera behind the trunk (where it is free) instead of squeezing it in front of the character.</item>
/// <item><b>Swing</b>: if the character stays hidden, turn the camera around it (up to <see cref="SwingMaxDegrees"/>)
/// to find a clear view; it turns back when the original view is clear. The player's mouse yaw is not changed.</item>
/// <item><b>Minimum distance</b>: never closer to the head than <see cref="MinHeadDistance"/>.</item>
/// </list>
/// Whatever the strategy, the camera is never inside geometry.
/// </summary>
public sealed class CameraTuning
{
    public string Name { get; init; } = "Custom";

    /// <summary>Seconds the head may be hidden before the camera reacts (0 = at once).</summary>
    public float OcclusionGrace { get; init; }

    /// <summary>Time constant (s) of moving in. 0 = snap.</summary>
    public float PullInTime { get; init; }

    /// <summary>Time constant (s) of moving back out.</summary>
    public float PushOutTime { get; init; } = 0.6f;

    /// <summary>Keep the camera behind a trunk when it is too close to the character to fit in front of it.</summary>
    public bool StayBehind { get; init; }

    /// <summary>"Too close": a trunk nearer than this to the shoulder point (m) counts as no room in front.</summary>
    public float StayBehindGap { get; init; } = 1.8f;

    /// <summary>Turn the camera around the character to find a clear view.</summary>
    public bool Swing { get; init; }

    public float SwingMaxDegrees { get; init; } = 40f;

    /// <summary>Time constant (s) of the swing turning.</summary>
    public float SwingTime { get; init; } = 0.35f;

    /// <summary>Seconds the original view must stay clear before swinging back.</summary>
    public float SwingReturnDelay { get; init; } = 0.4f;

    /// <summary>Minimum distance between the camera and the character's head (m). 0 = none.</summary>
    public float MinHeadDistance { get; init; }

    public override string ToString() => Name;

    // ---------------------------------------------------------------- Presets

    /// <summary>Milestone 1 behaviour: snap in at once when hidden, never inside geometry.</summary>
    public static readonly CameraTuning Snap = new() { Name = "Snap", PullInTime = 0f, PushOutTime = 0.33f, MinHeadDistance = 0f };

    /// <summary>Lag only: short occlusions ignored, smooth moves, minimum distance.</summary>
    public static readonly CameraTuning Lag = new()
    {
        Name = "Lag", OcclusionGrace = 0.25f, PullInTime = 0.2f, PushOutTime = 0.8f, MinHeadDistance = 1.1f,
    };

    /// <summary>Stay behind trunks that are too close, plus minimum distance (no lag).</summary>
    public static readonly CameraTuning Behind = new()
    {
        Name = "Behind", StayBehind = true, PullInTime = 0f, PushOutTime = 0.6f, MinHeadDistance = 1.1f,
    };

    /// <summary>Swing around to find a clear view, plus minimum distance (no lag).</summary>
    public static readonly CameraTuning SwingOnly = new()
    {
        Name = "Swing", Swing = true, PullInTime = 0f, PushOutTime = 0.6f, MinHeadDistance = 1.1f,
    };

    /// <summary>Lag and swing, minimum distance (stays behind only when there is no room in front of the head).</summary>
    public static readonly CameraTuning LagSwing = new()
    {
        Name = "LagSwing", OcclusionGrace = 0.15f, PullInTime = 0.18f, PushOutTime = 0.8f, Swing = true,
        SwingMaxDegrees = 50f, SwingTime = 0.3f, MinHeadDistance = 1.1f,
    };

    /// <summary>All three: lag, stay behind (only when the gap is very small), swing, minimum distance.</summary>
    public static readonly CameraTuning Mix = new()
    {
        Name = "Mix", OcclusionGrace = 0.15f, PullInTime = 0.18f, PushOutTime = 0.8f, StayBehind = true, StayBehindGap = 0.8f,
        Swing = true, SwingMaxDegrees = 50f, SwingTime = 0.3f, MinHeadDistance = 1.1f,
    };

    /// <summary>Every preset (tests compare them all).</summary>
    public static readonly CameraTuning[] All = [Snap, Lag, Behind, SwingOnly, LagSwing, Mix];

    /// <summary>
    /// The candidates Valentin tries in game (F2 cycles them), chosen from the forest-route benchmark (2026-12-20):
    /// Lag (smooth, delayed pull-in), Mix (also stays behind in very small gaps and swings a little), Swing (keeps
    /// the character in view by turning, jumpier). Snap snapped into the head; Behind alone jumped a lot.
    /// </summary>
    public static readonly CameraTuning[] Candidates = [Lag, Mix, SwingOnly];
}
