using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>The miasma's base layer where a body stands.</summary>
/// <param name="Thickness">Thickness of the layer there (m); 0 off the grid.</param>
/// <param name="FeetAboveGround">Height (m) of the feet over the ground there.</param>
public readonly record struct MiasmaContact(float Thickness, float FeetAboveGround);

/// <summary>
/// The miasma in the game: owns the simulation (pure C#, src/MiasmaGame.Simulation), lays the level's zones and steps
/// it at its own fixed rate (20 Hz) from <c>_PhysicsProcess</c> (docs/tech/godot-4.8.md §8). Debug keys:
/// <list type="bullet">
/// <item>miasma_time_scale (F4): time ×1, ×4, ×16, to see minutes of behaviour in seconds;</item>
/// <item>miasma_release (F6): release a pocket where <see cref="ReleaseAt"/> points (the player);</item>
/// <item>miasma_reset (F7): back to the level's zones.</item>
/// </list>
/// </summary>
public partial class MiasmaSystem : Node
{
    private static readonly StringName ActionTimeScale = "miasma_time_scale";
    private static readonly StringName ActionRelease = "miasma_release";
    private static readonly StringName ActionReset = "miasma_reset";
    private static readonly StringName MonitorStep = "miasma/step_ms";
    private static readonly float[] TimeScales = [1f, 4f, 16f];

    /// <summary>Seconds of game between simulation steps (20 Hz). How much miasma time a step advances is the
    /// settings' Dt (see <see cref="MiasmaTuning.TimeRate"/>).</summary>
    public const float StepInterval = 0.05f;

    /// <summary>The tunable values (edit in the inspector, also while running).</summary>
    [Export] public MiasmaTuning? Tuning;
    /// <summary>Where the release key drops miasma (the player).</summary>
    [Export] public Node3D? ReleaseAt;
    [Export] public float ReleaseRadius = 5f;
    [Export] public float ReleaseThickness = 2f;
    /// <summary>Most steps taken in one physics tick (so a slow frame does not snowball).</summary>
    [Export] public int MaxStepsPerTick = 24;
    /// <summary>Time multiplier at start: 0 = ×1, 1 = ×4, 2 = ×16 (the capture scene runs fast).</summary>
    [Export] public int StartTimeScale;

    private LevelData _level = new();

    /// <summary>The tall walls of the level. Off in the scenes that only measure walking, whose player cuts nothing.</summary>
    [Export] public bool Walls = true;
    private double _accumulator;
    private int _timeScaleIndex;
    private double _sinceSettingsCheck;
    private readonly Stopwatch _watch = new();

    public MiasmaSimulation? Simulation { get; private set; }

    /// <summary>Raised after the simulation stepped (once per physics tick in which it stepped).</summary>
    public event Action? Stepped;

    /// <summary>Time multiplier of the miasma (1, 4 or 16).</summary>
    public float TimeScale => TimeScales[_timeScaleIndex];

    /// <summary>Mean cost of the steps of the last tick that stepped (ms).</summary>
    public double StepMilliseconds { get; private set; }

    /// <summary>The settings a level starts with: the tuning resource's.</summary>
    public MiasmaSettings StartSettings => (Tuning ??= new MiasmaTuning()).ToSettings();

    /// <summary>Builds the grid and the simulation of a level, with its miasma as the player finds it.</summary>
    public void Start(LevelData level)
    {
        ArgumentNullException.ThrowIfNull(level);
        _level = Walls ? level : level with { Walls = [] };
        MiasmaSettings s = StartSettings;
        Simulation = _level.NewSimulation(s);
        Tongues.Eagerness = level.Tongues;
        GD.Print($"Miasma: {level.Name}, {Simulation.Grid.Size}×{Simulation.Grid.Size} cells, {Simulation.Mass():0} m³");
    }

    /// <summary>The level it was started with.</summary>
    public LevelData Level => _level;

    public override void _Ready()
    {
        Tuning ??= new MiasmaTuning();
        _timeScaleIndex = Math.Clamp(StartTimeScale, 0, TimeScales.Length - 1);
        Performance.AddCustomMonitor(MonitorStep, Callable.From(() => StepMilliseconds));
    }

