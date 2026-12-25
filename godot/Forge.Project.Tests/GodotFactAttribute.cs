using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A test that starts Godot through <see cref="GodotRun"/>. The GODOT (or GODOT_BIN) variable names Godot .NET; without it
/// the test is reported as skipped, or fails where REQUIRE_GODOT is 1. A path that is not there fails the test.</summary>
sealed class GodotFactAttribute : FactAttribute
{
    public GodotFactAttribute()
    {
        // Where Godot is required the test runs, and fails as it asks for the program.
        if (GodotRun.Named is null && Environment.GetEnvironmentVariable("REQUIRE_GODOT") != "1")
            Skip = "Set GODOT to Godot .NET.";
    }
}
