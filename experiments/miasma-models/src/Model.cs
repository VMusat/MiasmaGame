using System.Numerics;

namespace MiasmaModels;

/// <summary>Tunable parameters shared by all models (same meaning in each, so the comparison is fair).</summary>
public sealed record Params
{
    /// <summary>Fixed time step (s). 0.05 = 20 Hz.</summary>
    public float Dt { get; init; } = 0.05f;
    /// <summary>"Gravity" of the miasma: acceleration per unit slope of the miasma surface (m/s²).</summary>
    public float Gravity { get; init; } = 4f;
    /// <summary>Drag on open ground (1/s). Terminal speed on open ground = Gravity / Drag × slope.</summary>
    public float Drag { get; init; } = 1.2f;
    /// <summary>Determination acts as an invisible hill of this height (m) where D = 1.</summary>
    public float DeterminationHeight { get; init; } = 3f;
    /// <summary>Weight of the miasma's own thickness in its surface (1 = like a liquid; lower = less spreading).</summary>
    public float Pressure { get; init; } = 1f;
    /// <summary>Time constant (s) with which player forces (the wind field) fade.</summary>
    public float WindFade { get; init; } = 0.35f;
    /// <summary>Logistic growth rate (1/s) in deep forest where determination is ~0. 0 = off.</summary>
    public float GrowthRate { get; init; }
    /// <summary>Thickness (m) at which growth stops.</summary>
    public float GrowthCap { get; init; } = 1.5f;
    /// <summary>Use Parallel.For over rows (deterministic: every pass is a pure gather).</summary>
    public bool Parallel { get; init; }
}

/// <summary>
/// Common state and player forces. Density is the thickness of the miasma layer in metres (bruma ~0.3, niebla ~1,
/// corazón 3+), which also gives Milestone 3 the height of the fog volume directly.
/// Player abilities write a decaying "wind" velocity field (m/s) per cell; each model turns it into motion its own way.
/// </summary>
public abstract class Model
{
    protected Model(Grid grid, Params p)
    {
        Grid = grid; P = p; N = grid.N;
        Density = new float[grid.Count];
        WindX = new float[grid.Count];
        WindZ = new float[grid.Count];
    }

    public abstract string Name { get; }
    public Grid Grid { get; }
    public Params P { get; set; }
    public int N { get; }
    public float[] Density { get; }
    public float[] WindX { get; }
    public float[] WindZ { get; }
    /// <summary>Mass created by growth so far (m³); everything else must be conserved.</summary>
    public double Grown { get; protected set; }
    public long StepCount { get; protected set; }

    /// <summary>Advance one fixed step: transport, then growth, then fade the wind.</summary>
    public void Step()
    {
        Transport();
        if (P.GrowthRate > 0f) Grow();
        FadeWind();
        StepCount++;
    }

    protected abstract void Transport();

    /// <summary>Copy the whole state into <paramref name="target"/> (same type and size). No allocation.</summary>
    public virtual void CopyTo(Model target)
    {
        Array.Copy(Density, target.Density, Density.Length);
        Array.Copy(WindX, target.WindX, WindX.Length);
        Array.Copy(WindZ, target.WindZ, WindZ.Length);
        target.Grown = Grown; target.StepCount = StepCount; target.P = P;
    }

    public abstract Model CreateEmpty();

    public double Mass()
    {
        double m = 0;
        foreach (float v in Density) m += v;
        return m;
    }

    public float MinDensity()
    {
        float m = float.MaxValue;
        foreach (float v in Density) m = Math.Min(m, v);
        return m;
    }

    public float MaxDensity()
    {
        float m = float.MinValue;
        foreach (float v in Density) m = Math.Max(m, v);
        return m;
    }

    /// <summary>FNV-1a over the bits of the whole state.</summary>
    public virtual ulong Hash()
    {
        ulong h = 1469598103934665603UL;
        foreach (float v in Density) { h ^= BitConverter.SingleToUInt32Bits(v); h *= 1099511628211UL; }
        foreach (float v in WindX) { h ^= BitConverter.SingleToUInt32Bits(v); h *= 1099511628211UL; }
        return h;
    }

    // ------------------------------------------------------------------ growth (the only rule that creates mass)

