namespace MiasmaModels;

/// <summary>
/// Finite-volume base for the pipe and Darcy models. Each cell owns two signed edge fluxes (m³/s): to its east
/// neighbour (QE) and to its south neighbour (QS). A step is four passes, each a pure function of the previous
/// pass, so rows can run on any thread in any order and the result is bit-identical:
///   1. compute edge fluxes (model specific);
///   2. per cell, the factor that scales its outflow so it never sends more than it has (no negative density);
///   3. scale each edge by its upwind cell's factor;
///   4. density += dt × (inflow − outflow).
/// Every edge flux is subtracted from one cell and added to the other: mass is conserved up to float rounding.
/// </summary>
public abstract class FluxModel : Model
{
    protected FluxModel(Grid grid, Params p) : base(grid, p)
    {
        QE = new float[grid.Count];
        QS = new float[grid.Count];
        Scale = new float[grid.Count];
        _pass1 = FluxRows; _pass2 = LimitRows; _pass3 = ScaleRows; _pass4 = ApplyRows;
    }

    protected float[] QE { get; }
    protected float[] QS { get; }
    private float[] Scale { get; }

    private readonly Action<int> _pass1, _pass2, _pass3, _pass4;
    private const int RowsPerBand = 16;

    protected override void Transport()
    {
        Run(_pass1); Run(_pass2); Run(_pass3); Run(_pass4);
    }

    private void Run(Action<int> pass)
    {
        int bands = (N + RowsPerBand - 1) / RowsPerBand;
        if (P.Parallel) System.Threading.Tasks.Parallel.For(0, bands, pass);
        else for (int b = 0; b < bands; b++) pass(b);
    }

    private void FluxRows(int band)
    {
        int z1 = Math.Min(N, (band + 1) * RowsPerBand);
        for (int z = band * RowsPerBand; z < z1; z++) ComputeFluxRow(z);
    }

    /// <summary>Fill QE and QS for the cells of row z (edges to the east and to the south).</summary>
    protected abstract void ComputeFluxRow(int z);

    private void LimitRows(int band)
    {
        int n = N, z1 = Math.Min(N, (band + 1) * RowsPerBand);
        float dt = P.Dt;
        float[] h = Density, qe = QE, qs = QS, s = Scale;
        for (int z = band * RowsPerBand; z < z1; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float o = MathF.Max(qe[i], 0f) + MathF.Max(qs[i], 0f);
                if (x > 0) o += MathF.Max(-qe[i - 1], 0f);
                if (z > 0) o += MathF.Max(-qs[i - n], 0f);
                o *= dt;
                // The small margin keeps float rounding from leaving a -1e-9 behind when a cell empties.
                s[i] = o > h[i] ? h[i] * 0.99999f / o : 1f;
            }
        }
    }

    private void ScaleRows(int band)
    {
        int n = N, z1 = Math.Min(N, (band + 1) * RowsPerBand);
        float[] qe = QE, qs = QS, s = Scale;
        for (int z = band * RowsPerBand; z < z1; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float e = qe[i];
                if (e != 0f) qe[i] = e * (e > 0f ? s[i] : s[i + 1]);
                float so = qs[i];
                if (so != 0f) qs[i] = so * (so > 0f ? s[i] : s[i + n]);
            }
        }
    }

    private void ApplyRows(int band)
    {
        int n = N, z1 = Math.Min(N, (band + 1) * RowsPerBand);
        float dt = P.Dt;
        float[] h = Density, qe = QE, qs = QS;
        for (int z = band * RowsPerBand; z < z1; z++)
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

    public override void CopyTo(Model target)
    {
        base.CopyTo(target);
        var t = (FluxModel)target;
        Array.Copy(QE, t.QE, QE.Length);
        Array.Copy(QS, t.QS, QS.Length);
    }

    public override ulong Hash()
    {
        ulong h = base.Hash();
        foreach (float v in QE) { h ^= BitConverter.SingleToUInt32Bits(v); h *= 1099511628211UL; }
        foreach (float v in QS) { h ^= BitConverter.SingleToUInt32Bits(v); h *= 1099511628211UL; }
        return h;
    }
}

