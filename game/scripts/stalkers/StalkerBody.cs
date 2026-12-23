using System.Collections.Generic;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.Characters;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.Simulation.Sound;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Stalkers;

/// <summary>
/// The two-headed dog in the game: carries out what its <see cref="Stalker"/> (pure C#) wants, tells it where it really
/// ended up and poses its rig. Simpler than MobilityCharacter on purpose: it walks, steps up and falls.
/// </summary>
public partial class StalkerBody : CharacterBody3D
{
    private const float Radius = 0.4f, Height = 0.95f, StepSmoothing = 12f;

    private readonly StalkerRig _rig = new() { Name = "Rig" };
    private MotionProbe _probe = null!;
    private StepUpSolver _stepUp = null!;
    private float _offset, _yawBefore;
    private float? _leapsUp;
    private AudioStreamPlayer3D _growl = null!, _threat = null!, _teeth = null!;

    /// <summary>It has bitten somebody (index in <see cref="StalkerPack.People"/>).</summary>
    public event System.Action<int>? Bit;

    /// <summary>Its senses, mind and legs.</summary>
    public Stalker Self { get; private set; } = null!;
    public StalkerRig Rig => _rig;

    public static StalkerBody Create(Stalker mind) => new() { Self = mind, Name = "Dog" };

    public override void _Ready()
    {
        CollisionLayer = PhysicsLayers.Characters;
        CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees;
        AddChild(new CollisionShape3D { Name = "Shape", Shape = new CapsuleShape3D { Radius = Radius, Height = Height }, Position = new Vector3(0f, Height * 0.5f, 0f) });
        float highest = Self.Senses.Tuning.StepUp;
        FloorSnapLength = 0.5f;
        _probe = new MotionProbe(this, CollisionMask);
        _stepUp = new StepUpSolver(_probe) { MaxStepHeight = highest, FloorMaxAngle = FloorMaxAngle, MinForward = Radius * (1f - Mathf.Sin(FloorMaxAngle)) + 0.03f };
        AddChild(_rig);
        _growl = Voice(AbilitySounds.Growl(), 10f);
        _threat = Voice(AbilitySounds.Threat(), 14f);
        _teeth = Voice(AbilitySounds.Snap(), 8f);
        StalkerHunt hunt = Self.Mind.Hunt;
        hunt.Growled += leaps => (leaps ? _threat : _growl).Play();
        hunt.Leapt += up => _leapsUp = up;
        hunt.Bit += who =>
        {
            _teeth.Play();
            if (who >= 0) Bit?.Invoke(who);
        };
        Place(Self.Feet.ToGodot(), Self.Walk.Yaw);
    }

    private AudioStreamPlayer3D Voice(float[] sound, float carries)
    {
        var voice = new AudioStreamPlayer3D { Stream = AbilityVoice.Stream(sound), UnitSize = carries, MaxDistance = 70f, VolumeDb = 3f, Position = new Vector3(0f, 0.9f, 0f) };
        AddChild(voice);
        return voice;
    }

    /// <summary>Puts it somewhere, with nothing in mind.</summary>
    public void Place(Vector3 feet, float yaw)
    {
        GlobalPosition = feet + new Vector3(0f, 0.05f, 0f);
        Velocity = Vector3.Zero;
        (_offset, _yawBefore) = (0f, yaw);
        Self.Place(feet.ToNumerics(), yaw);
        ResetPhysicsInterpolation();
        _rig.Input = Self.Pose(GlobalPosition.ToNumerics(), default);
    }

    /// <summary>One physics step (<see cref="StalkerPack"/> calls it): thinks and moves.</summary>
    public void Tick(float dt, IReadOnlyList<StalkerPrey> people)
    {
        _yawBefore = Self.Walk.Yaw;
        NVector2 wants = Self.Update(dt, GlobalPosition.ToNumerics(), people);
        var flat = new Vector3(wants.X, 0f, wants.Y);
        bool leaps = Self.Mind.Hunt.Act == StalkerAct.Leap;
        float vertical = _leapsUp is { } up ? up : IsOnFloor() ? -1f : Velocity.Y - StalkerHunt.Gravity * dt, distance = flat.Length() * dt, before = GlobalPosition.Y;
        _leapsUp = null;
        bool stood = IsOnFloor() && !leaps;
        if (stood && distance > 1e-3f && _stepUp.TryStep(GlobalTransform, flat.Normalized(), distance))
        {
            GlobalPosition = _stepUp.ResultPosition;
            flat *= Mathf.Clamp(1f - _stepUp.ResultForward / distance, 0f, 1f);
        }
        Velocity = new Vector3(flat.X, vertical, flat.Z);
        MoveAndSlide();
        // Up or down a step at once: the body one sees takes a moment.
        float jumped = GlobalPosition.Y - before;
        if (stood && IsOnFloor() && Mathf.Abs(jumped) > 0.06f + 1.2f * distance) _offset = Mathf.Clamp(_offset - jumped, -0.8f, 0.8f);
    }

    public override void _Process(double delta)
    {
        _offset *= Mathf.Exp(-StepSmoothing * (float)delta);
        Vector3 root = GetGlobalTransformInterpolated().Origin + new Vector3(0f, _offset, 0f);
        NVector2 way = Self.Walk.Facing * Self.Walk.Speed;
        BeastInput pose = Self.Pose(root.ToNumerics(), new System.Numerics.Vector3(way.X, Self.Mind.Hunt.Act == StalkerAct.Leap ? Velocity.Y : 0f, way.Y));
        pose.Yaw = Mathf.LerpAngle(_yawBefore, Self.Walk.Yaw, (float)Engine.GetPhysicsInterpolationFraction());
        _rig.Input = pose;
    }
}
