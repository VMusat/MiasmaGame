using System;
using System.Linq;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Simulation;
using MiasmaGame.Survival;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Levels;

/// <summary>
/// One go at a level (Milestone 5): what to do, the errand, arriving and how it went. Failing sends the player back to the
/// entrance while the miasma goes on (<see cref="DissolutionMeter"/>); losing somebody does not restart it but is told in
/// the result (Valentin, 2026-12-22). In the test forest there is nothing to finish. F10 goes on to the next level.
/// </summary>
public partial class LevelRun : CanvasLayer
{
    private static readonly StringName ActionNext = "level_next";
    private const float ErrandReach = 3f, Together = 9f, WaitsAtTheExit = 20f;
    private static readonly Color Amber = new(1f, 0.85f, 0.4f);

    [Export] public CompanionGroup? Group;
    [Export] public DissolutionMeter? Meter;
    [Export] public MobilityCharacter? Player;

    private Forest _forest = null!;
    private LevelData _level = null!;
    private Label _goal = null!, _news = null!, _result = null!;
    private double _newsLeft;
    private float _atExit;

    /// <summary>The levels one goes through with F10; empty is the test forest.</summary>
    public static readonly string[] Playable = ["", "river", "lung", "eye", "clearing"];

    /// <summary>Is there something to finish here?</summary>
    public bool Playing { get; private set; }

    public bool ErrandDone { get; private set; }

    public bool Finished { get; private set; }

    /// <summary>Seconds of game since the player came in.</summary>
    public float Seconds { get; private set; }

    /// <summary>Companions beside the player at the end.</summary>
    public int Brought { get; private set; }

    /// <summary>Times one of them fell.</summary>
    public int Falls { get; private set; }

    public string GoalText => _goal.Text;

    public string ResultText => _result.Visible ? _result.Text : "";

    public override void _Ready()
    {
        Layer = 86;
        _goal = NewLabel("Goal", 18);
        _news = NewLabel("News", 24);
        _result = NewLabel("Result", 26);
        _news.Visible = _result.Visible = false;
    }

    /// <summary>Called by the root once everything else stands.</summary>
    public void Start(Forest forest)
    {
        ArgumentNullException.ThrowIfNull(forest);
        (_forest, _level) = (forest, forest.Level);
        Playing = forest.Objective.Length > 0;
        ErrandDone = _level.Errand is null;
        if (Group is not null)
        {
            Group.StateChanged += OnStateChanged;
            if (forest.SomebodyWaits && _level.Errand is { } errand) Group.LeaveWaiting(errand + new NVector2(0.9f, 0f));
        }
        if (Playing) Tell($"{_level.Name}", 5.0);
        ShowGoal();
    }

    public override void _ExitTree()
    {
        if (Group is not null && _forest is not null) Group.StateChanged -= OnStateChanged;
    }

    private void OnStateChanged(CompanionCondition who, CompanionState before)
    {
        if (before == CompanionState.Standing && who.Fate.State == CompanionState.Fallen) Falls++;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(ActionNext)) return;
        string now = Forest.Chosen ?? _forest.LevelId;
        Forest.Chosen = Playable[(Array.IndexOf(Playable, now) + 1) % Playable.Length];
        GetTree().CallDeferred(SceneTree.MethodName.ReloadCurrentScene);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Playing || Finished || Player is null || Meter is { Ending: true }) return;
        Seconds += (float)delta;
        var here = new NVector2(Player.GlobalPosition.X, Player.GlobalPosition.Z);
        if (!ErrandDone && NVector2.Distance(here, _level.Errand!.Value) < ErrandReach)
        {
            ErrandDone = true;
            CompanionBrain? fetched = Group?.Fetch();
            Tell(fetched is null ? "Now, the way out" : $"{fetched.DisplayName} is with you. Now, the way out", 4.0);
            ShowGoal();
        }
        if (!ErrandDone || NVector2.Distance(here, _level.Exit) > _level.ExitRadius)
        {
            if (_atExit > 0f)
            {
                _atExit = 0f;
                ShowGoal();
            }
            return;
        }
        // Those on their feet have a while to arrive.
        _atExit += (float)delta;
        CompanionBrain[] standing = Group is null ? [] : [.. Group.Members.Where(m => m.Active && !m.Gone)];
        CompanionBrain? missing = standing.FirstOrDefault(m => NVector2.Distance(m.Position2D, here) > Together);
        if (missing is not null && _atExit < WaitsAtTheExit)
        {
            _goal.Text = $"Waiting for {missing.DisplayName}   {Mathf.CeilToInt(WaitsAtTheExit - _atExit)} s";
            return;
        }
        Finished = true;
        Brought = standing.Count(m => NVector2.Distance(m.Position2D, here) <= Together);
        int failures = Meter?.Assimilations ?? 0;
        _result.Text = $"{_level.Name}\n{(int)Seconds / 60}:{(int)Seconds % 60:00}   with you: {Brought} of {Group?.Members.Count ?? 0}" +
                       $"{(Falls > 0 ? $"   falls: {Falls}" : "")}{(failures > 0 ? $"   assimilated: {failures}" : "")}\nF10 next level";
        _result.Visible = true;
        ShowGoal();
        GD.Print($"Level: {_level.Name} finished in {Seconds:0} s, {Brought} beside the player, {Falls} falls, {failures} assimilations");
    }

    private void ShowGoal()
    {
        _goal.Visible = Playing && !Finished;
        _goal.Text = ErrandDone && _level.Errand is not null ? "Leave by the far side" : _forest.Objective;
    }

    private void Tell(string what, double seconds)
    {
        _news.Text = what;
        _newsLeft = seconds;
    }

    public override void _Process(double delta)
    {
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        _newsLeft -= delta;
        _news.Visible = _newsLeft > 0;
        _news.Modulate = new Color(Amber, Mathf.Clamp((float)_newsLeft, 0f, 1f));
        Place(_goal, screen, 0.03f);
        Place(_news, screen, 0.1f);
        Place(_result, screen, 0.3f);
    }

    private static void Place(Label label, Vector2 screen, float down)
    {
        label.Position = new Vector2(screen.X * 0.5f - 350f, screen.Y * down);
        label.Size = new Vector2(700f, 30f);
    }

    private Label NewLabel(string name, int size)
    {
        var label = new Label { Name = name, HorizontalAlignment = HorizontalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 5);
        AddChild(label);
        return label;
    }
}
