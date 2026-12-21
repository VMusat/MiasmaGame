using System.Collections.Generic;
using Godot;

namespace MiasmaGame.Abilities;

/// <summary>What a mouse stroke drawn while concentrating means.</summary>
public enum StrokeKind
{
    /// <summary>Too short or not a known shape: nothing happens.</summary>
    None,
    /// <summary>A straight line: Cut.</summary>
    Line,
}

/// <summary>
/// Recognises the shape of a stroke drawn on screen (Valentin, 2026-12-21: abilities are expressed as mouse strokes
/// while concentrating; the shape chooses the ability). Only the straight line exists so far; new shapes are added
/// here.
/// </summary>
public static class StrokeRecognizer
{
    /// <summary>Shortest stroke (pixels, end to end) that counts.</summary>
    public const float MinLength = 60f;
    /// <summary>A line's end-to-end distance must be at least this share of the path drawn.</summary>
    public const float MinStraightness = 0.9f;
    /// <summary>No point of a line may be farther from the straight segment than this share of its length.</summary>
    public const float MaxDeviation = 0.15f;

    public static StrokeKind Recognize(IReadOnlyList<Vector2> points)
    {
        if (points.Count < 2) return StrokeKind.None;
        Vector2 a = points[0], b = points[^1];
        float chord = a.DistanceTo(b);
        if (chord < MinLength) return StrokeKind.None;

        float path = 0f, deviation = 0f;
        Vector2 direction = (b - a) / chord;
        for (int i = 1; i < points.Count; i++)
        {
            path += points[i - 1].DistanceTo(points[i]);
            Vector2 offset = points[i] - a;
            deviation = Mathf.Max(deviation, Mathf.Abs(offset.X * direction.Y - offset.Y * direction.X));
        }
        bool straight = chord >= MinStraightness * path && deviation <= MaxDeviation * chord;
        return straight ? StrokeKind.Line : StrokeKind.None;
    }
}
