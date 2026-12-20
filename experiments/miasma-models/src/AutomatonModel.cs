namespace MiasmaModels;

/// <summary>
/// Option C — rule-based cellular automaton (falling-sand style): cells are visited one by one and update in place.
/// Rule 1 (weight): send part of the level difference to the lower neighbours (level = terrain + thickness + determination hill),
/// slowed by the edge mobility. Rule 2 (wind): send a fraction along the wind to the x and z neighbours.
/// Every transfer is "take from me, give to you": conservative. The visiting order alternates between four sweeps
/// so no direction is favoured on average; it is deterministic but inherently sequential.
/// </summary>
public sealed class AutomatonModel(Grid grid, Params p) : Model(grid, p)
{
    public override string Name => "automaton";
    public override Model CreateEmpty() => new AutomatonModel(Grid, P);

    /// <summary>Fraction of the level difference moved per visit (0.5 would level two cells in one go).</summary>
    public float Share { get; init; } = 0.2f;

    protected override void Transport()
    {
        int n = N;
        int sweep = (int)(StepCount & 3);
        bool xRev = (sweep & 1) != 0, zRev = (sweep & 2) != 0;
        for (int zi = 0; zi < n; zi++)
        {
            int z = zRev ? n - 1 - zi : zi;
            for (int xi = 0; xi < n; xi++)
            {
                int x = xRev ? n - 1 - xi : xi;
                Visit(x, z);
            }
        }
    }

    private void Visit(int x, int z)
    {
        int n = N, i = z * n + x;
        float[] h = Density;
        float hi = h[i];
        if (hi <= 0f) return;
        var g = Grid;
        float c = P.Pressure, beta = P.DeterminationHeight;
        float li = g.H[i] + c * hi + beta * g.D[i];

        // Rule 1: weight. Differences towards lower neighbours, weighted by edge mobility.
        float dW = 0f, dE = 0f, dN = 0f, dS = 0f;
        if (x > 0) dW = MathF.Max(0f, li - Level(i - 1)) * g.KEast[i - 1];
        if (x < n - 1) dE = MathF.Max(0f, li - Level(i + 1)) * g.KEast[i];
        if (z > 0) dN = MathF.Max(0f, li - Level(i - n)) * g.KSouth[i - n];
        if (z < n - 1) dS = MathF.Max(0f, li - Level(i + n)) * g.KSouth[i];
        float sum = dW + dE + dN + dS;
        if (sum > 0f)
        {
            float move = MathF.Min(hi, Share * sum);
            float f = move / sum;
            Transfer(i, i - 1, dW * f); Transfer(i, i + 1, dE * f);
            Transfer(i, i - n, dN * f); Transfer(i, i + n, dS * f);
        }

        // Rule 2: wind.
        float wx = WindX[i], wz = WindZ[i];
        float speed = MathF.Abs(wx) + MathF.Abs(wz);
        if (speed > 0.05f)
        {
            float frac = MathF.Min(0.5f, speed * P.Dt);
            float amount = h[i] * frac;
            if (wx > 0f && x < n - 1) Transfer(i, i + 1, amount * wx / speed * g.KEast[i]);
            else if (wx < 0f && x > 0) Transfer(i, i - 1, amount * -wx / speed * g.KEast[i - 1]);
            if (wz > 0f && z < n - 1) Transfer(i, i + n, amount * wz / speed * g.KSouth[i]);
            else if (wz < 0f && z > 0) Transfer(i, i - n, amount * -wz / speed * g.KSouth[i - n]);
        }
    }

    private float Level(int j) => Grid.H[j] + P.Pressure * Density[j] + P.DeterminationHeight * Grid.D[j];

    private void Transfer(int from, int to, float amount)
    {
        if (amount <= 0f) return;
        amount = MathF.Min(amount, Density[from]);
        Density[from] -= amount;
        Density[to] += amount;
    }
}
