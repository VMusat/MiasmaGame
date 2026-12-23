using System.Numerics;

namespace MiasmaGame.Simulation;

/// <summary>
/// The miasma: a heavy layer flowing over the grid, simulated with virtual pipes (O'Brien &amp; Hodgins 1995; Mei,
/// Decaudin &amp; Hu 2007), chosen in experiments/miasma-models/REPORT.md.
/// <list type="bullet">
/// <item>Density is the thickness of the layer (m).</item>
/// <item>Each cell owns two signed edge fluxes (m³/s), to its east and to its south neighbour. A flux has momentum: it
/// accelerates with the drop of the miasma's surface (ground + thickness + an invisible hill of determination) and
/// with the wind written by player forces, and is damped by drag, stronger in the forest (drag / mobility).</item>
/// <item>Every flux is taken from one cell and given to the other, and a cell never sends more than it has: moving
/// miasma never creates or destroys it, and it is never negative. Only explicit rules change the amount, and each is
/// counted: growth and <see cref="Release"/> add (<see cref="Created"/>), thin films fade (<see cref="Dissipated"/>).</item>
/// <item>The forest holds it: below a threshold push it does not move among trees (<see cref="MiasmaSettings.ForestYield"/>),
/// so pockets placed in the forest stay as pockets.</item>
/// <item>Fixed step, no randomness, fixed order of operations: the same state and inputs give a bit-identical result.</item>
/// <item>No allocation per step.</item>
/// </list>
/// </summary>
public sealed class MiasmaSimulation
{
    private readonly float[] _scale;
    private readonly float[] _surface;
    // Ambient wind: per mode, sines and cosines along X and Z for this step (see UpdateAmbient).
    private readonly float[][] _ambientSinX, _ambientCosX, _ambientSinZ, _ambientCosZ;
    private readonly float[] _ambientX, _ambientZ;
    private IReadOnlyList<WindNode> _windNodes = [];
    private MiasmaSettings _settings;
    private float _windFadeFactor;
    private float _thinFadeFactor;

    public MiasmaSimulation(MiasmaGrid grid, MiasmaSettings settings)
    {
        ArgumentNullException.ThrowIfNull(grid);
        Grid = grid;
        int count = grid.Count;
        Density = new float[count];
        FluxEast = new float[count];
        FluxSouth = new float[count];
        WindX = new float[count];
        WindZ = new float[count];
        _scale = new float[count];
        _surface = new float[count];
        _ambientSinX = NewModes(grid.Size);
        _ambientCosX = NewModes(grid.Size);
        _ambientSinZ = NewModes(grid.Size);
        _ambientCosZ = NewModes(grid.Size);
        _ambientX = new float[count];
        _ambientZ = new float[count];
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        UpdateFactors();
    }

    private static float[][] NewModes(int size)
    {
        var modes = new float[AmbientModes][];
        for (int m = 0; m < AmbientModes; m++) modes[m] = new float[size];
        return modes;
    }

    public MiasmaGrid Grid { get; }

    /// <summary>The places where its own wind blows harder (level design). Empty by default.</summary>
    public IReadOnlyList<WindNode> WindNodes
    {
        get => _windNodes;
        set
        {
            _windNodes = value ?? throw new ArgumentNullException(nameof(value));
            _shadows = new WindShadow?[value.Count];
            for (int k = 0; k < value.Count; k++) _shadows[k] = value[k].Sheltered ? new WindShadow(Grid, value[k]) : null;
        }
    }

    private WindShadow?[] _shadows = [];

    /// <summary>What a node does not reach, or null if nothing stops it (for the debug view and level maps).</summary>
    public WindShadow? ShadowOf(int node) => _shadows[node];

    /// <summary>
    /// The wind (m/s) of the nodes at a place and a time (of miasma), with what shelters from it. Any time will do: what
    /// announces a wind asks for the one to come.
    /// </summary>
    public Vector2 NodeWindAt(Vector2 point, float time)
    {
        var (x, z) = MiasmaGrid.CellOf(point);
        if (!Grid.Contains(x, z)) return Vector2.Zero;
        Vector2 sum = Vector2.Zero;
        for (int k = 0; k < _windNodes.Count; k++)
        {
            Vector2 w = _windNodes[k].WindAt(point, time);
            if (w == Vector2.Zero) continue;
            if (_shadows[k] is { } shadow && x >= shadow.X0 && x <= shadow.X1 && z >= shadow.Z0 && z <= shadow.Z1)
                w *= shadow.Open(x, z, _windNodes[k].Heading(time));
            sum += w;
        }
        return sum;
    }

    /// <summary>Where the level puts miasma. Empty by default.</summary>
    public IReadOnlyList<MiasmaSpring> Springs { get; set; } = [];

    /// <summary>Where the level takes it away. Empty by default.</summary>
    public IReadOnlyList<MiasmaSink> Sinks { get; set; } = [];

    /// <summary>The miasma's own wind this step (global swirls plus the wind nodes), per cell (m/s).</summary>
    public float[] AmbientX => _ambientX;

