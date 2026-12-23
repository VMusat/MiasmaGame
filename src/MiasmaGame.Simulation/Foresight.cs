namespace MiasmaGame.Simulation;

/// <summary>
/// Read: where the miasma will be. A copy of the simulation, its wind and the Cuts at work runs ahead in the background
/// and keeps what it finds. The simulation is deterministic, so what is shown is exactly what will happen unless somebody acts.
/// </summary>
public sealed class Foresight : IDisposable
{
    /// <summary>Steps between one kept moment and the next.</summary>
    public const int Every = 10;

    private readonly MiasmaSimulation _ahead;
    private readonly CutForces _cuts = new();
    private readonly TongueForces _tongues = new();
    private readonly float[][] _moments;
    private Task _work = Task.CompletedTask;
    private volatile bool _stop;
    private volatile int _ready;
    private long _from;

    /// <param name="moments">How many moments it looks ahead (each <see cref="Every"/> steps).</param>
    public Foresight(MiasmaSimulation like, int moments)
    {
        ArgumentNullException.ThrowIfNull(like);
        _ahead = like.Clone();
        _moments = new float[moments + 1][];
        for (int k = 0; k <= moments; k++) _moments[k] = new float[like.Density.Length];
    }

    /// <summary>The last step it knows so far; under the starting one if it knows nothing.</summary>
    public long KnownUntil => _from + (_ready - 1) * (long)Every;

    /// <summary>Starts looking ahead from now. Only the copy is made here; the rest runs in the background.</summary>
    /// <param name="tongues">The tongues that go for people; ahead, people stay where they are now.</param>
    public void Start(MiasmaSimulation now, CutForces cuts, float stepSeconds, TongueForces? tongues = null)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(cuts);
        Stop();
        now.CopyTo(_ahead);
        cuts.CopyTo(_cuts);
        if (tongues is null) _tongues.Eagerness = 0f;
        else tongues.CopyTo(_tongues);
        _from = now.StepCount;
        _stop = false;
        _work = Task.Run(() => Run(stepSeconds));
    }

    private void Run(float stepSeconds)
    {
        for (int k = 0; k < _moments.Length; k++)
        {
            for (int s = 0; k > 0 && s < Every; s++)
            {
                if (_stop) return;
                _cuts.Apply(_ahead, stepSeconds);
                _tongues.Apply(_ahead, stepSeconds);
                _ahead.Step();
            }
            Array.Copy(_ahead.Density, _moments[k], _ahead.Density.Length);
            _ready = k + 1;
        }
    }

    /// <summary>
    /// The miasma's thickness at a step (between two kept moments, a mix of both). False if it is not known (yet).
    /// </summary>
    public bool Look(double step, float[] into)
    {
        ArgumentNullException.ThrowIfNull(into);
        int ready = _ready;
        double at = (step - _from) / Every;
        if (ready == 0 || at < 0 || at > ready - 1) return false;
        int k = Math.Min((int)at, ready - 1);
        float share = (float)(at - k);
        float[] a = _moments[k], b = _moments[Math.Min(k + 1, ready - 1)];
        if (share == 0f) Array.Copy(a, into, a.Length);
        else for (int i = 0; i < a.Length; i++) into[i] = a[i] + (b[i] - a[i]) * share;
        return true;
    }

    /// <summary>Forgets it all; waits at most for the step it was on.</summary>
    public void Stop()
    {
        _stop = true;
        _work.Wait();
        _ready = 0;
    }

    /// <summary>Waits until it has looked as far as it can (tests).</summary>
    public void Finish() => _work.Wait();

    public void Dispose() => Stop();
}
