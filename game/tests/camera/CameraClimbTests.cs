using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.Tests.WorldTests;
using MiasmaGame.WorldView;

namespace MiasmaGame.Tests.CameraTests;

/// <summary>The camera while the player hangs, pulls up and falls (risk G7 b): never inside anything, never lost, no jumps.</summary>
[TestSuite]
public class CameraClimbTests
{
    private const float Ground = 4f;

    [TestCase(0f), TestCase(60f), TestCase(-120f), RequireGodotRuntime]
    public async Task PullingUp_ItKeepsThePlayerInSight(float yaw)
    {
        var ledge = WorldRig.Data.Obstacle("ledge_2.2");
        using var rig = await WorldRig.Create(new Vector3(ledge.Center.X, Ground + 0.02f, ledge.Center.Z + ledge.Size.Z * 0.5f + 1.2f));
        await Watch(rig, yaw, 260, i => i is > 30 and < 230 ? new CharacterCommand { Move = Vector3.Forward, JumpPressed = i == 42 } : default);
        Check.Equal(1, rig.Character.PullCount, "pull-ups");
    }

    [TestCase(0f), TestCase(90f), TestCase(-90f), RequireGodotRuntime]
    public async Task FallingOffTheLog_HangingAndUpAgain_ItKeepsThePlayerInSight(float yaw)
    {
        var log = WorldRig.Data.Obstacle("log_bridge");
        System.Numerics.Vector3 p = System.Numerics.Vector3.Lerp(log.Start, log.End, 0.5f);
        using var rig = await WorldRig.Create(new Vector3(p.X, p.Y + log.Radius + 0.03f, p.Z));
        await Watch(rig, yaw, 330, i =>
        {
            if (i == 40) rig.Character.LoseBalance(Vector3.Back);
            return new CharacterCommand { Climb = i > 110 ? 1f : 0f };
        });
        Check.Equal(1, rig.Character.PullCount, "pull-ups");
    }

    private static async Task Watch(WorldRig rig, float yaw, int ticks, System.Func<int, CharacterCommand> play)
    {
        var camera = rig.AddCamera();
        camera.Yaw = Mathf.DegToRad(yaw);
        var space = rig.Root.GetWorld3D().DirectSpaceState;
        var exclude = new Godot.Collections.Array<Rid> { rig.Character.GetRid() };
        using var ball = new SphereShape3D { Radius = 0.1f };
        using var near = new PhysicsShapeQueryParameters3D { Shape = ball, CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees, Exclude = exclude };
        using var sight = new PhysicsRayQueryParameters3D { CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees, Exclude = exclude };
        int frames = 0, visible = 0, inside = 0, under = 0;
        float fastest = 0f;
        Vector3? last = null;
        await rig.Ticks(ticks, play, i =>
        {
            if (i < 20) return; // settling
            frames++;
            Vector3 cam = camera.Camera.GlobalPosition;
            near.Transform = new Transform3D(Basis.Identity, cam);
            if (space.IntersectShape(near, 1).Count > 0) inside++;
            if (cam.Y < WorldRig.Data.Terrain.SampleHeight(cam.X, cam.Z) + 0.05f) under++;
            sight.From = cam;
            sight.To = camera.HeadPosition;
            if (space.IntersectRay(sight).Count == 0) visible++;
            if (last is { } l) fastest = Mathf.Max(fastest, l.DistanceTo(cam));
            last = cam;
        });
        GD.Print($"    camera climbing, yaw {yaw:0}: visible {100f * visible / frames:0} %, inside {inside}, under {under}, fastest {fastest:0.00} m per tick");
        Check.True(inside == 0 && under == 0, $"inside {inside}, under the ground {under}");
        CheckExtra.Above(0.85f, (float)visible / frames, "share of the time the head is in sight");
        CheckExtra.Below(0.6f, fastest, "metres the camera moved in one tick");
    }
}
