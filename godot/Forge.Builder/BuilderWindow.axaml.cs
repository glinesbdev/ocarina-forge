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
    string _loadedDump = "";
    string? _builtProject;
    string? _builtGodot;
    string? _logPath;
    bool _busy;

    public BuilderWindow()
    {
        InitializeComponent();
        GodotPath.Text = Generator.FindGodot(null);
        Search.TextChanged += (_, _) => RenderMaps();
        DumpPath.TextChanged += (_, _) =>
        {
            if (Value(DumpPath) == _loadedDump) return;
            _maps = [];
            _selected.Clear();
            _loadedDump = "";
            RenderMaps();
        };
        OutputPath.TextChanged += (_, _) => UpdateSelection();
        GodotPath.TextChanged += (_, _) => UpdateSelection();
        Closing += (_, args) =>
        {
            if (!_busy) return;
            args.Cancel = true;
            Status.Text = "The project is still building.";
        };
        _logTimer.Tick += (_, _) => ShowBuildMessages();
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
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path) field.Text = path;
    }

    async void BrowseGodot(object? sender, RoutedEventArgs args)
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the Godot .NET executable",
            FileTypeFilter = OperatingSystem.IsWindows()
                ? [new FilePickerFileType("Programs") { Patterns = ["*.exe"] }, FilePickerFileTypes.All]
                : [FilePickerFileTypes.All],
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path) GodotPath.Text = path;
    }

    void LoadMapsClick(object? sender, RoutedEventArgs args) => LoadMaps();

    void LoadMaps()
    {
        try
        {
            string path = Value(DumpPath);
            if (path.Length == 0) throw new InvalidOperationException("Enter the dump folder.");
            _maps = MapSelection.Discover(DumpFolder.Open(path));
            _loadedDump = path;
            _selected.IntersectWith(_maps.Select(map => map.Banc));
            Status.Text = _maps.Count > 0 ? $"Found {_maps.Count} map versions." : "No map banks were found in this dump.";
        }
        catch (Exception ex)
        {
            _maps = [];
            _selected.Clear();
            _loadedDump = "";
            Status.Text = ex.Message;
        }
        RenderMaps();
    }

    void RenderMaps()
    {
        string filter = Value(Search);
        MapRows.Children.Clear();
        var visible = _maps.Where(map => $"{map.Name} {map.Age}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .GroupBy(map => map.Name);
        foreach (var group in visible)
        {
            var versions = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var map in group)
            {
                string age = char.ToUpperInvariant(map.Age[0]) + map.Age[1..];
                var toggle = new CheckBox { Content = age, IsChecked = _selected.Contains(map.Banc), Margin = new Thickness(0, 0, 9, 0) };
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
        SelectionCount.Text = $"{_selected.Count} selected";
        BuildButton.IsEnabled = !_busy && _selected.Count > 0 && Value(OutputPath).Length > 0 && Value(GodotPath).Length > 0;
    }

    async void BuildClick(object? sender, RoutedEventArgs args)
    {
        if (_busy || _selected.Count == 0) return;
        string[] banks = _selected.ToArray();
        string dump = _loadedDump, output = Value(OutputPath), godot = Value(GodotPath);
        _busy = true;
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
            int exitCode = await Task.Run(() => Generator.BuildSelected(dump, absoluteOutput, banks, godot, template, _buildMessages.Enqueue));
            if (exitCode == 0)
            {
                _builtProject = absoluteOutput;
                _builtGodot = Path.GetFullPath(godot);
                OpenButton.IsVisible = true;
            }
            Status.Text = exitCode == 0 ? $"Built {banks.Length} map versions. The project is ready to open."
                : $"Build failed with exit code {exitCode}. See Build output.";
            if (exitCode != 0) BuildOutput.IsExpanded = true;
        }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            _buildMessages.Enqueue(ex.Message);
            BuildOutput.IsExpanded = true;
        }
        finally
        {
            _logTimer.Stop();
            OpenLogButton.IsVisible = File.Exists(_logPath);
            ShowBuildMessages(updateStatus: false);
            _busy = false;
            Progress.IsVisible = false;
            Inputs.IsEnabled = true;
            UpdateSelection();
        }
    }

    void ShowBuildMessages(bool updateStatus = true)
    {
        bool changed = false;
        while (_buildMessages.TryDequeue(out string? text))
        {
            changed = true;
            if (updateStatus && text.StartsWith("Importing ", StringComparison.Ordinal)) Status.Text = text;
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
