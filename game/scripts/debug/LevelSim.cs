using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Levels;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.Stalkers;
using MiasmaGame.Survival;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// A simulated player in a level (scripts/playsim.ps1 -Scene LevelSim -Level lung), in the whole game: its body, its
/// companions, the real Cut. It plans like the ones of the map (tools/LevelWorkshop), so that the two can be compared.
/// PLAY_STYLE: patient (reads 8 s ahead and remembers the cycle), cutter (reads and opens its way), and three that only see
/// the present: newcomer (walks), slasher (cuts) and hurried (runs); PLAY_CHANCE: who comes, when it starts and how it misses. Prints one PLAY line.
/// </summary>
public partial class LevelSim : Node
{
    private const float Limit = 170f, FrameSeconds = 0.5f, CutLength = 11f;

    private Forest _forest = null!;
    private CompanionGroup _group = null!;
    private MobilityCharacter _player = null!;
    private DissolutionMeter _meter = null!;
    private Concentration _concentration = null!;
    private AspectPower _power = null!;
    private ThirdPersonCamera _camera = null!;
    private LevelRun _run = null!;
    private LevelSolver _solver = null!;
    private float _noticed; // the most the miasma has minded anybody (a tongue at 3), and how long it has minded the player
    private double _near;
    private StalkerPack _pack = null!;
    private Vector3 _aside;
    private float _reacts, _hunted;
    private int _bitten, _bittenOthers;
    private Random _random = new(1);
    private string _style = "patient";
    private Forecast? _cycle;
    private float[][] _secondsTo = [];
    private int[] _goals = [];
    private Crossers _who = Crossers.Escort;
    private List<TimedStep>? _plan;
    private float _time, _planned, _late, _replan, _start, _worst, _waited, _committed = -1f, _real, _spent, _lastPower;
    private double _cycleClock;
    private int _cuts, _empty, _down, _phase, _chance = 1, _jumps;
    private Vector3 _aimAt;
    private Vector2 _from, _to;
    private bool _done;
    private readonly bool _trace = OS.GetEnvironment("PLAY_TRACE").Length > 0;

    // cutter and patient foresee; slasher, newcomer and hurried only see what is there.
    private bool Cuts => _style is "cutter" or "slasher";
    private bool Reads => _style is "cutter" or "patient" or "reader";

    public override void _Ready()
    {
        ProcessPhysicsPriority = -5;
        _forest = GetParent().GetNode<Forest>("Forest");
        _group = _forest.GetNode<CompanionGroup>("Companions");
        _player = _forest.GetNode<MobilityCharacter>("Player");
        _meter = _forest.GetNode<DissolutionMeter>("Dissolution");
        _concentration = _forest.GetNode<Concentration>("Concentration");
        _power = _forest.GetNode<AspectPower>("AspectPower");
        _camera = _forest.GetNode<ThirdPersonCamera>("CameraRig");
        _run = _forest.GetNode<LevelRun>("LevelRun");
        _player.ReadDeviceInput = false;
        _pack = _forest.GetNode<StalkerPack>("Stalkers");
        _pack.Bitten += who =>
        {
            if (who == 0) _bitten++;
            else _bittenOthers++;
        };
        if (OS.GetEnvironment("PLAY_STYLE") is { Length: > 0 } style) _style = style;
        if (int.TryParse(OS.GetEnvironment("PLAY_CHANCE"), out int chance)) _chance = chance;
        if (OS.GetEnvironment("PLAY_TONGUES") is { Length: > 0 } tongues) _forest.Miasma.Tongues.Eagerness = float.Parse(tongues, CultureInfo.InvariantCulture);
        _random = new Random(_chance * 7919);
        _group.CastByChance((ulong)_chance);
        if (OS.GetEnvironment("PLAY_ORDER") == "close") _group.Give(CompanionOrder.Close);
        _group.StateChanged += (_, before) => { if (before == CompanionState.Standing) _down++; };

        LevelData level = _forest.Level;
        _solver = new LevelSolver(level.World);
        // Logs only for whoever is asked to: PLAY_LOGS=1.
        bool logs = OS.GetEnvironment("PLAY_LOGS") == "1";
        _who = _style switch
        {
            "hurried" => new Crossers(6.4f, 0.35f, 0.4f, logs, 1.5f),
            "cutter" or "slasher" => new Crossers(4.3f, 0.12f, 0.4f, logs, 2.5f),
            "newcomer" => new Crossers(4.3f, 0.1f, 0.4f, logs, 1.5f),
            // It keeps its people in mind: they walk several metres behind.
            _ => new Crossers(4.3f, 0.12f, logs ? 1f : 0.4f, logs, 2.5f),
        };
        int[] goals = [_solver.NodeAt(level.Exit)];
        if (level.Errand is { } errand) goals = [_solver.NodeAt(errand), .. goals];
        _goals = goals;
        _secondsTo = [.. _goals.Select(g => _solver.SecondsTo(g, _who))];
        MiasmaSimulation sim = _forest.Miasma.Simulation!;
        if (_style == "patient")
        {
            float longest = level.Springs.Select(s => s.Period).Concat(level.Winds.Select(w => w.Period)).Max();
            _cycle = Ahead(sim, longest / sim.Settings.Dt * MiasmaSystem.StepInterval, loops: true);
        }
        // Each comes in at another moment of the cycle.
        _start = 2.5f + (OS.GetEnvironment("PLAY_NOW").Length > 0 ? 0f : (float)_random.NextDouble() * 40f);
        _lastPower = _power.Current;
        Look(CompanionGroup.Scene(_solver.PositionOf(_goals[0])), 1f);
        _concentration.Cursor = GetViewport().GetVisibleRect().Size * 0.5f;
    }

