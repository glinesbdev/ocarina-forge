using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Longshot's fake game (<c>longshot-builder mod test</c>), which runs a mod's scripts without the game.</summary>
static class FakeGame
{
    /// <summary>The project's scripts as a mod, tested in Longshot's fake game by <paramref name="script"/>.</summary>
    /// <param name="content">A content module, for a test of what the mod adds.</param>
    /// <param name="more">Puts other files in the mod's folder.</param>
    public static void Run(string program, string project, string script, string? content = null, Action<string>? more = null)
    {
        string mod = Path.Combine(project, "fake-mod");
        Directory.CreateDirectory(Path.Combine(mod, "src"));
        Directory.CreateDirectory(Path.Combine(mod, "test"));
        foreach (string file in Directory.EnumerateFiles(ModScripts.Path(project)))
            File.Copy(file, Path.Combine(mod, "src", Path.GetFileName(file)));
        File.WriteAllBytes(Path.Combine(mod, LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test",
            new ModManifest(Content: content is null ? null : ModOverlay.ContentModule, Entry: ModScripts.Entry, ScriptPermissions: ModScripts.Permissions(project))));
        if (content is not null) File.WriteAllText(Path.Combine(mod, ModOverlay.ContentModule), content);
        more?.Invoke(mod);
        File.WriteAllText(Path.Combine(mod, "test", "worn.test.ts"), script);
        Test(program, mod, Path.Combine(project, "fake-cache"));
    }

    /// <summary>Runs the tests of a mod's folder, or with "check" Longshot's check of it.</summary>
    public static void Test(string program, string mod, string cache, string does = "test")
    {
        var start = new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "mod", does, mod }) start.ArgumentList.Add(argument);
        start.Environment["LONGSHOT_CACHE"] = cache;
        using var process = System.Diagnostics.Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output + errors.Result);
    }
}
