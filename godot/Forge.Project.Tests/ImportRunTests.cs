using System.Diagnostics;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The import that runs beside the editor, with a script in Godot's place. MapAddDockTests has the real one.</summary>
[Trait("Area", "Maps")]
public sealed class ImportRunTests : IDisposable
{
    const string Held = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";
    const string Added = "Banc/Graveyard/Graveyard_Child_Static.bcett.byml";

    readonly TempFolder _root = new("forge-importrun");
    string Project => Path.Combine(_root.Path, "project");

    bool Journalled => Directory.Exists(Path.Combine(Project, ".ocarina", "run"));

    /// <summary>The script waits for this file.</summary>
    string Go => Path.Combine(Project, "go");

    public ImportRunTests() => ManifestStore.SaveRequest(Project, new ProjectRequest { Banc = Held, SelectedBancs = [Held] });

    public void Dispose() => _root.Dispose();

    /// <summary>A program that says these lines and ends with this code.</summary>
    ImportRun Run(string[] says, int code = 0, bool waits = false)
    {
        bool windows = OperatingSystem.IsWindows();
        string script = Path.Combine(_root.Path, windows ? "godot.cmd" : "godot.sh");
        IEnumerable<string> lines = windows
            ? ["@echo off", .. says.Select(line => "echo " + line),
                .. waits ? new[] { ":wait", "if exist go goto done", "ping -n 2 127.0.0.1 >nul", "goto wait", ":done" } : [],
                $"exit /b {code}"]
            : ["#!/bin/sh", .. says.Select(line => $"echo '{line}'"),
                .. waits ? new[] { "while [ ! -e go ]; do sleep 0.1; done" } : [], $"exit {code}"];
        File.WriteAllText(script, string.Join(windows ? "\r\n" : "\n", lines) + "\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return new ImportRun(Project, script, []);
    }

    /// <summary>Puts a map in the request, as Add maps does.</summary>
    BuildPlan Add()
    {
        var request = ManifestStore.LoadRequest(Project);
        request.SelectedBancs.Add(Added);
        ManifestStore.SaveRequest(Project, request);
        return new BuildPlan(BuildKind.AddMaps, null, [Added], []);
    }

    static void Until(ImportRun run, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromMinutes(1), run.Message);
            run.Step();
            Thread.Sleep(5);
        }
    }

    [Theory]
    [InlineData(1, 4, 0, 0.25f)]
    [InlineData(1, 4, 50, 0.375f)]
    [InlineData(4, 4, 0, 1f)]
    [InlineData(0, 0, 0, 0f)]
    public void AStepIsReadFromItsLine(int done, int total, int percent, float progress)
    {
        var step = new ImportStep("Kokiri Forest (child): writing its scenes.", done, total, percent);

        Assert.Equal(step, ImportStep.Read(step.Line));
        Assert.Equal(progress, step.Progress);
    }

    [Theory]
    [InlineData("generate done")]
    [InlineData("import step")]
    [InlineData("import step 1 2")]
    [InlineData("import step one 2 3 words")]
    public void OtherLinesAreNoSteps(string line) => Assert.Null(ImportStep.Read(line));

    [Fact]
    public void TheImportIsToldWhoStartedIt()
    {
        Assert.Contains($"--steps={Environment.ProcessId}", ImportRun.Arguments(Project));
        Assert.Contains("--full", ImportRun.Arguments(Project, full: true));
        // The builder's, which nobody reads the steps of.
        Assert.False(ImportRun.TellsSteps(["--generate", "--full"]));
    }

    [Fact]
    public void AnImportTellsWhereItIsAndKeepsWhatItWrote()
    {
        var run = Run(
        [
            new ImportStep("Graveyard: writing.", 1, 2, 50).Line, "generate texture grass", "generate model stone written",
            "generate map written res://maps/child/Graveyard.tscn", "WARNING: a texture is missing", "generate done", "WARNING: closing",
        ], waits: true);

        run.Start("Adding 1 map.", Add);
        Assert.True(run.Busy);
        Assert.StartsWith("Adding 1 map.", run.Message);
        Until(run, () => run.Progress is not null);

        Assert.Equal(0.75f, run.Progress);
        Assert.StartsWith("Graveyard: writing.\nMap 2 of 2, 0:", run.Message);
        Assert.True(run.CanCancel);
        File.WriteAllText(Go, "");
        Until(run, () => !run.Busy);

        Assert.Equal(ImportEnd.Done, run.End);
        Assert.Equal(["res://maps/child/Graveyard.tscn"], run.Written);
        // Neither a line for each file nor what Godot says as it closes.
        Assert.Equal(["generate map written res://maps/child/Graveyard.tscn", "WARNING: a texture is missing"], run.TakeLines().Take(2));
        Assert.Contains(Added, ManifestStore.LoadRequest(Project).SelectedBancs);
        Assert.False(Journalled);
    }

    [Fact]
    public void CancelEndsTheImportAndKeepsWhatTheAuthorChanged()
    {
        var run = Run([new ImportStep("Graveyard: writing.", 0, 1, 10).Line], waits: true);
        run.Start("Adding 1 map.", Add);
        Until(run, () => run.Progress is not null);
        var request = ManifestStore.LoadRequest(Project);
        request.RemoveActors = true;
        ManifestStore.SaveRequest(Project, request);

        run.Cancel();

        Assert.False(run.CanCancel);
        Assert.Contains("Cancelled", run.Message);
        Until(run, () => !run.Busy);
        Assert.Equal((ImportEnd.Cancelled, 0), (run.End, run.Left.Count));
        request = ManifestStore.LoadRequest(Project);
        Assert.Equal([Held], request.SelectedBancs);
        Assert.True(request.RemoveActors);
        Assert.False(Journalled);
    }

    [Fact]
    public void CancelBeforeTheImportBeginsStartsNoGodot()
    {
        var run = Run(["generate done"]);
        using var change = new ManualResetEventSlim();
        run.Start("Adding 1 map.", () => { change.Wait(); return Add(); });

        run.Cancel();
        change.Set();
        Until(run, () => !run.Busy);

        Assert.Equal(ImportEnd.Cancelled, run.End);
        Assert.Equal([Held], ManifestStore.LoadRequest(Project).SelectedBancs);
    }

    [Theory]
    // An import that says why, one that just stops, and one that ends well without having finished.
    [InlineData(1, "System.InvalidOperationException: The dump is gone.", "The dump is gone.")]
    [InlineData(3, "generate map unchanged res://maps/child/KokiriForest.tscn", "ended early (code 3)")]
    [InlineData(0, "generate map unchanged res://maps/child/KokiriForest.tscn", "ended early (code 0)")]
    public void AFailedImportIsUndone(int code, string line, string problem)
    {
        var run = Run([line], code);
        run.Start("Adding 1 map.", Add);
        Until(run, () => !run.Busy);

        Assert.Equal(ImportEnd.Failed, run.End);
        Assert.Contains(problem, run.Problem);
        Assert.NotNull(run.Plan);
        Assert.Equal([Held], ManifestStore.LoadRequest(Project).SelectedBancs);
    }

    [Fact]
    public void ARefusedChangeStartsNoGodot()
    {
        var run = Run(["generate done"]);
        run.Start("Adding 1 map.", () => throw new InvalidOperationException("The project already holds these maps."));
        Until(run, () => !run.Busy);

        Assert.Equal((ImportEnd.Failed, "The project already holds these maps."), (run.End, run.Problem));
        Assert.Null(run.Plan);
        Assert.False(Journalled);
    }

    [Fact]
    public void AGodotThatDoesNotStartIsSaid()
    {
        var run = new ImportRun(Project, Path.Combine(_root.Path, "no-godot"), []);
        run.Start("Adding 1 map.", Add);
        Until(run, () => !run.Busy);

        Assert.Equal(ImportEnd.Failed, run.End);
        Assert.StartsWith("no-godot could not be started.", run.Problem);
        Assert.Equal([Held], ManifestStore.LoadRequest(Project).SelectedBancs);
    }

    [Fact]
    public void ClosingTheEditorPutsTheProjectBackBeforeItReturns()
    {
        var run = Run([new ImportStep("Graveyard: writing.", 0, 1, 10).Line], waits: true);
        run.Start("Adding 1 map.", Add);
        Until(run, () => run.Progress is not null);

        run.Close();

        Assert.False(run.Busy);
        Assert.Equal(ImportEnd.Cancelled, run.End);
        Assert.Equal([Held], ManifestStore.LoadRequest(Project).SelectedBancs);
        Assert.False(Journalled);
    }

    /// <summary>The author saves on the editor's thread while the run changes the project on another.</summary>
    [Fact]
    public void WhatIsSavedAtTheSameMomentIsNotTheImports()
    {
        string mine = Path.Combine(Project, "mine.txt"), its = Path.Combine(Project, "its.txt");
        var run = Run([], waits: true);
        using var saved = new ManualResetEventSlim();
        run.Start("Adding 1 map.", () =>
        {
            RunJournal.Writing(its);
            File.WriteAllText(its, "");
            saved.Wait();
            return Add();
        });
        Until(run, () => File.Exists(its));
        RunJournal.Writing(mine);
        File.WriteAllText(mine, "kept");
        saved.Set();

        run.Close();

        Assert.True(File.Exists(mine));
        Assert.False(File.Exists(its));
    }

    /// <summary>The editor reads what the project holds while the import writes it.</summary>
    [Fact]
    public async Task SavingWaitsForAReader()
    {
        ManifestStore.Save(Project, new ManifestDocument { Dump = "before" });
        Task saving;
        using (File.Open(ProjectPaths.Disk(Project, ProjectPaths.Manifest), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            saving = Task.Run(() => ManifestStore.Save(Project, new ManifestDocument { Dump = "after" }));
            await Task.Delay(200);
        }
        await saving;
        Assert.Equal("after", ManifestStore.Load(Project)!.Dump);
    }
}
