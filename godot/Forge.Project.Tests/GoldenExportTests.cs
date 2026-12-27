using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// One project with everything an export can hold (<see cref="GoldenExportFixture"/>), exported by headless Godot seven
/// ways, and compared with the results kept in <c>GoldenExport/</c>: what Forge says, in its order, and every file.
/// It notices any change of an export, wanted or not. After a change that is wanted, write the results again and look
/// at what git shows: run this test once with Godot and <c>FORGE_WRITE_GOLDEN=1</c> in the environment. That run
/// fails, so that it is never taken for a pass.
/// </summary>
[Collection("Headless editor")]
[Trait("Area", "Core")]
public sealed class GoldenExportTests : IDisposable
{
    const string Kept = "GoldenExport", WriteAgain = "FORGE_WRITE_GOLDEN";

    readonly TempFolder _root = new("forge-golden");
    string Project => Path.Combine(_root.Path, "golden");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task HeadlessEveryExportIsAsItWas()
    {
        await Make();
        var results = new List<(string Name, string Text)>();

        // To a current Longshot's mods folder, with all an export can be asked for. Another mod is beside it.
        string mods = Path.Combine(_root.Path, "mods"), collision = $"romfs/{GoldenExportFixture.ForestCollision}";
        Put(Path.Combine(mods, "neighbour", collision), "another mod's");
        string full = Path.Combine(mods, "golden");
        string said = await Export(mods, "--remove-actors", "--copy-collision");
        var first = Folder(full);
        results.Add(("full", said + Given() + Files(first)));

        // A second export into the same folder makes the same, so it writes no file again.
        var written = Written(full);
        Assert.Equal(said, await Export(mods, "--remove-actors", "--copy-collision"));
        Assert.Equal(Files(first), Files(Folder(full)));
        Assert.Equal(written, Written(full));

        // As one package.
        string package = Path.Combine(_root.Path, "golden.lsmod");
        said = await Export(package, "--remove-actors");
        results.Add(("package", said + Files(Zip(package), first)));

        // With nothing of the game's files in it, and the collision left where it is.
        string patches = Path.Combine(_root.Path, "patches", "mods");
        said = await Export(patches, "--remove-actors", "--patches-only", "--keep-collision");
        results.Add(("patches-only", said + Files(Folder(Path.Combine(patches, "golden")), first)));

        // With a manifest of the author's own, which names their modules and permissions: Forge adds none to it. (The one for
        // an older Longshot is not used here.)
        foreach (var (file, text) in GoldenExportFixture.OwnManifests) Put(Path.Combine(ModOverlay.Path(Project), file), text);
        results.Add(("own-manifest", await Beside("own-manifest", first)));
        foreach (var (file, _) in GoldenExportFixture.OwnManifests) File.Delete(Path.Combine(ModOverlay.Path(Project), file));

        // With a content module of the author's own, which Forge does not write into.
        string content = Path.Combine(ModOverlay.Path(Project), ModOverlay.ContentModule);
        Put(content, GoldenExportFixture.OwnContent);
        results.Add(("own-content", await Beside("own-content", first)));
        File.Delete(content);

        // To a Longshot from before profiles, which reads mod.json.
        string game = Path.Combine(_root.Path, "game");
        Put(Path.Combine(game, "mods.json"), "{}");
        said = await Export(Path.Combine(game, "mods"), "--remove-actors");
        results.Add(("old-longshot", said + Files(Folder(Path.Combine(game, "mods", "local", "golden")), first)));

        // With pictures in the game's place, which Longshot does not let one mod hold beside new content, with a
        // collision file of the author's, and with everything asked for turned off.
        string textures = Path.Combine(_root.Path, "textures", "mods");
        File.WriteAllBytes(Path.Combine(ModOverlay.Path(Project), "textures", "Bark_Alb.png"), PngImage.Plain(1, 2, 3));
        Put(Path.Combine(ModOverlay.Path(Project), collision), "a collision file of the author's");
        said = await Export(textures);
        results.Add(("textures", said + Files(Folder(Path.Combine(textures, "golden")), first)));

        Compare(results);
    }

