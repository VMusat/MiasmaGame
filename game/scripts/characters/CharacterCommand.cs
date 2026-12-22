using Godot;

namespace MiasmaGame.Characters;

/// <summary>
/// What a character wants to do on one physics tick. Filled by player input, AI or tests,
/// so the controller never reads devices directly when driven from outside.
/// </summary>
public struct CharacterCommand
{
    /// <summary>Desired horizontal direction in world space. Length 0..1 (analog magnitude); Y is ignored.</summary>
    public Vector3 Move;

    /// <summary>True on the tick the jump button went down (it is buffered for a short time).</summary>
    public bool JumpPressed;

    /// <summary>True while running (sprint held).</summary>
    public bool Sprint;

    /// <summary>Taking care: slow, and steady on a log or at an edge.</summary>
    public bool Steady;

    /// <summary>Its mind elsewhere (concentrating): it can only walk slowly.</summary>
    public bool Absorbed;

    /// <summary>Hanging: over 0 up, under 0 let go. Null = by <see cref="Move"/>, towards the wall or away from it.</summary>
    public float? Climb;

    /// <summary>Horizontal direction to face while standing still (AI); zero = keep facing the same way.</summary>
    public Vector3 Look;
}
