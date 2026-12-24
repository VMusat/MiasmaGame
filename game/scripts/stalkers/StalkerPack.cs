using System;
using System.Collections.Generic;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.Survival;
using MiasmaGame.World;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Stalkers;

/// <summary>
/// The stalkers of a level (Milestone 7): brings them in, tells them who is about and what there is to hear. Debug key
/// stalker_call (F12): one comes to a place near the player, in any level, never nearer than <see cref="NeverNearer"/>.
/// </summary>
public partial class StalkerPack : Node3D
{
    private static readonly StringName ActionCall = "stalker_call";
    public const float NeverNearer = 15f;
    // How far (m) things are heard: steps running and walking, a fall per m/s of it, a Cut, somebody calling out.
    private const float Running = 18f, Walking = 5f, StepEvery = 0.4f, Falling = 1.7f, HardFall = 4.5f, Cutting = 28f, Calling = 14f;

    [Export] public MobilityCharacter? Player;
    [Export] public CompanionGroup? Companions;
    [Export] public MiasmaSystem? Miasma;
    [Export] public PlayerHealth? Health;

    private readonly List<StalkerBody> _dogs = [];
    private readonly List<StalkerPrey> _people = [];
    private readonly float[] _untilStep = new float[StalkerMind.People], _fell = new float[StalkerMind.People];
    private LevelData? _level;
    private SightLines? _lines;
    private WalkSurfaces? _surfaces;
    private ulong _seed = 1;
    private StalkerPair? _pair;

    public IReadOnlyList<StalkerBody> Dogs => _dogs;
    /// <summary>The first two hunt together, if there are two.</summary>
    public StalkerPair? Pair => _pair;

    /// <summary>Who is about, as they see it: the player first, then the companions.</summary>
    public IReadOnlyList<StalkerPrey> People => _people;

    public StalkerTuning Tuning { get; set; } = new();

    /// <summary>Raised for every sound: where and how far it carries.</summary>
    public event Action<Vector3, float>? Sounded;

    public string NameOf(int who) => who == 0 ? "you" : Companions?.Members[who - 1].DisplayName ?? "?";

    /// <summary>Called by the level once the world and the miasma exist.</summary>
    public void Start(LevelData level)
    {
        ArgumentNullException.ThrowIfNull(level);
        _level = level;
        // To compare: STALKERS=0, a level without them; 2, each with another by its side.
        string many = OS.GetEnvironment("STALKERS");
        foreach (StalkerStart start in many == "0" ? [] : level.Stalkers)
        {
            Bring(start.At, Mathf.DegToRad(start.Yaw));
            if (many == "2") Bring(start.At + new NVector2(2.5f, 0f), Mathf.DegToRad(start.Yaw));
        }
        if (Miasma is not null) Miasma.CutStarted += OnCut;
        if (Companions is not null) Companions.Said += OnSaid;
        if (Health?.Meter is { } meter) meter.CameBack += GoBack;
    }

    public override void _ExitTree()
    {
        if (Miasma is not null) Miasma.CutStarted -= OnCut;
        if (Companions is not null) Companions.Said -= OnSaid;
        if (Health?.Meter is { } meter) meter.CameBack -= GoBack;
    }

    /// <summary>The player starts again from the entrance: they do too, from where the level has them, or from well away.</summary>
    private void GoBack()
    {
        Gather(0f);
        for (int k = 0; k < _dogs.Count; k++)
        {
            if (k < _level!.Stalkers.Count && FarEnough(_level.Stalkers[k].At)) _dogs[k].Place(_surfaces!.OnGround(_level.Stalkers[k].At).ToGodot(), Mathf.DegToRad(_level.Stalkers[k].Yaw));
            else if (Hidden() is { } at) _dogs[k].Place(_surfaces!.OnGround(at).ToGodot(), 0f);
        }
    }

    /// <summary>Its teeth in somebody. So far they only take life (Valentin, 2026-12-23).</summary>
    private void OnBit(StalkerBody dog, int who)
    {
        GD.Print($"Stalker: it bites {NameOf(who)}");
        Bitten?.Invoke(who);
        if (who == 0) Health?.Hurt(Tuning.BiteHarm, dog.GlobalPosition);
        else Companions!.Bitten(Companions.Members[who - 1], Tuning.BiteHarm);
    }

    /// <summary>Somebody has been bitten (index in <see cref="People"/>).</summary>
    public event Action<int>? Bitten;

    /// <summary>One more, at the nearest place to a point where it can stand.</summary>
    public StalkerBody Bring(NVector2 at, float yaw)
    {
        LevelData level = _level ?? throw new InvalidOperationException("No level yet.");
        _lines ??= new SightLines(level.World);
        _surfaces ??= StalkerWalk.SurfacesOf(level.World);
        StalkerBody dog = StalkerBody.Create(Stalker.In(level, Miasma!.Simulation!, _lines, _surfaces, Tuning, at, yaw, _seed++));
        StalkerMind mind = dog.Self.Mind;
        mind.Found += who => GD.Print($"Stalker: it has found {NameOf(who)}");
        mind.Lost += who => GD.Print($"Stalker: it has lost {NameOf(who)}");
        mind.Found += who => Companions?.OnHunted(who, first: true);
        mind.Turned += who => Companions?.OnHunted(who, first: false);
        dog.Bit += who => OnBit(dog, who);
        _dogs.Add(dog);
        if (_dogs.Count == 2) _pair = new StalkerPair(_dogs[0].Self, dog.Self);
        AddChild(dog, true);
        return dog;
    }

