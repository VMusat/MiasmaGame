using System.Diagnostics;
using System.Text;
using MiasmaGame.Simulation;
using MiasmaGame.Workshop;

// LevelWorkshop <out folder> <trips per profile, 0 = only the map> <level files…>
string output = args[0];
int trips = int.Parse(args[1]);
var texts = new string[args.Length - 2];
bool good = true;
Parallel.For(0, texts.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, k =>
{
    string file = args[k + 2], id = Path.GetFileNameWithoutExtension(file);
    var watch = Stopwatch.StartNew();
    var level = LevelData.FromJson(File.ReadAllText(file));
    Recording take = Recording.Of(level);
    Report? report = trips > 0 ? Score.Of(level, take, trips) : null;
    MapFiles.Write(Path.Combine(output, id), id, level, take, report);
    var text = new StringBuilder();
    text.AppendLine($"== {id} · {level.Name}: {level.World.Trees.Count} trees, mass {take.Mass.Min():0}-{take.Mass.Max():0} m3, cycle {take.CycleSeconds:0} s");
    if (report is not null)
    {
        foreach (Stretch s in report.Stretches)
            text.AppendLine($"   {(s.Fair ? "fair" : "SHUT")} {s.From} -> {s.To}: {s.Window.Crossing:0.0} s to cross, open {s.Window.Open:0.0} s from {s.Window.From:0.0}, wait at most {s.Window.LongestWait:0.0} s, {s.Window.Share:P0} of the cycle");
        foreach (WayCost w in report.Ways)
            text.AppendLine($"   {w.Kind,-6} {w.Success,5:P0}  {w.Seconds,4:0} s (waiting {w.Waited,3:0})  dissolved {w.Dissolved,4:P0}  aspect {w.Aspect,3:0} ({w.Cuts:0.0} cuts)  stamina {w.Stamina,4:P0}");
        text.AppendLine($"   difficulty {report.Difficulty:0.0}  playability {report.Playability:0.0}  {(report.Rejected.Count == 0 ? "OK" : "REJECTED: " + string.Join("; ", report.Rejected))}");
        if (report.Rejected.Count > 0) good = false;
    }
    text.Append($"   ({watch.Elapsed.TotalSeconds:0.0} s)");
    texts[k] = text.ToString();
});
foreach (string text in texts) Console.WriteLine(text);
return good ? 0 : 1;
