using Godot;

namespace MiasmaGame.Companions;

/// <summary>
/// The companions' tunable values, as a Godot resource editable in the inspector (also while the game runs).
/// Distances in metres, times in seconds.
/// </summary>
[GlobalClass]
public partial class CompanionTuning : Resource
{
    [ExportGroup("Close")]
    [Export] public float CloseDistance = 1.8f;

    [ExportGroup("Keep distance")]
    [Export] public float KeepDistance = 4.5f;

    [ExportGroup("Free")]
    /// <summary>Nearest and furthest place a free companion picks around the player.</summary>
    [Export] public float FreeNear = 3f;
    [Export] public float FreeFar = 7f;
    /// <summary>How long it keeps to a place before fancying another.</summary>
    [Export] public float WhimMin = 4f;
    [Export] public float WhimMax = 9f;
    /// <summary>Thickness (m) a free companion will not follow the player into; it waits at the edge or goes round.</summary>
    [Export] public float FreeWaitsAt = 0.35f;
    /// <summary>Distance to the player at which it stops waiting and comes anyway.</summary>
    [Export] public float FreeWaitsUpTo = 11f;

    [ExportGroup("Way round")]
    /// <summary>Following, how far from the player a detour may lead before it rather waits and says so.</summary>
    [Export] public float DetourUpTo = 15f;

    [ExportGroup("Go there")]
    [Export] public float GoRange = 40f;

    [ExportGroup("Movement")]
    /// <summary>Distance to its place from which it runs.</summary>
    [Export] public float RunFrom = 5f;
    /// <summary>Room it keeps to the player and to the others.</summary>
    [Export] public float PersonalSpace = 1.15f;
    /// <summary>Seconds between path searches.</summary>
    [Export] public float PathInterval = 0.4f;
    /// <summary>Shortest and longest time to react to an order or to the player setting off.</summary>
    [Export] public float ReactionMin = 0.15f;
    [Export] public float ReactionMax = 0.55f;

    [ExportGroup("Stalkers")]
    /// <summary>Those who flee keep this far from it if they can, but no further than this from the player.</summary>
    [Export] public float FleesTo = 16f;
    [Export] public float FleesUpTo = 24f;
    /// <summary>They stay on their guard this long after it has stopped hunting.</summary>
    [Export] public float OnGuard = 3f;

    [ExportGroup("Logs")]
    /// <summary>A clumsy one on a log feels hurried with the player further away than this (or running).</summary>
    [Export] public float HurriesFrom = 8f;

    [ExportGroup("Dissolution and rescue")]
    /// <summary>Dissolution (0..1) from which it leaves the miasma by itself, unless told to stay close.</summary>
    [Export] public float LeavesAt = 0.15f;
    /// <summary>Time to rescue a fallen one before the scars start, and time they take to cover it (read at level start).</summary>
    [Export] public float RescueSeconds = 20f;
    [Export] public float AssimilationSeconds = 15f;
    /// <summary>The help: how long the key is held, from how near, and under what thickness of miasma (m) at most.</summary>
    [Export] public float HelpSeconds = 2f;
    [Export] public float HelpReach = 1.8f;
    [Export] public float HelpThickness = 0.3f;
    /// <summary>Dissolution (0..1) it gets up with.</summary>
    [Export] public float RescuedAt = 0.6f;
}
