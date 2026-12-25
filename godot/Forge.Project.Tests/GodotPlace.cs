using System.Globalization;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// A place among the Godot runs of this PC, so that several test runs (worktrees, agents) do not miss each other's time
/// limits. Each place is a file that its holder keeps open for itself alone. The system lets go of it when the holder ends,
/// however that happens, and unlike a named semaphore it is there on Linux too.
/// </summary>
sealed class GodotPlace : IDisposable
{
    /// <summary>How many Godot runs go at once, over all test runs.</summary>
    public const string Variable = "FORGE_GODOT_RUNS";

    static readonly TimeSpan Longest = TimeSpan.FromHours(1);

    /// <summary>The place this test already has: a run inside a run shares it, or two such tests would wait for each other.</summary>
    static readonly AsyncLocal<GodotPlace?> Held = new();

    static string Folder => Path.Combine(Path.GetTempPath(), "ocarina-forge-godot-places");

    readonly FileStream? _file;
    bool _over;

    GodotPlace(FileStream? file) => _file = file;

    static int Limit()
    {
        string? set = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(set)) return 4;
        return int.TryParse(set, NumberStyles.None, CultureInfo.InvariantCulture, out int limit) && limit > 0 ? limit
            : throw new InvalidOperationException($"{Variable} is a whole number from 1, not {set}.");
    }

    public static GodotPlace Take()
    {
        GodotPlace? place;
        for (var end = DateTime.UtcNow + Longest; (place = TryTake()) is null; Thread.Sleep(200)) Check(end);
        return place;
    }

    /// <summary>A wait that keeps no thread, since the tests that are to give a place back may need one.</summary>
    public static async Task<GodotPlace> TakeAsync()
    {
        GodotPlace? place;
        for (var end = DateTime.UtcNow + Longest; (place = TryTake()) is null; await Task.Delay(200).ConfigureAwait(false)) Check(end);
        return place;
    }

    static void Check(DateTime end)
    {
        if (DateTime.UtcNow > end)
            throw new TimeoutException($"No place for a Godot run came free in {Longest.TotalMinutes} minutes. {Variable} sets how many there are; {Folder} holds them.");
    }

    static GodotPlace? TryTake()
    {
        if (Held.Value is { _over: false }) return new GodotPlace(null);
        int limit = Limit();
        Directory.CreateDirectory(Folder);
        for (int number = 1; number <= limit; number++)
        {
            try
            {
                var file = new FileStream(Path.Combine(Folder, number + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return Held.Value = new GodotPlace(file);
            }
            catch (IOException) { } // Another run has it.
        }
        return null;
    }

    public void Dispose()
    {
        _over = true;
        _file?.Dispose();
    }
}
