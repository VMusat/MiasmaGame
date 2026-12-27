using System;
using System.IO;
using System.Linq;
using Godot;
using MiasmaGame.Levels;
using MiasmaGame.Regions;
using MiasmaGame.Simulation;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Between the levels' scenes and their data (scripts/levels.ps1): LEVELS_DO=export writes levels/*.json from
/// scenes/levels/*.tscn (and levels/regions/*.json from scenes/regions/*.tscn); import makes the scene from the file (keeping its words, light and marks). LEVELS_ONLY: names, with commas.
/// </summary>
public partial class LevelFiles : Node
{
    public static string DataFolder => RegionScene.DataFolder;

    public override void _Ready()
    {
        string[] only = OS.GetEnvironment("LEVELS_ONLY").Split(',', StringSplitOptions.RemoveEmptyEntries);
        bool import = OS.GetEnvironment("LEVELS_DO") == "import";
        string scenes = ProjectSettings.GlobalizePath("res://scenes/levels");
        int code = 0;
        try
        {
            foreach (string file in Directory.GetFiles(import ? DataFolder : scenes, import ? "*.json" : "*.tscn"))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (only.Length > 0 && !only.Contains(id)) continue;
                if (import) Import(id, file);
                else File.WriteAllText(Path.Combine(DataFolder, id + ".json"), Read(id).ToJson().Replace("\r", "") + "\n");
                GD.Print($"LEVEL {id} {(import ? "imported" : "exported")}");
            }
            // The regions after the levels: they are made of them.
            string regions = Path.Combine(DataFolder, "regions");
            foreach (string file in Directory.GetFiles(import ? regions : ProjectSettings.GlobalizePath("res://scenes/regions"), import ? "*.json" : "*.tscn"))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (only.Length > 0 && !only.Contains(id)) continue;
                if (import) Save(RegionScene.FromData(RegionData.FromJson(File.ReadAllText(file))), $"res://scenes/regions/{id}.tscn");
                else File.WriteAllText(Path.Combine(regions, id + ".json"), ReadRegion(id).ToJson().Replace("\r", "") + "\n");
                GD.Print($"LEVEL region {id} {(import ? "imported" : "exported")}");
            }
        }
        catch (Exception wrong)
        {
            GD.PrintErr($"LEVEL ERROR {wrong}");
            code = 1;
        }
        GetTree().Quit(code);
    }

    public static LevelData Read(string id)
    {
        var scene = GD.Load<PackedScene>($"res://scenes/levels/{id}.tscn").Instantiate<LevelScene>();
        LevelData level = scene.ToData();
        scene.Free();
        return level;
    }

    public static RegionData ReadRegion(string id)
    {
        var scene = GD.Load<PackedScene>($"res://scenes/regions/{id}.tscn").Instantiate<RegionScene>();
        RegionData region = scene.ToData();
        scene.Free();
        return region;
    }

    private static void Import(string id, string file)
    {
        LevelScene scene = LevelScene.FromData(LevelData.FromJson(File.ReadAllText(file)));
        string path = $"res://scenes/levels/{id}.tscn";
        if (ResourceLoader.Exists(path))
        {
            var before = GD.Load<PackedScene>(path).Instantiate<LevelScene>();
            scene.LooksLike(before);
            before.Free();
        }
        Save(scene, path);
    }

    private static void Save(Node scene, string path)
    {
        using var packed = new PackedScene();
        Error error = packed.Pack(scene);
        if (error == Error.Ok) error = ResourceSaver.Save(packed, path);
        scene.Free();
        if (error != Error.Ok) throw new IOException($"{path}: {error}");
    }
}
