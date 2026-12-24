using System;
using System.Linq;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.Stalkers;
using MiasmaGame.Survival;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures of what the stalker perceives, not used in play: the test clearing seen from above with its senses drawn
/// (F3), one situation after another. STALKER_SCENES="1,2" plays only those.
/// 0 its rounds, 1 somebody in the open, 2 lost behind a rock, 3 only heard, 4 hidden in the fog. The hunt: 5 bitten,
/// 6 dodged, 7 up on a ledge, 8 with companions (one alone, one timid), 9 facing it, stepping aside every other time;
/// 10 (then there are two for good) a pair; 11 a hunter and 12 a healer, alone, who step aside.
/// </summary>
public partial class StalkerStage : Camera3D
{
    /// <param name="Way">Where the player goes, one after another.</param>
    private sealed record Act(string Name, float Seconds, NVector2 Dog, NVector2 Faces, float Waits, bool Runs, NVector2 Eye, NVector2 Looks, float High, NVector2[] Way, bool Dodges = false, bool Near = false, bool Company = false, bool Pair = false, int Only = -1);

    private static readonly Act[] Acts =
    [
        new("Its rounds", 14f, new(50, 30), new(46, 40), 0f, false, new(34, 54), new(42, 36), 16f, [new(4, 4)]),
        new("In the open: one head, the other, sure", 9f, new(32, 24), new(28, 25), 0f, false, new(27, 41), new(25, 24), 11f, [new(18.5f, 25.5f)]),
        new("Lost behind a rock: it looks where it saw you last", 24f, new(33, 27), new(20, 27), 2.6f, true, new(30, 48), new(26, 30), 16f, [new(24, 27.5f), new(21.3f, 29.5f), new(21.2f, 33), new(16.5f, 37), new(12, 46), new(6, 53)]),
        new("Behind it and the rock, running: heard, not seen, and it goes to look", 12f, new(29, 28.6f), new(50, 28), 1f, true, new(29, 45), new(26, 29), 13f, [new(14, 38), .. Laps(new(19.8f, 34.6f), 2.2f, 5)]),
        new("In the fog", 9f, new(28, 26), new(28, 10), 0f, false, new(30, 41), new(28, 18), 14f, [new(28, 11)]),
        new("It growls, chases, leaps and bites", 11f, new(33, 26), new(20, 26), 0f, true, new(26, 40), new(22, 25), 7f, [new(22, 26), new(8, 25)], Near: true),
        new("Changing direction once it is in the air", 15f, new(33, 26), new(20, 26), 0f, true, new(24, 42), new(20, 27), 9f, [new(22, 26), new(12, 25), new(9, 33), new(14, 38), new(22, 37)], Dodges: true, Near: true),
        new("Up on a ledge: it waits below, and goes", 26f, new(30, 53), new(32, 44), 0f, true, new(46, 50), new(32, 41), 9f, [new(32.5f, 44.5f), new(33, 40)], Near: true),
        new("The other one comes to you; the timid one runs, and so ends up alone", 14f, new(33, 26), new(20, 26), 60f, true, new(24, 43), new(20, 25), 12f, [new(21, 25)], Company: true),
        new("You stand up to it: it goes round you, and attacks in more than one way", 40f, new(33, 26), new(20, 26), 0f, true, new(26, 40), new(22, 25), 7f, [new(20, 25)], Dodges: true, Near: true),
        new("Two of them: they share out the room and take turns", 45f, new(33, 26), new(20, 26), 0f, true, new(26, 40), new(22, 25), 7f, [new(20, 25)], Dodges: true, Near: true, Pair: true),
        new("The hunter sees it coming and steps aside", 26f, new(33, 26), new(20, 26), 60f, true, new(24, 41), new(20, 25), 9f, [new(6, 50)], Company: true, Only: 0),
        new("The healer steps aside too, when not frozen with fear", 40f, new(33, 26), new(20, 26), 60f, true, new(24, 41), new(20, 25), 9f, [new(6, 50)], Company: true, Only: 1),
    ];

    private static NVector2[] Laps(NVector2 around, float radius, int laps) =>
        [.. Enumerable.Range(0, laps * 8).Select(k => around + new NVector2(Mathf.Cos(k * Mathf.Tau / 8f), Mathf.Sin(k * Mathf.Tau / 8f)) * radius)];

