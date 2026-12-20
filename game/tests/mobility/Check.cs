using System;

namespace MiasmaGame.Tests.Mobility;

public sealed class TestFailedException(string message) : Exception(message);

/// <summary>Minimal assertions. Throw <see cref="TestFailedException"/> on failure.</summary>
public static class Check
{
    public static void True(bool condition, string message = "Expected true")
    {
        if (!condition) throw new TestFailedException(message);
    }

    public static void NotNull(object? value, string message = "Expected non-null")
    {
        if (value is null) throw new TestFailedException(message);
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!Equals(expected, actual))
            throw new TestFailedException(message ?? $"Expected <{expected}> but was <{actual}>");
    }
}

public static class CheckExtra
{
    public static void Near(float expected, float actual, float tolerance, string what)
    {
        if (System.MathF.Abs(expected - actual) > tolerance)
            throw new TestFailedException($"{what}: expected {expected:0.###} +- {tolerance:0.###}, got {actual:0.####}");
    }

    public static void Below(float limit, float actual, string what)
    {
        if (!(actual < limit)) throw new TestFailedException($"{what}: expected < {limit:0.####}, got {actual:0.####}");
    }

    public static void Above(float limit, float actual, string what)
    {
        if (!(actual > limit)) throw new TestFailedException($"{what}: expected > {limit:0.####}, got {actual:0.####}");
    }
}
