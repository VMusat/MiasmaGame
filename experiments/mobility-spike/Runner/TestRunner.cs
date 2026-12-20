using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;

namespace MobilitySpike.Runner;

/// <summary>
/// Root node of TestRunner.tscn. Discovers [GodotTest] methods by reflection, runs them
/// sequentially inside the live SceneTree (so tests can await frames) and quits the engine
/// with exit code 0 (all passed) or 1 (any failure / error / timeout / no tests found).
/// Optional filter: pass "-- --filter=Substring" after the Godot arguments.
/// </summary>
public partial class TestRunner : Node
{
    public override void _Ready()
    {
        _ = RunAllAsync();
    }

    private async Task RunAllAsync()
    {
        int exitCode = 1;
        try
        {
            // Wait one frame: the root is still "busy setting up children" during _Ready,
            // so tests could not add nodes to it yet.
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            exitCode = await RunAsync();
        }
        catch (Exception e)
        {
            GD.PrintErr($"[TestRunner] Fatal error: {e}");
        }
        GetTree().Quit(exitCode);
    }

    private async Task<int> RunAsync()
    {
        string? filter = OS.GetCmdlineUserArgs()
            .Where(a => a.StartsWith("--filter=")).Select(a => a["--filter=".Length..]).FirstOrDefault();

        var tests = Discover(Assembly.GetExecutingAssembly())
            .Where(t => filter is null || $"{t.DeclaringType!.Name}.{t.Name}".Contains(filter))
            .ToList();

        if (tests.Count == 0)
        {
            GD.PrintErr("[TestRunner] No tests found.");
            return 1;
        }

        int passed = 0, failed = 0;
        var total = Stopwatch.StartNew();

        foreach (var method in tests)
        {
            string name = $"{method.DeclaringType!.Name}.{method.Name}";
            var sw = Stopwatch.StartNew();
            string? error = await RunOneAsync(method);
            sw.Stop();

            if (error is null)
            {
                passed++;
                GD.Print($"[PASS] {name} ({sw.ElapsedMilliseconds} ms)");
            }
            else
            {
                failed++;
                GD.PrintErr($"[FAIL] {name} ({sw.ElapsedMilliseconds} ms): {error}");
            }
        }

        GD.Print($"[TestRunner] {passed} passed, {failed} failed, {tests.Count} total ({total.ElapsedMilliseconds} ms)");
        return failed == 0 ? 0 : 1;
    }

    private static IEnumerable<MethodInfo> Discover(Assembly assembly) =>
        assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<GodotTestAttribute>() is not null)
            .OrderBy(m => m.DeclaringType!.FullName, StringComparer.Ordinal)
            .ThenBy(m => m.Name, StringComparer.Ordinal);

    /// <summary>Runs one test. Returns null on success or a failure description.</summary>
    private async Task<string?> RunOneAsync(MethodInfo method)
    {
        var attr = method.GetCustomAttribute<GodotTestAttribute>()!;
        try
        {
            object? instance = method.IsStatic ? null : Activator.CreateInstance(method.DeclaringType!);
            object?[] args = method.GetParameters().Length == 0 ? [] : [GetTree()];
            var result = method.Invoke(instance, args);

            if (result is Task task)
            {
                // Awaiting runs on Godot's main-thread sync context, so SceneTree access stays safe.
                var timeout = Task.Delay(TimeSpan.FromSeconds(attr.TimeoutSeconds));
                var finished = await Task.WhenAny(task, timeout);
                if (finished == timeout) return $"Timed out after {attr.TimeoutSeconds} s";
                await task; // rethrow failures
            }
            return null;
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            return Describe(e.InnerException);
        }
        catch (Exception e)
        {
            return Describe(e);
        }
    }

    private static string Describe(Exception e) =>
        e is TestFailedException ? e.Message : e.ToString();
}
