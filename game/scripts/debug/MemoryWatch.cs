using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;

namespace MiasmaGame.DebugTools;

/// <summary>
/// Listens to .NET's own memory events (risk G19): which types fill the memory (one sample per ~100 KB) and how long the
/// finalizer thread works after each collection. Only for performance runs: listening has a cost.
/// </summary>
public sealed class MemoryWatch : EventListener
{
    private const EventKeywords Collector = (EventKeywords)0x1;
    private readonly ConcurrentDictionary<string, long> _bytes = new();
    private readonly ConcurrentQueue<string> _log = new();
    private DateTime _finalizing, _collecting;

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, Collector);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        string name = e.EventName ?? "";
        if (name.StartsWith("GCAllocationTick"))
        {
            string type = Value(e, "TypeName")?.ToString() ?? "?";
            long amount = Convert.ToInt64(Value(e, "AllocationAmount64") ?? 0L);
            _bytes.AddOrUpdate(type, amount, (_, had) => had + amount);
        }
        else if (name.StartsWith("GCStart"))
        {
            _collecting = e.TimeStamp;
            _log.Enqueue($"collection of generation {Value(e, "Depth")} (type {Value(e, "Type")}, reason {Value(e, "Reason")})");
        }
        else if (name.StartsWith("GCEnd")) _log.Enqueue($"collection ended after {(e.TimeStamp - _collecting).TotalMilliseconds:0.0} ms");
        else if (name.StartsWith("GCHeapStats")) _log.Enqueue($"waiting for the finalizer {Value(e, "FinalizationPromotedCount")}, handles {Value(e, "GCHandleCount")}");
        else if (name.StartsWith("GCFinalizersBegin")) _finalizing = e.TimeStamp;
        else if (name.StartsWith("GCFinalizersEnd")) _log.Enqueue($"finalizer ran {Value(e, "Count")} objects in {(e.TimeStamp - _finalizing).TotalMilliseconds:0.0} ms");
    }

    private static object? Value(EventWrittenEventArgs e, string field)
    {
        int at = e.PayloadNames?.IndexOf(field) ?? -1;
        return at < 0 ? null : e.Payload![at];
    }

    /// <summary>What happened since the last call.</summary>
    public IEnumerable<string> News() { while (_log.TryDequeue(out string? line)) yield return line; }

    public void Forget() { _bytes.Clear(); _log.Clear(); }

    /// <summary>The types that took most memory, in MB.</summary>
    public string Top(int count) =>
        string.Join("; ", _bytes.OrderByDescending(p => p.Value).Take(count).Select(p => $"{p.Key} {p.Value / 1048576.0:0.0}"));
}
