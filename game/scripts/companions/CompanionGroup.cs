using System;
using System.Collections.Generic;
using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Companions;

/// <summary>
/// The player's companions (Milestone 6): holds what they share (who they follow, the paths, where the miasma is) and
/// passes on the orders, always to the whole group (Valentin, 2026-12-22): 1 close, 2 keep distance, 3 go where the
/// camera points, 4 free. Its children with a <see cref="CompanionBrain"/> are the members.
/// </summary>
public partial class CompanionGroup : Node3D
{
    private static readonly StringName ActionClose = "order_close", ActionDistance = "order_distance",
        ActionGo = "order_go", ActionFree = "order_free", ActionRescue = "rescue", ActionReset = "miasma_reset", ActionOthers = "companions_others";

    [Export] public MobilityCharacter? Leader;
    [Export] public ThirdPersonCamera? CameraRig;
    [Export] public MiasmaSystem? Miasma;
    [Export] public CompanionTuning Tuning = new();
    /// <summary>Who turns up in the places left to chance. The debug key (F9) goes on to the next number.</summary>
    [Export] public ulong Chance = 1;

    // How far (m) from the point asked for they may end up: in a dense forest the exact spot is often a trunk.
    private const float SendTolerance = 3.5f;

    private readonly List<CompanionBrain> _members = [];
    private readonly List<CompanionCondition> _conditions = [];
    private WorldData? _world;
    private float[] _noMiasma = [];
    private NVector2 _heading = new(0f, -1f);

    public IReadOnlyList<CompanionBrain> Members => _members;

    /// <summary>What the miasma has done to each one, in the order of <see cref="Members"/>.</summary>
    public IReadOnlyList<CompanionCondition> Conditions => _conditions;

    /// <summary>The fallen one the player could help up from where they stand, if any.</summary>
    public CompanionCondition? InReach { get; private set; }

    /// <summary>Raised when one falls, starts to scar, is lost or gets up: who, and how it was before.</summary>
    public event Action<CompanionCondition, CompanionState>? StateChanged;

    /// <summary>Raised when one finds no way to follow the player.</summary>
    public event Action<CompanionBrain>? LostTheWay;

    internal void OnNoWay(CompanionBrain who)
    {
        GD.Print($"Companions: {who.DisplayName} sees no way to the player");
        LostTheWay?.Invoke(who);
    }

    /// <summary>Raised when one says something: who and what.</summary>
    public event Action<CompanionBrain, string>? Said;

    internal void OnSaid(CompanionBrain who, string what)
    {
        GD.Print($"Companions: {who.DisplayName}: {what}");
        Said?.Invoke(who, what);
    }

    /// <summary>Metres from the top of a log or rock down to the ground under it.</summary>
    public float DropBelow(int raised)
    {
        System.Numerics.Vector3 top = Surfaces!.Points[raised].Position;
        return top.Y - OnGround(new NVector2(top.X, top.Z)).Y;
    }

    /// <summary>The player is standing on a log.</summary>
    public bool LeaderOnNarrow => LeaderRaisedAt >= 0 && Surfaces!.Points[LeaderRaisedAt].Narrow;

    /// <summary>Is there a log to walk along so near?</summary>
    public bool LogNear(Vector3 at, float within)
    {
        foreach (RaisedPoint p in Surfaces!.Points)
        {
            if (p.Narrow && Scene(p.Position).DistanceTo(at) < within) return true;
        }
        return false;
    }

    private CompanionHelp? _help;

    /// <summary>What the rescue key would do for somebody on their feet.</summary>
    public CompanionHelp Help => _help ??= new CompanionHelp(this);

    internal void OnStateChanged(CompanionCondition who, CompanionState before)
    {
        if (who.Fate.State == CompanionState.Lost) who.Brain!.Gone = true;
        GD.Print($"Companions: {who.Brain!.DisplayName} {before} -> {who.Fate.State}");
        StateChanged?.Invoke(who, before);
    }

    /// <summary>Everybody back, on their feet, unscarred and next to the player (debug: with the miasma's reset, F7).</summary>
    public void Restore()
    {
        foreach (CompanionCondition condition in _conditions)
        {
            condition.Fate.Reset();
            condition.Brain!.Gone = false;
            condition.Brain.Active = true;
        }
        GatherAroundLeader();
    }

