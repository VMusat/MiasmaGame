using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using FileAccess = Godot.FileAccess;
using MiasmaGame.Simulation;

namespace MiasmaGame.Abilities;

/// <summary>
/// Debug: keeps the strokes drawn by hand, one JSON line each, in user://strokes.jsonl, to adjust the recogniser to a real
/// hand (risk G9). Only on this computer, only in debug builds, and it stops at 1 MB.
/// </summary>
public static class StrokeRecorder
{
    public const string Path = "user://strokes.jsonl";
    private const ulong Largest = 1_000_000;

    public static void Keep(StrokeKind kind, float seconds, IReadOnlyList<System.Numerics.Vector2> points)
    {
        if (!OS.IsDebugBuild() || points.Count == 0) return;
        using FileAccess? file = FileAccess.FileExists(Path) ? FileAccess.Open(Path, FileAccess.ModeFlags.ReadWrite) : FileAccess.Open(Path, FileAccess.ModeFlags.Write);
        if (file is null || file.GetLength() > Largest) return;
        file.SeekEnd();
        var line = new StringBuilder();
        line.Append(CultureInfo.InvariantCulture, $"{{\"kind\":\"{kind}\",\"seconds\":{seconds:0.###},\"points\":[");
        for (int k = 0; k < points.Count; k++) line.Append(CultureInfo.InvariantCulture, $"{(k > 0 ? "," : "")}[{points[k].X:0.####},{points[k].Y:0.####}]");
        file.StoreLine(line.Append("]}").ToString());
    }
}
