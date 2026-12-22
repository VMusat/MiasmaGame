using System.Numerics;

namespace MiasmaGame.World;

/// <summary>
/// The mobility obstacle course on the flat ground of <see cref="WorldLayout.CourseMin"/>..<see cref="WorldLayout.CourseMax"/>.
/// Heights sit exactly on the limits decided for the character (2026-12-20): steps up to ~0.4 m are walked up,
/// 0.42–0.6 m only jumped, ledges up to ~1.9 m climbed after a jump, slopes up to 45 deg walked.
/// Every feature is approached from the south (+Z), walking north (-Z).
/// </summary>
public static class ObstacleCourse
{
    /// <summary>Row of rocky ledges (Z of their centre).</summary>
    public const float LedgeRowZ = 14f;

    /// <summary>Row of logs and ramps (Z of their centre).</summary>
    public const float LogRowZ = 32f;

    public static IEnumerable<Obstacle> Build(WorldLayout l)
    {
        float y = l.BaseHeight;
        Vector3 At(float x, float z) => new(x, y, z);

        // ---- Row A: rocky ledges, 4 m wide and 3 m deep.
        yield return Obstacle.Rock("ledge_0.4", At(12f, LedgeRowZ), new Vector3(4f, 0.4f, 3f));   // walked up
        yield return Obstacle.Rock("ledge_0.5", At(22f, LedgeRowZ), new Vector3(4f, 0.5f, 3f));   // only jumped
        yield return Obstacle.Rock("ledge_1.2", At(32f, LedgeRowZ), new Vector3(4f, 1.2f, 3f));   // climbed after a jump
        yield return Obstacle.Rock("ledge_1.7", At(42f, LedgeRowZ), new Vector3(4f, 1.7f, 3f));   // climbed after a jump
        yield return Obstacle.Rock("ledge_2.2", At(52f, LedgeRowZ), new Vector3(4f, 2.2f, 3f));   // hangs, then pulls itself up
        yield return Obstacle.Rock("ledge_3.0", At(82f, LedgeRowZ), new Vector3(4f, 3f, 3f));   // too high
        // A slab leaning back: its front face is climbable (top edge ~1.27 m) and its top slopes gently away (12 deg,
        // walkable). And a rock whose top is too steep to stand on (50 deg).
        yield return Obstacle.Rock("rock_tilted_12", At(62f, LedgeRowZ), new Vector3(4f, 1.3f, 3f), pitch: -12f);
        yield return Obstacle.Rock("rock_tilted_50", At(72f, LedgeRowZ), new Vector3(4f, 1.5f, 3f), pitch: 50f);

        // ---- Row B: fallen logs lying across the way (along X, 4 m long), a leaning log and ramps.
        yield return CrossLog("log_0.3", 12f, 0.15f, y);   // stepped over (a 0.3 m step)
        yield return CrossLog("log_0.6", 22f, 0.30f, y);   // jumped
        yield return CrossLog("log_1.4", 32f, 0.70f, y);   // climbed after a jump

        // A log leaning on a rock: a narrow, round ramp of ~13 deg up to the rock top. Its low end is half buried,
        // as a real one would be, so it starts as a 0.3 m step instead of a 0.6 m wall.
        yield return Obstacle.Rock("log_support", At(42f, LogRowZ - 4f), new Vector3(3f, 1.6f, 1.5f));
        yield return Obstacle.Log("log_leaning",
            new Vector3(42f, y, LogRowZ + 4f), new Vector3(42f, y + 1.6f + 0.3f, LogRowZ - 4f), 0.3f, y);

        // Ramps 2 m high rising towards -Z: 20, 35 and 45 deg are walkable, 55 deg is not.
        foreach (var (degrees, x) in new[] { (20f, 52f), (35f, 62f), (45f, 72f), (55f, 82f) })
        {
            float length = 2f / MathF.Tan(degrees * MathF.PI / 180f);
            yield return Obstacle.Ramp($"ramp_{degrees:0}", At(x, LogRowZ), 3f, 2f, length);
        }

        // ---- Drop tower: a 3 m platform reached by a 20 deg ramp, with lower platforms on its sides
        // so the character can drop 0.5, 1, 2 or 3 m.
        const float towerX = 96f, towerZ = 22f;
        yield return Obstacle.Rock("drop_platform", At(towerX, towerZ), new Vector3(6f, 3f, 6f));
        float rampLength = 3f / MathF.Tan(20f * MathF.PI / 180f);
        yield return Obstacle.Ramp("drop_ramp", At(towerX, towerZ + 3f + rampLength * 0.5f), 3f, 3f, rampLength);
        yield return Obstacle.Rock("drop_0.5", At(towerX - 4.5f, towerZ - 1.5f), new Vector3(3f, 2.5f, 3f)); // west
        yield return Obstacle.Rock("drop_1.0", At(towerX + 4.5f, towerZ - 1.5f), new Vector3(3f, 2f, 3f));   // east
        yield return Obstacle.Rock("drop_2.0", At(towerX - 1.5f, towerZ - 4.5f), new Vector3(3f, 1f, 3f));   // north
    }

    private static Obstacle CrossLog(string name, float x, float radius, float groundY) =>
        Obstacle.Log(name, new Vector3(x - 2f, groundY + radius, LogRowZ), new Vector3(x + 2f, groundY + radius, LogRowZ), radius, groundY);
}
