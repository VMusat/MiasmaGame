using System.Numerics;
using MiasmaGame.World;

namespace MiasmaGame.Simulation.Stalkers;

/// <summary>Somebody it could go for, now.</summary>
/// <param name="There">False: fallen, gone or not in the game. It pays them no attention.</param>
public readonly record struct StalkerPrey(Vector3 Feet, Vector3 Velocity, bool There = true)
{
    public Vector2 Flat => new(Feet.X, Feet.Z);
    public float Speed => new Vector2(Velocity.X, Velocity.Z).Length();
}

/// <summary>What it makes of a sound: which way, more or less, and how clearly (0..1).</summary>
public readonly record struct HeardSound(Vector3 Guess, float Strength);

/// <summary>
/// What a stalker can see and hear (Milestone 7). Solid things and fog hide; to be seen one has to be inside a cone. No
/// state: the same place and the same world give the same answer.
/// </summary>
public sealed class StalkerSenses(SightLines lines, MiasmaSimulation? miasma, StalkerTuning tuning)
{
    // What one sees of somebody standing: shins, belly and head, and how much each counts.
    private static readonly (float Height, float Share)[] Body = [(0.3f, 0.25f), (0.95f, 0.4f), (1.55f, 0.35f)];

    public SightLines Lines => lines;
    public StalkerTuning Tuning => tuning;

    /// <summary>Share (0..1) of somebody's body that can be seen from a point, whichever way one looks.</summary>
    public float Exposed(Vector3 eye, Vector3 feet)
    {
        float seen = 0f;
        foreach ((float height, float share) in Body)
        {
            Vector3 at = feet + new Vector3(0f, height, 0f);
            if (lines.Clear(eye, at)) seen += share * ThroughFog(eye, at);
        }
        return seen < tuning.LeastSeen ? 0f : seen;
    }

    /// <summary>What the fog lets through (0..1) between two points.</summary>
    public float ThroughFog(Vector3 from, Vector3 to)
    {
        if (miasma is null) return 1f;
        int samples = Math.Max(8, (int)(Vector3.Distance(from, to) * 1.5f));
        return MathF.Exp(-miasma.MetresInside(from, to, samples) / tuning.FogDepth);
    }

    /// <summary>How well (0..1) a head sees what is at an angle (radians) from where it looks.</summary>
    public float InCone(float angle)
    {
        float degrees = MathF.Abs(angle) * (180f / MathF.PI);
        return degrees >= tuning.HalfCone ? 0f : 1f - 0.65f * FogSight.Smooth(tuning.HalfSharp, tuning.HalfCone, degrees);
    }

    /// <summary>
    /// How fast it makes sure of somebody (share per second), from how much of them is exposed and how well the head that
    /// sees them best does. 0 = it does not see them.
    /// </summary>
    public float Notices(float exposed, float inCone, float distance, float speed)
    {
        float cone = distance < tuning.Feels ? 1f : distance > tuning.Sight ? 0f : inCone;
        if (exposed <= 0f || cone <= 0f) return 0f;
        float far = FogSight.Smooth(0f, 1f, (distance - 3f) / (tuning.Sight - 3f));
        float seconds = tuning.NoticesNear + (tuning.NoticesFar - tuning.NoticesNear) * far;
        float moving = speed < 0.3f ? tuning.StillShare : speed > 5.2f ? tuning.RunningShare : 1f;
        return exposed * cone * moving / seconds;
    }

    /// <summary>A sound that carries as far as <paramref name="reach"/>. False: it does not hear it.</summary>
    /// <param name="chance">-1..1: which way it is wrong, and how much of what it may be.</param>
    public bool Hears(Vector3 eye, Vector3 at, float reach, float chance, out HeardSound heard)
    {
        heard = default;
        float distance = Vector3.Distance(eye, at);
        if (distance >= reach) return false;
        if (!lines.Clear(eye, at + new Vector3(0f, 1f, 0f))) reach *= tuning.Muffled;
        if (distance >= reach) return false;
        float strength = 1f - distance / reach;
        (float sin, float cos) = MathF.SinCos(chance * (1f - strength) * tuning.EarError * (MathF.PI / 180f));
        Vector3 way = at - eye;
        var turned = new Vector3(way.X * cos - way.Z * sin, way.Y, way.X * sin + way.Z * cos);
        heard = new HeardSound(eye + turned, strength);
        return true;
    }
}
