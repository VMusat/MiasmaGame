using System.Diagnostics;
using System.Text;
using MiasmaGame.Simulation;
using MiasmaGame.Workshop;

// LevelWorkshop <out folder> <trips per profile, 0 = only the map> <level files…>
Console.OutputEncoding = Encoding.UTF8;
if (args[0] == "region")
{
    // LevelWorkshop region <out folder> <region file>: its map, with the miasma of each pass at the start of its cycle.
    var data = RegionData.FromJson(File.ReadAllText(args[2]));
    string levelsAt = Path.Combine(Path.GetDirectoryName(args[2])!, "..");
    var timer = Stopwatch.StartNew();
    Region region = data.Build(id => LevelData.FromJson(File.ReadAllText(Path.Combine(levelsAt, id + ".json"))));
    double ms = timer.Elapsed.TotalMilliseconds;
    MapFiles.WriteRegion(args[1], region);
    Console.WriteLine($"== {data.Name}: {region.World.Trees.Count} trees, {region.World.Obstacles.Count} obstacles, built in {ms:0} ms");
    return 0;
}
string output = args[0];
int trips = int.Parse(args[1]);
int levels = args.Length - 2;
bool good = true;
// One level at a time: each uses the whole computer for its crossings.
for (int k = 0; k < levels; k++)
{
    string file = args[k + 2], id = Path.GetFileNameWithoutExtension(file);
    var watch = Stopwatch.StartNew();
    var level = LevelData.FromJson(File.ReadAllText(file));
    Recording take = Recording.Of(level);
    Report? report = null;
    try { if (trips > 0) report = Score.Of(level, take, trips); }
    catch (InvalidDataException wrong) { Console.WriteLine("== BROKEN " + wrong.Message); good = false; }
    MapFiles.Write(Path.Combine(output, id), id, level, take, report);
    var text = new StringBuilder();
    text.AppendLine($"== {id} · {level.Name}: {level.World.Trees.Count} trees, mass {take.Mass.Min():0}-{take.Mass.Max():0} m3, cycle {take.CycleSeconds:0} s");
    if (report is not null)
    {
        foreach (Stretch s in report.Stretches)
            text.AppendLine($"   {(s.Fair ? "fair" : "SHUT")} {s.From} -> {s.To}: {s.Window.Crossing:0.0} s to cross, open {s.Window.Open:0.0} s from {s.Window.From:0.0}, wait at most {s.Window.LongestWait:0.0} s, {s.Window.Share:P0} of the cycle");
        foreach (View v in report.Views)
            text.AppendLine($"   lookout {v.Name}: {v.Seconds:0.0} s away, sees {v.Seen:P0} of the danger (from the entrance {v.SeenFromEntrance:P0})");
        foreach (WayCost w in report.Ways)
            text.AppendLine($"   {w.Kind,-6} {w.Success,5:P0}  {w.Seconds,4:0} s (waiting {w.Waited,3:0})  dissolved {w.Dissolved,4:P0}  aspect {w.Aspect,3:0} ({w.Cuts:0.0} cuts)  stamina {w.Stamina,4:P0}{(w.Own ? "" : "  (just walked)")}");
        text.AppendLine($"   without reading {report.Blind:P0}, without the land {report.Bare:P0}, waiting {report.WaitShare:P0}");
        text.AppendLine($"   difficulty {report.Difficulty:0.0}  playability {report.Playability:0.0}  {(report.Rejected.Count == 0 ? "OK" : "REJECTED: " + string.Join("; ", report.Rejected))}");
        if (report.Rejected.Count > 0) good = false;
    }
    text.Append($"   ({watch.Elapsed.TotalSeconds:0.0} s)");
    Console.WriteLine(text);
}
return good ? 0 : 1;