    private readonly Label _title = new() { Position = new Vector2(30f, 24f) };
    private Forest _forest = null!;
    private StalkerPack _pack = null!;
    private int[] _play = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
    private StalkerAct _doing;
    private NVector2 _aside;
    private int _act = -1, _next;
    private float _in = float.MaxValue;
    private StalkerMood _mood;

    public override void _Ready()
    {
        _forest = GetParent().GetNode<Forest>("Forest");
        _pack = _forest.GetNode<StalkerPack>("Stalkers");
        if (OS.GetEnvironment("STALKER_SCENES") is { Length: > 0 } only) _play = Array.ConvertAll(only.Split(','), int.Parse);
        _forest.Player.ReadDeviceInput = false;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        Fov = 50f;
        Current = true;
        foreach (string path in new[] { "CompanionHud", "DebugHud", "LevelRun", "StaminaBar", "HealthBar", "AspectPower", "DissolutionOverlay" }) _forest.GetNode<CanvasLayer>(path).Visible = false;
        foreach (CompanionBrain member in _forest.GetNode<CompanionGroup>("Companions").Members)
        {
            (member.Active, member.Gone) = (false, true);
            member.Body!.Visible = false;
        }
        _forest.GetNode<WorldEnvironment>("WorldEnvironment").Environment.FogEnabled = false;
        _title.AddThemeFontSizeOverride("font_size", 26);
        _title.AddThemeColorOverride("font_outline_color", Colors.Black);
        _title.AddThemeConstantOverride("outline_size", 6);
        AddChild(_title);
    }

    public override void _PhysicsProcess(double delta)
    {
        _in += (float)delta;
        if (_act < 0 || _in > Acts[_play[_act]].Seconds) Begin((_act + 1) % _play.Length);
        Act act = Acts[_play[_act]];
        Current = true;
        MobilityCharacter player = _forest.Player;
        player.Command = default;
        // Of a pair, whichever has its turn.
        int which = act.Pair && _pack.Pair is { } two ? two.Turn : 0;
        StalkerHunt hunt = _pack.Dogs[which].Self.Mind.Hunt;
        // In the hunt they set off when it growls, as anybody would.
        if (act.Near && _next == 1 && hunt.Act == StalkerAct.None) _in = Mathf.Min(_in, 6f);
        bool off = act.Near ? _next > 1 || hunt.Act != StalkerAct.None && hunt.For > 0.3f : _in > act.Waits;
        if (off && _next < act.Way.Length)
        {
            var way = new Vector3(act.Way[_next].X - player.GlobalPosition.X, 0f, act.Way[_next].Y - player.GlobalPosition.Z);
            if (way.Length() < 0.6f) _next++;
            else player.Command = new CharacterCommand { Move = way.Normalized(), Sprint = act.Runs, JumpPressed = act.Near && !act.Dodges && way.Length() < 4f && player.Velocity.Length() < 1.5f && Engine.GetPhysicsFrames() % 20 == 0 };
        }
        if (act.Dodges && ((act.Way.Length > 1 || hunt.Leaps % 2 == 0) && (hunt.Act is StalkerAct.Leap or StalkerAct.Strike && hunt.For > 0.25f || hunt.Act is StalkerAct.Recover or StalkerAct.Pass && hunt.For < 0.3f)))
        {
            if (_aside == default)
            {
                NVector2 facing = _pack.Dogs[which].Self.Walk.Facing;
                _aside = new NVector2(-facing.Y, facing.X);
            }
            player.Command = new CharacterCommand { Move = new Vector3(_aside.X, 0f, _aside.Y), Sprint = true };
        }
        else _aside = default;
        if (act.Near || act.Only >= 0) Follow((float)delta);
        if (hunt.Act != _doing)
        {
            _doing = hunt.Act;
            if (act.Near || act.Company) _title.Text = act.Name + (_doing == StalkerAct.None ? "" : $"\n{_doing} {_pack.NameOf(Mathf.Max(0, hunt.Prey))}");
            GD.Print($"PLAY   {_in:0.0} s dog {which} {_doing} {hunt.Kind} {hunt.Prey}, {_pack.Dogs[which].GlobalPosition.DistanceTo(player.GlobalPosition):0.0} m from you, bites {hunt.Bites} of {hunt.Leaps}");
        }
        StalkerMind mind = _pack.Dogs[0].Self.Mind;
        if (mind.Mood == _mood) return;
        _mood = mind.Mood;
        GD.Print($"PLAY {act.Name}: {_in:0.0} s {_mood}, sees you {mind.Suspicion(0) * 100f:0}%, hears {mind.Alarm * 100f:0}%");
    }