    private static Forecast Ahead(MiasmaSimulation sim, float seconds, bool loops)
    {
        MiasmaSimulation copy = sim.Clone();
        int steps = Mathf.RoundToInt(FrameSeconds / MiasmaSystem.StepInterval), count = Mathf.RoundToInt(seconds / FrameSeconds);
        var frames = new List<float[]>(count);
        for (int k = 0; k < count; k++)
        {
            frames.Add((float[])copy.Density.Clone());
            copy.Step(steps);
        }
        return new Forecast(frames, FrameSeconds, loops);
    }

    private int Goal => _run.ErrandDone ? _goals.Length - 1 : 0;

    public override void _PhysicsProcess(double delta)
    {
        TongueForces minding = _forest.Miasma.Tongues;
        for (int k = 0; k < _forest.Miasma.People.Count; k++) _noticed = Math.Max(_noticed, minding.Attention(k));
        if (minding.Attention(0) > 0f) _near += delta;
        if (_done) return;
        float dt = (float)delta;
        _time += dt;
        _cycleClock += dt;
        _real += dt / (float)Engine.TimeScale;
        _worst = Mathf.Max(_worst, _meter.State.Value);
        _spent += Mathf.Max(0f, _lastPower - _power.Current);
        _lastPower = _power.Current;
        if (_run.Finished || _time > Limit + _start || _meter.Assimilations > 2)
        {
            Report();
            return;
        }
        if (_time < _start || _meter.Ending)
        {
            _player.Command = default;
            _plan = null;
            _replan = 0f;
            return;
        }
        Vector3 here = _player.GlobalPosition;
        if (StepsAside(here, dt)) return;
        if (_trace && (int)(_time / 2f) != (int)((_time - dt) / 2f))
        {
            GD.Print($"T {_time:0} goal {Goal} phase {_phase} me {here:0.0} {_player.State} miasma {Miasma(here):0.00} dissolved {_meter.State.Value:0.00} plan {(_plan is null ? "none" : $"{_plan.Count} to {_plan[^1].Position:0.0} in {_plan[^1].Seconds:0.0}")}; " +
                     string.Join(" | ", _group.Members.Select(m => $"{m.DisplayName} {m.Body!.GlobalPosition:0.0} {m.Body.State} noway {m.NoWay} miasma {_group.ThicknessAt(m.Position2D):0.00}")));
        }
        if (_phase > 0)
        {
            Cut(here);
            return;
        }
        _replan -= dt;
        // Pushed off its way, or late: it looks again.
        if (_plan is not null && Flat(here, Along(_time - _planned - _late, out _)) > 3f) _replan = Mathf.Min(_replan, 0f);
        if (_replan <= 0f) Think(here);
        Follow(here, dt);
    }

    /// <summary>What anybody would do about a dog in the air: aside. Whoever reads is quicker about it.</summary>
    private bool StepsAside(Vector3 here, float dt)
    {
        if (_pack.Dogs.Any(d => d.Self.Mind.Hunt.Act != StalkerAct.None)) _hunted += dt;
        StalkerBody? dog = _pack.Dogs.FirstOrDefault(d => d.Self.Mind.Hunt is { Prey: 0, Act: StalkerAct.Leap or StalkerAct.Strike } hunt && Flat(d.GlobalPosition, here) < 8f);
        if (dog is null)
        {
            (_reacts, _aside) = (0f, default);
            return false;
        }
        if ((_reacts += dt) < (Reads ? 0.28f : 0.36f)) return false;
        if (_aside == default)
        {
            NVector2 facing = dog.Self.Walk.Facing;
            var left = new Vector3(facing.Y, 0f, -facing.X);
            // To the side with less miasma.
            _aside = Miasma(here + 2f * left) <= Miasma(here - 2f * left) ? left : -left;
        }
        _player.Command = new CharacterCommand { Move = _aside, Sprint = true };
        _replan = 0f;
        return true;
    }

