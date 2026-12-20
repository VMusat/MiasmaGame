using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.WorldView;
using static MiasmaGame.Tests.Mobility.CheckExtra;

namespace MiasmaGame.Tests.WorldTests;

/// <summary>The forest built in Godot matches its data.</summary>
[TestSuite]
public class WorldBuildTests
{
    [TestCase, RequireGodotRuntime]
    public async Task TerrainCollision_MatchesTheHeightData()
    {
        using var rig = await WorldRig.Create(new Vector3(28f, 10f, 96f));
        var space = rig.Root.GetWorld3D().DirectSpaceState;
        var data = WorldRig.Data;
        int checkedPoints = 0;
        var query = new PhysicsRayQueryParameters3D { CollisionMask = PhysicsLayers.World }; // reused: no leaked references
        for (float x = 3.5f; x < 125f; x += 11f)
        {
            for (float z = 3.5f; z < 125f; z += 11f)
            {
                query.From = new Vector3(x, 40f, z);
                query.To = new Vector3(x, -10f, z);
                var hit = space.IntersectRay(query);
                if (hit.Count == 0) continue;
                // Skip points where the ray hit an obstacle (rocks, logs) instead of the ground.
                if (((Node)hit["collider"]).Name != "Terrain") continue;
                float expected = data.Terrain.SampleHeight(x, z);
                Near(expected, ((Vector3)hit["position"]).Y, 0.05f, $"terrain height at ({x}, {z})");
                checkedPoints++;
            }
        }
        Check.True(checkedPoints > 100, $"only {checkedPoints} terrain points checked");
    }

    [TestCase, RequireGodotRuntime]
    public async Task EveryTreeHasACollider()
    {
        using var rig = await WorldRig.Create(new Vector3(28f, 10f, 96f));
        var colliders = rig.Builder.GetNode("Trees/TrunkColliders");
        Check.Equal(WorldRig.Data.Trees.Count, colliders.GetChildCount(), "trunk colliders");
    }

    [TestCase, RequireGodotRuntime]
    public async Task Player_StartsInTheClearingStandingOnTheGround()
    {
        var center = WorldRig.Data.Layout.ClearingCenter;
        float ground = WorldRig.Data.Terrain.SampleHeight(center.X, center.Y);
        using var rig = await WorldRig.Create(new Vector3(center.X, ground + 0.05f, center.Y));
        await rig.Ticks(60, _ => default);
        Check.True(rig.Character.IsOnFloor(), "not on the floor");
        Near(ground, rig.Feet.Y, 0.03f, "feet height");
    }
}
