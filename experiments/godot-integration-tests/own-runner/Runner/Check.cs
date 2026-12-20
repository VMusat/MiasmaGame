using System;

namespace GodotTestRunner;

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
