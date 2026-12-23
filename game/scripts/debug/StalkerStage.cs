using System;
using System.Linq;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.Stalkers;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures of what the stalker perceives, not used in play: the test clearing seen from above with its senses drawn
/// (F3), one situation after another. STALKER_SCENES="1,2" plays only those.
/// 0 its rounds, 1 somebody in the open, 2 lost behind a rock, 3 only heard, 4 hidden in the fog.
/// </summary>
public partial class StalkerStage : Camera3D
{
    /// <param name="Way">Where the player goes, one after another.</param>
    private sealed record Act(string Name, float Seconds, NVector2 Dog, NVector2 Faces, float Waits, bool Runs, NVector2 Eye, NVector2 Looks, float High, NVector2[] Way);

    private static readonly Act[] Acts =
    [
        new("Its rounds", 14f, new(50, 30), new(46, 40), 0f, false, new(34, 54), new(42, 36), 16f, [new(4, 4)]),
        new("In the open: one head, the other, sure", 9f, new(32, 24), new(28, 25), 0f, false, new(27, 41), new(25, 24), 11f, [new(18.5f, 25.5f)]),
        new("Lost behind a rock: it looks where it saw you last", 24f, new(33, 27), new(20, 27), 2.6f, true, new(30, 48), new(26, 30), 16f, [new(24, 27.5f), new(21.3f, 29.5f), new(21.2f, 33), new(16.5f, 37), new(12, 46), new(6, 53)]),
        new("Behind it and the rock, running: heard, not seen, and it goes to look", 12f, new(29, 28.6f), new(50, 28), 1f, true, new(29, 45), new(26, 29), 13f, [new(14, 38), .. Laps(new(19.8f, 34.6f), 2.2f, 5)]),
        new("In the fog", 9f, new(28, 26), new(28, 10), 0f, false, new(30, 41), new(28, 18), 14f, [new(28, 11)]),
    ];

    private static NVector2[] Laps(NVector2 around, float radius, int laps) =>
        [.. Enumerable.Range(0, laps * 8).Select(k => around + new NVector2(Mathf.Cos(k * Mathf.Tau / 8f), Mathf.Sin(k * Mathf.Tau / 8f)) * radius)];

    private readonly Label _title = new() { Position = new Vector2(30f, 24f) };
    private Forest _forest = null!;
    private StalkerPack _pack = null!;
    private int[] _play = [0, 1, 2, 3, 4];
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
        if (_in > act.Waits && _next < act.Way.Length)
        {
            var way = new Vector3(act.Way[_next].X - player.GlobalPosition.X, 0f, act.Way[_next].Y - player.GlobalPosition.Z);
            if (way.Length() < 0.6f) _next++;
            else player.Command = new CharacterCommand { Move = way.Normalized(), Sprint = act.Runs };
        }
        StalkerMind mind = _pack.Dogs[0].Self.Mind;
        if (mind.Mood == _mood) return;
        _mood = mind.Mood;
        GD.Print($"PLAY {act.Name}: {_in:0.0} s {_mood}, sees you {mind.Suspicion(0) * 100f:0}%, hears {mind.Alarm * 100f:0}%");
    }

    private void Begin(int act)
    {
        (_act, _in, _next) = (act, 0f, 1);
        Act a = Acts[_play[act]];
        _title.Text = a.Name;
        var map = _forest.GetNode<MiasmaMapView>("MiasmaMap");
        while (map.Current != MiasmaMapView.Mode.Stalkers) map.Cycle();
        map.Visible = false; // what is on the ground says it all
        _forest.Player.Teleport(On(a.Way[0], 0.05f));
        _pack.Dogs[0].Place(On(a.Dog, 0f), StalkerWalk.YawOf(a.Faces - a.Dog));
        _mood = StalkerMood.Patrol;
        LookAtFromPosition(On(a.Eye, a.High), On(a.Looks, 0f));
    }

    private Vector3 On(NVector2 p, float over) => new(p.X, _forest.World.Terrain.SampleHeight(p.X, p.Y) + over, p.Y);
}
