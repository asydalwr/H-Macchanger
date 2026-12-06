namespace LocalMacStudio.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class TestFactAttribute : Attribute;

public sealed class TestAssertionException : Exception
{
    public TestAssertionException(string message) : base(message) { }
}

public static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new TestAssertionException(message ?? "Expected condition to be true, but was false.");
        }
    }

    public static void False(bool condition, string? message = null)
    {
        if (condition)
        {
            throw new TestAssertionException(message ?? "Expected condition to be false, but was true.");
        }
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new TestAssertionException(message ?? $"Expected <{expected}>, but got <{actual}>.");
        }
    }

    public static void NotEqual<T>(T notExpected, T actual, string? message = null)
    {
        if (EqualityComparer<T>.Default.Equals(notExpected, actual))
        {
            throw new TestAssertionException(message ?? $"Expected value not equal to <{notExpected}>.");
        }
    }

    public static void NotNull(object? value, string? message = null)
    {
        if (value is null)
        {
            throw new TestAssertionException(message ?? "Expected non-null value.");
        }
    }

    public static void Null(object? value, string? message = null)
    {
        if (value is not null)
        {
            throw new TestAssertionException(message ?? $"Expected null, but got <{value}>.");
        }
    }

    public static void Contains(string expectedSubstring, string? actual, string? message = null)
    {
        if (actual is null || !actual.Contains(expectedSubstring, StringComparison.Ordinal))
        {
            throw new TestAssertionException(message ?? $"Expected '{actual}' to contain '{expectedSubstring}'.");
        }
    }
}