    /// <summary>An export with all that can be asked for into a mods folder of its own, told beside the first.</summary>
    async Task<string> Beside(string name, List<(string Path, byte[] Data)> first)
    {
        string mods = Path.Combine(_root.Path, name, "mods");
        return await Export(mods, "--remove-actors", "--copy-collision") + Files(Folder(Path.Combine(mods, "golden")), first);
    }

    /// <summary>Generates the project and makes every change of it the export is to hold.</summary>
    async Task Make()
    {
        string dump = GoldenExportFixture.Dump(Path.Combine(_root.Path, "dump"));
        Assert.Equal(0, GodotRun.Forge("new", dump, Project, "--template", ProjectScaffold.FindTemplate(null),
            "--map", GoldenExportFixture.Forest, "--map", GoldenExportFixture.Home));
        var (entry, bank) = NewMaps.Add(Project, "Golden Woods", "Home_Child", blank: false);
        // (only a blank one takes the water of a prefab)
        var (_, pool) = NewMaps.Add(Project, "Golden Pool", "Market_Child", blank: true);
        MapAdding.Apply(Project, NewMaps.Open(ManifestStore.LoadRequest(Project)), [bank, pool], replaceExisting: false);
        Assert.Equal(0, GodotRun.Forge("reimport", Project));

        foreach (string prop in new[] { "garden table", "unplaced table" })
        {
            Put(Path.Combine(_root.Path, prop + ".obj"), GoldenExportFixture.Box);
            await GodotRun.Passes(Project, "--", "--new-prop", Path.Combine(_root.Path, prop + ".obj"));
        }
        Assert.Equal([GoldenExportFixture.Prop, GoldenExportFixture.Loose], OwnProps.Ids(Project));

        foreach (var recipe in GoldenExportFixture.Recipes()) PrefabRecipes.Save(Project, recipe);
        await Stamp(GoldenExportFixture.Prefab, GoldenExportFixture.Forest, "50,0,7", 1);
        await Stamp(GoldenExportFixture.Pond, bank, "140,0,140", 5);
        await Stamp(GoldenExportFixture.Pond, pool, "20,0,20", 6);

        File.WriteAllText(Path.Combine(Project, "edit.gd"), GoldenExportFixture.Edits(bank, entry.Name));
        Assert.Contains("edits done", await GodotRun.Passes(Project, "--script", "res://edit.gd"));
        GoldenExportFixture.Project(Project, NewMaps.Open(ManifestStore.LoadRequest(Project)), entry.Name,
            GoldenExportFixture.Builder(Path.Combine(_root.Path, "builder")));
    }

    /// <summary>
    /// Places a prefab. Each of its parts gets a hash by chance as it is placed: here they are numbered from
    /// <paramref name="first"/>, in the scene's order.
    /// </summary>
    async Task Stamp(string prefab, string bank, string at, int first)
    {
        string scene = MapPaths.ForBanc(bank).Scene, file = ProjectPaths.Disk(Project, scene);
        await GodotRun.Passes(Project, "--", "--place-prefab", prefab, "--map", scene, "--at", at);
        string text = File.ReadAllText(file);
        foreach (string hash in Regex.Matches(text, "ocarina_new_hash = \"([0-9a-f]{16})\"").Select(found => found.Groups[1].Value).ToList())
            text = text.Replace(hash, $"{PrefabStamps.HighBits + (ulong)first++:x16}");
        File.WriteAllText(file, text);
    }

    /// <summary>An export, and what it said: its warnings in their order, then its counts.</summary>
    async Task<string> Export(string output, params string[] options)
    {
        string log = (await GodotRun.Passes(Project, ["--", "--export-longshot", output, "--mod-id", GoldenExportFixture.ModId, .. options])).ReplaceLineEndings("\n");
        Assert.DoesNotContain("SCRIPT ERROR", log);
        // (a warning is followed by where in Forge's code it came from; one of Godot's own is not the export's)
        var warnings = Regex.Matches(log, @"^WARNING: (.*?)\n +at: [^\n]*OcarinaForge\.", RegexOptions.Multiline | RegexOptions.Singleline)
            .Select(found => "- " + Plain(found.Groups[1].Value));
        var totals = log.Split('\n').Where(line => Regex.IsMatch(line, "^(exported|wrote) ")).Select(Plain);
        return $"# What it said\n\n{string.Join('\n', warnings.Concat(totals))}\n\n";
    }

