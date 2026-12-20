using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.Tests.WorldTests;
using MiasmaGame.WorldView;
using static MiasmaGame.Tests.Mobility.CheckExtra;

namespace MiasmaGame.Tests.CameraTests;

/// <summary>
/// The shoulder camera in the real forest (risk G1): it never goes inside a trunk or under the terrain, and the
/// character's head stays visible. Scripted runs through the densest forest with the camera turning.
/// </summary>
[TestSuite]
public class CameraTests
{
    private const int Second = 60;

    /// <summary>
    /// A real walkable path (from the world's WalkabilityMap, kept 0.6 m away from trunks) from the clearing through
    /// the densest forest to the hollow, then to the obstacle course and up the hill.
    /// </summary>
    private static readonly System.Lazy<Vector2[]> Route = new(() =>
    {
        var layout = WorldRig.Data.Layout;
        var map = new MiasmaGame.World.WalkabilityMap(WorldRig.Data, characterRadius: 0.6f);
        System.Numerics.Vector2[] stops = [layout.ClearingCenter, new(100f, 100f), layout.HollowCenter, new(40f, 38f), NearestWalkable(map, layout.HillCenter)];
        var points = new System.Collections.Generic.List<Vector2>();
        for (int s = 0; s + 1 < stops.Length; s++)
        {
            var segment = map.FindPath(stops[s], stops[s + 1]);
            GD.Print($"    route segment {stops[s]} -> {stops[s + 1]}: {segment.Count} cells");
            foreach (var p in segment) points.Add(new Vector2(p.X, p.Y));
        }
        return points.ToArray();
    });

    private static System.Numerics.Vector2 NearestWalkable(MiasmaGame.World.WalkabilityMap map, System.Numerics.Vector2 p)
    {
        for (int r = 0; r < 10; r++)
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                    if (map.IsWalkable((int)p.X + dx, (int)p.Y + dz)) return new((int)p.X + dx + 0.5f, (int)p.Y + dz + 0.5f);
        return p;
    }

    [TestCase, RequireGodotRuntime] public async Task ForestRoute_RightShoulder() => await RunRoute(1f, 0.7f);
    [TestCase, RequireGodotRuntime] public async Task ForestRoute_LeftShoulder() => await RunRoute(-1f, -0.9f);
    [TestCase, RequireGodotRuntime] public async Task ForestRoute_LookingDown() => await RunRoute(1f, 1.1f, pitchDegrees: -55f);
    [TestCase, RequireGodotRuntime] public async Task ForestRoute_LookingLevel() => await RunRoute(-1f, -0.5f, pitchDegrees: 5f);

