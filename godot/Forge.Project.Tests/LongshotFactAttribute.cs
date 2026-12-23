using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A test that runs Longshot's builder (its own check, its fake game). The LONGSHOT_BUILDER variable names the program;
/// without it the test is reported as skipped, and a path that is not there fails the test.</summary>
sealed class LongshotFactAttribute : FactAttribute
{
    const string Variable = "LONGSHOT_BUILDER";

    public LongshotFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable))) Skip = $"Set {Variable} to Longshot's builder.";
    }

    /// <summary>The program.</summary>
    public static string Program()
    {
        string? program = Environment.GetEnvironmentVariable(Variable);
        Assert.True(File.Exists(program), $"{Variable} names no file: {program}");
        return program!;
    }
}