    /// <summary>The player has been assimilated and is back in the clearing: those on their feet come back too.</summary>
    public void ComeBackWithLeader()
    {
        foreach (CompanionCondition condition in _conditions)
        {
            if (condition.Fate.State != CompanionState.Standing) continue;
            condition.Fate.Dissolution.Reset();
            condition.Fate.Health.Reset();
        }
        GatherAroundLeader();
    }

    /// <summary>For the group's own questions, with the player's abilities; each companion has another with its own.</summary>
    public CompanionPathfinder? Finder { get; private set; }

    /// <summary>The ground and the tops of logs and rocks, shared by all.</summary>
    public WalkSurfaces? Surfaces { get; private set; }

    /// <summary>The log or rock the player stands on (index in <see cref="WalkSurfaces.Points"/>), or -1.</summary>
    public int LeaderRaisedAt { get; private set; } = -1;

    public Vector3 LeaderFeet => Leader?.GlobalPosition ?? default;

    public CompanionOrder Order { get; private set; } = CompanionOrder.Free;

    /// <summary>Where they were last sent (world), with <see cref="CompanionOrder.GoThere"/>.</summary>
    public Vector3 OrderPoint { get; private set; }

    /// <summary>They were sent onto a log: there is little room.</summary>
    public bool OrderPointIsNarrow { get; private set; }

    /// <summary>Raised after an order: the order, and whether it can be done.</summary>
    public event Action<CompanionOrder, bool>? Ordered;

    public NVector2 LeaderPosition => Leader is null ? default : new(Leader.GlobalPosition.X, Leader.GlobalPosition.Z);

    public NVector2 LeaderVelocity => Leader is null ? default : new(Leader.Velocity.X, Leader.Velocity.Z);

    /// <summary>Where the player is heading, smoothed: a glance to the side does not send everybody running round.</summary>
    public NVector2 LeaderHeading => _heading;

    /// <summary>The miasma's thickness per cell, live.</summary>
    public float[] Thickness => Miasma?.Simulation?.Density ?? _noMiasma;

    /// <summary>Called by the level once the world exists: puts the companions around the player.</summary>
    public void Start(WorldData world)
    {
        _world = world;
        // The body is 0.35 m in radius: the rest is margin, because paths go from cell to cell.
        Surfaces = new WalkSurfaces(world, new WalkabilityMap(world, characterRadius: 0.6f));
        Finder = new CompanionPathfinder(Surfaces, WalkerAbility.Full);
        _noMiasma = new float[Finder.Map.Cells * Finder.Map.Cells];
        foreach (Node child in GetChildren())
        {
            foreach (Node inner in child.GetChildren())
            {
                if (inner is CompanionBrain brain) _members.Add(brain);
                else if (inner is CompanionCondition condition) _conditions.Add(condition);
                else if (inner is FogSilhouette outline) outline.Miasma = Miasma;
            }
        }
        for (int k = 0; k < _members.Count; k++) _members[k].Join(this, k);
        foreach (CompanionCondition condition in _conditions) condition.Join(this);
        List<CompanionSheet> anybody = CompanionRoster.Draw(Chance, _members.Count);
        for (int k = 0; k < _members.Count; k++)
        {
            if (_members[k].Profile is { } profile) Cast(k, profile.Random ? anybody[k] : profile.ToSheet());
        }
        GatherAroundLeader();
        if (Miasma is null) return;
        Miasma.People.Clear();
        if (Leader is not null) Miasma.People.Add((Leader, () => true));
        foreach (CompanionBrain member in _members) Miasma.People.Add((member.Body!, () => member.Active && !member.Gone));
        Miasma.TongueStarted += OnTongue;
    }

    public override void _ExitTree()
    {
        if (Miasma is not null) Miasma.TongueStarted -= OnTongue;
    }

