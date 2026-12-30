using System.Diagnostics;
using System.Text;
using OcarinaForge.Cli;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// Every start of Godot by a test: a build of a project, a headless run of it, or an editor with a check plugin. Each run takes
/// a <see cref="GodotPlace"/> first, and has its own settings, caches and block library, never those of whoever runs the tests.
/// </summary>
static class GodotRun
{
    /// <summary>What the script made by <see cref="Launcher"/> reads the program from.</summary>
    const string ProgramVariable = "FORGE_TEST_GODOT";

    /// <summary>Where a run keeps what Godot would keep for the user, by variable. The first is for Windows, XDG for Linux.</summary>
    static readonly (string Variable, string Name)[] Own =
    [
        ("APPDATA", "config"), ("XDG_CONFIG_HOME", "config"), ("LOCALAPPDATA", "local"), ("XDG_DATA_HOME", "data"),
        ("XDG_CACHE_HOME", "cache"),
        // (Windows gives the user's own settings folder whatever APPDATA says)
        (BlockLibrary.Variable, "library.json"),
    ];

    /// <summary>What GODOT or GODOT_BIN says, or null when neither is set.</summary>
    public static string? Named => new[] { "GODOT", "GODOT_BIN" }.Select(Environment.GetEnvironmentVariable)
        .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    /// <summary>Forge's command line with this Godot, and its exit code.</summary>
    public static int Forge(params string[] arguments) =>
        WithLauncher(godot => Generator.Run([.. arguments, "--godot", godot]));

    /// <summary>The builder's own call, whose lines can be read and which can be cancelled.</summary>
    public static int Build(string dump, string project, string[] maps, Action<string> report, CancellationToken cancel = default) =>
        WithLauncher(godot => Generator.BuildSelected(dump, project, maps, godot, ProjectScaffold.FindTemplate(null), report, cancel));

    /// <summary>A headless run of a project. The arguments for Forge's own code come after "--".</summary>
    public static Task<(int Code, string Output)> Project(string project, params string[] arguments) =>
        Start(["--headless", "--path", project, .. arguments], 10, null);

    /// <summary>A headless run of a project that must end well, and what it printed.</summary>
    public static async Task<string> Passes(string project, params string[] arguments)
    {
        var (code, output) = await Project(project, arguments);
        Assert.True(code == 0, output);
        return output;
    }

    /// <summary>A headless editor that a plugin of the project closes.</summary>
    /// <param name="frames">Closes the editor after this many frames if the plugin has not; 0 leaves it to the plugin.</param>
    /// <param name="settings">A folder for the editor's settings and block library, for runs that share them or a test that reads them; otherwise they are the run's own.</param>
    public static Task<(int Code, string Output)> Editor(string project, int frames = 20000, int minutes = 5, string? settings = null) =>
        Start(["--headless", "--editor", "--path", project, "--resolution", "1920x1030", "--quit-after", $"{frames}"], minutes, settings);

    /// <summary>Godot's own <c>--export-release</c> of a preset, with a path or without.</summary>
    /// <param name="settings">A folder for the editor's settings, as in <see cref="Editor"/>.</param>
    public static Task<(int Code, string Output)> Export(string project, string settings, params string[] arguments) =>
        Start(["--headless", "--path", project, "--export-release", .. arguments], 5, settings);

    /// <summary>Opens the project in an editor whose check plugin prints, after its word, what went wrong and that it is done.</summary>
    /// <returns>All that the editor printed.</returns>
    public static async Task<string> Checks(string project, string word, int frames = 20000, int minutes = 5, string? settings = null)
    {
        var (code, log) = await Editor(project, frames, minutes, settings);
        string[] said = log.Split('\n').Where(line => line.StartsWith(word + " ", StringComparison.Ordinal))
            .Select(line => line.TrimEnd()).ToArray();

        Assert.True(said.Contains(word + " done"), "The check did not finish.\n" + log);
        Assert.False(said.Any(line => line.StartsWith(word + " FAIL", StringComparison.Ordinal)), string.Join('\n', said) + "\n" + log);
        Assert.DoesNotContain("SCRIPT ERROR", log);
        Assert.DoesNotContain("were leaked at exit", log);
        Assert.True(code == 0, log);
        return log;
    }

