using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>
/// A game as Longshot takes it, a <c>.nup</c> file, made into the dump folder Forge reads. Longshot's builder exports
/// the original RomFS (<c>extract-romfs --game &lt;.nup&gt; --out &lt;folder&gt;</c> makes <c>&lt;folder&gt;/romfs</c>), and
/// Forge keeps that in a folder of its own, once for each <c>.nup</c>, so that it is not extracted again.
/// </summary>
public static class NupDump
{
    const string Marker = ".forge-nup.json";

    public static bool IsNup(string path) =>
        path.EndsWith(".nup", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    /// <summary>Where the extracted files go when nothing else is chosen: the user's <c>Games</c> folder.</summary>
    public static string DefaultRoot(string? userProfile = null) => Path.Combine(
        userProfile ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games");

    /// <summary>The folder that holds the extracted files of every <c>.nup</c>: the one chosen, else the default.</summary>
    public static string Root(string? chosen = null) =>
        string.IsNullOrWhiteSpace(chosen) ? DefaultRoot() : Path.GetFullPath(chosen.Trim());

    /// <summary>Where the first version of this feature kept them, which a finished extraction there still counts.</summary>
    public static string EarlierRoot(string? localAppData = null) => Path.Combine(
        localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OcarinaForge", "dumps");

    /// <summary>The folder for this <c>.nup</c>: its name and a hash of its path, size and time.</summary>
    public static string Folder(string nup, string? root = null)
    {
        var info = new FileInfo(nup);
        string key = $"{info.FullName.ToLowerInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..10].ToLowerInvariant();
        string name = new([.. Path.GetFileNameWithoutExtension(nup).Where(c => char.IsAsciiLetterOrDigit(c)).Take(24)]);
        return Path.Combine(root ?? Root(), (name.Length == 0 ? "game" : name) + "-" + hash);
    }

    /// <summary>The extracted folder when it was finished for this very <c>.nup</c>, else null.</summary>
    public static string? Ready(string nup, string? root = null, string? earlierRoot = null) =>
        ReadyIn(nup, Folder(nup, root)) ?? ReadyIn(nup, Folder(nup, earlierRoot ?? EarlierRoot()));

    static string? ReadyIn(string nup, string folder)
    {
        try
        {
            if (!File.Exists(Path.Combine(folder, Marker)) || !Directory.Exists(Path.Combine(folder, "romfs"))) return null;
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, Marker)));
            var info = new FileInfo(nup);
            var item = document.RootElement;
            return item.GetProperty("length").GetInt64() == info.Length
                && item.GetProperty("ticks").GetInt64() == info.LastWriteTimeUtc.Ticks ? folder : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>What the extraction needs free: the <c>.nup</c>'s size, since its files are most of it.</summary>
    public static long Needed(string nup) => new FileInfo(nup).Length;

    /// <summary>Why the folder's drive has too little room, or null.</summary>
    public static string? SpaceProblem(string folder, long needed)
    {
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(folder));
            if (root is null) return null;
            long free = new DriveInfo(root).AvailableFreeSpace;
            return free >= needed ? null
                : $"{root} has {free / (1L << 30)} GB free and the game's files take about {needed / (1L << 30)} GB.";
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>One thing the builder said while it worked.</summary>
    /// <param name="Fraction">How far it is, 0 to 1, or -1 when the line says nothing of it.</param>
    public sealed record Step(double Fraction, string Text);

    /// <summary>Reads one line of the builder's <c>--output json</c> events, as far as an extraction needs.</summary>
    public static (Step? Step, string? Error, bool Done) ReadEvent(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var item = document.RootElement;
            string type = item.TryGetProperty("type", out var kind) ? kind.GetString() ?? "" : "";
            string text = item.TryGetProperty("text", out var said) ? said.GetString() ?? "" : "";
            switch (type)
            {
                case "error": return (null, text.Length > 0 ? text : "The builder stopped.", false);
                case "done": return (null, null, true);
                case "progress":
                    double fraction = item.TryGetProperty("fraction", out var share) && share.TryGetDouble(out double value) ? value : -1;
                    if (fraction < 0 && item.TryGetProperty("bytes", out var bytes) && item.TryGetProperty("total", out var total)
                        && bytes.TryGetDouble(out double done) && total.TryGetDouble(out double all) && all > 0)
                        fraction = done / all;
                    return (new Step(fraction, text), null, false);
                case "stage" or "warning" or "log": return text.Length > 0 ? (new Step(-1, text), null, false) : (null, null, false);
            }
        }
        catch (JsonException) { }
        return (null, null, false);
    }

    /// <summary>
    /// Has the builder export the <c>.nup</c>'s RomFS into the <c>.nup</c>'s folder. The builder is started with
    /// <c>extract-romfs</c> as its first argument, and only when it names that command.
    /// </summary>
    /// <returns>The dump folder (the one that holds <c>romfs</c>).</returns>
    public static string Extract(string builder, string nup, Action<Step>? progress = null, string? root = null,
        CancellationToken cancel = default)
    {
        if (LongshotBuilder.Refusal(builder) is { } refusal) throw new InvalidOperationException(refusal);
        if (!LongshotBuilder.Has(builder, "extract-romfs"))
            throw new InvalidOperationException(
                $"{Path.GetFileName(builder)} cannot export the game's files (it has no extract-romfs command). Use a newer builder.");
        if (!File.Exists(nup)) throw new InvalidOperationException($"{nup} is not there.");
        string folder = Folder(nup, root);
        string romfs = Path.Combine(folder, "romfs");
        // The builder refuses a destination that is there, so what an earlier try left goes first.
        if (Directory.Exists(romfs)) Directory.Delete(romfs, true);
        if (File.Exists(Path.Combine(folder, Marker))) File.Delete(Path.Combine(folder, Marker));
        Directory.CreateDirectory(folder);

        var start = new ProcessStartInfo(builder)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (string argument in new[] { "extract-romfs", "--output", "json", "--game", nup, "--out", folder })
            start.ArgumentList.Add(argument);
        string? error = null;
        bool done = false;
        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The builder did not start.");
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            using var stop = cancel.Register(() =>
            {
                try { process.Kill(true); }
                catch (InvalidOperationException) { }
            });
            string? line;
            while ((line = process.StandardOutput.ReadLine()) is not null)
            {
                var (step, problem, finished) = ReadEvent(line);
                if (step is not null) progress?.Invoke(step);
                if (problem is not null) error = problem;
                if (finished) done = true;
            }
            process.WaitForExit();
            cancel.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 || !done || !Directory.Exists(romfs))
                throw new InvalidOperationException(error ?? $"The builder stopped with exit code {process.ExitCode}.");
        }
        catch
        {
            // A partial copy is not a dump: a later try starts again.
            try { if (Directory.Exists(romfs)) Directory.Delete(romfs, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
        var info = new FileInfo(nup);
        File.WriteAllText(Path.Combine(folder, Marker), JsonSerializer.Serialize(new
        {
            nup = info.FullName, length = info.Length, ticks = info.LastWriteTimeUtc.Ticks,
        }));
        return folder;
    }
}