/// <summary>
/// Option A — virtual pipes (O'Brien &amp; Hodgins 1995, Mei et al. 2007) adapted to a heavy gas: each edge flux has
/// momentum. It accelerates with the drop of the miasma surface (terrain + thickness + determination hill) and the
/// player's wind, and is damped by drag, which is stronger in the forest (drag / mobility). Shallow-water-like:
/// waves, inertia, and swirls that keep turning after a force stops.
/// </summary>
public sealed class PipesModel(Grid grid, Params p) : FluxModel(grid, p)
{
    public override string Name => "pipes";
    public override Model CreateEmpty() => new PipesModel(Grid, P);

    protected override void ComputeFluxRow(int z)
    {
        int n = N;
        float dt = P.Dt, g = P.Gravity, drag = P.Drag, c = P.Pressure, beta = P.DeterminationHeight;
        float[] h = Density, H = Grid.H, D = Grid.D, ke = Grid.KEast, ks = Grid.KSouth, wx = WindX, wz = WindZ;
        float[] qe = QE, qs = QS;
        for (int x = 0; x < n; x++)
        {
            int i = z * n + x;
            float pi = H[i] + c * h[i] + beta * D[i];
            float k = ke[i];
            if (k > 0f)
            {
                int j = i + 1;
                float he = 0.5f * (h[i] + h[j]);
                float pj = H[j] + c * h[j] + beta * D[j];
                float w = 0.5f * (wx[i] + wx[j]);
                // Implicit drag: unconditionally stable damping.
                qe[i] = he > 0f ? (qe[i] + dt * he * (g * (pi - pj) + drag * w)) / (1f + dt * drag / k) : 0f;
            }
            else qe[i] = 0f;

            k = ks[i];
            if (k > 0f)
            {
                int j = i + n;
                float he = 0.5f * (h[i] + h[j]);
                float pj = H[j] + c * h[j] + beta * D[j];
                float w = 0.5f * (wz[i] + wz[j]);
                qs[i] = he > 0f ? (qs[i] + dt * he * (g * (pi - pj) + drag * w)) / (1f + dt * drag / k) : 0f;
            }
            else qs[i] = 0f;
        }
    }
}

/// <summary>
/// Option B — flux-form advection without momentum (Darcy's law for flow through a porous medium): the velocity on
/// each edge is mobility × (surface slope × Gravity / Drag + wind); the flux carries the upwind cell's density
/// (donor cell, first-order upwind). Equivalent to option A with infinite drag.
/// </summary>
public sealed class DarcyModel(Grid grid, Params p) : FluxModel(grid, p)
{
    public override string Name => "darcy";
    public override Model CreateEmpty() => new DarcyModel(Grid, P);

    protected override void ComputeFluxRow(int z)
    {
        int n = N;
        float mob = P.Gravity / P.Drag, c = P.Pressure, beta = P.DeterminationHeight;
        float[] h = Density, H = Grid.H, D = Grid.D, ke = Grid.KEast, ks = Grid.KSouth, wx = WindX, wz = WindZ;
        float[] qe = QE, qs = QS;
        for (int x = 0; x < n; x++)
        {
            int i = z * n + x;
            float pi = H[i] + c * h[i] + beta * D[i];
            float k = ke[i];
            if (k > 0f)
            {
                int j = i + 1;
                float u = k * (mob * (pi - (H[j] + c * h[j] + beta * D[j])) + 0.5f * (wx[i] + wx[j]));
                qe[i] = u * (u > 0f ? h[i] : h[j]);
            }
            else qe[i] = 0f;

            k = ks[i];
            if (k > 0f)
            {
                int j = i + n;
                float u = k * (mob * (pi - (H[j] + c * h[j] + beta * D[j])) + 0.5f * (wz[i] + wz[j]));
                qs[i] = u * (u > 0f ? h[i] : h[j]);
            }
            else qs[i] = 0f;
        }
    }
}
