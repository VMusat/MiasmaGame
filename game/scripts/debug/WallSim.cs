using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Survival;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// A simulated player in front of a tall wall (scripts/playsim.ps1 -Scene WallSim): concentrates, draws an upright stroke
/// at its middle with a hand that misses a little, walks through and waits for its people on the other side; if the way
/// closes on them it cuts again. PLAY_STYLE: free or close (the order given before cutting); PLAY_CHANCE: who comes, how
/// it misses, and which wall (odd: to the hollow; even: the thicker one). Prints one PLAY line.
/// </summary>
public partial class WallSim : Node
{
    // Past the foot of the wall on the other side (m from its middle).
    private const float Limit = 75f, Past = 4f;

    private Forest _forest = null!;
    private CompanionGroup _group = null!;
    private MobilityCharacter _player = null!;
    private DissolutionMeter _meter = null!;
    private Concentration _concentration = null!;
    private MiasmaSystem _miasma = null!;
    private AspectPower _power = null!;
    private ThirdPersonCamera _camera = null!;
    private Random _random = new(1);
    private string _style = "free";
    private int _chance = 1, _cuts, _empty, _down, _phase;
    private float _time, _real, _worst, _opened = -1f, _crossed = -1f, _startPower;
    private Vector3 _near, _far;
    private Vector2 _from, _to;
    private float _settled, _together = -1f;
    private bool _done;
    private readonly bool _trace = OS.GetEnvironment("PLAY_TRACE").Length > 0;

    public override void _Ready()
    {
        ProcessPhysicsPriority = -5;
        _forest = GetParent().GetNode<Forest>("Forest");
        _group = _forest.GetNode<CompanionGroup>("Companions");
        _player = _forest.GetNode<MobilityCharacter>("Player");
        _meter = _forest.GetNode<DissolutionMeter>("Dissolution");
        _concentration = _forest.GetNode<Concentration>("Concentration");
        _miasma = _forest.GetNode<MiasmaSystem>("Miasma");
        _power = _forest.GetNode<AspectPower>("AspectPower");
        _camera = _forest.GetNode<ThirdPersonCamera>("CameraRig");
        _player.ReadDeviceInput = false;
        if (OS.GetEnvironment("PLAY_STYLE") is { Length: > 0 } style) _style = style;
        if (int.TryParse(OS.GetEnvironment("PLAY_CHANCE"), out int chance)) _chance = chance;
        _random = new Random(_chance);
        _group.CastByChance((ulong)_chance);
        if (_style == "close") _group.Give(CompanionOrder.Close);
        _group.StateChanged += (_, before) => { if (before == CompanionState.Standing) _down++; };

        MiasmaWall wall = MiasmaWall.ForPrototype(_forest.World)[(_chance + 1) % 2];
        NVector2 middle = (wall.From + wall.To) / 2f, line = NVector2.Normalize(wall.To - wall.From), across = new(line.Y, -line.X);
        if (across.X < 0f) across = -across;
        middle += line * (float)(_random.NextDouble() * 6.0 - 3.0);
        _near = Reachable(middle - across * 9f);
        _far = Reachable(middle + across * 9f);
        _player.Teleport(_near);
        _group.GatherAroundLeader();
        _concentration.Cursor = GetViewport().GetVisibleRect().Size * 0.5f;
        _startPower = _power.Current;
        LookAt(_far);
    }

    private Vector3 Reachable(NVector2 p)
    {
        var at = CompanionGroup.Core(_group.OnGround(p));
        return CompanionGroup.Scene(_group.Finder!.NearestReachable(at, at, out System.Numerics.Vector3 near) ? near : at);
    }

