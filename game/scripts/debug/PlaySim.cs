using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Simulation;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.Survival;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// A simulated player (scripts/playsim.ps1), for what can be measured while nobody can play: from the clearing, over the
/// log and on to the far side, in the whole game, with people drawn by chance. PLAY_STYLE: careful (Ctrl on the log,
/// waits, helps), normal (walks and corrects late, helps, waits when told) or rushed (always runs, waits for nobody).
/// It prints one PLAY line at the end. It says nothing about whether it is fun.
/// </summary>
public partial class PlaySim : Node
{
    private const float Reaction = 0.25f;

    private Forest _forest = null!;
    private CompanionGroup _group = null!;
    private MobilityCharacter _player = null!;
    private DissolutionMeter _meter = null!;
    private Obstacle _bridge;
    private string _style = "normal";
    private float _limit = 180f, _time, _untilPath, _winded, _lowest = 1f, _waited, _hung, _waitingFor, _told;
    private int _next, _leg, _hangs, _falls, _lost, _ledTimes, _noWays;
    private float _onLogFrom = -1f, _logSeconds;
    private bool _done;
    private readonly bool _trace = OS.GetEnvironment("PLAY_TRACE").Length > 0;
    private readonly List<PathStep> _path = new(64);
    private readonly Queue<float> _seen = new();
    private float _key, _behindMost;
    private Vector3[] _legs = [];
    private readonly Dictionary<CompanionBrain, MobilityState> _was = [];
    private readonly HashSet<CompanionBrain> _wasLed = [];

    public override void _Ready()
    {
        ProcessPhysicsPriority = -5;
        _forest = GetParent().GetNode<Forest>("Forest");
        _group = _forest.GetNode<CompanionGroup>("Companions");
        _player = _forest.GetNode<MobilityCharacter>("Player");
        _meter = _forest.GetNode<DissolutionMeter>("Dissolution");
        _bridge = _forest.World.Obstacle("log_bridge");
        _player.ReadDeviceInput = false;
        if (OS.GetEnvironment("PLAY_STYLE") is { Length: > 0 } style) _style = style;
        if (ulong.TryParse(OS.GetEnvironment("PLAY_CHANCE"), out ulong chance)) _group.CastByChance(chance);
        if (OS.GetEnvironment("PLAY_ORDER") == "close") _group.Give(CompanionOrder.Close);
        _legs = [OnLog(0.04f), OnLog(0.96f), _group.OnGround(new NVector2(112f, 72f))];
        for (int k = 0; k < (int)(Reaction * 60f); k++) _seen.Enqueue(0f);
        _group.StateChanged += (_, before) => { if (before == CompanionState.Standing) _falls++; };
        _group.LostTheWay += _ => _noWays++;
        _group.Said += (_, what) => { if (what.StartsWith("wait")) _told = _time + 0.8f; };
    }

    private bool Helps => _style != "rushed";

