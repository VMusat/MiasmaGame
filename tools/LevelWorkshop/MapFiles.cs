using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using MiasmaGame.Simulation;
using MiasmaGame.World;

namespace MiasmaGame.Workshop;

/// <summary>Hands a level's fields to draw_levels.py: raw 32-bit floats, one value per metre, and a JSON with the rest.</summary>
public static class MapFiles
{
    public static void Write(string folder, string id, LevelData level, Recording take, object? report = null)
    {
        Directory.CreateDirectory(folder);
        MiasmaGrid grid = take.Start.Grid;
        Save("ground", grid.Ground);
        Save("top", grid.Top);
        Save("forest", grid.Forest);
        Save("determination", grid.Determination);
        using (var stream = File.Create(Path.Combine(folder, "frames.f32")))
        {
            foreach (float[] frame in take.Frames) stream.Write(MemoryMarshal.AsBytes(frame.AsSpan()));
        }
        static float[] V(Vector2 v) => [v.X, v.Y];
        File.WriteAllText(Path.Combine(folder, "map.json"), JsonSerializer.Serialize(new
        {
            id,
            level.Name,
            size = grid.Size,
            frames = take.Frames.Count,
            frameSeconds = Recording.FrameSeconds,
            cycle = take.CycleSeconds,
            entrance = V(level.Entrance),
            exit = V(level.Exit),
            exitRadius = level.ExitRadius,
            errand = level.Errand is { } e ? V(e) : null,
            refuges = level.Refuges.Select(r => new { r.Name, at = V(r.At), r.Radius, r.Lookout }),
            trees = level.World.Trees.Select(t => new[] { t.Base.X, t.Base.Z, t.Radius }),
            rocks = level.Land.Rocks.Concat(level.Land.Walls.SelectMany(LevelLand.Pieces)).Select(r => new { r.Name, at = V(r.At), size = new[] { r.Size.X, r.Size.Y, r.Size.Z }, r.Yaw }),
            steps = level.Land.Steps.Select(s => new { s.Name, from = V(s.Foot), to = V(s.Top), s.Width }),
            logs = level.Land.Logs.Select(l => new { l.Name, from = V(l.From), to = V(l.To), l.Radius }),
            springs = level.Springs.Select(s => new { s.Name, at = V(s.Center), s.Radius, s.Period }),
            sinks = level.Sinks.Select(s => new { s.Name, at = V(s.Center), s.Radius, s.Rises }),
            winds = level.Winds.Select(w => new { w.Name, kind = w.Kind.ToString(), at = V(w.Center), to = w.To is { } t ? V(t) : null, w.Radius, w.Strength, w.Direction, w.Period, w.Phase }),
            report,
        }));

        void Save(string name, float[] values) => File.WriteAllBytes(Path.Combine(folder, name + ".f32"), MemoryMarshal.AsBytes(values.AsSpan()).ToArray());
    }
}