    /// <summary>What differs between runs taken out of a text: this run's folder, and the kind of slash after it.</summary>
    string Plain(string text)
    {
        foreach (string root in new[] { _root.Path, _root.Path.Replace('\\', '/') }) text = text.Replace(root, "<here>", StringComparison.OrdinalIgnoreCase);
        return Regex.Replace(text, @"<here>[^\s""']*", found => found.Value.Replace('\\', '/'));
    }

    /// <summary>What the builder was asked for, and the clips in what Godot's glTF exporter gave it.</summary>
    string Given()
    {
        string folder = Path.Combine(_root.Path, "builder");
        var text = new StringBuilder("# What Longshot's builder was given\n\n");
        foreach (string line in File.ReadAllLines(Path.Combine(folder, "given.txt")).Distinct()) text.Append(line.Trim()).Append('\n');
        foreach (string name in new[] { "clips", "loop" })
        {
            byte[] file = File.ReadAllBytes(Path.Combine(folder, $"given-{name}.glb"));
            using var gltf = JsonDocument.Parse(file.AsMemory(20, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(12))));
            var root = gltf.RootElement;
            text.Append($"{name}.glb: nodes {string.Join(", ", root.GetProperty("nodes").EnumerateArray().Select(node => node.GetProperty("name").GetString()))}\n");
            foreach (var clip in root.GetProperty("animations").EnumerateArray())
                foreach (var channel in clip.GetProperty("channels").EnumerateArray())
                {
                    var target = channel.GetProperty("target");
                    var times = root.GetProperty("accessors")[clip.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()].GetProperty("input").GetInt32()];
                    text.Append($"  {clip.GetProperty("name").GetString()}: {target.GetProperty("path").GetString()} of "
                        + $"{root.GetProperty("nodes")[target.GetProperty("node").GetInt32()].GetProperty("name").GetString()}, "
                        + $"{times.GetProperty("count").GetInt32()} keys to {times.GetProperty("max")[0].GetSingle().ToString("0.###", CultureInfo.InvariantCulture)} s\n");
                }
        }
        return text.Append('\n').ToString();
    }

    // ---- the results ----

    static List<(string Path, byte[] Data)> Folder(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Select(file => (Path: Path.GetRelativePath(folder, file).Replace('\\', '/'), Data: File.ReadAllBytes(file)))
        .OrderBy(file => file.Path, StringComparer.Ordinal)];

    static List<(string File, DateTime Written)> Written(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(file => (file, File.GetLastWriteTimeUtc(file)))];

    /// <summary>A package's files, in the order it has them.</summary>
    static List<(string Path, byte[] Data)> Zip(string package)
    {
        using var zip = ZipFile.OpenRead(package);
        return [.. zip.Entries.Select(entry =>
        {
            using var from = entry.Open();
            using var data = new MemoryStream();
            from.CopyTo(data);
            return (entry.FullName, data.ToArray());
        })];
    }

    /// <summary>The mod's files: their list, then each. One that is as in <paramref name="full"/> is only named.</summary>
    string Files(List<(string Path, byte[] Data)> files, List<(string Path, byte[] Data)>? full = null)
    {
        var text = new StringBuilder("# Its files\n\n");
        var other = (full ?? []).ToDictionary(file => file.Path, file => file.Data);
        bool Same((string Path, byte[] Data) file) => other.TryGetValue(file.Path, out var data) && data.AsSpan().SequenceEqual(file.Data);
        foreach (var file in files) text.Append($"{file.Path}{(Same(file) ? " (as in full.txt)" : "")}\n");
        foreach (var file in files.Where(file => !Same(file)))
            text.Append($"\n===== {file.Path}{(Fixed(file) ? ": Forge's own player, as it is\n" : Text(file.Data) is { } words ? "\n" + Marker(words, files) : $": {Binary(file)}\n")}");
        return text.ToString();
    }

    /// <summary>
    /// Whether a file is only a copy of a fixed source of Forge's, which is only named: a change of that source is read
    /// where it is made. The cutscene player is the one there is; the other scripts are put together for the project.
    /// </summary>
    static bool Fixed((string Path, byte[] Data) file) => file.Path == $"src/{Cutscenes.GeneratedPlayer}"
        && Encoding.UTF8.GetString(file.Data).ReplaceLineEndings("\n") == Cutscenes.Player.ReplaceLineEndings("\n");

    /// <summary>A text file's words, its lines ended alike: JSON is written with the system's own line ends. Null for any other file.</summary>
    string? Text(byte[] data)
    {
        try
        {
            string text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(data);
            if (text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) return null;
            text = Plain(text.ReplaceLineEndings("\n"));
            return text.EndsWith('\n') ? text : text + "\n(no line end)\n";
        }
        catch (DecoderFallbackException) { return null; }
    }

    /// <summary>Forge's list of the files it wrote has a hash of the manifest, which goes by its line ends.</summary>
    static string Marker(string text, List<(string Path, byte[] Data)> files)
    {
        foreach (var (path, data) in files)
            text = text.Replace("manifest:" + Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), $"manifest:<hash of {path}>");
        return text;
    }

    /// <summary>
    /// A file's kind, length and hash. What is compressed is told by what it holds: another version of a library
    /// packs the same bytes in another way.
    /// </summary>
    static string Binary((string Path, byte[] Data) file)
    {
        byte[] data = file.Data;
        if (ZstdFrames.IsZstd(data)) return "zstd of " + Told(ZstdFrames.Decompress(data, null));
        if (file.Path.EndsWith(".lspatch", StringComparison.Ordinal))
            // (the head: the lengths and hashes of the file it is of and of what it makes; the last 8 bytes are the frame's length)
            return $"a patch, head {Told(data[..92])}, zstd of {Told(ZstdFrames.Decompress(data[100..], null))}";
        if (data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']))
        {
            var image = PngImage.Decode(data, 8192);
            return $"a picture of {image.Width} by {image.Height}, pixels {Told(image.Rgba)}";
        }
        return Told(data);

        static string Told(byte[] data) => $"{data.Length} bytes, sha256 {Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()}";
    }

    static void Compare(List<(string Name, string Text)> results, [CallerFilePath] string here = "")
    {
        string folder = Path.Combine(Path.GetDirectoryName(here)!, Kept);
        if (Environment.GetEnvironmentVariable(WriteAgain) == "1")
        {
            Directory.CreateDirectory(folder);
            foreach (var (name, text) in results) File.WriteAllText(Path.Combine(folder, name + ".txt"), text);
            Assert.Fail($"The results were written again in {folder}. Look at what changed, then run without {WriteAgain}.");
        }
        var differ = new StringBuilder();
        foreach (var (name, text) in results)
        {
            string file = Path.Combine(folder, name + ".txt");
            string was = File.Exists(file) ? File.ReadAllText(file).ReplaceLineEndings("\n") : "(no such file)";
            if (was != text) differ.Append($"\n{Kept}/{name}.txt\n{Difference(was.Split('\n'), text.Split('\n'))}");
        }
        Assert.True(differ.Length == 0, $"An export is not as it was. If that is wanted, run once with {WriteAgain}=1 and look at what git shows.\n{differ}");
    }

    /// <summary>The lines only one of two texts has, each under the line above it that both have.</summary>
    static string Difference(string[] was, string[] now)
    {
        // How many lines are alike, at best, from each pair of lines to the ends.
        var alike = new int[was.Length + 1, now.Length + 1];
        for (int a = was.Length - 1; a >= 0; a--)
            for (int b = now.Length - 1; b >= 0; b--)
                alike[a, b] = was[a] == now[b] ? alike[a + 1, b + 1] + 1 : Math.Max(alike[a + 1, b], alike[a, b + 1]);
        var lines = new List<string>();
        for (int a = 0, b = 0, told = 0; a < was.Length || b < now.Length;)
        {
            if (a < was.Length && b < now.Length && was[a] == now[b])
            {
                a++;
                b++;
                continue;
            }
            if (a > 0 && a != told) lines.Add($"  {a}: {was[a - 1]}");
            if (b == now.Length || (a < was.Length && alike[a + 1, b] >= alike[a, b + 1])) lines.Add("- " + was[a++]);
            else lines.Add("+ " + now[b++]);
            told = a;
        }
        const int most = 60;
        return string.Join('\n', lines.Take(most)) + (lines.Count > most ? $"\n({lines.Count - most} more lines)\n" : "\n");
    }

    static void Put(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
