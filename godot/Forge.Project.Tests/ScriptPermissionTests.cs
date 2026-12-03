using OcarinaForge.Import;
using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The mod's declared permissions follow the code: added by themselves, never taken away, never the player's grant.</summary>
public sealed class ScriptPermissionTests : IDisposable
{
    readonly string _project = Path.Combine(Path.GetTempPath(), "forge-perm-" + Guid.NewGuid().ToString("N"));

    public ScriptPermissionTests() => Directory.CreateDirectory(_project);

    public void Dispose()
    {
        try { Directory.Delete(_project, true); } catch (IOException) { }
    }

    string Src(string name) => Path.Combine(ModScripts.Path(_project), name);

    void Write(string name, string text)
    {
        Directory.CreateDirectory(ModScripts.Path(_project));
        File.WriteAllText(Src(name), text);
    }

    const string Reads = "import { state } from \"longshot/game\";\nstate();\n";
    const string Spawns = "import { spawn } from \"longshot/actors\";\nspawn(\"X\");\n";

    [Fact]
    public void AddsWhatACodeClearlyNeedsAndSaysWhichScriptNeededIt()
    {
        Write("main.ts", Reads);
        var added = ModScripts.AddNeeded(_project);
        Assert.Equal([new ModScripts.AddedPermission("state.read", "main.ts")], added);
        Assert.Equal(["state.read"], ModScripts.Permissions(_project));
        Assert.Equal(added, ModScripts.Added(_project));
        // Nothing new: nothing is added or told again.
        Assert.Empty(ModScripts.AddNeeded(_project));
        // Code that is edited to need more: the new permission is added, with the file that needs it.
        Write("other.ts", Spawns);
        var more = ModScripts.AddNeeded(_project);
        Assert.Contains(more, item => item.Permission == "actors.spawn" && item.File == "other.ts");
        Assert.Contains("actors.read", ModScripts.Permissions(_project));
    }

    [Fact]
    public void ACodeThatNeedsNothingAddsNothing()
    {
        Write("main.ts", "const x = 1;\n");
        Assert.Empty(ModScripts.AddNeeded(_project));
        Assert.Empty(ModScripts.Permissions(_project));
    }

    [Fact]
    public void NeverRemovesAPermissionTheOwnerTickedAndMarksItUnused()
    {
        Write("main.ts", Reads);
        ModScripts.SetPermissions(_project, ["state.read", "items.grant"]);
        ModScripts.AddNeeded(_project);
        Assert.Contains("items.grant", ModScripts.Permissions(_project));
        Assert.Equal(["items.grant"], ModScripts.Unused(_project));
        // The code stops needing state.read: still ticked, now also unused.
        Write("main.ts", "const x = 1;\n");
        ModScripts.AddNeeded(_project);
        Assert.Equal(["items.grant", "state.read"], ModScripts.Permissions(_project));
        Assert.Equal(["items.grant", "state.read"], ModScripts.Unused(_project));
    }

    [Fact]
    public void UndoUnticksWhatWasAddedAndItIsNotAddedAgainUntilAsked()
    {
        Write("main.ts", Reads);
        ModScripts.SetPermissions(_project, ["items.read"]);
        ModScripts.AddNeeded(_project);
        ModScripts.UndoAdded(_project);
        Assert.Equal(["items.read"], ModScripts.Permissions(_project));
        Assert.Empty(ModScripts.Added(_project));
        // Edited and checked again: it stays off.
        Write("main.ts", Reads + "// more\n");
        Assert.Empty(ModScripts.AddNeeded(_project));
        Assert.DoesNotContain("state.read", ModScripts.Permissions(_project));
        // The player asks: now it is added.
        ModScripts.ForgetDeclined(_project);
        Assert.Single(ModScripts.AddNeeded(_project));
        Assert.Contains("state.read", ModScripts.Permissions(_project));
    }

    [Fact]
    public void AnUntickedNeededBoxIsNotTickedAgainByItselfAndTickingItClearsThat()
    {
        Write("main.ts", Reads);
        ModScripts.AddNeeded(_project);
        ModScripts.SetTicked(_project, []);
        Assert.Contains("state.read", ModScripts.Declined(_project));
        Assert.Empty(ModScripts.AddNeeded(_project));
        ModScripts.SetTicked(_project, ["state.read"]);
        Assert.Empty(ModScripts.Declined(_project));
    }

    [Fact]
    public void ANewScriptFromTheCharacterTabsButtonOrATemplateTicksAndTellsIt()
    {
        FlagHooks.Add(_project, "Shop_SelectItemIndex");
        Assert.Contains("state.read", ModScripts.Permissions(_project));
        Assert.Contains(ModScripts.Added(_project), item => item.Permission == "state.read" && item.File == "hook-Shop_SelectItemIndex.ts");
        ModScripts.ClearAdded(_project);
        Assert.Empty(ModScripts.Added(_project));
        Assert.Contains("state.read", ModScripts.Permissions(_project));
    }

    [Fact]
    public void NeverWritesAGrantOfThePlayer()
    {
        Write("main.ts", Reads + Spawns);
        ModScripts.AddNeeded(_project);
        // Everything this makes is in the project's mod folder: no profile or trust file, and no "granted" anywhere.
        foreach (string file in Directory.EnumerateFiles(_project, "*", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain("profile.json", Path.GetFileName(file));
            Assert.DoesNotContain("trust.json", Path.GetFileName(file));
            Assert.DoesNotContain("\"granted\"", File.ReadAllText(file));
        }
    }

    [Fact]
    public void TheManifestOfAnExportCarriesWhatWasAdded()
    {
        Write("main.ts", Reads + Spawns);
        ModScripts.AddNeeded(_project);
        string dump = SyntheticDump.Write(Path.Combine(_project, "..", "dump-" + Guid.NewGuid().ToString("N")));
        var result = ModOverlay.Collect(DumpFolder.Open(dump), _project, LongshotManifest.Toml, "local/test");
        Assert.Equal(["actors.read", "actors.spawn", "state.read"], result.Manifest.Permissions!.Order(StringComparer.Ordinal));
    }

    /// <summary>The real check, where this PC has the builder: the manifest made from the added permissions passes.</summary>
    [Fact]
    public void LongshotsCheckPassesOnTheManifestMadeFromAddedPermissions()
    {
        string? program = new[]
        {
            Environment.GetEnvironmentVariable("LONGSHOT_BUILDER"),
            @"C:\Users\gline\src\longshot-mod-api-next\target\x86_64-pc-windows-gnullvm\release\longshot-builder.exe",
        }.FirstOrDefault(path => !string.IsNullOrEmpty(path) && File.Exists(path));
        if (program is null) return;
        FlagHooks.Add(_project, "Shop_SelectItemIndex");
        Write("more.ts", Spawns);
        File.WriteAllText(Src("main.ts"), File.ReadAllText(Src("main.ts")) + "import \"./more.ts\";\n");
        ModScripts.AddNeeded(_project);
        var result = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(result.Ran && result.Ok, string.Join("; ", result.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        // Without the automatic permissions the same mod fails, so the pass above is not a no-op.
        ModScripts.SetPermissions(_project, []);
        Assert.False(ScriptCheck.Run(program, _project, "local/test").Ok);
    }
}