    /// <summary>
    /// The first dog, or a new one, comes to somewhere near the player: out of thick miasma if there is any at hand, and
    /// at least <see cref="NeverNearer"/> from everybody. Null: there is no such place.
    /// </summary>
    public StalkerBody? Call()
    {
        if (_level is null || Player is null || Miasma?.Simulation is null) return null;
        Gather(0f);
        _surfaces ??= StalkerWalk.SurfacesOf(_level.World);
        if (Hidden() is not { } at) return null;
        // Not looking at anybody yet.
        var player = new NVector2(Player.GlobalPosition.X, Player.GlobalPosition.Z);
        float yaw = StalkerWalk.YawOf(new NVector2(-(player - at).Y, (player - at).X));
        if (_dogs.Count == 0) return Bring(at, yaw);
        _dogs[0].Place(_surfaces.OnGround(at).ToGodot(), yaw);
        return _dogs[0];
    }

    private bool FarEnough(NVector2 p)
    {
        // The player always counts, also while coming back.
        if (Player is not null && NVector2.Distance(new(Player.GlobalPosition.X, Player.GlobalPosition.Z), p) <= NeverNearer + 1f) return false;
        foreach (StalkerPrey prey in _people)
        {
            if (prey.There && NVector2.Distance(prey.Flat, p) <= NeverNearer + 1f) return false;
        }
        return true;
    }

    /// <summary>The best place for one to come out of, near the player but not too near anybody.</summary>
    private NVector2? Hidden()
    {
        MiasmaSimulation sim = Miasma!.Simulation!;
        var player = new NVector2(Player!.GlobalPosition.X, Player.GlobalPosition.Z);
        (float best, NVector2 at) = (float.MinValue, default);
        for (int z = 2; z < _surfaces!.Map.Cells - 2; z++)
        {
            for (int x = 2; x < _surfaces.Map.Cells - 2; x++)
            {
                if (!_surfaces.Map.IsWalkable(x, z)) continue;
                var p = new NVector2(x + 0.5f, z + 0.5f);
                if (!FarEnough(p)) continue;
                float score = 6f * Mathf.Min(sim.DensityAt(p), 2f) - Mathf.Abs(NVector2.Distance(p, player) - 20f);
                if (score > best) (best, at) = (score, p);
            }
        }
        return best == float.MinValue ? null : at;
    }

    /// <summary>Something to hear, for all of them.</summary>
    public void Sound(Vector3 at, float reach)
    {
        foreach (StalkerBody dog in _dogs) dog.Self.Hear(at.ToNumerics(), reach);
        Sounded?.Invoke(at, reach);
    }

    private void OnCut(Vector3 from, Vector3 to, CutStrength strength) => Sound(from, Cutting);

    private void OnSaid(CompanionBrain who, string what) => Sound(who.Body!.GlobalPosition, Calling);

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionCall)) Call();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_dogs.Count == 0) return;
        Gather((float)delta);
        _pair?.Update((float)delta);
        foreach (StalkerBody dog in _dogs)
        {
            dog.Tick((float)delta, _people);
            StalkerHunt hunt = dog.Self.Mind.Hunt;
            if (hunt.Act != StalkerAct.None) Companions?.Danger(dog.GlobalPosition);
            if (hunt.Act is StalkerAct.Leap or StalkerAct.Strike)
                Companions?.Strike(new StrikeLine(new(dog.GlobalPosition.X, dog.GlobalPosition.Z), dog.Self.Walk.Facing, new(hunt.LeapTo.X, hunt.LeapTo.Z)));
        }
    }

    private void Gather(float dt)
    {
        _people.Clear();
        if (Player is not null) Add(Player, Health is not { State.Empty: true } and not { Meter.Ending: true }, 0.5f, dt);
        if (Companions is null) return;
        foreach (CompanionBrain member in Companions.Members) Add(member.Body!, member.Active && !member.Gone, member.Stats.Noise, dt);
    }

    /// <param name="noise">0..1, 0.5 like anybody.</param>
    private void Add(MobilityCharacter body, bool there, float noise, float dt)
    {
        int who = _people.Count;
        if (who >= StalkerMind.People) return;
        Vector3 v = body.Velocity;
        var prey = new StalkerPrey(body.GlobalPosition.ToNumerics(), v.ToNumerics(), there);
        _people.Add(prey);
        if (!there || dt <= 0f) return;
        bool stands = body.State == MobilityState.Grounded;
        if (!stands) _fell[who] = Mathf.Max(_fell[who], -v.Y);
        else
        {
            if (_fell[who] > HardFall) Sound(body.GlobalPosition, _fell[who] * Falling * (0.6f + 0.8f * noise));
            _fell[who] = 0f;
        }
        _untilStep[who] -= dt;
        if (!stands || _untilStep[who] > 0f || prey.Speed < 1f) return;
        _untilStep[who] = StepEvery;
        Sound(body.GlobalPosition, (prey.Speed > body.FreeSpeed ? Running : Walking) * (0.6f + 0.8f * noise));
    }
}