    private Vector3 OnLog(float share)
    {
        System.Numerics.Vector3 p = System.Numerics.Vector3.Lerp(_bridge.Start, _bridge.End, share);
        return new Vector3(p.X, p.Y + _bridge.Radius + 0.03f, p.Z);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_done) return;
        float dt = (float)delta;
        _time += dt;
        Measure(dt);
        if (_trace && (int)(_time / 4f) != (int)((_time - dt) / 4f))
        {
            GD.Print($"T {_time:0} leg {_leg} me {_player.GlobalPosition:0.0} {_player.State} waited {_waited:0}; " + string.Join(" | ", _group.Members.Select(m => $"{m.DisplayName} {m.Body!.GlobalPosition:0.0} {m.Body.State} raised {m.Raised} noway {m.NoWay} led {m.Led} out {m.WantsOut} waits {m.WaitingOutside} miasma {_group.ThicknessAt(m.Position2D):0.00}")) + $" help {_group.Help.Kind}");
        }
        Vector3 here = _player.GlobalPosition;
        if (_leg < _legs.Length && Flat(here, _legs[_leg]) < 1.2f && Mathf.Abs(here.Y - _legs[_leg].Y) < 1f) _leg++;
        // Everybody who is coming has a while to catch up.
        bool together = _group.Members.All(m => m.Gone || !m.Active || Flat(m.Body!.GlobalPosition, here) < 12f);
        if (_leg >= _legs.Length && (together || (_waitingFor += dt) > 25f) || _time > _limit)
        {
            Report();
            return;
        }
        Input.ActionRelease("rescue");
        if (_player.State == MobilityState.Hanging)
        {
            _player.Command = new CharacterCommand { Climb = _player.Hold.Time > 0.6f ? 1f : 0f };
            return;
        }
        Act(here, dt);
    }

    /// <summary>What to do now: help, wait, or go on.</summary>
    private void Act(Vector3 here, float dt)
    {
        Vector3 goal = _leg < _legs.Length ? _legs[_leg] : here;
        bool wait = _leg >= _legs.Length;
        if (Helps)
        {
            CompanionBrain? hanging = _group.Members.FirstOrDefault(m => m.Active && m.Body!.State == MobilityState.Hanging && m.Body.Hold.Phase != HoldPhase.Pulling);
            CompanionBrain? afraid = _group.Members.FirstOrDefault(m => m.Active && m.WouldBeLed && _ledTimes < 3 && m.Body!.State == MobilityState.Grounded);
            CompanionBrain? led = _group.Members.FirstOrDefault(m => m.Led);
            bool haul = _group.Help.Kind == HelpKind.Haul && _group.Help.Who is { } below && (below.Led || below.WouldBeLed || below.NoWay);
            if (haul || _group.Help.Kind is HelpKind.PullUp || _group.Help.Kind == HelpKind.Lead && _ledTimes < 3 || _group.InReach is not null)
            {
                Input.ActionPress("rescue");
                _player.Command = default;
                return;
            }
            if (hanging is not null) (goal, wait) = (hanging.Body!.Hold.Top, false);
            else if (afraid is not null) (goal, wait) = (afraid.Body!.GlobalPosition, false);
            else
            {
                // On the log or taking somebody over it, never far ahead.
                float behind = _group.Members.Where(m => m.Active && !m.Gone && !m.WouldBeLed && m.Body!.GlobalPosition.X < here.X).Select(m => Flat(m.Body!.GlobalPosition, here)).DefaultIfEmpty(0f).Max();
                float patience = led is not null ? 3f : _style == "careful" ? 7.5f : 12f; // a free one rests up to 7 m away
                bool told = _time > _told && _time < _told + 4f;
                if ((behind > patience || told) && _waited < 60f && _leg < _legs.Length)
                {
                    _waited += dt;
                    wait = true;
                }
            }
        }
        Vector3 way = wait ? Vector3.Zero : Towards(here, goal, dt, out _);
        bool narrow = _player.Footing.Narrow, jump = false;
        if (!wait && _next < _path.Count && _path[_next].Kind == StepKind.Up && _player.State == MobilityState.Grounded
            && _path[_next].Position.Y - here.Y > 0.4f && Flat(here, CompanionGroup.Scene(_path[_next].Position)) < 1.4f) jump = true;
        // Leans against the fall, late, as a person would.
        Vector3 lean = _player.Footing.Lean, side = narrow ? Vector3.Up.Cross(way) : Vector3.Zero;
        _seen.Enqueue(narrow ? lean.Dot(side) : 0f);
        float seen = _seen.Dequeue();
        if (_key == 0f && Mathf.Abs(seen) > 0.25f) _key = -Mathf.Sign(seen);
        else if (_key != 0f && seen * -_key < 0.2f) _key = 0f;
        bool steady = _style == "careful" && (narrow || _player.Footing.AtEdge) || _group.Members.Any(m => m.Led) && narrow;
        if (narrow && !steady && way != Vector3.Zero) way = (way + side * _key).Normalized();
        bool sprint = _style == "rushed" || _style == "normal" && !narrow && _player.Stamina.Share > 0.4f && _leg == 0;
        _player.Command = new CharacterCommand { Move = way, Sprint = sprint, Steady = steady, JumpPressed = jump };
    }

    private Vector3 Towards(Vector3 here, Vector3 goal, float dt, out float distance)
    {
        distance = Flat(here, goal);
        _untilPath -= dt;
        if (_untilPath <= 0f && _player.State == MobilityState.Grounded)
        {
            _untilPath = 0.5f;
            MiasmaAversion mind = _style == "rushed" ? MiasmaAversion.Bold : MiasmaAversion.Careful;
            _group.Finder!.Find(CompanionGroup.Core(here), CompanionGroup.Core(goal), _group.Thickness, mind, _path);
            _next = _path.Count > 1 ? 1 : 0;
        }
        while (_next < _path.Count - 1 && Flat(here, CompanionGroup.Scene(_path[_next].Position)) < 0.6f && Mathf.Abs(here.Y - _path[_next].Position.Y) < 0.6f) _next++;
        if (_next >= _path.Count) return Vector3.Zero;
        Vector3 to = CompanionGroup.Scene(_path[_next].Position) - here;
        to.Y = 0f;
        return to.Length() < 0.15f ? Vector3.Zero : to.Normalized();
    }

    private void Measure(float dt)
    {
        if (_player.Stamina.Winded) _winded += dt;
        _lowest = Mathf.Min(_lowest, _player.Stamina.Share);
        if (_player.State == MobilityState.Hanging) _hung += dt;
        bool overLog = _player.GlobalPosition.X > OnLog(0.05f).X && _player.GlobalPosition.X < OnLog(0.95f).X && _player.GlobalPosition.Y > OnLog(0.5f).Y - 2.2f;
        if (overLog) _logSeconds += dt;
        foreach (CompanionBrain m in _group.Members)
        {
            MobilityState now = m.Body!.State;
            if (now == MobilityState.Hanging && _was.GetValueOrDefault(m) != now) _hangs++;
            _was[m] = now;
            if (m.Led && !_wasLed.Contains(m)) _ledTimes++;
            if (m.Led) _wasLed.Add(m);
            else _wasLed.Remove(m);
            if (m.Active && !m.Gone) _behindMost = Mathf.Max(_behindMost, Flat(m.Body.GlobalPosition, _player.GlobalPosition));
        }
    }

    private void Report()
    {
        _done = true;
        int[] w = _player.Weight.Counts;
        int with = _group.Members.Count(m => m.Active && !m.Gone && Flat(m.Body!.GlobalPosition, _player.GlobalPosition) < 14f);
        string people = string.Join("+", _group.Members.Select(m => $"{m.Sheet.Trade}{(m.Sheet.Quirk == CompanionQuirk.None ? "" : "/" + m.Sheet.Quirk)}"));
        GD.Print(string.Create(CultureInfo.InvariantCulture,
            $"PLAY style={_style} chance={_group.Chance} arrived={_leg >= _legs.Length} time={_time:0} log={_logSeconds:0} waited={_waited:0} falls={_player.FallCount} caught={_player.CaughtCount} pulled={_player.PullCount} " +
            $"stumbles={w[(int)WeightAction.Stumble]} hard={w[(int)WeightAction.Hands] + w[(int)WeightAction.Roll]} winded={_winded:0} stamina_min={_lowest:0.00} assimilated={_meter.Assimilations} " +
            $"with={with} hung={_hangs} rescued={_group.Members.Sum(m => m.Body!.PullCount)} down={_falls} gone={_group.Members.Count(m => m.Gone)} noway={_noWays} led={_ledTimes} stuck={_group.Members.Sum(m => m.StuckCount)} behind={_behindMost:0} at={_player.GlobalPosition.X:0},{_player.GlobalPosition.Z:0} people={people}"));
        GetTree().Quit();
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
