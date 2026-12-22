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

    /// <summary>True while running (sprint held). No stamina yet: it arrives with the survival systems.</summary>
    public bool Sprint;

    /// <summary>Horizontal direction to face while standing still (AI); zero = keep facing the same way.</summary>
    public Vector3 Look;
}