    /// <summary>The miasma reaches for somebody: the most watchful one says so, and whoever it is for steps back if it is one of them.</summary>
    private void OnTongue(HarmfulTongue tongue)
    {
        CompanionBrain? watchful = null;
        foreach (CompanionBrain m in _members)
        {
            if (m.Active && !m.Gone && !m.Waiting && m.Stats.Awareness >= Mathf.Max(0.5f, watchful?.Stats.Awareness ?? 0f)) watchful = m;
        }
        CompanionBrain? prey = tongue.Prey > 0 && tongue.Prey <= _members.Count ? _members[tongue.Prey - 1] : null;
        if (watchful is not null) OnSaid(watchful, prey is null ? "it reaches for you, back!" : prey == watchful ? "it reaches for me!" : $"it reaches for {prey.DisplayName}!");
        if (prey is null) return;
        NVector2 here = prey.Position2D;
        // Straight away from it if there is room, or a little to one side.
        foreach (float turn in (ReadOnlySpan<float>)[0f, 35f, -35f, 70f, -70f])
        {
            NVector2 to = here + Turned(tongue.Way, turn) * 5.5f;
            if (ThicknessAt(to) > 0.1f || prey.Finder?.IsClear(to, to) != true) continue;
            prey.StepBack(to, 3f, 1.2f - 0.9f * prey.Stats.Awareness);
            return;
        }
    }

    private float _dangerLeft, _saidDanger = float.NegativeInfinity, _clock;

    /// <summary>A stalker hunts one of them, or has until a moment ago; and where it is.</summary>
    public bool InDanger => _dangerLeft > 0f;
    public NVector2 DangerAt { get; private set; }

    /// <summary>A stalker is hunting, there: told every tick while it lasts.</summary>
    public void Danger(Vector3 at)
    {
        _dangerLeft = Tuning.OnGuard;
        DangerAt = new NVector2(at.X, at.Z);
    }

    /// <summary>It goes for somebody (0 the player): one of them says for whom.</summary>
    public void OnHunted(int who, bool first)
    {
        if (!first && _clock - _saidDanger < 4f) return;
        CompanionBrain? says = null;
        foreach (CompanionBrain m in _members)
        {
            if (m.Active && !m.Gone && !m.Waiting && m.Stats.Awareness >= (says?.Stats.Awareness ?? 0f)) says = m;
        }
        if (says is null) return;
        _saidDanger = _clock;
        CompanionBrain? prey = who > 0 && who <= _members.Count ? _members[who - 1] : null;
        OnSaid(says, prey is null ? "a dog! It's after you!" : prey == says ? "it's after me!" : $"it's after {prey.DisplayName}!");
    }

    private readonly List<(StrikeLine Line, ulong At)> _strikes = [];

    /// <summary>A stalker is on its way through the air, or over the last metres: told every tick while it lasts.</summary>
    public void Strike(StrikeLine line)
    {
        ulong now = Engine.GetPhysicsFrames();
        _strikes.RemoveAll(s => s.At != now);
        _strikes.Add((line, now));
    }

    /// <summary>The attack whose teeth will close nearest to a place, if there is one.</summary>
    public StrikeLine? StrikeAt(NVector2 here)
    {
        ulong now = Engine.GetPhysicsFrames();
        StrikeLine? nearest = null;
        foreach ((StrikeLine line, ulong at) in _strikes)
        {
            if (now - at <= 1 && (nearest is not { } n || NVector2.Distance(line.To, here) < NVector2.Distance(n.To, here))) nearest = line;
        }
        return nearest;
    }

    private float _saidFrozen = float.NegativeInfinity;

    /// <summary>One of them cannot move for fear.</summary>
    public void Freezes(CompanionBrain who)
    {
        if (_clock - _saidFrozen < 8f) return;
        _saidFrozen = _clock;
        OnSaid(who, "I can't move!");
    }

    /// <summary>One of them has been bitten.</summary>
    public void Bitten(CompanionBrain who, float harm)
    {
        foreach (CompanionCondition condition in _conditions)
        {
            if (condition.Brain != who) continue;
            condition.Fate.Health.Hurt(harm);
            OnSaid(who, "aagh!");
        }
    }

    private static NVector2 Turned(NVector2 v, float degrees)
    {
        (float sin, float cos) = Mathf.SinCos(Mathf.DegToRad(degrees));
        return new NVector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }

