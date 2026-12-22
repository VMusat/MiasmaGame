using System.Text;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.Tests.WorldTests;

namespace MiasmaGame.Tests.CharactersTests;

/// <summary>On ordinary ground nothing of this may show: no stop, no skid, no stumble, no lost balance.</summary>
[TestSuite]
public class FalseStopTests
{
    /// <summary>Straight lines all over the forest, along both axes, sliding round the trunks.</summary>
    [TestCase(false), TestCase(true), RequireGodotRuntime]
    public async Task AllOverTheForest_NoEdgeThatIsNotThere(bool sprint)
    {
        using var rig = await WorldRig.Create(new Vector3(20f, WorldRig.Data.Terrain.SampleHeight(20f, 100f) + 0.02f, 100f));
        rig.Character.RunStamina = 0f;
        var where = new StringBuilder();
        int found = 0, wrong = 0;
        for (int line = 0; line < 12; line++)
        {
            float at = 50f + line * 6f;
            Vector3 way = line % 2 == 0 ? Vector3.Right : Vector3.Back;
            Vector3 start = line % 2 == 0 ? new Vector3(8f, 0f, at) : new Vector3(at, 0f, 48f);
            rig.Character.Teleport(start with { Y = WorldRig.Data.Terrain.SampleHeight(start.X, start.Z) + 0.05f });
            await rig.Ticks(360, i => new CharacterCommand { Move = (way + 0.4f * Mathf.Sin(i * 0.05f) * way.Cross(Vector3.Up)).Normalized(), Sprint = sprint }, _ =>
            {
                Footing footing = rig.Character.Footing;
                if (!footing.AtEdge && !footing.Skidding && !footing.Narrow) return;
                found++;
                // Is there a real drop near? Highest and lowest ground within 1.5 m.
                Vector3 feet = rig.Feet;
                float low = float.MaxValue;
                for (int k = 0; k < 16; k++)
                {
                    Vector3 p = feet + new Vector3(Mathf.Cos(k * Mathf.Tau / 16f), 0f, Mathf.Sin(k * Mathf.Tau / 16f)) * (k % 2 == 0 ? 1.8f : 0.7f);
                    low = Mathf.Min(low, WorldRig.Data.Terrain.SampleHeight(p.X, p.Z));
                }
                if (feet.Y - low > 1.15f) return;
                wrong++;
                if (wrong % 10 == 1 && where.Length < 600) where.Append($"{feet} edge {footing.AtEdge} skid {footing.Skidding} narrow {footing.Narrow} low {feet.Y - low:0.00}; ");
            });
        }
        GD.Print($"Edges: {found} ticks near a real or false edge, {wrong} false. {where}");
        Check.True(wrong == 0, $"{wrong} ticks held back with no drop: {where}");
        Check.Equal(0, rig.Character.FallCount, "falls");
        int[] counts = rig.Character.Weight.Counts;
        int stumbles = counts[(int)WeightAction.Stumble], slips = counts[(int)WeightAction.Slip];
        GD.Print($"Weight: {stumbles} stumbles, {slips} slips, {counts[(int)WeightAction.Heavy]} heavy landings in 72 s {(sprint ? "running" : "walking")}");
        // Running blindly through the forest trips now and then; walking, never.
        Check.True(sprint ? stumbles + slips <= 6 : stumbles + slips == 0, $"{stumbles} stumbles and {slips} slips");
    }
}
