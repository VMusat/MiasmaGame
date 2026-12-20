using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.CameraRig;
using MiasmaGame.Characters;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.Tests.WorldTests;
using MiasmaGame.WorldView;
using static MiasmaGame.Tests.Mobility.CheckExtra;

namespace MiasmaGame.Tests.CameraTests;

/// <summary>
/// The shoulder camera in the real forest, for every tuning preset (risk G1 / G7). A scripted run follows a real path
/// (clearing → densest forest → hollow → obstacle course → hill) with the camera turning. Every preset must never put
/// the camera inside geometry or under the terrain; each line printed compares presets (visibility, distance, pops).
/// </summary>
[TestSuite]
public class CameraTests
{
    private const int Second = 60;

    private static readonly System.Lazy<Vector2[]> Route = new(() =>
    {
        var layout = WorldRig.Data.Layout;
        var map = new MiasmaGame.World.WalkabilityMap(WorldRig.Data, characterRadius: 0.6f);
        System.Numerics.Vector2[] stops = [layout.ClearingCenter, new(100f, 100f), layout.HollowCenter, new(40f, 38f), NearestWalkable(map, layout.HillCenter)];
        var points = new System.Collections.Generic.List<Vector2>();
        for (int s = 0; s + 1 < stops.Length; s++)
        {
            foreach (var p in map.FindPath(stops[s], stops[s + 1])) points.Add(new Vector2(p.X, p.Y));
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

    [TestCase, RequireGodotRuntime] public async Task Snap_Right() => await RunRoute(CameraTuning.Snap, 1f, 0.7f, -17f);
    [TestCase, RequireGodotRuntime] public async Task Snap_LeftLevel() => await RunRoute(CameraTuning.Snap, -1f, -0.5f, 5f);
    [TestCase, RequireGodotRuntime] public async Task Lag_Right() => await RunRoute(CameraTuning.Lag, 1f, 0.7f, -17f);
    [TestCase, RequireGodotRuntime] public async Task Lag_LeftLevel() => await RunRoute(CameraTuning.Lag, -1f, -0.5f, 5f);
    [TestCase, RequireGodotRuntime] public async Task Behind_Right() => await RunRoute(CameraTuning.Behind, 1f, 0.7f, -17f);
    [TestCase, RequireGodotRuntime] public async Task Behind_LeftLevel() => await RunRoute(CameraTuning.Behind, -1f, -0.5f, 5f);
    [TestCase, RequireGodotRuntime] public async Task Swing_Right() => await RunRoute(CameraTuning.SwingOnly, 1f, 0.7f, -17f);
    [TestCase, RequireGodotRuntime] public async Task Swing_LeftLevel() => await RunRoute(CameraTuning.SwingOnly, -1f, -0.5f, 5f);
    [TestCase, RequireGodotRuntime] public async Task LagSwing_Right() => await RunRoute(CameraTuning.LagSwing, 1f, 0.7f, -17f);
    [TestCase, RequireGodotRuntime] public async Task LagSwing_LeftLevel() => await RunRoute(CameraTuning.LagSwing, -1f, -0.5f, 5f);
    [TestCase, RequireGodotRuntime] public async Task Mix1_Right() => await RunRoute(CameraTuning.Mix1, 1f, 0.7f, -17f);
    [TestCase, RequireGodotRuntime] public async Task Mix1_LeftLevel() => await RunRoute(CameraTuning.Mix1, -1f, -0.5f, 5f);
    [TestCase, RequireGodotRuntime] public async Task Mix_Right() => await RunRoute(CameraTuning.Mix, 1f, 0.7f, -17f);
    [TestCase, RequireGodotRuntime] public async Task Mix_LeftLevel() => await RunRoute(CameraTuning.Mix, -1f, -0.5f, 5f);

    private static async Task RunRoute(CameraTuning tuning, float side, float turnSpeed, float pitchDegrees)
    {
        Vector2[] route = Route.Value;
        Check.True(route.Length > 100, $"route too short ({route.Length} cells)");
        float y = WorldRig.Data.Terrain.SampleHeight(route[0].X, route[0].Y);
        using var rig = await WorldRig.Create(new Vector3(route[0].X, y + 0.05f, route[0].Y));
        var camera = rig.AddCamera();
        camera.Tuning = tuning;
        if (side < 0f) camera.SwitchShoulder();
        camera.Pitch = Mathf.DegToRad(pitchDegrees);
        var space = rig.Root.GetWorld3D().DirectSpaceState;
        var exclude = new Godot.Collections.Array<Rid> { rig.Character.GetRid() };
        var nearPlane = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = 0.1f },
            CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees,
            Exclude = exclude,
        };

        // One reusable query (creating one per frame leaks thousands of references and fails the test run at exit).
        var sightRay = new PhysicsRayQueryParameters3D { CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees, Exclude = exclude };
        int index = 0, frames = 0, visible = 0, run = 0, longestHidden = 0, inside = 0, under = 0, pops = 0, nearHead = 0, jerks = 0;
        var jerkCauses = new System.Collections.Generic.Dictionary<string, int>();
        Vector3? lastStep = null;
        float distanceSum = 0f, minHead = float.MaxValue, swingSum = 0f, distanceTravel = 0f, lastDistance = -1f;
        Vector3? lastOffset = null;
        int seconds = (int)(route.Length / 6f) + 10;
        await rig.Ticks(seconds * Second, _ =>
        {
            Vector3 feet = rig.Feet;
            Vector2 here = new(feet.X, feet.Z);
            while (index < route.Length - 1 && here.DistanceTo(route[index]) < 0.7f) index++;
            if (index >= route.Length - 1 && here.DistanceTo(route[^1]) < 0.7f) return default;
            Vector2 dir = (route[index] - here).Normalized();
            return new CharacterCommand { Move = new Vector3(dir.X, 0f, dir.Y), Sprint = true };
        }, i =>
        {
            camera.Yaw += turnSpeed / Second;
            if (i < 10) return; // camera settling
            frames++;
            Vector3 cam = camera.Camera.GlobalPosition;
            Vector3 head = camera.HeadPosition;

            nearPlane.Transform = new Transform3D(Basis.Identity, cam);
            if (space.IntersectShape(nearPlane, 1).Count > 0) inside++;
            if (cam.Y < WorldRig.Data.Terrain.SampleHeight(cam.X, cam.Z) + 0.05f) under++;

            sightRay.From = cam;
            sightRay.To = head;
            if (space.IntersectRay(sightRay).Count == 0) { visible++; run = 0; }
            else { run++; longestHidden = Mathf.Max(longestHidden, run); }

            float headDistance = cam.DistanceTo(head);
            minHead = Mathf.Min(minHead, headDistance);
            if (headDistance < 0.8f) nearHead++;
            distanceSum += camera.CurrentDistance;
            // How much the distance goes back and forth: total change of the camera-head distance.
            if (lastDistance >= 0f) distanceTravel += Mathf.Abs(headDistance - lastDistance);
            lastDistance = headDistance;
            swingSum += Mathf.Abs(camera.SwingDegrees);

            // A pop: the camera jumps more than 25 cm relative to the character in one frame.
            Vector3 offset = cam - head;
            if (lastOffset is { } last)
            {
                if ((offset - last).Length() > 0.25f) pops++;
                // A jerk: the camera's movement relative to the character changes abruptly from one frame to the next
                // (what Valentin sees as a "tirón"; turning and smooth moves change by well under 10 cm per frame).
                Vector3 step = offset - last;
                if (lastStep is { } previousStep && (step - previousStep).Length() > 0.1f)
                {
                    jerks++;
                    string cause = $"{camera.Placement}/{rig.Character.State}"; jerkCauses[cause] = jerkCauses.GetValueOrDefault(cause) + 1;
                }
                lastStep = step;
            }
            lastOffset = offset;
        });

        float visibleShare = (float)visible / frames;
        float progress = (float)index / (route.Length - 1);
        GD.Print($"    CAMERA {tuning.Name,-6} side={side,2} pitch={pitchDegrees,3}: visible {visibleShare:P1}, longest hidden {longestHidden / 60f:0.00} s, " +
                 $"avg distance {distanceSum / frames:0.00} m, min to head {minHead:0.00} m, frames < 0.8 m from head {nearHead}, " +
                 $"pops {pops}, jerks {jerks} ({string.Join(" ", System.Linq.Enumerable.Select(jerkCauses, k => $"{k.Key} {k.Value}"))}), distance change {distanceTravel / (frames / 60f):0.00} m/s, avg swing {swingSum / frames:0.0} deg, inside {inside}, under {under}, route {progress:P0}");

        // Hard rules for every preset.
        Check.Equal(0, inside, "frames with the camera (near plane) inside a trunk or obstacle");
        Check.Equal(0, under, "frames with the camera under the terrain");
        Above(0.9f, progress, "share of the route walked (did the character get stuck?)");
        // Presets with a minimum distance must keep it (small tolerance for the frame it settles).
        if (tuning.MinHeadDistance > 0f) Above(tuning.MinHeadDistance - 0.25f, minHead, "closest the camera got to the head");
        // Visibility: the snapping camera must see the character almost always; the others accept short occlusions
        // (that is their point), but never a long one.
        if (tuning == CameraTuning.Snap) Above(0.99f, visibleShare, "share of frames where the head is visible");
        else
        {
            // 80 %: Valentin accepts short occlusions for a steadier camera (2026-12-20); the silhouette shows the character.
            Above(0.8f, visibleShare, "share of frames where the head is visible");
            Below(tuning.OcclusionGrace + 1.5f, longestHidden / 60f, "longest time the head stays hidden (s)");
        }
    }

    /// <summary>
    /// Valentin's test (2026-12-20): stand behind a trunk and turn the camera slowly around the character with the
    /// mouse. The camera must follow the mouse exactly (no swing pulling it back), never go inside the trunk, keep its
    /// minimum distance and not jump around.
    /// </summary>
    [TestCase, RequireGodotRuntime] public async Task Mix_OrbitNearTrunk() => await Orbit(CameraTuning.Mix, 1f, true);
    [TestCase, RequireGodotRuntime] public async Task Mix_OrbitWithTrunkOnTheArm() => await Orbit(CameraTuning.Mix, 3f, true);
    [TestCase, RequireGodotRuntime] public async Task Mix_OrbitAmongTrunks() => await Orbit(CameraTuning.Mix, -1f, true);
    [TestCase, RequireGodotRuntime] public async Task Mix_TinyMouseMovesAmongTrunks() => await Orbit(CameraTuning.Mix, -1f, true, tremble: true);
    [TestCase, RequireGodotRuntime] public async Task Mix1_TinyMouseMovesAmongTrunks() => await Orbit(CameraTuning.Mix1, -1f, false, tremble: true);
    [TestCase, RequireGodotRuntime] public async Task Mix1_OrbitNearTrunk() => await Orbit(CameraTuning.Mix1, 1f, false);
    [TestCase, RequireGodotRuntime] public async Task Mix1_OrbitWithTrunkOnTheArm() => await Orbit(CameraTuning.Mix1, 3f, false);
    [TestCase, RequireGodotRuntime] public async Task Mix1_OrbitAmongTrunks() => await Orbit(CameraTuning.Mix1, -1f, false);

    /// <param name="gap">Distance from the trunk's surface to the character: 1 m (the sight line crosses the trunk) or
    /// 3 m (the camera itself must get past it); negative: among trunks (the walkable spot with most trunks within the
    /// camera's reach, like Valentin's third video).</param>
    /// <param name="strict">Assert (the tuned Mix); otherwise only print, to compare.</param>
    /// <param name="tremble">Instead of a steady turn, small irregular mouse moves back and forth that drift slowly
    /// round (Valentin's video, 2026-12-20: standing still, the camera shook beside a trunk).</param>
    private static async Task Orbit(CameraTuning tuning, float gap, bool strict, bool tremble = false)
    {
        // A thick trunk with free, flat ground on its south side.
        var data = WorldRig.Data;
        static float Gap(MiasmaGame.World.TreeTrunk a, MiasmaGame.World.TreeTrunk b) =>
            new Vector2(a.Base.X - b.Base.X, a.Base.Z - b.Base.Z).Length() - a.Radius - b.Radius;
        // The thick trunk (r >= 0.35 m) with the most room around it, away from the edges of the map.
        var trunk = System.Linq.Enumerable.MaxBy(
            System.Linq.Enumerable.Where(data.Trees, t => t.Radius >= 0.35f && t.Base.X is > 20f and < 108f && t.Base.Z is > 20f and < 108f),
            t => System.Linq.Enumerable.Min(System.Linq.Enumerable.Select(
                System.Linq.Enumerable.Where(data.Trees, o => !o.Equals(t)), o => Gap(o, t))));
        var stand = gap >= 0f ? new Vector2(trunk.Base.X, trunk.Base.Z + trunk.Radius + gap) : CrowdedSpot();
        float y = data.Terrain.SampleHeight(stand.X, stand.Y);
        using var rig = await WorldRig.Create(new Vector3(stand.X, y + 0.05f, stand.Y));
        var camera = rig.AddCamera();
        camera.Tuning = tuning;
        camera.Pitch = Mathf.DegToRad(-12f);
        camera.Yaw = Mathf.Pi; // looking north, the trunk just in front of the character
        await rig.Ticks(Second, _ => default);

        var space = rig.Root.GetWorld3D().DirectSpaceState;
        var nearPlane = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = 0.1f },
            CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees,
            Exclude = new Godot.Collections.Array<Rid> { rig.Character.GetRid() },
        };
        int inside = 0, pops = 0, hidden = 0, frames = 0, jerks = 0;
        float maxKink = 0f, maxSlideStep = 0f, lastSlide = 0f;
        Vector3? lastStep = null;
        float maxSwing = 0f, minHead = float.MaxValue;
        Vector3? lastOffset = null;
        float rate = Mathf.Tau / (12f * Second); // a full turn in 12 s
        await rig.Ticks(12 * Second, _ => default, i =>
        {
            float yawDelta = tremble ? rate * 0.5f + 0.006f * Mathf.Sin(i * 0.9f) + 0.004f * Mathf.Sin(i * 2.3f + 1f) : rate;
            camera.Look(yawDelta, tremble ? 0.002f * Mathf.Sin(i * 1.7f) : 0f);
            frames++;
            Vector3 cam = camera.Camera.GlobalPosition;
            nearPlane.Transform = new Transform3D(Basis.Identity, cam);
            if (space.IntersectShape(nearPlane, 1).Count > 0) inside++;
            maxSwing = Mathf.Max(maxSwing, Mathf.Abs(camera.SwingDegrees));
            minHead = Mathf.Min(minHead, camera.HeadDistance);
            if (camera.HeadOccluded) hidden++;
            // How much the distance the camera is held back changes in one frame (printed only: it changes naturally
            // while sliding; the kinks measure shaking).
            if (frames > 5) maxSlideStep = Mathf.Max(maxSlideStep, Mathf.Abs(camera.Slide - lastSlide));
            lastSlide = camera.Slide;
            Vector3 offset = cam - camera.HeadPosition;
            if (lastOffset is { } last)
            {
                if ((offset - last).Length() > 0.25f) pops++;
                Vector3 step = offset - last;
                if (lastStep is { } previousStep)
                {
                    float kink = (step - previousStep).Length();
                    if (frames > 5) maxKink = Mathf.Max(maxKink, kink);
                    if (kink > 0.1f) jerks++;
                }
                lastStep = step;
            }
            lastOffset = offset;
        });
        GD.Print($"    ORBIT {tuning.Name,-4} {(gap >= 0f ? $"gap {gap} m" : "among trunks")}{(tremble ? " tiny moves" : "")}: max swing against the mouse {maxSwing:0.0} deg, " +
                 $"min to head {minHead:0.00} m, pops {pops}, jerks {jerks}, largest kink {maxKink * 100f:0} cm, largest hold step {maxSlideStep * 100f:0} cm, hidden {(float)hidden / frames:P0}, inside {inside}");
        Check.Equal(0, inside, "frames with the camera inside the trunk");
        if (!strict) return;
        Below(0.5f, maxSwing, "largest swing added to the mouse's yaw (deg)");
        Above(tuning.MinHeadDistance - 0.25f, minHead, "closest the camera got to the head");
        Below(1f, pops, "camera jumps during the turn");
        Below(1f, jerks, "abrupt changes (> 10 cm) of the camera's movement between frames during the turn");
    }

    /// <summary>
    /// Valentin's video (2026-12-20): walking past the vertical side of a ramp, the camera (on the shoulder towards the
    /// ramp) ran into the flat face head-on, had nowhere to slide and stayed behind while the character walked away,
    /// hidden, until it jumped seconds later. Walk south past the side of the 20° ramp, starting north of its 2 m high
    /// vertical end, which the trailing camera meets head-on.
    /// The camera must not stay held back far for long, nor be inside geometry.
    /// </summary>
    [TestCase, RequireGodotRuntime] public async Task Mix_WalkPastRampWall() => await WalkPastWall(CameraTuning.Mix, true);
    [TestCase, RequireGodotRuntime] public async Task Mix1_WalkPastRampWall() => await WalkPastWall(CameraTuning.Mix1, false);

    private static async Task WalkPastWall(CameraTuning tuning, bool strict)
    {
        var ramp = WorldRig.Obstacle("ramp_20");
        float maxX = ramp.Center.X + ramp.Size.X * 0.5f;
        float minZ = ramp.Center.Z - ramp.Size.Z * 0.5f, maxZ = ramp.Center.Z + ramp.Size.Z * 0.5f;
        float x = maxX + 0.45f;
        var start = new Vector2(x, minZ - 3f);
        float y = WorldRig.Data.Terrain.SampleHeight(start.X, start.Y);
        using var rig = await WorldRig.Create(new Vector3(start.X, y + 0.05f, start.Y));
        var camera = rig.AddCamera();
        camera.Tuning = tuning;
        camera.Pitch = 0f;
        camera.Yaw = Mathf.Pi; // looking towards +Z (south), the right shoulder (-X) towards the ramp
        await rig.Ticks(Second / 2, _ => default);

        var space = rig.Root.GetWorld3D().DirectSpaceState;
        var nearPlane = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = 0.1f },
            CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees,
            Exclude = new Godot.Collections.Array<Rid> { rig.Character.GetRid() },
        };
        int inside = 0, pops = 0, heldFrames = 0, longestHeld = 0, hiddenRun = 0, longestHidden = 0;
        float maxHeld = 0f;
        Vector3? lastOffset = null;
        await rig.Ticks(4 * Second, _ => rig.Feet.Z < maxZ + 10f ? new CharacterCommand { Move = new Vector3(0f, 0f, 1f) } : default, i =>
        {
            // The player keeps touching the mouse a little, as in the video.
            camera.Look(0.003f * Mathf.Sin(i * 0.9f), 0f);
            Vector3 cam = camera.Camera.GlobalPosition;
            nearPlane.Transform = new Transform3D(Basis.Identity, cam);
            if (space.IntersectShape(nearPlane, 1).Count > 0) inside++;
            maxHeld = Mathf.Max(maxHeld, camera.Slide);
            heldFrames = camera.Slide > 1f ? heldFrames + 1 : 0;
            longestHeld = Mathf.Max(longestHeld, heldFrames);
            hiddenRun = camera.HeadOccluded ? hiddenRun + 1 : 0;
            longestHidden = Mathf.Max(longestHidden, hiddenRun);
            Vector3 offset = cam - camera.HeadPosition;
            if (lastOffset is { } last && (offset - last).Length() > 0.25f) pops++;
            lastOffset = offset;
        });
        GD.Print($"    WALL {tuning.Name,-4}: most held back {maxHeld:0.00} m, longest held > 1 m {longestHeld / 60f:0.00} s, " +
                 $"longest hidden {longestHidden / 60f:0.00} s, pops {pops}, inside {inside}");
        Check.Equal(0, inside, "frames with the camera inside the ramp");
        if (!strict) return;
        Below(0.4f, longestHeld / 60f, "longest time the camera is held back more than 1 m (s)");
        Below(1f, longestHidden / 60f, "longest time the character is hidden (s)");
        Below(3f, pops, "camera jumps");
    }

    /// <summary>A walkable spot with as many trunks as possible within 4.5 m (but none closer than 1.2 m).</summary>
    private static Vector2 CrowdedSpot()
    {
        var data = WorldRig.Data;
        var map = new MiasmaGame.World.WalkabilityMap(data, characterRadius: 0.6f);
        Vector2 best = default;
        int bestCount = -1;
        for (int z = 30; z < 100; z++)
            for (int x = 30; x < 100; x++)
            {
                if (!map.IsWalkable(x, z)) continue;
                var p = new Vector2(x + 0.5f, z + 0.5f);
                int count = 0;
                bool tooClose = false;
                foreach (var t in data.Trees)
                {
                    float d = new Vector2(t.Base.X - p.X, t.Base.Z - p.Y).Length() - t.Radius;
                    if (d < 1.2f) { tooClose = true; break; }
                    if (d < 4.5f) count++;
                }
                if (!tooClose && count > bestCount) { bestCount = count; best = p; }
            }
        return best;
    }

    /// <summary>Wheel zoom (Valentin, 2026-12-20): out at most 30 % beyond the normal distance, in close to the
    /// character. In the open clearing the camera reaches both limits.</summary>
    [TestCase, RequireGodotRuntime]
    public async Task Zoom_ReachesItsLimitsInTheOpen()
    {
        var center = WorldRig.Data.Layout.ClearingCenter;
        float y = WorldRig.Data.Terrain.SampleHeight(center.X, center.Y);
        using var rig = await WorldRig.Create(new Vector3(center.X, y + 0.05f, center.Y));
        var camera = rig.AddCamera();
        camera.Tuning = CameraTuning.Mix;
        camera.Pitch = Mathf.DegToRad(-10f);
        await rig.Ticks(Second / 2, _ => default);

        camera.ZoomBy(-100f);
        await rig.Ticks(Second, _ => default);
        Near(camera.Distance * camera.ZoomOutFactor, camera.ZoomDistance, 0.001f, "zoom distance after zooming all the way out");
        Near(camera.ZoomDistance, camera.CurrentDistance, 0.1f, "arm length zoomed out in the open");

        camera.ZoomBy(100f);
        await rig.Ticks(Second, _ => default);
        Near(camera.ZoomMinDistance, camera.ZoomDistance, 0.001f, "zoom distance after zooming all the way in");
        Near(camera.ZoomMinDistance, camera.CurrentDistance, 0.15f, "arm length zoomed in in the open");
        Above(CameraTuning.Mix.MinHeadDistance - 0.05f, camera.HeadDistance, "distance to the head zoomed in");

        camera.ZoomBy(-3f);
        float expected = Mathf.Min(camera.ZoomMinDistance / Mathf.Pow(1f - camera.ZoomStep, 3f), camera.Distance * camera.ZoomOutFactor);
        await rig.Ticks(Second, _ => default);
        Near(expected, camera.CurrentDistance, 0.15f, "arm length three notches out");
    }

    /// <summary>Zooming in and out over and over while turning among trunks: never inside a trunk, never too close to
    /// the head, wherever there is no room.</summary>
    [TestCase, RequireGodotRuntime]
    public async Task Zoom_AmongTrunks_NeverInsideNorTooClose()
    {
        var stand = CrowdedSpot();
        float y = WorldRig.Data.Terrain.SampleHeight(stand.X, stand.Y);
        using var rig = await WorldRig.Create(new Vector3(stand.X, y + 0.05f, stand.Y));
        var camera = rig.AddCamera();
        camera.Tuning = CameraTuning.Mix;
        camera.Pitch = Mathf.DegToRad(-12f);
        await rig.Ticks(Second / 2, _ => default);
        var space = rig.Root.GetWorld3D().DirectSpaceState;
        var nearPlane = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = 0.1f },
            CollisionMask = PhysicsLayers.World | PhysicsLayers.Trees,
            Exclude = new Godot.Collections.Array<Rid> { rig.Character.GetRid() },
        };
        int inside = 0;
        float minHead = float.MaxValue;
        await rig.Ticks(12 * Second, _ => default, i =>
        {
            camera.Look(Mathf.Tau / (12f * Second), 0f);
            if (i % 20 == 0) camera.ZoomBy((i / 20) % 6 < 3 ? 4f : -4f);
            nearPlane.Transform = new Transform3D(Basis.Identity, camera.Camera.GlobalPosition);
            if (space.IntersectShape(nearPlane, 1).Count > 0) inside++;
            if (i > 10) minHead = Mathf.Min(minHead, camera.HeadDistance);
        });
        GD.Print($"    ZOOM among trunks: min to head {minHead:0.00} m, inside {inside}");
        Check.Equal(0, inside, "frames with the camera inside a trunk while zooming");
        Above(CameraTuning.Mix.MinHeadDistance - 0.25f, minHead, "closest the camera got to the head while zooming");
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

    [TestCase, RequireGodotRuntime]
    public async Task CycleTuning_GoesThroughAllCandidates()
    {
        var center = WorldRig.Data.Layout.ClearingCenter;
        float y = WorldRig.Data.Terrain.SampleHeight(center.X, center.Y);
        using var rig = await WorldRig.Create(new Vector3(center.X, y + 0.05f, center.Y));
        var camera = rig.AddCamera();
        await rig.Ticks(2, _ => default);
        var seen = new System.Collections.Generic.HashSet<string>();
        for (int i = 0; i < CameraTuning.Candidates.Length; i++)
        {
            seen.Add(camera.Tuning.Name);
            camera.CycleTuning();
        }
        Check.Equal(CameraTuning.Candidates.Length, seen.Count, "distinct candidates reached by cycling");
        Check.Equal(CameraTuning.Candidates[0].Name, camera.Tuning.Name, "cycling wraps around");
    }
}
