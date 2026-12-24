using System;
using System.Globalization;
using System.Text;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation.Stalkers;
using MiasmaGame.World;

namespace MiasmaGame.Stalkers;

/// <summary>
/// For seeing why a stalker noticed somebody or did not (F3, the map's stalkers mode): over the ground, what each head
/// sees now (amber the left, blue the right, cut off by what hides), where it last saw somebody (red ring), where it
/// thinks a sound came from (green) and its way (white). Above it, what it is about and how sure it is of each person.
/// </summary>
public partial class StalkerView : Node3D
{
    private const float RedrawEvery = 0.1f, Over = 0.14f;
    private const int Rays = 18;
    private static readonly Color[] Heads = [new(1f, 0.7f, 0.15f), new(0.25f, 0.65f, 1f)];
    private static readonly Color Seen = new(1f, 0.2f, 0.2f), Sound = new(0.3f, 1f, 0.45f), Way = new(1f, 1f, 1f, 0.6f);

    [Export] public StalkerPack? Pack;
    [Export] public MiasmaMapView? Map;

    private readonly ImmediateMesh _mesh = new();
    private readonly Label _label = new() { HorizontalAlignment = HorizontalAlignment.Center, Size = new Vector2(400f, 60f) };
    private readonly CanvasLayer _screen = new() { Layer = 88 };
    private StandardMaterial3D _material = null!;
    private float _left;

    /// <summary>What it says above the first one (for tests).</summary>
    public string Text => _label.Text;