    /// <summary>Somebody takes the place of a member, as fresh as they come.</summary>
    public void Cast(int member, CompanionSheet sheet)
    {
        CompanionBrain brain = _members[member];
        brain.Become(sheet);
        brain.Gone = false;
        brain.Active = true;
        foreach (CompanionCondition condition in _conditions)
        {
            if (condition.Brain == brain) condition.Join(this);
        }
        GD.Print($"Companions: {sheet.Name}, {sheet.Trade}, {sheet.Quirk}{(sheet.QuirkHidden ? " (hidden)" : "")}");
        PeopleChanged?.Invoke();
    }

    /// <summary>Other people by chance in every place (debug).</summary>
    public void CastByChance(ulong chance)
    {
        Chance = chance;
        GD.Print($"Companions by chance, number {chance}");
        List<CompanionSheet> people = CompanionRoster.Draw(chance, _members.Count);
        for (int k = 0; k < _members.Count; k++) Cast(k, people[k]);
        GatherAroundLeader();
        Give(CompanionOrder.Free);
    }

    /// <summary>Raised when somebody else takes a place, or more is known about one.</summary>
    public event Action? PeopleChanged;

    /// <summary>Raised when a hidden quirk comes out.</summary>
    public event Action<CompanionBrain>? QuirkFound;

    /// <summary>Raised when a watchful one sees the miasma coming: who, and from where (world, from the player).</summary>
    public event Action<CompanionBrain, NVector2>? Warned;

    internal void OnQuirkFound(CompanionBrain who)
    {
        QuirkFound?.Invoke(who);
        PeopleChanged?.Invoke();
    }

    private readonly CompanionLookout _lookout = new();

    /// <summary>Puts every standing companion next to the player (level start, coming back after the end).</summary>
    public void GatherAroundLeader()
    {
        if (Leader is null || Finder is null) return;
        for (int k = 0; k < _members.Count; k++)
        {
            if (!_members[k].Active || _members[k].Waiting) continue;
            float side = k % 2 == 0 ? 1f : -1f;
            NVector2 beside = LeaderPosition + new NVector2(side * 2f, 2f + k);
            Finder.NearestReachable(Core(OnGround(LeaderPosition)), Core(OnGround(beside)), out System.Numerics.Vector3 at);
            _members[k].PlaceAt(OnGround(new NVector2(at.X, at.Z)));
        }
    }

    /// <summary>The last one is not with the player yet: it waits somewhere to be fetched.</summary>
    public void LeaveWaiting(NVector2 at)
    {
        if (_members.Count == 0) return;
        CompanionBrain last = _members[^1];
        last.Waiting = true;
        last.PlaceAt(OnGround(at));
    }

    /// <summary>The player has come for whoever waited: it follows like the rest. Null if nobody did.</summary>
    public CompanionBrain? Fetch()
    {
        foreach (CompanionBrain member in _members)
        {
            if (!member.Waiting) continue;
            member.Waiting = false;
            member.Obey(Order == CompanionOrder.GoThere ? CompanionOrder.Free : Order);
            return member;
        }
        return null;
    }

