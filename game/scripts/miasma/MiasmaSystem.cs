using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.World;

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

    private IReadOnlyList<MiasmaZone> _zones = [];
    private double _accumulator;
    private int _timeScaleIndex;
    private double _sinceSettingsCheck;
    private bool _usingTuning;
    private readonly Stopwatch _watch = new();

    public MiasmaSimulation? Simulation { get; private set; }

    /// <summary>Raised after the simulation stepped (once per physics tick in which it stepped).</summary>
    public event Action? Stepped;

    /// <summary>Time multiplier of the miasma (1, 4 or 16).</summary>
    public float TimeScale => TimeScales[_timeScaleIndex];

    /// <summary>Mean cost of the steps of the last tick that stepped (ms).</summary>
    public double StepMilliseconds { get; private set; }

    /// <summary>Builds the grid and the simulation for this world and lays the prototype's zones.</summary>
    public void Start(WorldData world, MiasmaSettings? settings = null)
    {
        Tuning ??= new MiasmaTuning();
        MiasmaSettings s = settings ?? Tuning.ToSettings();
        var grid = MiasmaGrid.FromWorld(world, s);
        Simulation = new MiasmaSimulation(grid, s);
        _zones = MiasmaZone.ForPrototype(world, grid);
        Simulation.Reset(_zones);
        Simulation.WindNodes = MiasmaZone.WindForPrototype(_zones);
        _usingTuning = settings is null;
        GD.Print($"Miasma: {grid.Size}×{grid.Size} cells, {_zones.Count} zones, {Simulation.Mass():0} m³");
    }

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
            ApplyForces();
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
    /// Starts a Cut along a world segment. The wind that opens the corridor is applied on every step for
    /// <paramref name="seconds"/> of game time: it hits <paramref name="burst"/> times harder at first and eases off
    /// (an impact, then a push), torn by <paramref name="turbulence"/> (0..1). Then the miasma closes in by itself.
    /// </summary>
    public void StartCut(Vector3 from, Vector3 to, float halfWidth, float speed, float seconds, float burst = 2.5f, float turbulence = 0.8f)
    {
        _cutSeed++;
        _cuts.Add(new ActiveCut(new System.Numerics.Vector2(from.X, from.Z), new System.Numerics.Vector2(to.X, to.Z),
            halfWidth, speed, burst, turbulence, _cutSeed, 0, Mathf.CeilToInt(seconds / StepInterval)));
    }

    /// <summary>Cuts still being applied.</summary>
    public int ActiveCuts => _cuts.Count;

    private void ApplyForces()
    {
        for (int k = _cuts.Count - 1; k >= 0; k--)
        {
            ActiveCut cut = _cuts[k];
            // Burst: from `Burst` times the speed down to the speed, with a 0.25 s time constant (game time).
            float elapsed = cut.Step * StepInterval;
            float speed = cut.Speed * (1f + (cut.Burst - 1f) * Mathf.Exp(-elapsed / 0.25f));
            Simulation!.Cut(cut.From, cut.To, cut.HalfWidth, speed, cut.Turbulence, cut.Seed);
            if (cut.Step + 1 >= cut.Steps) _cuts.RemoveAt(k);
            else _cuts[k] = cut with { Step = cut.Step + 1 };
        }
    }

    private readonly record struct ActiveCut(System.Numerics.Vector2 From, System.Numerics.Vector2 To, float HalfWidth,
        float Speed, float Burst, float Turbulence, int Seed, int Step, int Steps);

    private readonly List<ActiveCut> _cuts = [];
    private int _cutSeed;

    public void ResetToZones()
    {
        Simulation?.Reset(_zones);
        _cuts.Clear();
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
        if (!_usingTuning || Tuning is null) return;
        _sinceSettingsCheck += delta;
        if (_sinceSettingsCheck < 1.0) return;
        _sinceSettingsCheck = 0;
        MiasmaSettings fromTuning = Tuning.ToSettings();
        if (fromTuning != Simulation!.Settings) Simulation.Settings = fromTuning;
    }
}