    public float[] AmbientZ => _ambientZ;

    /// <summary>The values in use. They can change between steps (tuning while playing).</summary>
    public MiasmaSettings Settings
    {
        get => _settings;
        set
        {
            _settings = value ?? throw new ArgumentNullException(nameof(value));
            UpdateFactors();
        }
    }

    private void UpdateFactors()
    {
        _windFadeFactor = MathF.Exp(-_settings.Dt / _settings.WindFade);
        _thinFadeFactor = MathF.Exp(-_settings.Dt / _settings.ThinFadeTime);
    }

    /// <summary>Thickness of the miasma layer per cell (m).</summary>
    public float[] Density { get; }

    /// <summary>Flux from each cell to its east neighbour (m³/s; negative = westward).</summary>
    public float[] FluxEast { get; }

    /// <summary>Flux from each cell to its south neighbour (m³/s; negative = northward).</summary>
    public float[] FluxSouth { get; }

    /// <summary>Wind written by player forces (m/s), fading over time.</summary>
    public float[] WindX { get; }

    public float[] WindZ { get; }

    /// <summary>Steps taken.</summary>
    public long StepCount { get; private set; }

    /// <summary>Simulated time (s) since the last reset. Drives the ambient wind, so it is part of the state.</summary>
    public double Time { get; private set; }

    /// <summary>Miasma created by growth so far (m³).</summary>
    public double Grown { get; private set; }

    /// <summary>Miasma gone because it spread too thin (m³).</summary>
    public double Dissipated { get; private set; }

    /// <summary>Miasma added on purpose with <see cref="Release"/> so far (m³).</summary>
    public double Released { get; private set; }

    /// <summary>All the miasma created since the last reset (m³).</summary>
    public double Created => Grown + Released + Refilled + Sprung;

    /// <summary>Miasma put in by springs so far (m³), part of <see cref="Created"/>.</summary>
    public double Sprung { get; private set; }

    /// <summary>Miasma taken away by sinks so far (m³), chimneys included.</summary>
    public double Drained { get; private set; }

    /// <summary>The part of <see cref="Drained"/> that chimneys lifted to the high haze (m³).</summary>
    public double Risen { get; private set; }

    /// <summary>Net change by explicit rules since the last reset (m³): mass = initial mass + Created − Dissipated − Drained.</summary>
    public double NetChange => Created - Dissipated - Drained;

    // ------------------------------------------------------------------------------------------- State

    /// <summary>
    /// The starting state: empty, then each zone laid down (level design places the miasma; Valentin, 2026-12-21).
    /// The zones are the initial mass, not counted as created.
    /// </summary>
    public void Reset(IReadOnlyList<MiasmaZone> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        Clear();
        _zones = zones;
        _zoneAmounts = new double[zones.Count];
        for (int k = 0; k < zones.Count; k++)
        {
            LayDisc(zones[k].Center, zones[k].Radius, zones[k].Thickness);
            _zoneAmounts[k] = AmountInZone(zones[k]);
        }
    }

    /// <summary>Lays a wall's miasma, as part of the starting state (its pull is in the grid: <see cref="MiasmaGrid.Raise"/>).</summary>
    public void Lay(MiasmaWall wall)
    {
        for (int z = 0; z < Grid.Size; z++)
        {
            for (int x = 0; x < Grid.Size; x++)
            {
                int i = Grid.Index(x, z);
                Density[i] = MathF.Max(Density[i], wall.Height * wall.Share(new Vector2(x + 0.5f, z + 0.5f)));
            }
        }
    }

    private IReadOnlyList<MiasmaZone> _zones = [];
    private double[] _zoneAmounts = [];

    /// <summary>Miasma added by zone sources so far (m³), part of <see cref="Created"/>.</summary>
    public double Refilled { get; private set; }

