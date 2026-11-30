using System.Diagnostics;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Cli;

public static class Program
{
    public static int Main(string[] args) => Generator.Run(args);
}

/// <summary>A build was cancelled and undone.</summary>
public sealed class BuildCancelledException(IReadOnlyList<string> notUndone)
    : OperationCanceledException("The build was cancelled.")
{
    /// <summary>Files that could not be removed or put back. Empty when the project is as it was.</summary>
    public IReadOnlyList<string> NotUndone { get; } = notUndone;
}

public static class Generator
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return args.Length == 0 ? 2 : 0;
        }
        try
        {
            return args[0] switch
            {
                "new" => New(args.Skip(1).ToArray()),
                "list-maps" => ListMaps(args.Skip(1).ToArray()),
                "models" => Models(args.Skip(1).ToArray()),
                "reimport" => Reimport(args.Skip(1).ToArray()),
                "check" => Check(args.Skip(1).ToArray()),
                "skin-check" => SkinCheck(args.Skip(1).ToArray()),
                "prefab" => Prefab(args.Skip(1).ToArray()),
                _ => Unknown(args[0]),
            };
        }
        catch (Exception exc) when (exc is InvalidOperationException or ImportException)
        {
            Console.Error.WriteLine(exc.Message);
            return 1;
        }
    }

    static int New(string[] args)
    {
        var options = Options.Parse(args, allowMaps: true);
        if (options.Positionals.Count != 2)
        {
            Console.Error.WriteLine("usage: ocarina-forge-godot new <dump> <projectDir> [--godot <path>] [--banc <romfs path> | --map <bank> ...]");
            return 2;
        }
        string dump = Path.GetFullPath(options.Positionals[0]);
        string project = Path.GetFullPath(options.Positionals[1]);
        if (options.Maps.Count > 0)
        {
            if (options.Get("banc") is not null)
                throw new InvalidOperationException("Choose either --banc or one or more --map options.");
            return BuildSelected(dump, project, options.Maps, options.Get("godot"), options.Get("template"), Console.WriteLine);
        }
        if (File.Exists(ProjectPaths.Disk(project, ProjectPaths.Request)) && ManifestStore.LoadRequest(project).ModelsOnly)
            throw new InvalidOperationException("Choose an output folder for the map project, or use reimport for this model catalog.");
        var opened = DumpFolder.Open(dump);
        string banc = options.Get("banc") ?? FieldLoader.DefaultBanc;
        if (!opened.Exists(banc))
        {
            string bare = banc.EndsWith(".zs", StringComparison.Ordinal) ? banc[..^3] : banc + ".zs";
            if (opened.Exists(bare)) banc = bare;
        }
        if (!opened.Exists(banc))
            throw new ImportException($"placement file is not in this dump: {banc}");
        ProjectScaffold.Write(ProjectScaffold.FindTemplate(options.Get("template")), project, dump, banc);
        Console.WriteLine($"scaffolded {project}");
        return Generate(project, options.Get("godot"));
    }

    static int ListMaps(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("usage: ocarina-forge-godot list-maps <dump>");
            return 2;
        }
        foreach (var map in MapSelection.Discover(DumpFolder.Open(args[0])))
            Console.WriteLine($"{map.Banc}    {map.Name} ({map.Age})");
        return 0;
    }

    static int Prefab(string[] args)
    {
        var options = Options.Parse(args);
        return PrefabCommand.Run(options.Positionals, options.Get("placement"), options.Get("save"),
            options.Get("name"), Console.Out, Console.Error);
    }

    static int Models(string[] args)
    {
        var options = Options.Parse(args);
        if (options.Positionals.Count != 2 || options.Get("banc") is not null)
        {
            Console.Error.WriteLine("usage: ocarina-forge-godot models <dump> <projectDir> [--godot <path>] [--prefix <model or actor prefix>]");
            return 2;
        }
        var dump = DumpFolder.Open(options.Positionals[0]);
        string project = Path.GetFullPath(options.Positionals[1]);
        if (File.Exists(Path.Combine(project, "project.godot")))
            throw new InvalidOperationException("Choose a new catalog folder. Use reimport to update an existing catalog.");
        ProjectScaffold.Write(ProjectScaffold.FindTemplate(options.Get("template")), project, dump.Root, "",
            modelsOnly: true, modelPrefix: options.Get("prefix") ?? "");
        Console.WriteLine($"scaffolded model catalog {project}");
        return Generate(project, options.Get("godot"));
    }

    static int Reimport(string[] args)
    {
        var options = Options.Parse(args);
        if (options.Positionals.Count < 1)
        {
            Console.Error.WriteLine("usage: ocarina-forge-godot reimport <projectDir> [--godot <path>]");
            return 2;
        }
        string project = Path.GetFullPath(options.Positionals[0]);
        var request = ManifestStore.LoadRequest(project);
        if (!Directory.Exists(request.Dump))
            throw new ImportException($"dump folder does not exist: {request.Dump}");
        ProjectScaffold.Write(ProjectScaffold.FindTemplate(options.Get("template")), project, request.Dump, request.Banc,
            request.ModelsOnly, request.ModelPrefix, request.SelectedBancs);
        ManifestStore.SaveRequest(project, request);
        Console.WriteLine($"refreshed addon in {project}");
        // Reimport compares everything with the dump again, rather than trusting what is there.
        return Generate(project, options.Get("godot"), full: true);
    }

    static int SkinCheck(string[] args)
    {
        var options = Options.Parse(args);
        if (options.Positionals.Count != 1)
        {
            Console.Error.WriteLine("usage: ocarina-forge-godot skin-check <dump> [--prefix <model or actor prefix>]");
            return 2;
        }
        var dump = DumpFolder.Open(Path.GetFullPath(options.Positionals[0]));
        string prefix = options.Get("prefix") ?? "";
        var notes = new List<string>();
        var sources = ModelCatalog.Discover(dump, prefix, notes).ToList();
        var animations = new AnimationLocator(dump);
        int skinned = 0, flagged = 0, failed = 0;
        var mappings = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            List<ImportedModel> models;
            try { models = BfresReader.Read(source.Read(dump)); }
            catch (Exception exc) when (exc is ImportException or IOException)
            {
                failed++;
                Console.WriteLine($"skip {source.Path}: {exc.Message}");
                continue;
            }
            foreach (var model in models)
            {
                if (!model.Parts.Any(part => part.Weights is { Count: > 0 } || part.SkinCount > 0)) continue;
                string actor = source.Actor ?? model.Name;
                try { animations.Attach(actor, new ResolvedModel { Model = model, Path = source.Path }, notes); }
                catch (Exception exc) when (exc is ImportException or IOException)
                {
                    notes.Add($"{actor}: {exc.Message}");
                }
                skinned++;
                string mapping = model.SkinMapping.Length == 0 ? "unbound" : model.SkinMapping;
                mappings[mapping] = mappings.GetValueOrDefault(mapping) + 1;
                if (model.SkinFindings.Count == 0) continue;
                flagged++;
                Console.WriteLine($"{actor} {model.Name} mapping {mapping}");
                foreach (string finding in model.SkinFindings) Console.WriteLine($"  {finding}");
            }
        }
        var tally = string.Join(", ", mappings.OrderBy(item => item.Key).Select(item => $"{item.Key} {item.Value}"));
        Console.WriteLine($"skin-check sources {sources.Count} skinned {skinned} flagged {flagged} unreadable {failed}");
        if (tally.Length > 0) Console.WriteLine($"skin-check mappings {tally}");
        foreach (string note in notes.Take(12)) Console.WriteLine($"note {note}");
        return 0;
    }

    static int Check(string[] args)
    {
        var options = Options.Parse(args);
        if (options.Positionals.Count < 1)
        {
            Console.Error.WriteLine("usage: ocarina-forge-godot check <projectDir> [--godot <path>]");
            return 2;
        }
        string project = Path.GetFullPath(options.Positionals[0]);
        string? godot = FindGodot(options.Get("godot"));
        if (godot is null)
        {
            Console.Error.WriteLine("Godot 4.7 .NET was not found. Pass --godot or set GODOT.");
            return 2;
        }
        return RunProcess(godot, project, new[] { "--headless", "--path", project, "--", "--check" });
    }

    static int Generate(string project, string? godotArg, Action<string>? report = null, bool full = false,
        CancellationToken cancel = default)
    {
        string? godot = FindGodot(godotArg);
        if (godot is null)
        {
            (report ?? Console.Error.WriteLine)("Godot 4.7 .NET was not found. Pass --godot or set GODOT.");
            return 2;
        }
        report?.Invoke("Building the Godot project");
        // The compiled addon and what the compiler keeps about it.
        RunJournal.WritingFolder(Path.Combine(project, ".godot", "mono", "temp"));
        // Without build servers, stopping this process stops the whole build.
        int built = RunProcess("dotnet", project, ["build", ProjectScaffold.ProjectFile, "-c", "Debug", "--nologo",
            "--disable-build-servers"], report, cancel: cancel);
        if (built != 0) return built;
        (report ?? Console.WriteLine)($"godot {godot}");
        string[] arguments = ["--headless", "--path", project, "--", "--generate"];
        return RunProcess(godot, project, full ? [.. arguments, "--full"] : arguments, report, cancel: cancel);
    }

    static int RunProcess(string file, string workingDirectory, string[] arguments, Action<string>? report = null,
        int timeoutMilliseconds = -1, CancellationToken cancel = default)
    {
        cancel.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(file)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = report is not null,
            RedirectStandardError = report is not null,
            CreateNoWindow = report is not null,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"could not start {file}");
        if (report is not null)
        {
            process.OutputDataReceived += (_, line) => { if (line.Data is { } text) report(text); };
            process.ErrorDataReceived += (_, line) => { if (line.Data is { } text) report(text); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        var clock = Stopwatch.StartNew();
        while (!process.WaitForExit(200))
        {
            bool late = timeoutMilliseconds >= 0 && clock.ElapsedMilliseconds >= timeoutMilliseconds;
            if (!late && !cancel.IsCancellationRequested) continue;
            // Only the process this build started, and what it started.
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            cancel.ThrowIfCancellationRequested();
            throw new InvalidOperationException($"{Path.GetFileName(file)} did not respond in time.");
        }
        process.WaitForExit();
        return process.ExitCode;
    }

    public static string? FindGodot(string? given)
    {
        if (!string.IsNullOrWhiteSpace(given))
            return File.Exists(given) ? ConsoleExecutable(given) : null;
        foreach (string? candidate in new[] { Environment.GetEnvironmentVariable("GODOT"), Environment.GetEnvironmentVariable("GODOT_BIN") })
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate)) return ConsoleExecutable(candidate);
        }
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (path is not null)
        {
            foreach (string dir in path.Split(Path.PathSeparator))
            {
                foreach (string name in OperatingSystem.IsWindows() ? new[] { "godot.exe", "godot4.exe" } : new[] { "godot", "godot4", "Godot" })
                {
                    string full = Path.Combine(dir, name);
                    if (File.Exists(full)) return ConsoleExecutable(full);
                }
            }
        }
        const string linux = "/tmp/godot/Godot_v4.7.2-stable_mono_linux_x86_64/Godot_v4.7.2-stable_mono_linux.x86_64";
        return File.Exists(linux) ? linux : null;
    }

    static string ConsoleExecutable(string path)
    {
        string full = Path.GetFullPath(path);
        if (!OperatingSystem.IsWindows() || !full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return full;
        string console = full[..^4] + "_console.exe";
        return File.Exists(console) ? console : full;
    }

    /// <param name="cancel">
    /// Stops the build and undoes it, then throws <see cref="BuildCancelledException"/>.
    /// </param>
    public static int BuildSelected(string dumpPath, string projectPath, IEnumerable<string> banks,
        string? godot, string? template, Action<string> report, CancellationToken cancel = default)
    {
        var dump = DumpFolder.Open(dumpPath);
        var selected = MapSelection.Resolve(dump, banks);
        string project = Path.GetFullPath(projectPath);
        if (IsInside(dump.Root, project) || IsInside(dump.Romfs, project) || IsInside(project, dump.Root))
            throw new InvalidOperationException("Choose an output folder separate from the game dump.");
        string executable = FindGodot(godot)
            ?? throw new InvalidOperationException("Select the Godot 4.7.2 .NET executable.");
        var versions = new System.Collections.Concurrent.ConcurrentQueue<string>();
        int probe = RunProcess(executable, Path.GetDirectoryName(executable)!, ["--version"], versions.Enqueue, 10000,
            cancel);
        if (probe != 0 || !versions.Any(line => line.StartsWith("4.7.2.", StringComparison.Ordinal)
            && line.Contains(".mono.", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Choose the Godot 4.7.2 .NET executable. The selected file did not report that version.");
        string source = ProjectScaffold.FindTemplate(template);
        var plan = ProjectUpdate.Plan(dump, project, selected);
        if (plan.Kind == BuildKind.Blocked) throw new InvalidOperationException(plan.Problem);

        cancel.ThrowIfCancellationRequested();
        // From here on the project changes. The journal can put it back.
        var journal = RunJournal.Start(project);
        string logPath = ProjectPaths.Disk(project, ProjectPaths.BuildLog);
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        using var logFile = new StreamWriter(logPath) { AutoFlush = true };
        var log = TextWriter.Synchronized(logFile);
        void Record(string line)
        {
            log.WriteLine(line);
            report(line);
        }

        Record($"Build started at {DateTimeOffset.Now:O}");
        Record($"Build log: {logPath}");
        foreach (string banc in selected) Record($"Selected {banc}");
        try
        {
            if (plan.Kind == BuildKind.Create)
            {
                Record("Creating the Godot project");
                ProjectScaffold.Write(source, project, dump.Root, selected[0], selectedBancs: selected);
            }
            else
            {
                Record(plan.Kind == BuildKind.AddMaps
                    ? "Refreshing the addon and adding maps to the existing project"
                    : "Refreshing the addon and resuming the existing project");
                foreach (string banc in plan.Added) Record($"Adding {banc}");
                foreach (string banc in plan.Replaced)
                    Record($"{ProjectUpdate.Describe(banc)} is written again "
                        + (plan.Outdated ? "because an older Forge made it. " : "to share actors with its other age. ")
                        + $"Copies of replaced scenes go to {Backups.Folder}");
                ProjectScaffold.RefreshAddon(source, project);
                if (plan.Kind == BuildKind.AddMaps)
                {
                    var request = ManifestStore.LoadRequest(project);
                    request.SelectedBancs = selected;
                    ManifestStore.SaveRequest(project, request);
                }
            }
            int code = Generate(project, executable, Record, cancel: cancel);
            cancel.ThrowIfCancellationRequested();
            journal.Commit();
            Record($"Build finished with exit code {code}");
            return code;
        }
        // Whatever failed once cancelling was asked for, the build is undone.
        catch (Exception) when (cancel.IsCancellationRequested)
        {
            Record("Build cancelled. Removing what it wrote.");
            logFile.Dispose();
            var failed = journal.Rollback();
            string[] outcome = failed.Count == 0
                ? ["The files the build wrote were removed, and those it replaced were put back."]
                : [.. failed.Select(item => $"Could not undo {item}"),
                    $"Copies of replaced files are under {Backups.Folder}."];
            foreach (string line in outcome) report(line);
            // A project that was there before keeps the log of what happened.
            if (File.Exists(logPath)) File.AppendAllLines(logPath, outcome);
            throw new BuildCancelledException(failed);
        }
        catch (Exception ex)
        {
            // A build that fails keeps what it finished, so the next one can resume.
            journal.Commit();
            Record(ex.ToString());
            throw;
        }
    }

    static bool IsInside(string parent, string child)
    {
        string relative = Path.GetRelativePath(parent, child);
        return !Path.IsPathRooted(relative) && relative != ".."
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    static int Unknown(string command)
    {
        Console.Error.WriteLine($"unknown command {command}");
        PrintHelp();
        return 2;
    }

    static void PrintHelp()
    {
        Console.WriteLine("""
            ocarina-forge-godot new <dump> <projectDir> [--godot <Godot exe>] [--banc <romfs path> | --map <bank> ...] [--template <dir>]
            ocarina-forge-godot list-maps <dump>
            ocarina-forge-godot models <dump> <projectDir> [--godot <Godot exe>] [--prefix <model or actor prefix>] [--template <dir>]
            ocarina-forge-godot reimport <projectDir> [--godot <Godot exe>] [--template <dir>]
            ocarina-forge-godot check <projectDir> [--godot <Godot exe>]
            ocarina-forge-godot skin-check <dump> [--prefix <model or actor prefix>]
            ocarina-forge-godot prefab <dump> <map> [<actor>] [--placement <hash>] [--save <projectDir>] [--name <name>]

            Writes a Godot 4.7 project. Models, materials, textures, and maps
            are native resources. .ocarina/manifest.json records each output, its romfs sources, and a hash.
            A second run leaves outputs whose sources have not changed.
            """);
    }

    sealed class Options
    {
        public List<string> Positionals { get; } = new();
        public List<string> Maps { get; } = new();
        readonly Dictionary<string, string> _flags = new(StringComparer.Ordinal);

        public string? Get(string name) => _flags.TryGetValue(name, out var value) ? value : null;

        public static Options Parse(string[] args, bool allowMaps = false)
        {
            var options = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (allowMaps && arg == "--map")
                {
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                        throw new InvalidOperationException("--map needs a bank path from list-maps.");
                    options.Maps.Add(args[++i]);
                }
                else if (arg is "--godot" or "--banc" or "--template" or "--prefix"
                    or "--placement" or "--save" or "--name")
                {
                    if (i + 1 >= args.Length) throw new InvalidOperationException($"{arg} needs a value");
                    options._flags[arg[2..]] = args[++i];
                }
                else if (arg.StartsWith("--", StringComparison.Ordinal))
                    throw new InvalidOperationException($"unknown option {arg}");
                else options.Positionals.Add(arg);
            }
            return options;
        }
    }
}
