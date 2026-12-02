using System.Diagnostics;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>One thing Longshot's check found in a script or the manifest.</summary>
/// <param name="File">The file in the mod, as <c>src/main.ts</c>; empty when it names none.</param>
/// <param name="Line">1-based, or 0.</param>
/// <param name="Severity"><c>error</c>, <c>warning</c> or <c>hint</c>.</param>
public sealed record ScriptProblem(string File, int Line, int Column, string Severity, string Text);

/// <summary>What the check said.</summary>
/// <param name="Ran">False when the program could not be run or answered nothing readable (the problem says why).</param>
public sealed record ScriptCheckResult(bool Ran, bool Ok, IReadOnlyList<ScriptProblem> Problems);

/// <summary>
/// Longshot's own <c>mod check</c> over the project's scripts: the game's compiler reads each module and links it, and
/// the lint rules compare the permissions the code uses with those the manifest asks for. Forge puts the scripts and the
/// manifest it would export into a throwaway folder for it, so the project needs no export first.
/// </summary>
public static class ScriptCheck
{
    /// <summary>Notes that are about publishing a mod, which a mod for oneself does not need.</summary>
    static readonly string[] Quiet = ["manifest.license", "manifest.local"];

    /// <summary>
    /// Why this program must not be run for a check, or null. A check starts the program, and a program that is the game
    /// (<c>longshot.exe</c> beside its <c>romfs</c> folder, <c>longshot-game.exe</c>, the launcher's <c>Longshot.exe</c>)
    /// would start the game. Only a builder is run.
    /// </summary>
    public static string? Refusal(string program)
    {
        if (program.Length == 0) return "Set the Longshot builder (longshot-builder.exe) to check the scripts.";
        if (!File.Exists(program)) return "That file is not there.";
        string name = Path.GetFileNameWithoutExtension(program);
        string? folder = Path.GetDirectoryName(Path.GetFullPath(program));
        bool game = folder is not null && Directory.Exists(Path.Combine(folder, "romfs"));
        if (!name.Contains("builder", StringComparison.OrdinalIgnoreCase) || game)
            return $"{Path.GetFileName(program)} is not the Longshot builder, and may start the game, so it is not run. "
                + "Use the builder: longshot-builder.exe (LongshotBuilder.exe).";
        return null;
    }

    public static ScriptCheckResult Run(string program, string projectDir, string modId, TimeSpan? limit = null)
    {
        if (Refusal(program) is { } refusal) return Failed(refusal);
        string folder = Path.Combine(Path.GetTempPath(), "forge-scriptcheck-" + Guid.NewGuid().ToString("N"));
        try
        {
            Stage(projectDir, modId, folder);
            return Parse(Invoke(program, folder, limit ?? TimeSpan.FromSeconds(60)));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return Failed(ex.Message);
        }
        finally
        {
            foreach (string leftover in new[] { folder, folder + "-cache" })
            {
                try { if (Directory.Exists(leftover)) Directory.Delete(leftover, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>The mod as an export would hold it, for what the check reads: the manifest and the scripts.</summary>
    static void Stage(string projectDir, string modId, string folder)
    {
        string source = ModScripts.Path(projectDir);
        string own = Path.Combine(ModOverlay.Path(projectDir), LongshotManifest.Toml);
        Directory.CreateDirectory(Path.Combine(folder, ModScripts.Folder));
        if (File.Exists(own)) File.Copy(own, Path.Combine(folder, LongshotManifest.Toml));
        else
        {
            var needs = new ModManifest(Entry: ModScripts.HasEntry(projectDir) ? ModScripts.Entry : null,
                ScriptPermissions: ModScripts.Permissions(projectDir));
            File.WriteAllBytes(Path.Combine(folder, LongshotManifest.Toml),
                LongshotManifest.New(LongshotManifest.Toml, modId, "Forge script check", needs));
        }
        if (!Directory.Exists(source)) return;
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string dest = Path.Combine(folder, ModScripts.Folder, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest);
        }
    }

    static string Invoke(string program, string folder, TimeSpan limit)
    {
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (string argument in new[] { "--output", "json", "mod", "check", folder }) start.ArgumentList.Add(argument);
        // A cache of its own, so that the check leaves nothing in the player's.
        start.Environment["LONGSHOT_CACHE"] = folder + "-cache";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("The program did not start.");
        var output = process.StandardOutput.ReadToEndAsync();
        process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(limit))
        {
            try { process.Kill(true); }
            catch (InvalidOperationException) { }
            throw new InvalidOperationException($"The check did not finish in {limit.TotalSeconds:0} seconds.");
        }
        return output.GetAwaiter().GetResult();
    }

    /// <summary>Reads the program's JSON answer.</summary>
    public static ScriptCheckResult Parse(string json)
    {
        try
        {
            int start = json.IndexOf('{');
            if (start < 0) return Failed("The program answered nothing a check could be read from. It may not be the Longshot builder.");
            using var document = JsonDocument.Parse(json[start..]);
            var root = document.RootElement;
            bool ok = root.TryGetProperty("ok", out var flag) && flag.ValueKind == JsonValueKind.True;
            var problems = new List<ScriptProblem>();
            if (root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object
                && result.TryGetProperty("problems", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (item.TryGetProperty("code", out var code) && Quiet.Contains(code.GetString())) continue;
                    problems.Add(new ScriptProblem(Text(item, "file"), Number(item, "line"), Number(item, "col"),
                        Text(item, "severity"), Text(item, "text")));
                }
            }
            else if (!ok && root.TryGetProperty("error", out var error))
                problems.Add(new ScriptProblem("", 0, 0, "error", Text(error, "text")));
            return new ScriptCheckResult(true, ok, problems);
        }
        catch (JsonException)
        {
            return Failed("The program's answer could not be read.");
        }
    }

    static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    static int Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.TryGetInt32(out int number) ? number : 0;

    static ScriptCheckResult Failed(string why) =>
        new(false, false, [new ScriptProblem("", 0, 0, "error", why)]);
}