    private Vector3 _middle;

    /// <summary>Beside the two of them, near enough to see the teeth.</summary>
    private void Follow(float dt)
    {
        int only = Acts[_play[_act]].Only;
        Vector3 a = only >= 0 ? _forest.GetNode<CompanionGroup>("Companions").Members[only].Body!.GlobalPosition : _forest.Player.GlobalPosition, b = _pack.Dogs[0].GlobalPosition;
        Vector3 middle = a.Lerp(b, 0.45f);
        bool pair = Acts[_play[_act]].Pair && _pack.Dogs.Count > 1;
        if (pair) middle = a.Lerp((b + _pack.Dogs[1].GlobalPosition) * 0.5f, 0.35f);
        _middle = _middle == default ? middle : _middle.Lerp(middle, 1f - Mathf.Exp(-4f * dt));
        float back = pair ? Mathf.Clamp(Mathf.Max(a.DistanceTo(b), a.DistanceTo(_pack.Dogs[1].GlobalPosition)) * 1.3f, 9f, 18f) : Mathf.Clamp(a.DistanceTo(b) * 0.75f, 5.5f, 15f);
        LookAtFromPosition(_middle + new Vector3(0.25f, 0.8f, 1f).Normalized() * back, _middle + Vector3.Up * 0.8f);
    }

    private void Begin(int act)
    {
        (_act, _in, _next) = (act, 0f, 1);
        Act a = Acts[_play[act]];
        _title.Text = a.Name;
        var map = _forest.GetNode<MiasmaMapView>("MiasmaMap");
        while (map.Current != (a.Near || a.Only >= 0 ? MiasmaMapView.Mode.Off : MiasmaMapView.Mode.Stalkers)) map.Cycle();
        (_middle, _doing) = (default, StalkerAct.None);
        _forest.GetNode<PlayerHealth>("Health").State.Reset();
        CompanionGroup group = _forest.GetNode<CompanionGroup>("Companions");
        for (int k = 0; k < group.Members.Count; k++)
        {
            CompanionBrain member = group.Members[k];
            if (a.Company) group.Cast(k, new CompanionSheet(k == 0 ? "Timid" : "Alone", CompanionTrade.None, CompanionStats.Plain with { Combat = k == 0 ? CombatAttitude.Flees : CombatAttitude.Protects }));
            if (a.Only >= 0) group.Cast(k, new CompanionSheet(k == 0 ? "Hunter" : "Healer", k == 0 ? CompanionTrade.Hunter : CompanionTrade.Healer, CompanionRoster.Typical(k == 0 ? CompanionTrade.Hunter : CompanionTrade.Healer)));
            bool there = a.Company && (a.Only < 0 || a.Only == k);
            member.Gone = !there;
            member.Body!.Visible = there;
            if (there) member.PlaceAt(On(a.Only >= 0 ? new NVector2(20, 26) : k == 0 ? new NVector2(20, 27) : new NVector2(23, 14), 0.05f));
            if (a.Only == k) group.SendTo(On(new NVector2(20, 26), 0.05f));
        }
        map.Visible = false; // what is on the ground says it all
        _forest.Player.Teleport(On(a.Way[0], 0.05f));
        _pack.Dogs[0].Place(On(a.Dog, 0f), StalkerWalk.YawOf(a.Faces - a.Dog));
        if (a.Pair)
        {
            StalkerBody other = _pack.Dogs.Count > 1 ? _pack.Dogs[1] : _pack.Bring(a.Dog + new NVector2(1f, 3f), 0f);
            other.Place(On(a.Dog + new NVector2(1f, 3f), 0f), StalkerWalk.YawOf(a.Faces - a.Dog));
        }
        _mood = StalkerMood.Patrol;
        LookAtFromPosition(On(a.Eye, a.High), On(a.Looks, 0f));
    }

    private Vector3 On(NVector2 p, float over) => new(p.X, _forest.World.Terrain.SampleHeight(p.X, p.Y) + over, p.Y);
}
