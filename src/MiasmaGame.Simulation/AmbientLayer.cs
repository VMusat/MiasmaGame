namespace MiasmaGame.Simulation;

/// <summary>Tuning of the <see cref="AmbientLayer"/>.</summary>
/// <param name="OpenHeight">Height (m) the high layer rises above a full base layer in the open.</param>
/// <param name="ForestHeight">Height (m) it rises among trees (Valentin, 2026-12-22: higher, up to the treetops).</param>
/// <param name="CoverFrom">Base thickness (m) below which there is no high layer.</param>
/// <param name="CoverFull">Base thickness (m) from which the high layer reaches its full height.</param>
/// <param name="BlurRadius">Smoothing radius in cells: the high layer is a soft hood, not the base's shape.</param>
/// <param name="Lag">Share of the gap to the goal closed per update (0..1): it drifts after the base, slowly.</param>
/// <param name="FrostFrom">Base thickness (m) from which the miasma leaves frost (vault: frost on the edges).</param>
/// <param name="FrostFull">Base thickness (m) that leaves full frost.</param>
/// <param name="FrostFade">Share of the frost that melts per update once the miasma has gone (0.005 at 10 Hz ≈ 20 s).</param>
public sealed record AmbientLayerSettings(
    float OpenHeight = 6f,
    float ForestHeight = 20f,
    float CoverFrom = 0.05f,
    float CoverFull = 1f,
    int BlurRadius = 4,
    float Lag = 0.06f,
    float FrostFrom = 0.03f,
    float FrostFull = 0.4f,
    float FrostFade = 0.005f)
{
    public static readonly AmbientLayerSettings Default = new();
}

/// <summary>
/// The high ambient layer over the miasma (vault, "Altura: capa base y capa alta"): purely visual, it never touches
/// the simulation. Per cell it keeps the world height of its top: the base layer's top plus a height that grows with
/// how much miasma there is and with the forest, smoothed and lagged, and never below the base. It also keeps the
/// <b>frost</b> the miasma leaves: where it is or has just been (how much, and up to what height), melting slowly after
/// it goes; the embryo of the vault's temperature field. No allocation per update.
/// </summary>
public sealed class AmbientLayer
{
    private readonly MiasmaGrid _grid;
    private readonly AmbientLayerSettings _settings;
    private readonly float[] _goal, _scratch;

    public AmbientLayer(MiasmaGrid grid, AmbientLayerSettings? settings = null)
    {
        _grid = grid;
        _settings = settings ?? AmbientLayerSettings.Default;
        int count = grid.Size * grid.Size;
        Top = new float[count];
        Frost = new float[count];
        FrostTop = new float[count];
        _goal = new float[count];
        _scratch = new float[count];
    }

    /// <summary>World height (m) of the high layer's top, per cell (same indexing as the grid).</summary>
    public float[] Top { get; }

    /// <summary>Frost left by the miasma per cell (0..1).</summary>
    public float[] Frost { get; }

    /// <summary>World height (m) up to which the frost reaches, per cell (the recent top of the base layer).</summary>
    public float[] FrostTop { get; }

    /// <summary>Puts the top on the base layer's top (no high layer yet) and the frost where the miasma lies now.</summary>
    public void Reset(MiasmaSimulation sim)
    {
        float[] ground = _grid.Ground, h = sim.Density;
        for (int i = 0; i < Top.Length; i++)
        {
            Top[i] = ground[i] + h[i];
            Frost[i] = FrostCover(h[i]);
            FrostTop[i] = ground[i] + h[i];
        }
    }

    private float FrostCover(float thickness)
    {
        float c = Math.Clamp((thickness - _settings.FrostFrom) / MathF.Max(_settings.FrostFull - _settings.FrostFrom, 1e-4f), 0f, 1f);
        return c * c * (3f - 2f * c);
    }

    /// <summary>One update: moves the top a share (<see cref="AmbientLayerSettings.Lag"/>) towards its goal.</summary>
    public void Update(MiasmaSimulation sim)
    {
        AmbientLayerSettings s = _settings;
        float[] ground = _grid.Ground, forest = _grid.Forest, h = sim.Density;
        float span = MathF.Max(s.CoverFull - s.CoverFrom, 1e-4f);
        for (int i = 0; i < _goal.Length; i++)
        {
            float c = Math.Clamp((h[i] - s.CoverFrom) / span, 0f, 1f);
            float cover = c * c * (3f - 2f * c);
            _goal[i] = cover * (s.OpenHeight + (s.ForestHeight - s.OpenHeight) * forest[i]);
        }
        BoxBlur(_goal, _scratch, _grid.Size, s.BlurRadius);
        for (int i = 0; i < Top.Length; i++)
        {
            float baseTop = ground[i] + h[i];
            float goal = baseTop + _goal[i];
            Top[i] = MathF.Max(baseTop, Top[i] + (goal - Top[i]) * s.Lag);

            // Frost: set at once where the miasma is, melts slowly after; its height follows the highest recent top.
            float melted = Frost[i] * (1f - s.FrostFade);
            float frost = FrostCover(h[i]);
            Frost[i] = MathF.Max(melted, frost);
            float fallen = FrostTop[i] - (FrostTop[i] - ground[i]) * s.FrostFade;
            FrostTop[i] = frost > 0f ? MathF.Max(fallen, baseTop) : fallen;
        }
    }

    /// <summary>Separable box blur with a sliding window (cost independent of the radius); edges clamp.</summary>
    private static void BoxBlur(float[] values, float[] scratch, int n, int r)
    {
        if (r <= 0) return;
        float inv = 1f / (2 * r + 1);
        for (int z = 0; z < n; z++)
        {
            int row = z * n;
            float sum = 0f;
            for (int k = -r; k <= r; k++) sum += values[row + Math.Clamp(k, 0, n - 1)];
            for (int x = 0; x < n; x++)
            {
                scratch[row + x] = sum * inv;
                sum += values[row + Math.Min(x + r + 1, n - 1)] - values[row + Math.Max(x - r, 0)];
            }
        }
        for (int x = 0; x < n; x++)
        {
            float sum = 0f;
            for (int k = -r; k <= r; k++) sum += scratch[Math.Clamp(k, 0, n - 1) * n + x];
            for (int z = 0; z < n; z++)
            {
                values[z * n + x] = sum * inv;
                sum += scratch[Math.Min(z + r + 1, n - 1) * n + x] - scratch[Math.Max(z - r, 0) * n + x];
            }
        }
    }
}