    private void Grow()
    {
        var g = Grid;
        float rate = P.GrowthRate * P.Dt, cap = P.GrowthCap;
        double grown = 0;
        for (int i = 0; i < Density.Length; i++)
        {
            float h = Density[i];
            if (h < 1e-3f) continue; // only where it already is: it spreads by transport, grows by this rule
            float where = g.Forest[i] * (1f - g.D[i]) * (1f - g.D[i]);
            float add = rate * where * h * (1f - h / cap);
            if (add <= 0f) continue;
            Density[i] = h + add;
            grown += add;
        }
        Grown += grown;
    }

    private void FadeWind()
    {
        float f = MathF.Exp(-P.Dt / P.WindFade);
        for (int i = 0; i < WindX.Length; i++) { WindX[i] *= f; WindZ[i] *= f; }
    }

    // ------------------------------------------------------------------ player forces (write into the wind field)

    /// <summary>Set the wind in a cell, keeping the stronger of the old and new values.</summary>
    private void Blow(int x, int z, Vector2 v)
    {
        if (x < 0 || z < 0 || x >= N || z >= N) return;
        int i = z * N + x;
        if (v.LengthSquared() >= WindX[i] * WindX[i] + WindZ[i] * WindZ[i]) { WindX[i] = v.X; WindZ[i] = v.Y; }
    }

    /// <summary>Walking through: push along <paramref name="dir"/> and to the sides, within a radius.</summary>
    public void Push(Vector2 at, Vector2 dir, float radius, float speed)
    {
        for (int z = (int)(at.Y - radius); z <= (int)(at.Y + radius); z++)
            for (int x = (int)(at.X - radius); x <= (int)(at.X + radius); x++)
            {
                Vector2 c = new(x + 0.5f, z + 0.5f), d = c - at;
                float dist = d.Length();
                if (dist >= radius) continue;
                Vector2 outward = dist > 1e-3f ? d / dist : dir;
                Blow(x, z, Vector2.Normalize(dir + outward) * speed * (1f - dist / radius));
            }
    }

    /// <summary>Cut: push away from both sides of the segment a–b.</summary>
    public void Cut(Vector2 a, Vector2 b, float halfWidth, float speed)
    {
        Vector2 ab = b - a; float len2 = ab.LengthSquared();
        Vector2 normal = Vector2.Normalize(new Vector2(-ab.Y, ab.X));
        int x0 = (int)(MathF.Min(a.X, b.X) - halfWidth), x1 = (int)(MathF.Max(a.X, b.X) + halfWidth);
        int z0 = (int)(MathF.Min(a.Y, b.Y) - halfWidth), z1 = (int)(MathF.Max(a.Y, b.Y) + halfWidth);
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 c = new(x + 0.5f, z + 0.5f);
                float t = Math.Clamp(Vector2.Dot(c - a, ab) / len2, 0f, 1f);
                Vector2 off = c - (a + ab * t);
                float dist = off.Length();
                if (dist >= halfWidth) continue;
                float side = Vector2.Dot(off, normal) >= 0f ? 1f : -1f;
                // Strong at the line, fading at the edge of the corridor.
                Blow(x, z, normal * side * speed * (1f - 0.5f * dist / halfWidth));
            }
    }

    /// <summary>Whirl: gather towards a point (inward plus a swirl).</summary>
    public void Whirl(Vector2 at, float radius, float speed) => Radial(at, radius, -speed, 0.6f * speed);

    /// <summary>Spin: disperse in all directions.</summary>
    public void Spin(Vector2 at, float radius, float speed) => Radial(at, radius, speed, 0f);

    private void Radial(Vector2 at, float radius, float radialSpeed, float swirlSpeed)
    {
        for (int z = (int)(at.Y - radius); z <= (int)(at.Y + radius); z++)
            for (int x = (int)(at.X - radius); x <= (int)(at.X + radius); x++)
            {
                Vector2 d = new Vector2(x + 0.5f, z + 0.5f) - at;
                float dist = d.Length();
                if (dist >= radius || dist < 1e-3f) continue;
                Vector2 dir = d / dist, tangent = new(-dir.Y, dir.X);
                float fall = MathF.Min(1f, dist / 1.5f) * (1f - dist / radius); // zero at the centre and the rim
                Blow(x, z, (dir * radialSpeed + tangent * swirlSpeed) * fall * 2f);
            }
    }
}
