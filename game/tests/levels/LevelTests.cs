using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Characters;
using MiasmaGame.Companions;
using MiasmaGame.DebugTools;
using MiasmaGame.Levels;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Survival;
using MiasmaGame.Tests.Mobility;
using MiasmaGame.WorldView;

namespace MiasmaGame.Tests.LevelsTests;

/// <summary>The levels of Milestone 5 in the game: scene and data agree, and one can be played from end to end.</summary>
[TestSuite]
public class LevelTests
{
    private static async Task<(ISceneRunner Runner, Forest Forest)> Load(string id)
    {
        Forest.Chosen = id;
        try
        {
            var runner = ISceneRunner.Load("res://scenes/world/Forest.tscn", true);
            await runner.SimulateFrames(3);
            return (runner, (Forest)runner.Scene());
        }
        finally
        {
            Forest.Chosen = null;
        }
    }

    [TestCase, RequireGodotRuntime]
    public void TheRegionScene_SaysTheSameAsItsFile()
    {
        string file = File.ReadAllText(Path.Combine(LevelFiles.DataFolder, "regions", "twisted_wood.json")).Replace("\r", "").Trim();
        Check.True(LevelFiles.ReadRegion("twisted_wood").ToJson().Replace("\r", "").Trim() == file, "the scene and its file differ. Run .\\scripts\\levels.ps1 -Export");
    }

    [TestCase, RequireGodotRuntime]
    public void EveryLevelScene_SaysTheSameAsItsFile()
    {
        foreach (string id in LevelRun.Playable.Where(id => id.Length > 0))
        {
            string file = File.ReadAllText(Path.Combine(LevelFiles.DataFolder, id + ".json")).Replace("\r", "").Trim();
            Check.True(LevelFiles.Read(id).ToJson().Replace("\r", "").Trim() == file, $"{id}: the scene and levels/{id}.json differ. Run .\\scripts\\levels.ps1 -Export");
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task TheLung_IsPlayedFromTheEntrance_ThroughWhoeverWaits_ToTheExit()
    {
        var (runner, forest) = await Load("lung");
        using var _ = runner;
        var run = forest.GetNode<LevelRun>("LevelRun");
        var group = forest.GetNode<CompanionGroup>("Companions");
        MiasmaSimulation sim = forest.Miasma.Simulation!;
        Check.True(run.Playing && !run.ErrandDone, "there is nothing to do in the level");
        Check.Equal(forest.Level.Land.Size, sim.Grid.Size);
        CheckExtra.Above(100f, (float)(sim.Mass() + sim.Drained), "miasma there once it has settled (m³)");
        Vector3 entrance = forest.GetNode<DissolutionMeter>("Dissolution").RespawnPoint;
        CheckExtra.Below(1f, new Vector2(entrance.X - forest.Level.Entrance.X, entrance.Z - forest.Level.Entrance.Y).Length(), "from where one comes back to the entrance (m)");

        Vector3 looks = -forest.CameraRig.Camera.GlobalBasis.Z;
        CheckExtra.Above(0.9f, new Vector2(looks.X, looks.Z).Normalized().X, "how much one comes in looking at the lantern (1 = straight at it)");

        CompanionBrain waits = group.Members[^1];
        Vector3 there = waits.Body!.GlobalPosition;
        group.Give(CompanionOrder.Close);
        await runner.SimulateFrames(60);
        Check.True(waits.Waiting && waits.Body.GlobalPosition.DistanceTo(there) < 0.5f, "whoever waits at the lantern did not wait");

        // Leaving without them is not leaving.
        Go(forest, forest.Level.Exit);
        await runner.SimulateFrames(5);
        Check.True(!run.Finished, "finished without the errand");
        Go(forest, forest.Level.Errand!.Value);
        await runner.SimulateFrames(5);
        Check.True(run.ErrandDone && !waits.Waiting, "reached, but nobody was fetched");
        Go(forest, forest.Level.Exit);
        group.GatherAroundLeader();
        await runner.SimulateFrames(5);
        Check.True(run.Finished, "at the exit with everybody, and not finished");
        Check.Equal(2, run.Brought);
        Check.True(run.ResultText.Contains("with you: 2 of 2"), run.ResultText);
    }

    private static void Go(Forest forest, System.Numerics.Vector2 to) =>
        forest.Player.Teleport(new Vector3(to.X, forest.World.Terrain.SampleHeight(to.X, to.Y) + 0.05f, to.Y));

    [TestCase, RequireGodotRuntime]
    public async Task TheEye_AnnouncesItsWind_AndItsTreesGrewWithIt()
    {
        var (runner, forest) = await Load("eye");
        using var _ = runner;
        var signs = forest.GetNode<WindSigns>("WindSigns");
        MiasmaSimulation sim = forest.Miasma.Simulation!;
        // Two seconds of game are 0.7 of miasma, more where it lives faster.
        CheckExtra.Near(0.7f * forest.Level.Pace, signs.Ahead - (float)sim.Time, 0.01f, "how far ahead the signs go (s of miasma)");
        Go(forest, new(24f, 60f));
        WindNode eye = forest.Level.Winds[0];
        // It comes in at a lull; a while later it blows its hardest.
        float calm = signs.Loudness(0);
        int few = await Leaves();
        float peak = eye.Period * MathF.Ceiling((float)sim.Time / eye.Period + 0.25f) + eye.Period * 0.25f;
        sim.Step((int)((peak - signs.Ahead) / sim.Settings.Dt));
        int many = await Leaves();
        CheckExtra.Above(calm + 0.5f, signs.Loudness(0), "whistle at the peak (calm: a tenth)");
        CheckExtra.Above(few + 15f, many, $"leaves in the air at the peak ({few} in the lull)");

        async Task<int> Leaves()
        {
            int most = 0;
            for (int k = 0; k < 12; k++)
            {
                await runner.SimulateFrames(15);
                most = Math.Max(most, signs.Flying);
            }
            return most;
        }

        int with = 0, all = 0;
        for (int k = 0; k < forest.World.Trees.Count; k++)
        {
            var at = new System.Numerics.Vector2(forest.World.Trees[k].Base.X, forest.World.Trees[k].Base.Z);
            Vector2 lean = LevelDressing.Lean(forest.Level, at);
            if (lean == Vector2.Zero) continue;
            all++;
            System.Numerics.Vector2 upwind = eye.Upwind(at, 0f);
            if (lean.Dot(new Vector2(upwind.X, upwind.Y)) < 0f) with++;
        }
        CheckExtra.Above(10f, all, "crooked trees");
        Check.Equal(all, with);
    }
}
