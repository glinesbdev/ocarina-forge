namespace OcarinaForge.Project;

public static class ProjectScaffold
{
    /// <summary>The C# project file. Godot builds the one named after <c>dotnet/project/assembly_name</c>.</summary>
    public const string ProjectFile = "OcarinaForge.Generated.csproj";

    /// <summary>The name earlier versions wrote, which Godot's Build button does not find.</summary>
    const string FormerProjectFile = "OcarinaForge.csproj";

    public static string FindTemplate(string? given)
    {
        if (!string.IsNullOrWhiteSpace(given))
        {
            string full = Path.GetFullPath(given);
            if (File.Exists(Path.Combine(full, "project.godot"))) return full;
            throw new InvalidOperationException($"template has no project.godot: {full}");
        }
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "godot", "template", "project.godot");
            if (File.Exists(candidate)) return Path.Combine(dir.FullName, "godot", "template");
            dir = dir.Parent;
        }
        throw new InvalidOperationException("godot/template was not found. Pass --template.");
    }

    /// <summary>Copies the editor shell and refreshes the addon. Leaves models, maps, and textures in place.</summary>
    public static void Write(string templateDir, string projectDir, string dump, string banc,
        bool modelsOnly = false, string modelPrefix = "", List<string>? selectedBancs = null)
    {
        RenameProjectFile(projectDir);
        CopyTemplate(templateDir, projectDir);
        RemoveMoved(projectDir);
        CopyLibraries(projectDir);
        ManifestStore.SaveRequest(projectDir, new ProjectRequest { Dump = Path.GetFullPath(dump), Banc = banc,
            ModelsOnly = modelsOnly, ModelPrefix = modelPrefix, SelectedBancs = selectedBancs ?? [] });
    }

    public static void RefreshAddon(string templateDir, string projectDir)
    {
        RenameProjectFile(projectDir);
        // The Character and Cutscenes tabs are plugins of their own (a plugin has one main screen).
        foreach (string name in new[] { "ocarina_forge", "ocarina_forge_characters", "ocarina_forge_cutscenes" })
        {
            string addon = Path.Combine("addons", name);
            if (Directory.Exists(Path.Combine(templateDir, addon)))
                CopyTemplate(Path.Combine(templateDir, addon), Path.Combine(projectDir, addon));
        }
        RemoveMoved(projectDir);
        SwitchOff(projectDir, FormerAddon);
        AddBuildImport(projectDir);
        CopyLibraries(projectDir);
        ModFiles.Show(projectDir);
    }

    /// <summary>
    /// Files that an earlier Forge put in one addon and this one has in another. A copy left behind defines the same class
    /// twice, so the project would not build.
    /// </summary>
    static readonly string[] Moved =
    [
        "addons/ocarina_forge_characters/FlagSuggest.cs",
        "addons/ocarina_forge_characters/BlocksData.cs",
        "addons/ocarina_forge_characters/BlocksPalette.cs",
        "addons/ocarina_forge_characters/BlocksPanel.cs",
        // What an actor holds is a section of the Inspector now.
        "addons/ocarina_forge/DropPicker.cs",
        // The Forge tab does what the Talk dock did.
        "addons/ocarina_forge/ConversationDock.cs",
        // The Scripts tab was an addon of its own, and is part of the Forge tab now.
        .. new[]
        {
            "BlocksData.cs", "BlocksPalette.cs", "BlocksPanel.cs", "BlocksPanel.Actions.cs", "BlocksPanel.Conditions.cs", "BlocksPanel.More.cs",
            "BlocksPanel.Names.cs", "BlocksPanel.Rules.cs", "BlocksPanel.Talks.cs", "BlocksPanel.Tunings.cs", "ScriptsPlugin.cs",
            "ScriptsWorkspace.cs", "plugin.cfg",
        }.Select(file => $"addons/{FormerAddon}/{file}"),
    ];

    /// <summary>The addon that an earlier Forge had for its Scripts tab.</summary>
    const string FormerAddon = "ocarina_forge_scripts";

    static void RemoveMoved(string projectDir)
    {
        foreach (string old in Moved)
            foreach (string file in new[] { old, old + ".uid" })
            {
                string path = Path.Combine(projectDir, file.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path)) continue;
                RunJournal.Writing(path);
                File.Delete(path);
            }
        // (a file of the author's own in it stays, and so does the folder then)
        string former = Path.Combine(projectDir, "addons", FormerAddon);
        if (Directory.Exists(former) && !Directory.EnumerateFileSystemEntries(former).Any()) Directory.Delete(former);
    }

    /// <summary>
    /// Takes an addon that Forge no longer has out of the project's list of plugins, which a refresh otherwise leaves to the
    /// author: Godot says at each start that it cannot find it. The other plugins stay, in their order.
    /// </summary>
    static void SwitchOff(string projectDir, string addon)
    {
        string file = Path.Combine(projectDir, "project.godot"), entry = $"\"res://addons/{addon}/plugin.cfg\"";
        if (!File.Exists(file)) return;
        string text = File.ReadAllText(file);
        int at = text.IndexOf(entry, StringComparison.Ordinal);
        if (at < 0) return;
        // With the comma after it, or as the last one the comma before it.
        int end = at + entry.Length;
        while (end < text.Length && text[end] == ' ') end++;
        if (end < text.Length && text[end] == ',')
            do end++; while (end < text.Length && text[end] == ' ');
        else
        {
            int before = text[..at].TrimEnd().Length - 1;
            if (text[before] == ',') at = before;
        }
        RunJournal.Writing(file);
        File.WriteAllText(file, text[..at] + text[end..]);
    }

    /// <summary>
    /// Gives a project made by an earlier Forge the project file name Godot builds, keeping the file's contents. Two
    /// project files would stop a plain <c>dotnet build</c>, so when both are there, the one that cannot build the
    /// addon, or the old one, goes to the backups folder.
    /// </summary>
    public static void RenameProjectFile(string projectDir)
    {
        string former = Path.Combine(projectDir, FormerProjectFile);
        if (!File.Exists(former)) return;
        string current = Path.Combine(projectDir, ProjectFile);
        if (File.Exists(current))
        {
            // A file Godot made on its own does not reference the Forge libraries.
            bool keepCurrent = File.ReadAllText(current).Contains("OcarinaForge.Import", StringComparison.Ordinal);
            string dropped = keepCurrent ? former : current;
            string backup = Path.Combine(projectDir, Backups.Folder,
                DateTime.Now.ToString("yyyyMMdd-HHmmss"), Path.GetFileName(dropped));
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            RunJournal.Writing(backup);
            File.Copy(dropped, backup, true);
            RunJournal.Writing(dropped);
            File.Delete(dropped);
            if (keepCurrent) return;
        }
        RunJournal.Writing(former);
        RunJournal.Writing(current);
        File.Move(former, current);
    }

    /// <summary>What the project file imports: how the addon and the event scripts are compiled.</summary>
    const string BuildImport = "addons/ocarina_forge/compile/OcarinaForge.targets";

    /// <summary>
    /// Adds that import to the project file of a project made by an earlier Forge, and changes nothing else in it: the
    /// file is the user's, so a refresh does not replace it.
    /// </summary>
    static void AddBuildImport(string projectDir)
    {
        string file = Path.Combine(projectDir, ProjectFile);
        if (!File.Exists(file) || !File.Exists(Path.Combine(projectDir, BuildImport))) return;
        string text = File.ReadAllText(file);
        int end = text.LastIndexOf("</Project>", StringComparison.Ordinal);
        if (end < 0 || text.Replace('\\', '/').Contains(BuildImport, StringComparison.Ordinal)) return;
        string line = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        RunJournal.Writing(file);
        File.WriteAllText(file, text[..end] + $"  <Import Project=\"{BuildImport}\" />" + line + text[end..]);
    }

    static void CopyTemplate(string templateDir, string projectDir)
    {
        Directory.CreateDirectory(projectDir);
        foreach (string source in Directory.EnumerateFiles(templateDir, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(templateDir, source);
            if (Skip(relative)) continue;
            string destName = relative.Replace('\\', '/').Equals("gitignore.txt", StringComparison.Ordinal) ? ".gitignore" : relative;
            string dest = Path.Combine(projectDir, destName);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            CopyIfChanged(source, dest);
        }
    }

    /// <summary>
    /// Copies <paramref name="source"/> over <paramref name="dest"/> when their contents differ, and dates the copy now.
    /// File.Copy keeps the source's date, which is older than the project's last build: MSBuild and Godot would take the
    /// new file for one they already built and keep running the old add-on. A file that is the same is left alone, so a
    /// refresh that changes nothing makes no rebuild. True when it copied.
    /// </summary>
    public static bool CopyIfChanged(string source, string dest)
    {
        if (File.Exists(dest) && SameContents(source, dest)) return false;
        RunJournal.Writing(dest);
        File.Copy(source, dest, true);
        File.SetLastWriteTimeUtc(dest, DateTime.UtcNow);
        return true;
    }

    static bool SameContents(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    public static void CopyLibraries(string projectDir)
    {
        string dest = Path.Combine(projectDir, "addons", "ocarina_forge", "lib");
        Directory.CreateDirectory(dest);
        Copy(typeof(DumpFolder).Assembly.Location, dest);
        Copy(typeof(ProjectPlan).Assembly.Location, dest);
        string? folder = Path.GetDirectoryName(typeof(DumpFolder).Assembly.Location);
        if (folder is not null)
        {
            string zstd = Path.Combine(folder, "ZstdSharp.dll");
            if (File.Exists(zstd)) Copy(zstd, dest);
            Copy(Path.Combine(folder, "AssetRipper.TextureDecoder.dll"), dest);
        }
    }

    static void Copy(string source, string destDir)
    {
        if (string.IsNullOrEmpty(source) || !File.Exists(source))
            throw new InvalidOperationException($"library is missing: {source}");
        CopyIfChanged(source, Path.Combine(destDir, Path.GetFileName(source)));
    }

    static bool Skip(string relative)
    {
        string path = relative.Replace('\\', '/');
        if (path.StartsWith(".godot/", StringComparison.Ordinal) || path.Contains("/.godot/", StringComparison.Ordinal)) return true;
        if (path.StartsWith("bin/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal)) return true;
        if (path.StartsWith("obj/", StringComparison.Ordinal) || path.Contains("/obj/", StringComparison.Ordinal)) return true;
        if (path.EndsWith(".uid", StringComparison.Ordinal)) return true;
        return false;
    }
}
