using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Builder;

public partial class BuilderWindow : Window
{
    readonly HashSet<string> _selected = new(StringComparer.Ordinal);
    readonly ConcurrentQueue<string> _buildMessages = new();
    readonly Queue<string> _visibleMessages = new();
    readonly DispatcherTimer _logTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    IReadOnlyList<MapChoice> _maps = [];
    DumpFolder? _dump;
    string _loadedDump = "";
    /// <summary>The project already in the output folder.</summary>
    ExistingProject? _project;
    BuildPlan? _plan;
    /// <summary>The replacement the person was last asked to confirm.</summary>
    string _replacement = "";
    string? _builtProject;
    string? _builtGodot;
    string? _logPath;
    bool _busy;
    /// <summary>Cancels the running build.</summary>
    CancellationTokenSource? _cancel;
    readonly string _settingsPath;
    readonly BuilderSettings _settings;

    public BuilderWindow() : this(BuilderSettings.DefaultPath) { }

    /// <param name="settingsPath">Where the paths last used are kept.</param>
    public BuilderWindow(string settingsPath)
    {
        InitializeComponent();
        _settingsPath = settingsPath;
        _settings = BuilderSettings.Load(settingsPath);
        // A Godot that was moved or replaced since gives way to the one found now.
        GodotPath.Text = File.Exists(_settings.Godot) ? _settings.Godot
            : Generator.FindGodot(null) ?? _settings.Godot;
        Search.TextChanged += (_, _) => RenderMaps();
        DumpPath.TextChanged += (_, _) =>
        {
            if (Value(DumpPath) == _loadedDump) return;
            _maps = [];
            _selected.Clear();
            _dump = null;
            _loadedDump = "";
            ReadOutput();
        };
        OutputPath.TextChanged += (_, _) => ReadOutput(fillDump: true);
        GodotPath.TextChanged += (_, _) => UpdateSelection();
        ConfirmReplace.IsCheckedChanged += (_, _) => UpdateSelection();
        Closing += (_, args) =>
        {
            if (!_busy)
            {
                Remember();
                return;
            }
            args.Cancel = true;
            Status.Text = "The project is still building. Cancel the build before closing.";
        };
        _logTimer.Tick += (_, _) => ShowBuildMessages();

        DumpPath.Text = _settings.Dump;
        OutputPath.Text = _settings.Output;
        // After the window shows, so a slow drive does not hold it back.
        Opened += (_, _) =>
        {
            if (_loadedDump.Length == 0 && Directory.Exists(Value(DumpPath))) LoadMaps();
        };
    }

    /// <summary>
    /// Saves the paths for next time. A build saves them as they are; otherwise only one that exists replaces the
    /// saved one.
    /// </summary>
    void Remember(bool building = false)
    {
        string dump = Value(DumpPath), output = Value(OutputPath), godot = Value(GodotPath);
        if (building || Directory.Exists(dump)) _settings.Dump = dump;
        if (building || Directory.Exists(output)) _settings.Output = Path.GetFullPath(output);
        if (building || File.Exists(godot)) _settings.Godot = godot;
        _settings.Save(_settingsPath);
    }

    async void BrowseDump(object? sender, RoutedEventArgs args)
    {
        await PickFolder(DumpPath, "Choose the game dump folder");
        if (Value(DumpPath).Length > 0 && Value(DumpPath) != _loadedDump) LoadMaps();
    }

    async void BrowseOutput(object? sender, RoutedEventArgs args) =>
        await PickFolder(OutputPath, "Choose the Godot project folder");