    private void LookAt(Vector3 goal)
    {
        Vector3 d = goal - _player.GlobalPosition;
        _camera.Yaw = Mathf.Atan2(-d.X, -d.Z);
        _camera.Pitch = Mathf.DegToRad(-6f);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_done) return;
        float dt = (float)delta;
        _time += dt;
        _real += dt / (float)Engine.TimeScale;
        _worst = Mathf.Max(_worst, _meter.State.Value);
        Vector3 here = _player.GlobalPosition;
        if (_trace && (int)(_time / 2f) != (int)((_time - dt) / 2f))
        {
            GD.Print($"T {_time:0} phase {_phase} me {here:0.0} cuts {_cuts} ahead {Ahead(here, _far):0.00}; " + string.Join(" | ", _group.Members.Select(m => $"{m.DisplayName} {m.Body!.GlobalPosition:0.0} {m.Body.State} noway {m.NoWay} out {m.WantsOut} waits {m.WaitingOutside} miasma {_group.ThicknessAt(m.Position2D):0.00}")));
        }
        bool over = Side(here) > Past;
        if (over && _crossed < 0f) _crossed = _time;
        CompanionBrain[] behind = [.. _group.Members.Where(m => m.Active && !m.Gone && !Across(m, here))];
        // Through is through only if they are all still well once the wall has closed behind them.
        _settled = over && behind.Length == 0 ? _settled + dt : 0f;
        if (_settled > 0f && _together < 0f) _together = _time;
        if (_settled > 8f || _time > Limit || _meter.Assimilations > 0)
        {
            Report(over);
            return;
        }
        // Across, with somebody left behind: towards them, but not into the miasma.
        Vector3 goal = over ? _near : _far;
        switch (_phase)
        {
            case 0: // looks, and gets ready
                _player.Command = default;
                LookAt(goal);
                if (_real > (_cuts == 0 ? 3f : 0.6f)) Next(1);
                break;
            case 1:
                if (Ahead(here, goal) < 0.2f && _cuts > 0) Next(5);
                else if (_concentration.CooldownLeft <= 0 && _concentration.Begin()) Next(2);
                break;
            case 2: // aims
                if (!_concentration.Active) Next(0);
                else if (_real > 0.45f)
                {
                    Aim(over);
                    _concentration.StartStroke(_from);
                    Next(3);
                }
                break;
            case 3:
                float t = Mathf.Min(1f, _real / 0.45f);
                _concentration.DrawTo(_from.Lerp(_to, t) + new Vector2(Mathf.Sin(t * 9f) * 0.004f * GetViewport().GetVisibleRect().Size.Y, 0f));
                if (t < 1f) break;
                _concentration.FinishStroke();
                _cuts++;
                if (_trace) GD.Print($"T {_time:0.0} stroke {_concentration.LastStroke} {_concentration.LastPlan} from {_from} to {_to}");
                if (_concentration.LastStroke != StrokeKind.Line || _concentration.LastPlan.Empty) _empty++;
                Next(4);
                break;
            case 4: // waits for it to open
                if (_real > 0.3f && Ahead(here, goal) < 0.2f)
                {
                    if (_opened < 0f) _opened = _real;
                    Next(5);
                }
                else if (_real > 2.5f) Next(0);
                break;
            case 5: // goes, or stands aside while the others come
                if (over)
                {
                    // On to where there is room for everybody.
                    _player.Command = new CharacterCommand { Move = Flat(here, _far) > 1f ? Walk(here, _far, _far - here) : Vector3.Zero };
                    // It closed on them: again, from this side.
                    if (_real > 3f && behind.Length > 0 && Ahead(here, goal) > 0.3f && _cuts < 4) Next(0);
                    break;
                }
                float next = Ahead(here, here + (goal - here).Normalized() * 3f);
                Vector3 way = (goal - here) with { Y = 0f };
                // Closing in front of it: back, if it is not half way yet.
                if (next > 0.35f && Side(here) < -1.5f)
                {
                    _player.Command = new CharacterCommand { Move = (_near - here).Normalized() };
                    if (Flat(here, _near) < 1.5f || _group.ThicknessAt(new NVector2(here.X, here.Z)) < 0.05f && _real > 1f) Next(0);
                    break;
                }
                _player.Command = new CharacterCommand { Move = Walk(here, goal, way) };
                break;
        }
    }

    private readonly List<PathStep> _path = new(64);

    // Round the trunks, minding the miasma as anybody would.
    private Vector3 Walk(Vector3 here, Vector3 goal, Vector3 straight)
    {
        _group.Finder!.Find(CompanionGroup.Core(here), CompanionGroup.Core(goal), _group.Thickness, MiasmaAversion.Bold, _path);
        foreach (PathStep step in _path)
        {
            Vector3 to = (CompanionGroup.Scene(step.Position) - here) with { Y = 0f };
            if (to.Length() > 0.7f) return to.Normalized();
        }
        return straight.Normalized();
    }

    // An upright stroke at the middle of what it sees of the wall, some 4 % of the screen off.
    private void Aim(bool back)
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        Vector3 wall = (_near + _far) * 0.5f;
        wall.Y = _group.OnGround(new NVector2(wall.X, wall.Z)).Y + 2.2f;
        Vector2 at = _concentration.CameraRig!.Camera.UnprojectPosition(wall) / size;
        at = new Vector2(Mathf.Clamp(at.X, 0.2f, 0.8f), Mathf.Clamp(at.Y, 0.3f, 0.6f)) + new Vector2(Miss(), Miss());
        float half = 0.14f + 0.05f * (float)_random.NextDouble();
        _from = (at - new Vector2(Miss() * 0.5f, half)) * size;
        _to = (at + new Vector2(Miss() * 0.5f, half)) * size;
    }

    private float Miss() => (float)(_random.NextDouble() + _random.NextDouble() - 1.0) * 0.04f;

    /// <summary>The thickest miasma on the clearest line towards a place, allowing a metre to either side.</summary>
    private float Ahead(Vector3 from, Vector3 to)
    {
        float worst = 0f;
        Vector3 d = to - from;
        Vector3 side = new Vector3(-d.Z, 0f, d.X).Normalized();
        int n = Mathf.Max(1, (int)(Flat(from, to) * 2f));
        for (int k = 1; k <= n; k++)
        {
            float best = float.MaxValue;
            for (float s = -1f; s <= 1f; s += 1f)
            {
                Vector3 p = from + d * k / n + side * s;
                best = Mathf.Min(best, _group.ThicknessAt(new NVector2(p.X, p.Z)));
            }
            worst = Mathf.Max(worst, best);
        }
        return worst;
    }

    // Metres past the middle of the wall (under 0: before it).
    private float Side(Vector3 p) => (p - (_near + _far) * 0.5f).Dot(((_far - _near) with { Y = 0f }).Normalized());

    /// <summary>On the player's side: past the wall, or by the player with no miasma between them.</summary>
    private bool Across(CompanionBrain m, Vector3 player)
    {
        Vector3 at = m.Body!.GlobalPosition;
        return Side(at) >= Past || Side(at) > 0f && Flat(at, player) < 5f && Ahead(at, player) < 0.15f;
    }

    private void Next(int phase)
    {
        _phase = phase;
        _real = 0f;
    }

    private void Report(bool over)
    {
        _done = true;
        int with = _group.Members.Count(m => m.Active && !m.Gone && Across(m, _player.GlobalPosition));
        GD.Print(string.Create(CultureInfo.InvariantCulture,
            $"PLAY style={_style} chance={_chance} arrived={over && _meter.Assimilations == 0} time={(_together < 0f ? _time : _together):0} crossed={_crossed:0.0} opened={_opened:0.0} cuts={_cuts} empty={_empty} aspect={_startPower - _power.Current:0} dissolved={_worst * 100f:0} with={with} down={_down} gone={_group.Members.Count(m => m.Gone)} people={string.Join("+", _group.Members.Select(m => $"{m.Sheet.Trade}/{m.Sheet.Quirk}"))}"));
        GetTree().Quit();
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