    public override void _Ready()
    {
        _material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableFog = true, RenderPriority = 100,
        };
        AddChild(new MeshInstance3D { Name = "Drawn", Mesh = _mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _label.AddThemeFontSizeOverride("font_size", 18);
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 6);
        _screen.AddChild(_label);
        AddChild(_screen);
        _screen.Visible = false;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        Visible = Map?.Current == MiasmaMapView.Mode.Stalkers && Pack is { Dogs.Count: > 0 };
        _screen.Visible = Visible;
        if (!Visible) return;
        StalkerBody first = Pack!.Dogs[0];
        Vector3 above = first.Rig.GlobalPosition + new Vector3(0f, 1.6f, 0f);
        Camera3D? camera = GetViewport().GetCamera3D();
        _label.Visible = camera is not null && !camera.IsPositionBehind(above);
        if (_label.Visible) _label.Position = camera!.UnprojectPosition(above) - new Vector2(200f, 60f);
        _left -= (float)delta;
        if (_left > 0f) return;
        _left = RedrawEvery;
        _label.Text = Describe(first.Self.Mind);
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, _material);
        foreach (StalkerBody dog in Pack.Dogs) Draw(dog.Self);
        _mesh.SurfaceEnd();
    }

    private string Describe(StalkerMind mind)
    {
        var text = new StringBuilder(mind.Mood switch
        {
            StalkerMood.Patrol => "patrolling", StalkerMood.Wary => "wary", StalkerMood.Sure => $"{Doing(mind.Hunt.Act)} {(mind.Hunt.Prey >= 0 ? Pack!.NameOf(mind.Hunt.Prey) : "")}", _ => "searching",
        });
        text.Append(CultureInfo.InvariantCulture, $"   hears {mind.Alarm * 100f:0}%\n");
        for (int k = 0; k < Pack!.People.Count; k++)
        {
            if (Pack.People[k].There) text.Append(CultureInfo.InvariantCulture, $"{Pack.NameOf(k)} {mind.Suspicion(k) * 100f:0}%   ");
        }
        return text.ToString().TrimEnd();
    }

    private static string Doing(StalkerAct act) => act switch
    {
        StalkerAct.Announce => "GROWLS at", StalkerAct.Chase => "CHASES", StalkerAct.Circle => "goes round", StalkerAct.Rush => "RUSHES at", StalkerAct.Round => "CLOSES IN on", StalkerAct.Strike => "STRIKES at", StalkerAct.Pass => "runs on past", StalkerAct.Gather => "ABOUT TO LEAP at", StalkerAct.Leap => "LEAPS at",
        StalkerAct.Recover => "recovers, after", StalkerAct.Below => "waits under", _ => "SURE of",
    };

    private void Draw(Stalker stalker)
    {
        StalkerTuning t = stalker.Senses.Tuning;
        StalkerMind mind = stalker.Mind;
        float half = Mathf.DegToRad(t.HalfCone);
        for (int head = 0; head < 2; head++)
        {
            float middle = stalker.Walk.Yaw + mind.Head(head);
            bool sees = head == mind.Lead && mind.Focus >= 0;
            float before = 0f;
            for (int k = 0; k <= Rays; k++)
            {
                float at = Mathf.Lerp(-half, half, k / (float)Rays), reach = Reach(stalker, middle + at, t.Sight);
                if (k > 0)
                {
                    float last = Mathf.Lerp(-half, half, (k - 1) / (float)Rays), sharp = stalker.Senses.InCone(0.5f * (at + last));
                    var color = new Color(Heads[head], (sees ? 0.42f : 0.26f) * (0.35f + 0.65f * sharp));
                    Slice(stalker, middle + last, middle + at, Mathf.Min(before, reach), color);
                }
                before = reach;
            }
        }
        if (mind.Focus >= 0 && mind.LastSeen(mind.Focus) is { } seen) Ring(seen.ToGodot(), 0.8f, 0.16f, Seen);
        if (mind.Hunt.Act is StalkerAct.Leap or StalkerAct.Strike) Ring(mind.Hunt.LeapTo.ToGodot(), t.BiteReach, 0.3f, Seen);
        if (mind.Heard is { } heard)
        {
            float vague = 0.8f + 3f * (1f - heard.Strength);
            Ring(heard.Guess.ToGodot(), vague, 0.16f, Sound);
            Line(stalker.Feet.ToGodot(), heard.Guess.ToGodot(), 0.08f, Sound);
        }
        if (stalker.Walk.Arrived) return;
        for (int k = 1; k < stalker.Walk.Path.Count; k++) Line(stalker.Walk.Path[k - 1].Position.ToGodot(), stalker.Walk.Path[k].Position.ToGodot(), 0.05f, Way);
    }

    /// <summary>How far one would see somebody that way: to something solid, or to where the fog hides most of them.</summary>
    private static float Reach(Stalker stalker, float yaw, float sight)
    {
        System.Numerics.Vector3 eye = stalker.Eye, way = new(-MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        float solid = stalker.Senses.Lines.Reach(eye, eye + way * sight) * sight;
        for (float d = 1f; d < solid; d += 1f)
        {
            if (stalker.Senses.ThroughFog(eye, eye + way * d) < 0.3f) return d;
        }
        return solid;
    }

    private void Slice(Stalker stalker, float from, float to, float reach, Color color)
    {
        const float step = 2f;
        System.Numerics.Vector3 eye = stalker.Eye;
        Vector3 On(float yaw, float far) => Ground(new Vector3(eye.X - Mathf.Sin(yaw) * far, 0f, eye.Z - Mathf.Cos(yaw) * far));
        for (float d = 0.3f; d < reach; d += step)
        {
            float end = Mathf.Min(reach, d + step);
            Quad(On(from, d), On(to, d), On(to, end), On(from, end), color);
        }
    }

    private void Ring(Vector3 at, float radius, float width, Color color)
    {
        const int sides = 24;
        Vector3 On(int k, float r) => Ground(at + new Vector3(Mathf.Cos(Mathf.Tau * k / sides), 0f, Mathf.Sin(Mathf.Tau * k / sides)) * r);
        for (int k = 0; k < sides; k++) Quad(On(k, radius), On(k + 1, radius), On(k + 1, radius + width), On(k, radius + width), color);
    }

    private void Line(Vector3 from, Vector3 to, float half, Color color)
    {
        Vector3 way = to - from;
        way.Y = 0f;
        float length = way.Length();
        if (length < 0.1f) return;
        way /= length;
        Vector3 side = new Vector3(-way.Z, 0f, way.X) * half;
        for (float d = 0f; d < length; d += 1f)
        {
            Vector3 a = from + way * d, b = from + way * Mathf.Min(length, d + 1f);
            Quad(Ground(a - side), Ground(a + side), Ground(b + side), Ground(b - side), color);
        }
    }

    private Vector3 Ground(Vector3 p) => p with { Y = _heights!.SampleHeight(p.X, p.Z) + Over };

    private Heightfield? _heights => Pack!.Dogs[0].Self.Senses.Lines.World.Terrain;

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        foreach (Vector3 p in (ReadOnlySpan<Vector3>)[a, b, c, a, c, d])
        {
            _mesh.SurfaceSetColor(color);
            _mesh.SurfaceAddVertex(p);
        }
    }
}