    async Task PickFolder(TextBox field, string title)
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            SuggestedStartLocation = await StartIn(Value(field)),
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path) field.Text = path;
    }

    async void BrowseGodot(object? sender, RoutedEventArgs args)
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the Godot .NET executable",
            SuggestedStartLocation = await StartIn(Path.GetDirectoryName(Value(GodotPath)) ?? ""),
            FileTypeFilter = OperatingSystem.IsWindows()
                ? [new FilePickerFileType("Programs") { Patterns = ["*.exe"] }, FilePickerFileTypes.All]
                : [FilePickerFileTypes.All],
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path) GodotPath.Text = path;
    }

    /// <summary>Opens a picker at the folder already entered, when it exists.</summary>
    async Task<IStorageFolder?> StartIn(string folder) =>
        Directory.Exists(folder) ? await StorageProvider.TryGetFolderFromPathAsync(Path.GetFullPath(folder)) : null;

    void LoadMapsClick(object? sender, RoutedEventArgs args) => LoadMaps();

    void LoadMaps()
    {
        try
        {
            string path = Value(DumpPath);
            if (path.Length == 0) throw new InvalidOperationException("Enter the dump folder.");
            var dump = DumpFolder.Open(path);
            _maps = MapSelection.Discover(dump);
            _dump = dump;
            _loadedDump = path;
            _selected.IntersectWith(_maps.Select(map => map.Banc));
            Status.Text = _maps.Count > 0 ? $"Found {_maps.Count} map versions." : "No map banks were found in this dump.";
            Remember();
        }
        catch (Exception ex)
        {
            _maps = [];
            _selected.Clear();
            _dump = null;
            _loadedDump = "";
            Status.Text = ex.Message;
        }
        ReadOutput();
    }

    /// <summary>Looks for a project in the output folder, and shows the maps it already holds.</summary>
    void ReadOutput(bool fillDump = false)
    {
        _project = null;
        try
        {
            if (Value(OutputPath) is { Length: > 0 } output)
                _project = ProjectUpdate.Detect(Path.GetFullPath(output), _dump);
        }
        catch (Exception) { /* Planning the build reports why the project cannot be read. */ }
        if (fillDump && _project is { ModelsOnly: false } found && Value(DumpPath).Length == 0 && Directory.Exists(found.Dump))
        {
            DumpPath.Text = found.Dump;
            LoadMaps();
            return;
        }
        RenderMaps();
    }

    /// <summary>The maps the output project holds, when the loaded dump is the one it came from.</summary>
    IReadOnlyList<string> Held() =>
        _project is { ModelsOnly: false } project && _dump is not null && ProjectUpdate.SamePath(project.Dump, _dump.Root)
            ? project.Banks : [];

    string[] Banks() => Held().Union(_selected, StringComparer.Ordinal).ToArray();

    void RenderMaps()
    {
        string filter = Value(Search);
        var held = Held().ToHashSet(StringComparer.Ordinal);
        MapRows.Children.Clear();
        var visible = _maps.Where(map => $"{map.Name} {map.Age}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .GroupBy(map => map.Name);
        foreach (var group in visible)
        {
            var versions = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var map in group)
            {
                string age = char.ToUpperInvariant(map.Age[0]) + map.Age[1..];
                bool kept = held.Contains(map.Banc);
                var toggle = new CheckBox
                {
                    Content = age,
                    IsChecked = kept || _selected.Contains(map.Banc),
                    IsEnabled = !kept,
                    Margin = new Thickness(0, 0, 9, 0),
                };
                if (kept) ToolTip.SetTip(versions, "A greyed, checked age is already in this project.");
                Avalonia.Automation.AutomationProperties.SetName(toggle, $"{map.Name} {age}");
                toggle.IsCheckedChanged += (_, _) =>
                {
                    if (toggle.IsChecked == true) _selected.Add(map.Banc);
                    else _selected.Remove(map.Banc);
                    UpdateSelection();
                };
                versions.Children.Add(toggle);
            }
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(5, 0) };
            row.Children.Add(new TextBlock
            {
                Text = group.Key,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
            });
            Grid.SetColumn(versions, 1);
            row.Children.Add(versions);
            MapRows.Children.Add(row);
        }
        EmptyMaps.IsVisible = MapRows.Children.Count == 0;
        EmptyMaps.Text = _loadedDump.Length == 0 ? "Choose a dump and load its maps."
            : _maps.Count == 0 ? "No maps found in this dump." : "No maps match this filter.";
        UpdateSelection();
    }

    void ClearSelection(object? sender, RoutedEventArgs args)
    {
        _selected.Clear();
        RenderMaps();
    }

    void UpdateSelection()
    {
        string[] banks = Banks();
        int held = Held().Count;
        SelectionCount.Text = held > 0 ? $"{held} in project, {banks.Length - held} to add" : $"{banks.Length} selected";

        _plan = null;
        string problem = "";
        string output = Value(OutputPath);
        if (_dump is not null && output.Length > 0)
        {
            try { _plan = ProjectUpdate.Plan(_dump, Path.GetFullPath(output), banks); }
            catch (Exception ex) { problem = ex.Message; }
        }
        BuildButton.Content = _plan?.Kind switch
        {
            BuildKind.AddMaps => "Add maps",
            BuildKind.Rebuild => "Rebuild project",
            _ => "Build project",
        };

        string notice = problem.Length > 0 ? problem : Notice();
        ProjectNotice.Text = notice;
        ProjectNotice.IsVisible = notice.Length > 0;
        bool replaces = _plan is { Replaced.Count: > 0 };
        string replacement = replaces ? $"{output}|{string.Join('|', _plan!.Replaced)}" : "";
        if (replacement != _replacement)
        {
            _replacement = replacement;
            ConfirmReplace.IsChecked = false;
        }
        ConfirmReplace.IsVisible = replaces;
        ConfirmReplace.IsEnabled = !_busy;

        BuildButton.IsEnabled = !_busy && banks.Length > 0 && Value(GodotPath).Length > 0
            && _plan is { Kind: not BuildKind.Blocked } && (!replaces || ConfirmReplace.IsChecked == true);
    }

    /// <summary>What the build will do to the project already in the output folder.</summary>
    string Notice()
    {
        if (_plan is null)
        {
            return _project switch
            {
                null => "",
                { ModelsOnly: true } => "This folder holds a model catalog, which takes no maps.",
                _ => $"This folder holds a project. To add maps to it, load the maps of its dump: {_project.Dump}",
            };
        }
        if (_plan.Kind == BuildKind.Create) return "";
        if (_plan.Kind == BuildKind.Blocked) return _plan.Problem;
        int count = _plan.Existing!.Banks.Count;
        string text = _plan.Kind == BuildKind.AddMaps
            ? $"Adds {Names(_plan.Added)} to this project."
            : $"This folder holds a project with {count} map version{(count == 1 ? "" : "s")}. Select more to add them, or rebuild it.";
        if (_plan.Replaced.Count > 0)
        {
            text += $" {Names(_plan.Replaced)} will be written again "
                + (_plan.Outdated ? "because an older Forge made this project." : "because both ages share actors.")
                + $" Your edits there are replaced; copies are kept in {Backups.Folder}.";
        }
        return text + " Close the project in Godot first.";

        string Names(IReadOnlyList<string> banks) => string.Join(", ", banks.Select(bank =>
            _maps.FirstOrDefault(map => map.Banc == bank) is { } map ? $"{map.Name} ({map.Age})" : ProjectUpdate.Describe(bank)));
    }

    async void BuildClick(object? sender, RoutedEventArgs args)
    {
        UpdateSelection();
        if (!BuildButton.IsEnabled) return;
        string[] banks = Banks();
        var plan = _plan!;
        string dump = _loadedDump, output = Value(OutputPath), godot = Value(GodotPath);
        Remember(building: true);
        _busy = true;
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        CancelButton.IsEnabled = true;
        CancelButton.IsVisible = true;
        Inputs.IsEnabled = false;
        OpenButton.IsVisible = false;
        OpenLogButton.IsVisible = false;
        _logPath = null;
        Progress.IsVisible = true;
        Status.Text = "Starting the build…";
        Log.Text = "";
        _buildMessages.Clear();
        _visibleMessages.Clear();
        _logTimer.Start();
        UpdateSelection();
        try
        {
            string absoluteOutput = Path.GetFullPath(output);
            _logPath = ProjectPaths.Disk(absoluteOutput, ProjectPaths.BuildLog);
            string template = Path.Combine(AppContext.BaseDirectory, "template");
            int exitCode = await Task.Run(() => Generator.BuildSelected(dump, absoluteOutput, banks, godot, template,
                _buildMessages.Enqueue, cancel.Token));
            if (exitCode == 0)
            {
                _builtProject = absoluteOutput;
                _builtGodot = Path.GetFullPath(godot);
                OpenButton.IsVisible = true;
            }
            string done = plan.Kind == BuildKind.AddMaps ? $"Added {plan.Added.Count}" : $"Built {banks.Length}";
            Status.Text = exitCode == 0 ? $"{done} map versions. The project is ready to open."
                : $"Build failed with exit code {exitCode}. See Build output.";
            if (exitCode != 0) BuildOutput.IsExpanded = true;
        }
        catch (OperationCanceledException ex)
        {
            int left = ex is BuildCancelledException cancelled ? cancelled.NotUndone.Count : 0;
            Status.Text = left > 0
                ? $"Build cancelled, but {left} file{(left == 1 ? "" : "s")} could not be undone. See Build output."
                : plan.Kind == BuildKind.Create
                    ? "Build cancelled. The files it made were removed."
                    : "Build cancelled. The project's files are as they were before it.";
            if (left > 0) BuildOutput.IsExpanded = true;
        }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            _buildMessages.Enqueue(ex.Message);
            BuildOutput.IsExpanded = true;
        }
        finally
        {
            _cancel = null;
            CancelButton.IsVisible = false;
            _logTimer.Stop();
            OpenLogButton.IsVisible = File.Exists(_logPath);
            ShowBuildMessages(updateStatus: false);
            _busy = false;
            Progress.IsVisible = false;
            Inputs.IsEnabled = true;
            ReadOutput();
        }
    }

    void CancelClick(object? sender, RoutedEventArgs args)
    {
        if (_cancel is not { IsCancellationRequested: false } cancel) return;
        CancelButton.IsEnabled = false;
        Status.Text = "Cancelling. Removing what the build wrote…";
        cancel.Cancel();
    }

    void ShowBuildMessages(bool updateStatus = true)
    {
        bool changed = false;
        while (_buildMessages.TryDequeue(out string? text))
        {
            changed = true;
            if (updateStatus && _cancel?.IsCancellationRequested != true
                && text.StartsWith("Importing ", StringComparison.Ordinal)) Status.Text = text;
            _visibleMessages.Enqueue(text);
            if (_visibleMessages.Count > 180) _visibleMessages.Dequeue();
        }
        if (!changed) return;
        Log.Text = string.Join(Environment.NewLine, _visibleMessages);
        LogScroll.ScrollToEnd();
    }

    void OpenBuildLog(object? sender, RoutedEventArgs args)
    {
        if (_logPath is not { } path) return;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    void OpenProject(object? sender, RoutedEventArgs args)
    {
        if (_builtProject is not { } project || _builtGodot is not { } godot) return;
        try
        {
            const string consoleSuffix = "_console.exe";
            if (OperatingSystem.IsWindows() && godot.EndsWith(consoleSuffix, StringComparison.OrdinalIgnoreCase))
            {
                string editor = godot[..^consoleSuffix.Length] + ".exe";
                if (File.Exists(editor)) godot = editor;
            }
            var start = new ProcessStartInfo(godot) { UseShellExecute = false, WorkingDirectory = project };
            foreach (string item in new[] { "--editor", "--path", project }) start.ArgumentList.Add(item);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Godot did not start.");
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    static string Value(TextBox field) => field.Text?.Trim() ?? "";
}