    private float Miasma(Vector3 p) => _group.ThicknessAt(new NVector2(p.X, p.Z));

    private void Think(Vector3 here)
    {
        int goal = Goal, node = _solver.NodeAt(new NVector2(here.X, here.Z), raised: _group.LeaderRaisedAt >= 0);
        MiasmaSimulation sim = _forest.Miasma.Simulation!;
        Forecast forecast = Reads ? Ahead(sim, 8f, false) : new Forecast([(float[])sim.Density.Clone()], 1f, false);
        if (_cycle is not null)
        {
            // After what it reads, what it remembers of the cycle.
            var frames = new List<float[]>(forecast.Frames);
            while (frames.Count < 160) frames.Add(_cycle.Frames[_cycle.IndexAt(_cycleClock + frames.Count * FrameSeconds)]);
            forecast = new Forecast(frames, FrameSeconds, false);
        }
        float straight = _secondsTo[goal][node], within = goal == _goals.Length - 1 ? _forest.Level.ExitRadius * 0.4f : 1.5f, now = _meter.State.Value;
        float horizon = straight * 1.3f + (_cycle is not null ? 45f : Reads ? 10f : 3f);
        float limit = Mathf.Max(_who.Limit, Mathf.Min(0.95f, now + 0.08f));
        bool going = _time < _committed;
        _plan = going ? _solver.Find(node, _goals[goal], forecast, 0, _who with { Limit = 0.6f }, straight + 2f, within, now, secondsTo: _secondsTo[goal]) : null;
        _plan ??= _solver.Find(node, _goals[goal], forecast, 0, _who with { Limit = limit }, horizon, within, now, settle: true, secondsTo: _secondsTo[goal]);
        _plan ??= _solver.Find(node, _goals[goal], forecast, 0, _who with { Limit = 1f }, horizon, within, now, settle: true, secondsTo: _secondsTo[goal]);
        _planned = _time;
        bool waits = _plan is { Count: > 1 } && Flat(CompanionGroup.Scene(_plan[1].Position), CompanionGroup.Scene(_plan[0].Position)) < 0.1f;
        _late = (float)_random.NextDouble() * (waits ? 0.6f : 0.15f);
        _replan = _cycle is not null ? 2.5f : 1.5f;
        if (!Cuts || going || _concentration.CooldownLeft > 0 || _player.State != MobilityState.Grounded) return;
        bool gets = _plan is { Count: > 0 } && Flat(CompanionGroup.Scene(_plan[^1].Position), CompanionGroup.Scene(_solver.PositionOf(_goals[goal]))) <= within + 0.1f;
        if (!gets || _plan![^1].Seconds - straight > 3f) OpenAWay(node, goal, straight, here);
    }

    /// <summary>Along the way it would walk if there were no miasma, from where that way goes into it.</summary>
    private void OpenAWay(int node, int goal, float straight, Vector3 here)
    {
        List<TimedStep>? open = _solver.Find(node, _goals[goal], new Forecast([new float[_forest.Miasma.Simulation!.Density.Length]], 1f, false), 0, _who, straight + 1f, 1.5f, secondsTo: _secondsTo[goal]);
        if (open is null) return;
        int into = open.FindIndex(s => Miasma(CompanionGroup.Scene(s.Position)) > 0.35f);
        if (into < 0) return;
        if (Flat(CompanionGroup.Scene(open[into].Position), here) > 4.5f)
        {
            _plan = open[..Math.Max(1, into - 3)]; // up to the edge first
            _planned = _time;
            _late = 0f;
            _replan = Mathf.Min(1.5f, _plan[^1].Seconds + 0.1f);
            return;
        }
        int far = into;
        while (far + 1 < open.Count && Flat(here, CompanionGroup.Scene(open[far].Position)) < CutLength * 0.6f) far++;
        _aimAt = CompanionGroup.Scene(open[far].Position);
        Next(1);
    }

    // ---- The Cut, with the hand: concentrates, aims at the way it wants, draws, waits for it to open.

    private void Cut(Vector3 here)
    {
        _player.Command = default;
        Look(_aimAt, 0.25f);
        switch (_phase)
        {
            case 1:
                if (_real > 0.5f && _concentration.CooldownLeft <= 0 && _concentration.Begin()) Next(2);
                else if (_real > 4f) Next(0);
                break;
            case 2:
                if (!_concentration.Active) Next(0);
                else if (_real > 0.5f)
                {
                    Aim();
                    _concentration.StartStroke(_from);
                    Next(3);
                }
                break;
            case 3:
                float t = Mathf.Min(1f, _real / 0.45f);
                _concentration.Cursor = _from.Lerp(_to, t);
                _concentration.DrawTo(_concentration.Cursor.Value);
                if (t < 1f) break;
                _concentration.FinishStroke();
                _cuts++;
                if (_concentration.LastStroke != StrokeKind.Line || _concentration.LastPlan.Empty) _empty++;
                else if (!Reads) _committed = _time + 7f; // whoever reads goes when it is best to
                if (_trace) GD.Print($"T {_time:0.0} stroke {_concentration.LastStroke} {_concentration.LastPlan}");
                Next(4);
                break;
            default:
                if (_real < 0.45f) break;
                _concentration.Cursor = GetViewport().GetVisibleRect().Size * 0.5f;
                _replan = 0f;
                Next(0);
                break;
        }
    }