    /// <summary>Writes an editor plugin of one script into a project. The project's settings still have to turn it on.</summary>
    public static void AddPlugin(string project, string name, string script)
    {
        string folder = Path.Combine(project, "addons", name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "plugin.cfg"),
            $"[plugin]\nname=\"{name}\"\ndescription=\"\"\nauthor=\"\"\nversion=\"1\"\nscript=\"check.gd\"\n");
        File.WriteAllText(Path.Combine(folder, "check.gd"), script);
    }

    static string Program()
    {
        string? godot = Named;
        Assert.True(godot is not null, "Set GODOT to Godot .NET.");
        Assert.True(File.Exists(godot), $"GODOT names no file: {godot}");
        return Generator.FindGodot(godot)!;
    }

    static async Task<(int Code, string Output)> Start(string[] arguments, int minutes, string? settings)
    {
        var start = new ProcessStartInfo(Program())
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            // Godot writes UTF-8, whatever the code page of the PC.
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var own = settings is null ? new TempFolder("forge-godot") : null;
        foreach (var (variable, path) in Folders(settings ?? own!.Path)) start.Environment[variable] = path;
        // Godot's program for a console waits for all that was started in it, and the compiler's server stays for ten minutes.
        start.Environment["UseSharedCompilation"] = "false";
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";

        // The time limit starts once there is a place, not while other runs have them all.
        using var place = await GodotPlace.TakeAsync().ConfigureAwait(false);
        using var process = Process.Start(start)!;
        var output = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(minutes));
        string late = "";
        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A script that fails before it quits leaves Godot running.
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            late = $"\nGodot did not finish in {minutes} minutes and was stopped: {string.Join(' ', arguments)}";
        }
        return (process.ExitCode, string.Concat(await output.ConfigureAwait(false)) + late);
    }

    /// <summary>
    /// Forge's builder starts Godot itself, in the environment of the whole test run. So it is given a script that sets the run's
    /// own folders for Godot alone: what else a build starts, such as the compiler, keeps the user's package cache.
    /// </summary>
    static int WithLauncher(Func<string, int> build)
    {
        string program = Program();
        using var own = new TempFolder("forge-godot");
        string launcher = Launcher(own.Path);
        Environment.SetEnvironmentVariable(ProgramVariable, program);
        using var place = GodotPlace.Take();
        return build(launcher);
    }

    static string Launcher(string folder)
    {
        var own = Folders(folder);
        // The script names its own folder and the program by variables, so that it holds no letters cmd would misread.
        if (OperatingSystem.IsWindows())
        {
            string script = Path.Combine(folder, "godot.cmd");
            File.WriteAllText(script, "@echo off\r\n"
                + string.Concat(own.Select(item => $"set \"{item.Variable}=%~dp0{Path.GetFileName(item.Path)}\"\r\n"))
                + $"\"%{ProgramVariable}%\" %*\r\n");
            return script;
        }
        else
        {
            string script = Path.Combine(folder, "godot.sh");
            File.WriteAllText(script, "#!/bin/sh\nown=$(dirname \"$0\")\n"
                + string.Concat(own.Select(item => $"export {item.Variable}=\"$own/{Path.GetFileName(item.Path)}\"\n"))
                + $"exec \"${ProgramVariable}\" \"$@\"\n");
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return script;
        }
    }

    static (string Variable, string Path)[] Folders(string root)
    {
        var own = Own.Select(item => (item.Variable, Path: Path.Combine(root, item.Name))).ToArray();
        foreach (var (variable, path) in own)
            if (variable != BlockLibrary.Variable) Directory.CreateDirectory(path);
        return own;
    }
}