    private double AmountInZone(MiasmaZone zone)
    {
        var (x0, x1, z0, z1) = Bounds(zone.Center, zone.Radius);
        double amount = 0;
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), zone.Center) < zone.Radius) amount += Density[Grid.Index(x, z)];
            }
        }
        return amount;
    }

    /// <summary>
    /// Sources: each zone with a refill rate is topped up towards what it was laid with, but never by more than what
    /// has faded away (thin films): miasma the wind only moved out of the zone still exists, so the level's total
    /// stays what it was laid with. No allocation.
    /// </summary>
    private void RefillZones()
    {
        for (int k = 0; k < _zones.Count; k++)
        {
            MiasmaZone zone = _zones[k];
            if (zone.Refill <= 0f) continue;
            double budget = Dissipated - Refilled;
            if (budget <= 0) return;
            double missing = Math.Min(_zoneAmounts[k] - AmountInZone(zone), budget / (zone.Refill * _settings.Dt));
            if (missing <= 0) continue;
            // Spread like the zone was laid (thicker in the middle), adding rate × dt × missing in total.
            var (x0, x1, z0, z1) = Bounds(zone.Center, zone.Radius);
            double shape = 0;
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++) shape += ZoneProfile(zone, x, z);
            }
            if (shape <= 0) continue;
            float perShape = (float)(missing * zone.Refill * _settings.Dt / shape);
            double added = 0;
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float a = perShape * ZoneProfile(zone, x, z);
                    if (a <= 0f) continue;
                    Density[Grid.Index(x, z)] += a;
                    added += a;
                }
            }
            Refilled += added;
        }
    }

    private static float ZoneProfile(MiasmaZone zone, int x, int z)
    {
        float distance = Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), zone.Center);
        return distance < zone.Radius ? MathF.Min(1f, 2f * (1f - distance / zone.Radius)) : 0f;
    }

    private (int X0, int X1, int Z0, int Z1) Bounds(Vector2 at, float radius) =>
        (Math.Max(0, (int)MathF.Floor(at.X - radius)), Math.Min(Grid.Size - 1, (int)MathF.Ceiling(at.X + radius)),
         Math.Max(0, (int)MathF.Floor(at.Y - radius)), Math.Min(Grid.Size - 1, (int)MathF.Ceiling(at.Y + radius)));

    /// <summary>Empty: no miasma, no motion.</summary>
    public void Clear()
    {
        Array.Clear(Density);
        Array.Clear(FluxEast);
        Array.Clear(FluxSouth);
        Array.Clear(WindX);
        Array.Clear(WindZ);
        StepCount = 0;
        Time = 0;
        Grown = 0;
        Released = 0;
        Dissipated = 0;
        Refilled = 0;
        Sprung = 0;
        Drained = 0;
        Risen = 0;
        _zones = [];
        _zoneAmounts = [];
    }

    /// <summary>Copies the whole state into another simulation on the same grid (for Read). No allocation.</summary>
    public void CopyTo(MiasmaSimulation target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Grid != Grid) throw new ArgumentException("The target must use the same grid.", nameof(target));
        Array.Copy(Density, target.Density, Density.Length);
        Array.Copy(FluxEast, target.FluxEast, FluxEast.Length);
        Array.Copy(FluxSouth, target.FluxSouth, FluxSouth.Length);
        Array.Copy(WindX, target.WindX, WindX.Length);
        Array.Copy(WindZ, target.WindZ, WindZ.Length);
        target.Settings = _settings;
        target.StepCount = StepCount;
        target.Time = Time;
        target._windNodes = _windNodes;
        target._shadows = _shadows;
        target.Springs = Springs;
        target.Sinks = Sinks;
        target.Grown = Grown;
        target.Released = Released;
        target.Dissipated = Dissipated;
        target.Refilled = Refilled;
        target.Sprung = Sprung;
        target.Drained = Drained;
        target.Risen = Risen;
        target._zones = _zones;
        target._zoneAmounts = _zoneAmounts;
    }

    /// <summary>A copy of this simulation, to run ahead in time without touching the original.</summary>
    public MiasmaSimulation Clone()
    {
        var copy = new MiasmaSimulation(Grid, _settings);
        CopyTo(copy);
        return copy;
    }

    /// <summary>Total miasma (m³), summed in double in a fixed order.</summary>
    public double Mass()
    {
        double mass = 0;
        foreach (float v in Density) mass += v;
        return mass;
    }

    public float MinDensity()
    {
        float min = float.MaxValue;
        foreach (float v in Density) min = MathF.Min(min, v);
        return min;
    }

    public float MaxDensity()
    {
        float max = 0f;
        foreach (float v in Density) max = MathF.Max(max, v);
        return max;
    }

    /// <summary>How the miasma moves at a point (m/s of its own clock); zero where there is next to none.</summary>
    public Vector2 VelocityAt(Vector2 world)
    {
        var (x, z) = MiasmaGrid.CellOf(world);
        if (x < 1 || z < 1 || x >= Grid.Size - 1 || z >= Grid.Size - 1) return Vector2.Zero;
        int i = Grid.Index(x, z);
        if (Density[i] < 0.05f) return Vector2.Zero;
        return new Vector2(FluxEast[i - 1] + FluxEast[i], FluxSouth[i - Grid.Size] + FluxSouth[i]) / (2f * Density[i]);
    }

    /// <summary>Thickness at a world point (X, Z): the cell's value, 0 outside the grid.</summary>
    public float DensityAt(Vector2 world)
    {
        var (x, z) = MiasmaGrid.CellOf(world);
        return Grid.Contains(x, z) ? Density[Grid.Index(x, z)] : 0f;
    }

    /// <summary>
    /// Metres of a straight segment (world positions, Y up) that run inside the base layer: under ground + thickness of
    /// the cell they cross. Sampled at <paramref name="samples"/> points (midpoint rule). For lines of sight through the
    /// miasma (the character's silhouette; later, creatures and companions). No allocation.
    /// </summary>
    public float MetresInside(Vector3 from, Vector3 to, int samples = 16)
    {
        float length = Vector3.Distance(from, to);
        if (length <= 0f || samples <= 0) return 0f;
        float step = length / samples, inside = 0f;
        for (int k = 0; k < samples; k++)
        {
            Vector3 p = Vector3.Lerp(from, to, (k + 0.5f) / samples);
            var (x, z) = MiasmaGrid.CellOf(new Vector2(p.X, p.Z));
            if (!Grid.Contains(x, z)) continue;
            int i = Grid.Index(x, z);
            if (Density[i] > 0f && p.Y < Grid.Ground[i] + Density[i]) inside += step;
        }
        return inside;
    }

    /// <summary>
    /// FNV-1a hash over the bits of the whole state (density, fluxes, wind, clock, step count and the amount counters):
    /// equal hashes = same state. The step count matters: the torn Cut's noise is driven by it.
    /// </summary>
    public ulong Hash()
    {
        ulong h = 1469598103934665603UL;
        h = HashArray(h, Density);
        h = HashArray(h, FluxEast);
        h = HashArray(h, FluxSouth);
        h = HashArray(h, WindX);
        h = HashArray(h, WindZ);
        foreach (double value in (ReadOnlySpan<double>)[Time, StepCount, Grown, Released, Dissipated, Refilled])
        {
            h ^= (ulong)BitConverter.DoubleToInt64Bits(value);
            h *= 1099511628211UL;
        }
        // Only where there are springs or sinks, so that a level without them keeps the hash it had before they existed.
        if (Sprung != 0 || Drained != 0)
        {
            foreach (double value in (ReadOnlySpan<double>)[Sprung, Drained, Risen])
            {
                h ^= (ulong)BitConverter.DoubleToInt64Bits(value);
                h *= 1099511628211UL;
            }
        }
        return h;
    }

    private static ulong HashArray(ulong h, float[] values)
    {
        foreach (float v in values)
        {
            h ^= BitConverter.SingleToUInt32Bits(v);
            h *= 1099511628211UL;
        }
        return h;
    }

    // ------------------------------------------------------------------------------------------- Step

    /// <summary>Advances one fixed step: transport, growth, then the wind fades.</summary>
    public void Step()
    {
        UpdateAmbient();
        ComputeFluxes();
        LimitOutflow();
        ScaleFluxes();
        ApplyFluxes();
        if (_settings.GrowthRate > 0f) Grow();
        if (_settings.ThinThreshold > 0f) DissipateThin();
        if (_zones.Count > 0) RefillZones();
        if (Springs.Count > 0) Fill();
        if (Sinks.Count > 0) Drain();
        FadeWind();
        StepCount++;
        Time += _settings.Dt;
    }

    // Ambient wind (Valentin, 2026-12-21): the miasma is never still. Two slowly drifting patterns of swirls (a
    // divergence-free wind from the stream function sin(kx + a(t)) × sin(kz + b(t))), stronger in gusts. A pure
    // function of the simulated time: deterministic, and Read sees it coming.
    private const int AmbientModes = 2;
    private static readonly float[] AmbientWavelength = [48f, 27f];
    private static readonly float[] AmbientShare = [0.65f, 0.35f];
    private static readonly float[] AmbientDriftX = [0.031f, -0.047f];
    private static readonly float[] AmbientDriftZ = [-0.023f, 0.039f];

    private void UpdateAmbient()
    {
        MiasmaSettings s = _settings;
        float[] ax = _ambientX, az = _ambientZ;
        int n = Grid.Size;
        float t = (float)Time;
        if (s.AmbientWind <= 0f)
        {
            Array.Clear(ax);
            Array.Clear(az);
        }
        else
        {
            float gust = MathF.Max(0f, MathF.Sin(MathF.Tau * t / s.AmbientGustPeriod));
            float strength = s.AmbientWind * (s.AmbientCalm + (1f - s.AmbientCalm) * gust * gust);
            for (int m = 0; m < AmbientModes; m++)
            {
                float k = MathF.Tau / AmbientWavelength[m], phaseX = AmbientDriftX[m] * t, phaseZ = AmbientDriftZ[m] * t + 1.7f * m;
                float[] sinX = _ambientSinX[m], cosX = _ambientCosX[m], sinZ = _ambientSinZ[m], cosZ = _ambientCosZ[m];
                float share = AmbientShare[m];
                for (int i = 0; i < n; i++)
                {
                    (float sx, float cx) = MathF.SinCos(k * (i + 0.5f) + phaseX);
                    (float sz, float cz) = MathF.SinCos(k * (i + 0.5f) + phaseZ);
                    sinX[i] = sx * share;
                    cosX[i] = cx * share;
                    sinZ[i] = sz;
                    cosZ[i] = cz;
                }
            }
            float[] sinX0 = _ambientSinX[0], cosX0 = _ambientCosX[0], sinX1 = _ambientSinX[1], cosX1 = _ambientCosX[1];
            for (int z = 0; z < n; z++)
            {
                float sinZ0 = _ambientSinZ[0][z], cosZ0 = _ambientCosZ[0][z], sinZ1 = _ambientSinZ[1][z], cosZ1 = _ambientCosZ[1][z];
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    ax[i] = strength * (sinX0[x] * cosZ0 + sinX1[x] * cosZ1);
                    az[i] = -strength * (cosX0[x] * sinZ0 + cosX1[x] * sinZ1);
                }
            }
        }

        // Wind nodes add their own wind where they reach.
        for (int k = 0; k < _windNodes.Count; k++)
        {
            WindNode node = _windNodes[k];
            (Vector2 min, Vector2 max) = node.Bounds;
            int x0 = Math.Max(0, (int)MathF.Floor(min.X)), x1 = Math.Min(n - 1, (int)MathF.Ceiling(max.X));
            int z0 = Math.Max(0, (int)MathF.Floor(min.Y)), z1 = Math.Min(n - 1, (int)MathF.Ceiling(max.Y));
            WindShadow? shadow = _shadows[k];
            float heading = node.Heading(t);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 w = node.WindAt(new Vector2(x + 0.5f, z + 0.5f), t);
                    if (shadow is not null) w *= shadow.Open(x, z, heading);
                    int i = z * n + x;
                    ax[i] += w.X;
                    az[i] += w.Y;
                }
            }
        }
    }

    /// <summary>Advances several steps.</summary>
    public void Step(int steps)
    {
        for (int k = 0; k < steps; k++) Step();
    }

    /// <summary>Pass 1: each edge flux accelerates with the surface drop and the wind; implicit drag (always stable).</summary>
    private void ComputeFluxes()
    {
        int n = Grid.Size;
        MiasmaSettings s = _settings;
        float dt = s.Dt, g = s.Gravity, drag = s.Drag, c = s.Pressure, beta = s.DeterminationHeight, yield = s.ForestYield;
        float alpha = s.ForestAttraction, thick = s.ForestThickening;
        float[] forest = Grid.Forest, level = _surface;
        float[] h = Density, ground = Grid.Ground, d = Grid.Determination, forestEast = Grid.ForestEast, forestSouth = Grid.ForestSouth;
        for (int i = 0; i < level.Length; i++) level[i] = Surface(ground[i], h[i], d[i], forest[i], c, beta, alpha, thick);
        float[] mobilityEast = Grid.MobilityEast, mobilitySouth = Grid.MobilitySouth, wx = WindX, wz = WindZ;
        float[] qe = FluxEast, qs = FluxSouth;
        float[] ambientXs = _ambientX, ambientZs = _ambientZ;
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float surface = level[i];
                float ambientX = ambientXs[i];
                float ambientZ = ambientZs[i];

                float k = mobilityEast[i];
                if (k > 0f)
                {
                    int j = i + 1;
                    float edge = 0.5f * (h[i] + h[j]);
                    float other = level[j];
                    float wind = 0.5f * (wx[i] + wx[j]) + ambientX;
                    float push = Yield(g * (surface - other) + drag * wind, yield * forestEast[i], edge);
                    qe[i] = edge > 0f ? (qe[i] + dt * edge * push) / (1f + dt * drag / k) : 0f;
                }
                else qe[i] = 0f;

                k = mobilitySouth[i];
                if (k > 0f)
                {
                    int j = i + n;
                    float edge = 0.5f * (h[i] + h[j]);
                    float other = level[j];
                    float wind = 0.5f * (wz[i] + wz[j]) + ambientZ;
                    float push = Yield(g * (surface - other) + drag * wind, yield * forestSouth[i], edge);
                    qs[i] = edge > 0f ? (qs[i] + dt * edge * push) / (1f + dt * drag / k) : 0f;
                }
                else qs[i] = 0f;
            }
        }
    }

    /// <summary>
    /// The forest holds the miasma back like a yield-stress fluid (mud, snow): a push weaker than the threshold does not
    /// move it; a stronger one moves it with the threshold taken off. The threshold is a stress, so it falls with the
    /// thickness: thick miasma runs downhill through the trees, thin miasma clings to them. Open ground has none.
    /// </summary>
    /// <summary>
    /// The level the miasma flows down: ground, plus its own thickness (less in the forest, where it piles up thicker),
    /// plus an invisible hill of determination, minus an invisible hollow where the forest is dense (the forest draws it
    /// in and holds it, as in the lore).
    /// </summary>
    private static float Surface(float ground, float thickness, float determination, float forest,
        float pressure, float determinationHeight, float attraction, float thickening) =>
        ground + pressure * (1f - thickening * forest) * thickness + determinationHeight * determination - attraction * forest;

    private const float MinYieldThickness = 0.1f;

    private static float Yield(float push, float stress, float thickness)
    {
        if (stress <= 0f) return push;
        float threshold = stress / MathF.Max(thickness, MinYieldThickness);
        if (push > threshold) return push - threshold;
        if (push < -threshold) return push + threshold;
        return 0f;
    }

    /// <summary>Pass 2: per cell, the factor that keeps its total outflow within what it has (never negative).</summary>
    private void LimitOutflow()
    {
        int n = Grid.Size;
        float dt = _settings.Dt;
        float[] h = Density, qe = FluxEast, qs = FluxSouth, scale = _scale;
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float outflow = MathF.Max(qe[i], 0f) + MathF.Max(qs[i], 0f);
                if (x > 0) outflow += MathF.Max(-qe[i - 1], 0f);
                if (z > 0) outflow += MathF.Max(-qs[i - n], 0f);
                outflow *= dt;
                // The small margin keeps float rounding from leaving a -1e-9 behind when a cell empties.
                scale[i] = outflow > h[i] ? h[i] * 0.99999f / outflow : 1f;
            }
        }
    }

    /// <summary>Pass 3: each edge is scaled by the factor of the cell it flows out of.</summary>
    private void ScaleFluxes()
    {
        int n = Grid.Size;
        float[] qe = FluxEast, qs = FluxSouth, scale = _scale;
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float e = qe[i];
                if (e != 0f) qe[i] = e * (e > 0f ? scale[i] : scale[i + 1]);
                float so = qs[i];
                if (so != 0f) qs[i] = so * (so > 0f ? scale[i] : scale[i + n]);
            }
        }
    }

    /// <summary>Pass 4: density += dt × (inflow − outflow).</summary>
    private void ApplyFluxes()
    {
        int n = Grid.Size;
        float dt = _settings.Dt;
        float[] h = Density, qe = FluxEast, qs = FluxSouth;
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float net = -qe[i] - qs[i];
                if (x > 0) net += qe[i - 1];
                if (z > 0) net += qs[i - n];
                h[i] += dt * net;
            }
        }
    }

    /// <summary>
    /// Growth, the only rule that creates miasma: logistic, only where there already is some, in forest, strongest
    /// where determination is 0, stopping at <see cref="MiasmaSettings.GrowthCap"/>.
    /// </summary>
    private void Grow()
    {
        float rate = _settings.GrowthRate * _settings.Dt, cap = _settings.GrowthCap;
        float[] h = Density, forest = Grid.Forest, d = Grid.Determination;
        double grown = 0;
        for (int i = 0; i < h.Length; i++)
        {
            float v = h[i];
            if (v < 1e-3f) continue; // it spreads by flowing; it grows by this rule
            float open = 1f - d[i];
            float add = rate * forest[i] * open * open * v * (1f - v / cap);
            if (add <= 0f) continue;
            h[i] = v + add;
            grown += add;
        }
        Grown += grown;
    }

    /// <summary>
    /// Miasma spread thinner than <see cref="MiasmaSettings.ThinThreshold"/> fades away, so a pocket does not end up
    /// as a film over the whole map (Valentin, 2026-12-21). Counted in <see cref="Dissipated"/>.
    /// </summary>
    private void DissipateThin()
    {
        float threshold = _settings.ThinThreshold, factor = _thinFadeFactor;
        float[] h = Density;
        double gone = 0;
        for (int i = 0; i < h.Length; i++)
        {
            float v = h[i];
            if (v <= 0f || v >= threshold) continue;
            float next = v * factor;
            if (next < 1e-3f) next = 0f;
            gone += v - next;
            h[i] = next;
        }
        Dissipated += gone;
    }

    /// <summary>Springs top up what is under their level, less where determination is high. Counted in <see cref="Sprung"/>.</summary>
    private void Fill()
    {
        float dt = _settings.Dt, t = (float)Time;
        double added = 0;
        for (int k = 0; k < Springs.Count; k++)
        {
            MiasmaSpring spring = Springs[k];
            float share = MathF.Min(1f, spring.Rate * dt) * spring.Pulse(t);
            if (share <= 0f) continue;
            var (x0, x1, z0, z1) = Bounds(spring.Center, spring.Radius);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), spring.Center);
                    if (distance >= spring.Radius) continue;
                    int i = Grid.Index(x, z);
                    float level = spring.Level * MathF.Min(1f, 2f * (1f - distance / spring.Radius)) * (1f - Math.Clamp(Grid.Determination[i], 0f, 1f));
                    float add = share * (level - Density[i]);
                    if (add <= 0f) continue;
                    Density[i] += add;
                    added += add;
                }
            }
        }
        Sprung += added;
    }

    /// <summary>Sinks take a share of what is over them. Counted in <see cref="Drained"/>.</summary>
    private void Drain()
    {
        float dt = _settings.Dt, t = (float)Time;
        for (int k = 0; k < Sinks.Count; k++)
        {
            MiasmaSink sink = Sinks[k];
            float rate = sink.Rate * sink.Pulse(t);
            if (rate <= 0f) continue;
            double taken = 0;
            var (x0, x1, z0, z1) = Bounds(sink.Center, sink.Radius);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), sink.Center);
                    if (distance >= sink.Radius) continue;
                    int i = Grid.Index(x, z);
                    float take = Density[i] * MathF.Min(1f, rate * dt * MathF.Min(1f, 2f * (1f - distance / sink.Radius)));
                    Density[i] -= take;
                    taken += take;
                }
            }
            Drained += taken;
            if (sink.Rises) Risen += taken;
        }
    }

    private void FadeWind()
    {
        float f = _windFadeFactor;
        float[] wx = WindX, wz = WindZ;
        for (int i = 0; i < wx.Length; i++)
        {
            wx[i] *= f;
            wz[i] *= f;
        }
    }

    // ------------------------------------------------------------------------------------------- Adding miasma

    /// <summary>
    /// Adds miasma on purpose (a debug key now; sources later): a disc of the given thickness with a soft rim, around a
    /// world point. Counted in <see cref="Released"/>. Returns the amount added (m³).
    /// </summary>
    public double Release(Vector2 at, float radius, float thickness)
    {
        double added = LayDisc(at, radius, thickness);
        Released += added;
        return added;
    }

    private double LayDisc(Vector2 at, float radius, float thickness)
    {
        var disc = new DiscVisitor(radius, thickness);
        ForEachCellWithin(at, radius, ref disc);
        return disc.Added;
    }

    private struct DiscVisitor(float radius, float thickness) : ICellVisitor
    {
        public double Added;

        public void Visit(MiasmaSimulation sim, int i, Vector2 offset, float distance)
        {
            float add = thickness * MathF.Min(1f, 2f * (1f - distance / radius));
            sim.Density[i] += add;
            Added += add;
        }
    }

    // ------------------------------------------------------------------------------------------- Player forces
    // Forces write a wind (m/s) into cells, keeping the stronger of the old and new values; it fades with
    // MiasmaSettings.WindFade. They move miasma, never create or destroy it.

    /// <summary>Walking through: pushes ahead along <paramref name="direction"/> and out to the sides.</summary>
    public void Push(Vector2 at, Vector2 direction, float radius, float speed)
    {
        var push = new PushVisitor(direction, radius, speed);
        ForEachCellWithin(at, radius, ref push);
    }

    private readonly struct PushVisitor(Vector2 direction, float radius, float speed) : ICellVisitor
    {
        public void Visit(MiasmaSimulation sim, int i, Vector2 offset, float distance)
        {
            Vector2 outward = distance > 1e-3f ? offset / distance : direction;
            Vector2 push = direction + outward;
            if (push.LengthSquared() < 1e-6f) push = outward;
            sim.Blow(i, Vector2.Normalize(push) * speed * (1f - distance / radius));
        }
    }

    /// <summary>
    /// Cut: pushes away to both sides of the segment a–b, opening a corridor. With <paramref name="turbulence"/> (0..1)
    /// the corridor is not a clean strip: its width wavers along the line and the push turns and gusts from cell to
    /// cell and from step to step, so a gas is torn rather than sliced (Valentin, 2026-12-21). The noise depends on
    /// the cell, the step and <paramref name="seed"/> only: deterministic.
    /// </summary>
    public void Cut(Vector2 a, Vector2 b, float halfWidth, float speed, float turbulence = 0f, int seed = 0)
    {
        Vector2 ab = b - a;
        float length2 = ab.LengthSquared();
        if (length2 < 1e-6f) return;
        float length = MathF.Sqrt(length2);
        var tangent = ab / length;
        var normal = new Vector2(-tangent.Y, tangent.X);
        float reach = halfWidth * (1f + 0.5f * turbulence);
        float time = StepCount / 6f;
        int x0 = (int)MathF.Floor(MathF.Min(a.X, b.X) - reach), x1 = (int)MathF.Ceiling(MathF.Max(a.X, b.X) + reach);
        int z0 = (int)MathF.Floor(MathF.Min(a.Y, b.Y) - reach), z1 = (int)MathF.Ceiling(MathF.Max(a.Y, b.Y) + reach);
        for (int z = Math.Max(0, z0); z <= Math.Min(Grid.Size - 1, z1); z++)
        {
            for (int x = Math.Max(0, x0); x <= Math.Min(Grid.Size - 1, x1); x++)
            {
                var centre = new Vector2(x + 0.5f, z + 0.5f);
                float t = Math.Clamp(Vector2.Dot(centre - a, ab) / length2, 0f, 1f);
                Vector2 offset = centre - (a + ab * t);
                float distance = offset.Length();
                float width = halfWidth;
                if (turbulence > 0f) width *= 1f + 0.45f * turbulence * Noise.Value(t * length / 3.5f, time * 0.4f, seed);
                if (distance >= width) continue;
                float side = Vector2.Dot(offset, normal) >= 0f ? 1f : -1f;
                Vector2 push = normal * side;
                float strength = speed * (1f - 0.5f * distance / width);
                if (turbulence > 0f)
                {
                    // The push swings up to ~50° and along the line, and gusts between half and one and a half times.
                    float swing = 0.9f * turbulence * Noise.Value(x / 2.5f, z / 2.5f, time, seed + 1);
                    (float sin, float cos) = MathF.SinCos(swing);
                    push = new Vector2(push.X * cos - push.Y * sin, push.X * sin + push.Y * cos)
                        + tangent * (0.5f * turbulence * Noise.Value(x / 3f, z / 3f, time, seed + 2));
                    strength *= 1f + 0.5f * turbulence * Noise.Value(x / 2f, z / 2f, time * 1.7f, seed + 3);
                }
                Blow(Grid.Index(x, z), Vector2.Normalize(push) * strength);
            }
        }
    }

    /// <summary>
    /// Draws the miasma out in a tongue (Milestone 7): along the line from <paramref name="root"/> to
    /// <paramref name="head"/>, and in towards that line so that it stays thin; around the root it gathers from
    /// <paramref name="gather"/> metres. A negative speed draws it back. Determination weakens it until it stops. Moves miasma, creates none.
    /// </summary>
    public void Draw(Vector2 root, Vector2 head, float halfWidth, float gather, float speed)
    {
        Vector2 along = head - root;
        float length = along.Length();
        if (length < 1e-3f) return;
        along /= length;
        var normal = new Vector2(-along.Y, along.X);
        float reach = MathF.Max(gather, 2f * halfWidth);
        int x0 = (int)MathF.Floor(MathF.Min(root.X, head.X) - reach), x1 = (int)MathF.Ceiling(MathF.Max(root.X, head.X) + reach);
        int z0 = (int)MathF.Floor(MathF.Min(root.Y, head.Y) - reach), z1 = (int)MathF.Ceiling(MathF.Max(root.Y, head.Y) + reach);
        for (int z = Math.Max(0, z0); z <= Math.Min(Grid.Size - 1, z1); z++)
        {
            for (int x = Math.Max(0, x0); x <= Math.Min(Grid.Size - 1, x1); x++)
            {
                Vector2 p = new Vector2(x + 0.5f, z + 0.5f) - root;
                float t = Vector2.Dot(p, along), side = Vector2.Dot(p, normal), off = MathF.Abs(side);
                if (t > length + 0.5f) continue;
                if (t < 0f)
                {
                    // Behind the root: from all around, towards it.
                    float d = p.Length();
                    if (d < gather && d > 1e-3f) Blow(Grid.Index(x, z), -p / d * speed * (1f - 0.5f * d / gather));
                    continue;
                }
                if (off > 2f * halfWidth) continue;
                float core = Math.Clamp(1.5f - off / halfWidth, 0f, 1f);
                Vector2 wind = along * (speed * core) - normal * (MathF.Sign(side) * MathF.Abs(speed) * 0.5f * MathF.Min(1f, off / halfWidth));
                int i = Grid.Index(x, z);
                Blow(i, wind * Math.Clamp(1f - 3f * Grid.Determination[i], 0f, 1f));
            }
        }
    }

    /// <summary>Whirl: gathers towards a point (inward with a swirl).</summary>
    public void Whirl(Vector2 at, float radius, float speed) => Radial(at, radius, -speed, 0.6f * speed);

    /// <summary>Spin: disperses in all directions.</summary>
    public void Spin(Vector2 at, float radius, float speed) => Radial(at, radius, speed, 0f);

    private void Radial(Vector2 at, float radius, float radialSpeed, float swirlSpeed)
    {
        var radial = new RadialVisitor(radius, radialSpeed, swirlSpeed);
        ForEachCellWithin(at, radius, ref radial);
    }

    private readonly struct RadialVisitor(float radius, float radialSpeed, float swirlSpeed) : ICellVisitor
    {
        public void Visit(MiasmaSimulation sim, int i, Vector2 offset, float distance)
        {
            if (distance < 1e-3f) return;
            Vector2 direction = offset / distance, tangent = new(-direction.Y, direction.X);
            float fall = MathF.Min(1f, distance / 1.5f) * (1f - distance / radius); // zero at the centre and the rim
            sim.Blow(i, (direction * radialSpeed + tangent * swirlSpeed) * fall * 2f);
        }
    }

    private void Blow(int i, Vector2 wind)
    {
        if (wind.LengthSquared() >= WindX[i] * WindX[i] + WindZ[i] * WindZ[i])
        {
            WindX[i] = wind.X;
            WindZ[i] = wind.Y;
        }
    }

    /// <summary>What a force does to one cell within its reach.</summary>
    private interface ICellVisitor
    {
        void Visit(MiasmaSimulation sim, int i, Vector2 offset, float distance);
    }

    /// <summary>
    /// Visits (index, offset from the point, distance) for cells whose centre is within the radius. A struct visitor
    /// instead of a lambda: a capturing lambda allocated ~100 bytes per call, and forces run every step.
    /// </summary>
    private void ForEachCellWithin<TVisitor>(Vector2 at, float radius, ref TVisitor visitor) where TVisitor : struct, ICellVisitor
    {
        int x0 = (int)MathF.Floor(at.X - radius), x1 = (int)MathF.Ceiling(at.X + radius);
        int z0 = (int)MathF.Floor(at.Y - radius), z1 = (int)MathF.Ceiling(at.Y + radius);
        for (int z = Math.Max(0, z0); z <= Math.Min(Grid.Size - 1, z1); z++)
        {
            for (int x = Math.Max(0, x0); x <= Math.Min(Grid.Size - 1, x1); x++)
            {
                Vector2 offset = new Vector2(x + 0.5f, z + 0.5f) - at;
                float distance = offset.Length();
                if (distance < radius) visitor.Visit(this, Grid.Index(x, z), offset, distance);
            }
        }
    }
}