    /// <summary>To the core's own vectors, and back.</summary>
    public static System.Numerics.Vector3 Core(Vector3 v) => new(v.X, v.Y, v.Z);
    public static Vector3 Scene(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    public Vector3 OnGround(NVector2 p) => new(p.X, (_world?.Terrain.SampleHeight(p.X, p.Y) ?? 0f) + 0.05f, p.Y);

    public float ThicknessAt(NVector2 p)
    {
        int n = Finder?.Map.Cells ?? 0;
        var (x, z) = MiasmaGrid.CellOf(p);
        return x < 0 || z < 0 || x >= n || z >= n ? 0f : Thickness[z * n + x];
    }

    /// <summary>The nearest walkable place without miasma, up to 12 m away.</summary>
    public bool NearestClear(NVector2 from, out NVector2 clear)
    {
        clear = from;
        if (Finder is null) return false;
        var (cx, cz) = MiasmaGrid.CellOf(from);
        float best = float.MaxValue;
        for (int z = cz - 12; z <= cz + 12; z++)
        {
            for (int x = cx - 12; x <= cx + 12; x++)
            {
                if (!Finder.Map.IsWalkable(x, z)) continue;
                var at = new NVector2(x + 0.5f, z + 0.5f);
                float d = NVector2.DistanceSquared(at, from);
                if (d >= best || ThicknessAt(at) > 0.03f) continue;
                best = d;
                clear = at;
            }
        }
        return best < float.MaxValue;
    }

    public override void _PhysicsProcess(double delta)
    {
        UpdateHelp((float)delta);
        _clock += (float)delta;
        _dangerLeft -= (float)delta;
        // In the air (jumping about on the log) the last answer stands.
        if (Surfaces is not null && Leader?.State == MobilityState.Grounded) LeaderRaisedAt = Surfaces.RaisedAt(Core(LeaderFeet));
        if (Finder is not null && _lookout.Watch(this, (float)delta, out CompanionBrain who, out NVector2 from))
        {
            Warned?.Invoke(who, from);
            who.ShowQuirk(CompanionQuirk.KeenEyed);
        }
        NVector2 v = LeaderVelocity;
        if (v.Length() < 0.5f) return;
        NVector2 blended = _heading + (NVector2.Normalize(v) - _heading) * Mathf.Min(1f, 2.5f * (float)delta);
        // Turning right round: the blend passes through nothing.
        _heading = NVector2.Normalize(blended.Length() > 0.05f ? blended : v);
    }

    private BodyRig? _leaderRig;

    /// <summary>Holding the rescue key next to a fallen one helps the nearest.</summary>
    private void UpdateHelp(float dt)
    {
        InReach = null;
        float nearest = Tuning.HelpReach;
        foreach (CompanionCondition condition in _conditions)
        {
            condition.Helped = false;
            float d = NVector2.Distance(condition.Brain!.Position2D, LeaderPosition);
            if (!condition.Fate.IsDown || d > nearest) continue;
            nearest = d;
            InReach = condition;
        }
        bool held = Input.IsActionPressed(ActionRescue);
        if (InReach is not null) InReach.Helped = held;
        Help.Update(dt, InReach is not null, held);
        // The player kneels down over them.
        _leaderRig ??= Leader?.GetNodeOrNull<BodyRig>("Visual/Rig");
        Vector3? over = InReach is { Helped: true } ? InReach.Brain!.Body!.GlobalPosition : Help.HandsAt;
        if (_leaderRig is null || Leader is null || over is null && _leaderRig.Helping is null) return;
        _leaderRig.Helping = over;
        Leader.Command.Look = over is null ? Vector3.Zero : over.Value - Leader.GlobalPosition;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionReset)) Restore();
        if (@event.IsActionPressed(ActionOthers)) CastByChance(Chance + 1);
        if (@event.IsActionPressed(ActionClose)) Give(CompanionOrder.Close);
        else if (@event.IsActionPressed(ActionDistance)) Give(CompanionOrder.KeepDistance);
        else if (@event.IsActionPressed(ActionFree)) Give(CompanionOrder.Free);
        else if (@event.IsActionPressed(ActionGo) && PointedAt(out Vector3 point)) SendTo(point);
    }

    /// <summary>Close, keep distance or free, for everybody.</summary>
    public void Give(CompanionOrder order)
    {
        Order = order;
        foreach (CompanionBrain member in _members)
        {
            if (!member.Waiting) member.Obey(order);
        }
        Ordered?.Invoke(order, true);
    }

    /// <summary>
    /// Sends everybody to a point, side by side, to wait there. If nobody can get there the previous order stands and
    /// <see cref="Ordered"/> says so.
    /// </summary>
    public bool SendTo(Vector3 point)
    {
        if (Finder is null) return false;
        int raised = Surfaces!.RaisedAt(Core(point));
        bool narrow = raised >= 0 && Surfaces.Points[raised].Narrow;
        if (raised < 0) point = OnGround(new NVector2(point.X, point.Z)); // the side of a rock or a trunk: its foot
        var at = new NVector2(point.X, point.Z);
        NVector2 way = at - LeaderPosition;
        NVector2 across = way.Length() > 0.1f ? new NVector2(-way.Y, way.X) / way.Length() : NVector2.UnitX;
        // On a log there is only room one behind the other.
        if (narrow) across = Surfaces.Points[raised].Along;
        bool anyone = false;
        for (int k = 0; k < _members.Count; k++)
        {
            CompanionBrain member = _members[k];
            if (!member.Active || member.Waiting || member.Finder is null) continue;
            float side = _members.Count == 1 ? 0f : (k % 2 == 0 ? 1f : -1f) * 0.9f;
            NVector2 own = at + across * side;
            var place = new Vector3(own.X, raised >= 0 ? point.Y : OnGround(own).Y, own.Y);
            if (!member.Finder.NearestReachable(Core(member.Body!.GlobalPosition), Core(place), out System.Numerics.Vector3 best)) continue;
            Vector3 spot = Scene(best);
            // Somewhere else: too far, or under the log it was sent onto.
            if (new Vector2(spot.X - at.X, spot.Z - at.Y).Length() > SendTolerance || (raised >= 0 && spot.Y < point.Y - 0.7f)) continue;
            member.Obey(CompanionOrder.GoThere, spot);
            anyone = true;
        }
        if (anyone)
        {
            Order = CompanionOrder.GoThere;
            OrderPointIsNarrow = narrow;
            OrderPoint = raised >= 0 ? Scene(Surfaces.Points[raised].Position) : point;
        }
        Ordered?.Invoke(CompanionOrder.GoThere, anyone);
        return anyone;
    }

    /// <summary>The ground, or the top of a log or rock, in the middle of the view; beyond the range (or at the sky), the furthest place that way.</summary>
    private bool PointedAt(out Vector3 point)
    {
        point = default;
        Camera3D? camera = CameraRig?.Camera ?? GetViewport().GetCamera3D();
        if (camera is null || Leader is null) return false;
        Vector3 origin = camera.GlobalPosition, direction = -camera.GlobalBasis.Z, anchor = Leader.GlobalPosition;
        using var query = PhysicsRayQueryParameters3D.Create(origin, origin + direction * 400f, PhysicsLayers.World);
        using var hit = camera.GetWorld3D().DirectSpaceState.IntersectRay(query);
        float seen = hit.Count > 0 ? origin.DistanceTo((Vector3)hit["position"]) : 400f;
        if (hit.Count > 0) point = (Vector3)hit["position"];
        bool onTop = hit.Count > 0 && Surfaces!.RaisedAt(Core(point)) >= 0;
        // A log from afar is a thin thing to aim at: passing close to its top, in front of whatever was hit, will do.
        if (!onTop && NearTop(origin, direction, seen + 1f, out Vector3 top)) (point, seen) = (top, 0f);
        if (hit.Count > 0 || seen == 0f)
        {
            if (new Vector2(point.X - anchor.X, point.Z - anchor.Z).Length() <= Tuning.GoRange) return true;
        }
        var flat = new Vector2(direction.X, direction.Z);
        if (flat.LengthSquared() < 1e-6f) return false;
        flat = flat.Normalized() * Tuning.GoRange;
        float edge = (Finder?.Map.Cells ?? 1) - 0.5f;
        point = OnGround(new NVector2(Mathf.Clamp(anchor.X + flat.X, 0.5f, edge), Mathf.Clamp(anchor.Z + flat.Y, 0.5f, edge)));
        return true;
    }

    /// <summary>The top of a log the line of sight passes within half a metre of (more from afar), the nearest to it.</summary>
    private bool NearTop(Vector3 origin, Vector3 direction, float upTo, out Vector3 top)
    {
        top = default;
        float best = 1f;
        foreach (RaisedPoint p in Surfaces!.Points)
        {
            if (!p.Narrow) continue;
            Vector3 at = Scene(p.Position);
            float along = (at - origin).Dot(direction);
            if (along < 1f || along > upTo) continue;
            float off = at.DistanceTo(origin + direction * along) / (0.55f + 0.015f * along);
            if (off >= best) continue;
            best = off;
            top = at;
        }
        return best < 1f;
    }
}
