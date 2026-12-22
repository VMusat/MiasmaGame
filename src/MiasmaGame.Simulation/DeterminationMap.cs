using System.Numerics;
using System.Text.Json.Serialization;

namespace MiasmaGame.Simulation;

/// <summary>A place painted with determination by level design: an old lantern, a refuge, a trodden path.</summary>
/// <param name="From">Its centre, or where the path starts.</param>
/// <param name="Radius">Where it ends (m); full over the inner half.</param>
/// <param name="Value">0 (undetermined) to 1 (determined).</param>
/// <param name="To">For a path: where it ends.</param>
[method: JsonConstructor]
public readonly record struct DeterminedPlace(string Name, Vector2 From, float Radius, float Value, Vector2? To = null)
{
    public float At(Vector2 p)
    {
        Vector2 line = (To ?? From) - From;
        float along = line.LengthSquared() > 1e-4f ? Math.Clamp(Vector2.Dot(p - From, line) / line.LengthSquared(), 0f, 1f) : 0f;
        return Value * (1f - FogSight.Smooth(0.5f * Radius, Radius, Vector2.Distance(p, From + line * along)));
    }
}

/// <summary>
/// The slow layer of the world (design note "Determinación"), in its basic form: a coarse mesh with the value level
/// design painted. High values repel the miasma and dampen the springs. What the player does will change it later.
/// </summary>
public sealed class DeterminationMap
{
    /// <summary>Metres per cell: coarser than the miasma's grid.</summary>
    public const float CellSize = 4f;

    private readonly float[] _values;

    public DeterminationMap(int metres, IReadOnlyList<DeterminedPlace> places)
    {
        ArgumentNullException.ThrowIfNull(places);
        Side = (int)MathF.Ceiling(metres / CellSize) + 1;
        _values = new float[Side * Side];
        for (int z = 0; z < Side; z++)
        {
            for (int x = 0; x < Side; x++)
            {
                float value = 0f;
                foreach (DeterminedPlace place in places) value = MathF.Max(value, place.At(new Vector2(x, z) * CellSize));
                _values[z * Side + x] = value;
            }
        }
    }

    /// <summary>Knots per side (they stand at the corners of the cells).</summary>
    public int Side { get; }

    /// <summary>The value at a place (0..1), smooth between knots.</summary>
    public float At(Vector2 p)
    {
        float x = Math.Clamp(p.X / CellSize, 0f, Side - 1.001f), z = Math.Clamp(p.Y / CellSize, 0f, Side - 1.001f);
        int ix = (int)x, iz = (int)z, i = iz * Side + ix;
        float tx = x - ix, tz = z - iz;
        return (_values[i] * (1f - tx) + _values[i + 1] * tx) * (1f - tz) + (_values[i + Side] * (1f - tx) + _values[i + Side + 1] * tx) * tz;
    }
}