    private static async Task RunRoute(float side, float turnSpeed, float pitchDegrees = -17f)
    {
        Vector2[] route = Route.Value;
        Check.True(route.Length > 100, $"route too short ({route.Length} cells)");
        float y = WorldRig.Data.Terrain.SampleHeight(route[0].X, route[0].Y);
        using var rig = await WorldRig.Create(new Vector3(route[0].X, y + 0.05f, route[0].Y));
        var camera = rig.AddCamera();
        if (side < 0f) camera.SwitchShoulder();
        camera.Pitch = Mathf.DegToRad(pitchDegrees);
        var space = rig.Root.GetWorld3D().DirectSpaceState;
        var exclude = new Godot.Collections.Array<Rid> { rig.Character.GetRid() };

        int index = 0, frames = 0, visible = 0, run = 0, longestHidden = 0, inside = 0, under = 0, fullDistanceFrames = 0;
        float distanceSum = 0f;
        int seconds = (int)(route.Length / 6f) + 10; // sprinting at ~7 m/s through 1 m cells, with margin
        await rig.Ticks(seconds * Second, _ =>
        {
            Vector3 feet = rig.Feet;
            Vector2 here = new(feet.X, feet.Z);
            // Follow the path cell by cell (aiming further ahead cuts corners into trunks).
            while (index < route.Length - 1 && here.DistanceTo(route[index]) < 0.7f) index++;
            if (index >= route.Length - 1 && here.DistanceTo(route[^1]) < 0.7f) return default;
            Vector2 dir = (route[index] - here).Normalized();
            return new CharacterCommand { Move = new Vector3(dir.X, 0f, dir.Y), Sprint = true };
        }, i =>
        {
            camera.Yaw += turnSpeed / Second;
            if (i < 10) return; // camera settling
            frames++;
            distanceSum += camera.CurrentDistance;
            if (camera.CurrentDistance > camera.Distance - 0.05f) fullDistanceFrames++;
            Vector3 cam = camera.Camera.GlobalPosition;

            // Inside a trunk or obstacle?
            var point = new PhysicsPointQueryParameters3D
            {
                Position = cam,
                CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees,
                Exclude = exclude,
            };
            if (space.IntersectPoint(point).Count > 0) inside++;
            if (cam.Y < WorldRig.Data.Terrain.SampleHeight(cam.X, cam.Z) + 0.05f) under++;

            // Can it see the head?
            var ray = PhysicsRayQueryParameters3D.Create(cam, camera.HeadPosition, PhysicsLayers.World | PhysicsLayers.Trees, exclude);
            if (space.IntersectRay(ray).Count == 0) { visible++; run = 0; }
            else { run++; longestHidden = Mathf.Max(longestHidden, run); }
        });

        float visibleShare = (float)visible / frames;
        float progress = (float)index / (route.Length - 1);
        GD.Print($"    camera route side={side} pitch={pitchDegrees}: frames {frames}, visible {visibleShare:P2}, " +
                 $"longest hidden {longestHidden} frames, inside {inside}, under terrain {under}, route progress {progress:P0} of {route.Length} cells, " +
                 $"stopped at {rig.Feet} next {route[index]} steps {rig.Character.StepUpCount} climbs {rig.Character.ClimbCount}");
        float averageDistance = distanceSum / frames;
        GD.Print($"    camera distance: average {averageDistance:0.00} m of {camera.Distance} m, at full distance {(float)fullDistanceFrames / frames:P0} of frames");
        Above(0.9f, progress, "share of the route the character walked (did it get stuck?)");
        // Seeing the character must not come from hugging it: on average the camera stays well back.
        Above(2.5f, averageDistance, "average camera distance");
        Check.Equal(0, inside, "frames with the camera inside a trunk or obstacle");
        Check.Equal(0, under, "frames with the camera under the terrain");
        Above(0.99f, visibleShare, "share of frames where the character's head is visible");
        Below(13, longestHidden, "longest run of frames with the head hidden (0.2 s = 12 frames)");
    }

    [TestCase, RequireGodotRuntime]
    public async Task SwitchShoulder_MovesToTheOtherSideSmoothly()
    {
        var center = WorldRig.Data.Layout.ClearingCenter;
        float y = WorldRig.Data.Terrain.SampleHeight(center.X, center.Y);
        using var rig = await WorldRig.Create(new Vector3(center.X, y + 0.05f, center.Y));
        var camera = rig.AddCamera();
        await rig.Ticks(Second, _ => default);
        Near(camera.ShoulderOffset, camera.CurrentOffset, 0.01f, "offset on the right shoulder");

        camera.SwitchShoulder();
        float maxStep = 0f, previous = camera.CurrentOffset;
        await rig.Ticks(Second, _ => default, _ =>
        {
            maxStep = Mathf.Max(maxStep, Mathf.Abs(camera.CurrentOffset - previous));
            previous = camera.CurrentOffset;
        });
        Near(-camera.ShoulderOffset, camera.CurrentOffset, 0.01f, "offset on the left shoulder after 1 s");
        Below(0.2f, maxStep, "largest jump of the offset in one frame (should be smooth)");
    }
}