    private void Aim()
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        Vector2 at = _camera.Camera.UnprojectPosition(_aimAt + Vector3.Up * 1.3f) / size;
        at = new Vector2(Mathf.Clamp(at.X, 0.25f, 0.75f), Mathf.Clamp(at.Y, 0.35f, 0.62f)) + new Vector2(Miss(), Miss());
        const float half = 0.16f;
        _from = (at - new Vector2(Miss() * 0.5f, half)) * size;
        _to = (at + new Vector2(Miss() * 0.5f, half)) * size;
    }

    private float Miss() => (float)(_random.NextDouble() + _random.NextDouble() - 1.0) * 0.03f;

    private void Next(int phase)
    {
        _phase = phase;
        _real = 0f;
    }

    // ---- Walking.

    /// <summary>Where the plan has it so many seconds after it was made.</summary>
    private Vector3 Along(float seconds, out int step)
    {
        List<TimedStep> plan = _plan!;
        step = 0;
        while (step + 1 < plan.Count && plan[step + 1].Seconds <= seconds) step++;
        Vector3 a = CompanionGroup.Scene(plan[step].Position);
        if (step + 1 >= plan.Count) return a;
        float span = plan[step + 1].Seconds - plan[step].Seconds;
        return span <= 0f ? a : a.Lerp(CompanionGroup.Scene(plan[step + 1].Position), Mathf.Clamp((seconds - plan[step].Seconds) / span, 0f, 1f));
    }

    private void Follow(Vector3 here, float dt)
    {
        if (_plan is null)
        {
            _player.Command = default;
            _waited += dt;
            return;
        }
        float t = _time - _planned - _late;
        // A little ahead on the plan: the body takes a moment to do as it is told.
        Vector3 target = Along(Mathf.Max(0f, t + 0.35f), out int step), way = (target - here) with { Y = 0f };
        bool run = _style == "hurried" && !_player.Stamina.Winded;
        bool up = step + 1 < _plan.Count && _plan[step + 1].Position.Y > here.Y + 0.55f && Flat(here, CompanionGroup.Scene(_plan[step + 1].Position)) < 1.6f;
        if (up) way = (CompanionGroup.Scene(_plan[step + 1].Position) - here) with { Y = 0f };
        float far = way.Length();
        if (far < 0.25f)
        {
            _waited += dt;
            _player.Command = default;
        }
        else
        {
            bool jump = up && _player.State == MobilityState.Grounded && ++_jumps % 12 == 1;
            _player.Command = new CharacterCommand { Move = way / far * Mathf.Min(1f, far / 0.6f), Sprint = run || far > 2.2f, JumpPressed = jump };
        }
        // Looks where it is going, or at what it waits for.
        Vector3 later = Along(Mathf.Max(0f, t) + 2.5f, out _);
        Look(Flat(later, here) > 1.5f ? later : CompanionGroup.Scene(_solver.PositionOf(_goals[Goal])), 1.6f * dt);
    }

    private void Look(Vector3 at, float share)
    {
        Vector3 d = at - _player.GlobalPosition;
        if (new Vector2(d.X, d.Z).Length() < 0.5f) return;
        _camera.Yaw = Mathf.LerpAngle(_camera.Yaw, Mathf.Atan2(-d.X, -d.Z), Mathf.Min(1f, share));
        _camera.Pitch = Mathf.DegToRad(-9f);
    }

    private void Report()
    {
        _done = true;
        GD.Print(string.Create(CultureInfo.InvariantCulture,
            $"PLAY style={_style} chance={_chance} arrived={_run.Finished && _meter.Assimilations == 0} time={_time - _start:0} waited={_waited:0} cuts={_cuts} empty={_empty} aspect={_spent:0} dissolved={_worst * 100f:0} with={_run.Brought} down={_down} tongues={_forest.Miasma.Tongues.Lunges} noticed={_noticed:0.0} near={_near:0.0} gone={_group.Members.Count(m => m.Gone)} ends={_meter.Assimilations} bitten={_bitten} others={_bittenOthers} hunted={_hunted:0} people={string.Join("+", _group.Members.Select(m => $"{m.Sheet.Trade}/{m.Sheet.Quirk}"))}"));
        if (OS.GetEnvironment("PLAY_STAY").Length == 0) GetTree().Quit();
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