    public override void _ExitTree()
    {
        if (Performance.HasCustomMonitor(MonitorStep)) Performance.RemoveCustomMonitor(MonitorStep);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Simulation is null) return;
        ApplyTuningChanges(delta);
        _accumulator += delta * TimeScale;
        double dt = StepInterval;
        int steps = 0;
        _watch.Restart();
        while (_accumulator >= dt && steps < MaxStepsPerTick)
        {
            _cuts.Apply(Simulation, StepInterval);
            MindPeople();
            Tongues.Apply(Simulation, StepInterval);
            Simulation.Step();
            _accumulator -= dt;
            steps++;
        }
        if (steps == MaxStepsPerTick) _accumulator = 0; // fell behind: drop the backlog rather than snowball
        if (steps == 0) return;
        StepMilliseconds = _watch.Elapsed.TotalMilliseconds / steps;
        Stepped?.Invoke();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionTimeScale)) CycleTimeScale();
        else if (@event.IsActionPressed(ActionRelease)) ReleaseHere();
        else if (@event.IsActionPressed(ActionReset)) ResetToZones();
    }

    public void CycleTimeScale() => _timeScaleIndex = (_timeScaleIndex + 1) % TimeScales.Length;

    /// <summary>Drops a pocket of miasma at <see cref="ReleaseAt"/>. Returns the amount added (m³).</summary>
    public double ReleaseHere()
    {
        if (Simulation is null || ReleaseAt is null) return 0;
        Vector3 p = ReleaseAt.GlobalPosition;
        return Simulation.Release(new System.Numerics.Vector2(p.X, p.Z), ReleaseRadius, ReleaseThickness);
    }

    /// <summary>
    /// Starts a Cut along a line of the map: it runs along it, hits, and holds the way open for as long as the
    /// Montaraz's power and the place allow (<see cref="CutStrength.With"/>).
    /// </summary>
    /// <returns>How strong it really is there.</returns>
    public CutStrength StartCut(Vector3 from, Vector3 to, CutStrength strength, float power = 1f)
    {
        System.Numerics.Vector2 a = new(from.X, from.Z), b = new(to.X, to.Z);
        CutStrength s = strength.With(power, _level.Pace * MiasmaWall.ClosingAlong(_level.Walls, a, b));
        _cuts.Start(a, b, s);
        Tongues.Sever(a, b);
        CutStarted?.Invoke(from, to, s);
        return s;
    }

    /// <summary>A Cut has just struck: where, and how strong it really is there.</summary>
    public event Action<Vector3, Vector3, CutStrength>? CutStarted;

    /// <summary>Cuts still being applied.</summary>
    public int ActiveCuts => _cuts.Count;

    private readonly CutForces _cuts = new();

    /// <summary>Has somebody look ahead from now, with the wind and the Cuts at work.</summary>
    public void Foresee(Foresight foresight)
    {
        ArgumentNullException.ThrowIfNull(foresight);
        if (Simulation is not null) foresight.Start(Simulation, _cuts, StepInterval, Tongues);
    }

    /// <summary>The tongues that go for who lingers by the edge (Milestone 7).</summary>
    public TongueForces Tongues { get; } = new();

    /// <summary>Whom the miasma can go for, and whether it minds them now. The first is the player.</summary>
    public List<(Node3D Body, Func<bool> There)> People { get; } = [];

    /// <summary>One begins to swell towards somebody (index in <see cref="People"/>).</summary>
    public event Action<HarmfulTongue>? TongueStarted;

    private int _lastTongue = -1;

    // Up on a rock or a log they are out of its reach.
    private const float OutOfReach = 1.1f;

    private void MindPeople()
    {
        for (int k = 0; k < People.Count && k < TongueForces.People; k++)
        {
            Vector3 p = People[k].Body.GlobalPosition;
            Tongues.Mind(k, new System.Numerics.Vector2(p.X, p.Z), People[k].There() && ContactAt(p).FeetAboveGround < OutOfReach);
        }
        foreach (HarmfulTongue tongue in Tongues.Tongues)
        {
            if (tongue.Id <= _lastTongue) continue;
            _lastTongue = tongue.Id;
            TongueStarted?.Invoke(tongue);
            break;
        }
    }

    public void ResetToZones()
    {
        if (Simulation is not null) _level.Lay(Simulation);
        _cuts.Clear();
        Tongues.Clear();
        _accumulator = 0;
    }

    /// <summary>The miasma on a body with its feet at a world position. Off the grid there is none.</summary>
    public MiasmaContact ContactAt(Vector3 feet)
    {
        if (Simulation is not { } sim) return default;
        var (x, z) = MiasmaGrid.CellOf(new System.Numerics.Vector2(feet.X, feet.Z));
        if (!sim.Grid.Contains(x, z)) return default;
        int i = sim.Grid.Index(x, z);
        return new MiasmaContact(sim.Density[i], feet.Y - sim.Grid.Ground[i]);
    }

    /// <summary>Thickness of the miasma at a world position (m).</summary>
    public float DensityAt(Vector3 world) =>
        Simulation?.DensityAt(new System.Numerics.Vector2(world.X, world.Z)) ?? 0f;

    private void ApplyTuningChanges(double delta)
    {
        if (Tuning is null) return;
        _sinceSettingsCheck += delta;
        if (_sinceSettingsCheck < 1.0) return;
        _sinceSettingsCheck = 0;
        MiasmaSettings fromTuning = _level.At(Tuning.ToSettings());
        if (fromTuning != Simulation!.Settings) Simulation.Settings = fromTuning;
    }
}
