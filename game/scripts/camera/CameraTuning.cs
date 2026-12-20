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

    /// <summary>Seconds the wanted length must stay longer before the camera starts moving back out (keeps it at
    /// intermediate distances when trunks pass quickly). 0 = at once.</summary>
    public float PushOutDelay { get; init; }

    /// <summary>Fastest the arm length may change by smoothing (m/s). 0 = no limit. Collisions are not limited.</summary>
    public float MaxSpeed { get; init; }

    /// <summary>
    /// When the camera point is inside a trunk: how much farther a jump to behind the trunk may be than a jump to in
    /// front of it and still be chosen (1.5 = behind wins unless it is 1.5 times longer). 0 = old rule (behind only when
    /// the gap in front is too small). Behind a trunk the character may be hidden: the silhouette shows it.
    /// </summary>
    public float BehindPreference { get; init; }

    /// <summary>How far beyond the normal distance the camera may go to stay behind a trunk (m).</summary>
    public float BehindExtra { get; init; }

    /// <summary>Seconds the character may stay hidden behind a trunk (after the grace) before the camera goes in front.</summary>
    public float BehindHoldTime { get; init; } = 1f;

    /// <summary>
    /// Move the camera from where it was towards the wanted point, sliding along what it touches (see
    /// ThirdPersonCamera.SlideFollow), instead of placing it anew each frame and jumping out of geometry.
    /// </summary>
    public bool SlideFollow { get; init; }

    /// <summary>Extra speed (m/s) with which a held-back camera catches up with the wanted point.</summary>
    public float CatchUpSpeed { get; init; } = 3f;

    /// <summary>
    /// Held back farther than this (m) and still falling behind, with the character hidden, for
    /// <see cref="StuckTime"/> (s): the camera cuts in front of the obstacle (a flat wall met head-on).
    /// </summary>
    public float StuckDistance { get; init; } = 0.8f;

    public float StuckTime { get; init; } = 0.3f;

    /// <summary>
    /// Build the arm as one straight line from the pivot to the over-the-shoulder point, instead of a sideways shoulder
    /// point (checked against trunks beside the character) plus an arm behind it. Removes the sideways jumps when
    /// passing a trunk; the shoulder offset shrinks with the arm.
    /// </summary>
    public bool ArmFromPivot { get; init; }

    /// <summary>
    /// While the player turns the camera with the mouse and for this long after (s), the camera does not swing and does
    /// not move in because of trunks: it never fights the mouse. 0 = off.
    /// </summary>
    public float LookRespectTime { get; init; }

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

    /// <summary>First Mix (chosen by Valentin, 2026-12-20): lag, stay behind (only when the gap is very small), swing,
    /// minimum distance. Too quick between near and far, and its swing fought the mouse behind a trunk.</summary>
    public static readonly CameraTuning Mix1 = new()
    {
        Name = "Mix1", OcclusionGrace = 0.15f, PullInTime = 0.18f, PushOutTime = 0.8f, StayBehind = true, StayBehindGap = 0.8f,
        Swing = true, SwingMaxDegrees = 50f, SwingTime = 0.3f, MinHeadDistance = 1.1f,
    };

    /// <summary>
    /// Mix after Valentin's feedback (2026-12-20). Round 1: more lag (longer grace, slower in and out, a delay before
    /// moving out, a speed limit) so it stays at intermediate distances; while the mouse turns the camera it neither
    /// swings nor pulls in (a grey silhouette shows the hidden character), and a swing is given back to the mouse as
    /// soon as the player moves it. Round 2 (his videos): the arm is one line from the pivot (no sideways jumps beside
    /// trunks), hidden time does not build up while the mouse moves, and pulling in is slower. Round 3 (the camera
    /// shook beside trunks): instead of being placed anew each frame, the camera moves from where it was and slides
    /// along what it touches.
    /// </summary>
    public static readonly CameraTuning Mix = new()
    {
        Name = "Mix", OcclusionGrace = 0.4f, PullInTime = 0.6f, PushOutTime = 1.2f, PushOutDelay = 0.5f, MaxSpeed = 2f,
        StayBehind = true, StayBehindGap = 0.8f, BehindPreference = 1.5f, BehindExtra = 1.2f, BehindHoldTime = 0.6f,
        SlideFollow = true, ArmFromPivot = true,
        Swing = true, SwingMaxDegrees = 35f, SwingTime = 0.7f, SwingReturnDelay = 0.6f, LookRespectTime = 1f,
        MinHeadDistance = 1.1f,
    };

    /// <summary>Every preset (tests compare them all).</summary>
    public static readonly CameraTuning[] All = [Snap, Lag, Behind, SwingOnly, LagSwing, Mix1, Mix];

    /// <summary>
    /// The candidates Valentin tries in game (F2 cycles them). From the first round (Lag, Mix, Swing; 2026-12-20) he
    /// chose Mix; now the tuned Mix and the first one, to compare.
    /// </summary>
    public static readonly CameraTuning[] Candidates = [Mix, Mix1];
}
