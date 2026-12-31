using System.Buffers.Binary;
using System.Text;
using ZstdSharp;

namespace OcarinaForge.Project;

/// <summary>
/// What of the project names an own item (<c>:MoonDisc</c>): the maps whose chests and enemies hold it, own actors that drop
/// it, other items that take it out, shops, conversations, quests, screens, blocks and scripts. They go by its folder's name, so they follow when that is renamed and
/// are said when it is deleted (<see cref="ModFileChanges"/>). Scenes the editor has open, and those in Godot's binary form,
/// are the add-on's to change.
/// </summary>
public static class OwnItemUsers
{
    /// <summary>The files that name an item, below the project's folder, maps with the rest.</summary>
    /// <param name="lying">With the maps where it lies on the ground (<see cref="OwnItemGround"/>).</param>
    public static List<string> Of(string projectDir, string id, bool lying = false) =>
        [.. Files(projectDir, id).Concat(TextScenes(projectDir, id, lying)).Concat(BinaryScenes(projectDir, id, lying)).Concat(OwnActorPlaces.Names(projectDir, id)).Distinct()];

    /// <summary>The files Forge writes that name one: own actors, other items, shops, conversations, quests. (The blocks have a renaming of their own.)</summary>
    static IEnumerable<string> Files(string projectDir, string id)
    {
        var files = OwnActors.Ids(projectDir).Select(actor => $"{OwnActors.Folder}/{actor}/{OwnActors.File}")
            .Concat(OwnItems.Ids(projectDir).Select(item => $"{OwnItems.Folder}/{item}/{OwnItems.File}")).ToList();
        foreach (string folder in new[] { Shops.Folder, OwnTalks.Folder, ModFiles.Quests }.Select(folder => $"{ModOverlay.Folder}/{folder}"))
            if (Directory.Exists(Path.Combine(projectDir, folder)))
                files.AddRange(Directory.EnumerateFiles(Path.Combine(projectDir, folder), "*.json").Select(file => $"{folder}/{Path.GetFileName(file)}").Order(StringComparer.Ordinal));
        return files.Where(file => Text(Path.Combine(projectDir, file)).Contains(Quoted(id), StringComparison.Ordinal));
    }

    /// <summary>The scenes in Godot's text form that hold one, in what a placement was given or in what a screen shows.</summary>
    public static IEnumerable<string> TextScenes(string projectDir, string id, bool lying = false) => OwnActorPlaces.TextScenes(projectDir)
        .Where(scene => Text(Path.Combine(projectDir, scene)) is var text && (text.Contains(Quoted(id), StringComparison.Ordinal) || GameValues.NamesItem(text, id)
            || lying && text.Contains($"path=\"{OwnItemGround.Scene(id)}\"", StringComparison.Ordinal))).Order(StringComparer.Ordinal);

    /// <summary>The scenes in Godot's binary form that do (a map's <c>Actors.scn</c>). Only Godot can change those.</summary>
    public static IEnumerable<string> BinaryScenes(string projectDir, string id, bool lying = false)
    {
        // (a text is written with its end)
        byte[] named = Encoding.UTF8.GetBytes(OwnItems.Named(id) + "\0"), scene = Encoding.UTF8.GetBytes(OwnItemGround.Scene(id) + "\0");
        return OwnActorPlaces.Binary(projectDir).Where(file => Unpacked(Path.Combine(projectDir, file)) is var held && (held.AsSpan().IndexOf(named) >= 0 || lying && held.AsSpan().IndexOf(scene) >= 0)).Order(StringComparer.Ordinal);
    }

    static string Quoted(string id) => $"\"{OwnItems.Named(id)}\"";

    static string Text(string file)
    {
        try { return File.Exists(file) ? File.ReadAllText(file) : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>What a binary scene holds: Godot packs it in blocks (<c>RSCC</c>, zstd).</summary>
    internal static byte[] Unpacked(string file)
    {
        byte[] data;
        try { data = File.ReadAllBytes(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        const int head = 16, zstd = 2;
        if (data.Length < head || !data.AsSpan(0, 4).SequenceEqual("RSCC"u8) || BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)) != zstd) return data;
        int block = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8)), total = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        if (block <= 0 || total < 0) return [];
        int count = total / block + 1, at = head + 4 * count;
        if (at > data.Length) return [];
        var whole = new MemoryStream(total);
        using var unpack = new Decompressor();
        try
        {
            for (int i = 0; i < count; i++)
            {
                int size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(head + 4 * i));
                whole.Write(unpack.Unwrap(data.AsSpan(at, size), block));
                at += size;
            }
        }
        // (a file cut short, or one still being written)
        catch (Exception ex) when (ex is ZstdException or ArgumentOutOfRangeException) { }
        return whole.ToArray();
    }

    /// <summary>
    /// Has the project name an item by its new id: Forge's files, the blocks, and the scenes in text form.
    /// </summary>
    /// <param name="not">Scenes left alone (<c>res://</c>): those the editor has open and writes itself.</param>
    /// <returns>What was changed, below the project's folder, and what could not be and why.</returns>
    public static (List<string> Changed, List<string> Problems) Follow(string projectDir, string from, string to, IReadOnlySet<string>? not = null)
    {
        var changed = new List<string>();
        var problems = new List<string>();
        foreach (string file in Files(projectDir, from).Concat(TextScenes(projectDir, from).Where(scene => not?.Contains("res://" + scene) != true)).ToList())
            try
            {
                string disk = Path.Combine(projectDir, file), text = File.ReadAllText(disk);
                RunJournal.Writing(disk);
                File.WriteAllText(disk, GameValues.WithItem(text.Replace(Quoted(from), Quoted(to), StringComparison.Ordinal), from, to));
                changed.Add(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problems.Add($"{file} still has the old name: {ex.Message}"); }
        OwnScreens.Follow(projectDir, kept => GameValues.WithItem(kept, from, to));
        if (OwnActorPlaces.Follow(projectDir, from, to, out bool wrong) is { Length: > 0 } said)
            if (wrong) problems.Add(said);
            else changed.Add("your blocks");
        return (changed, problems);
    }

    /// <summary>The items among renamed files that have a new id, each once.</summary>
    public static List<(string From, string To)> Renamed(IEnumerable<(string From, string To)> files) =>
        [.. files.Select(file => (From: IdOf(file.From), To: IdOf(file.To))).Where(item => item.From is not null && item.To is not null && item.From != item.To)
            .Select(item => (item.From!, item.To!)).Distinct()];

    /// <summary>Follows items whose folders were renamed, and says what is left for the author.</summary>
    internal static void Moved(string projectDir, IReadOnlyList<(string From, string To)> files, ModFileOutcome outcome, IReadOnlySet<string>? not)
    {
        // (a copy, or two that swap their names: what names an item that is still there goes on meaning that)
        foreach (var (from, to) in Renamed(files).Where(item => !OwnItems.Ids(projectDir).Contains(item.From)))
        {
            string file = $"{OwnItems.Folder}/{to}/{OwnItems.File}", was = $"{OwnItems.Folder}/{from}/{OwnItems.File}";
            var (changed, problems) = Follow(projectDir, from, to, not);
            if (changed.Count > 0) outcome.Done.Add($"{string.Join(", ", changed)} {(changed.Count == 1 ? "follows" : "follow")} the new name.");
            foreach (string problem in problems) outcome.Add(problem, file, was);
            // (the maps the editor has to change itself come after this)
            if (OwnActorPlaces.Names(projectDir, from).Concat(OwnItemEvents.Named(projectDir, from)).Distinct().ToList() is { Count: > 0 } users)
                outcome.Add($"{(users.Count == 1 ? "It is" : "They are")} still named {from} by {string.Join(", ", users)}. Change the name there too, or put it back.", file, was);
            outcome.Done.Add($"To the game {to} is a new item: in a save that has {from}, Link no longer has it.");
        }
    }

    /// <summary>Says what still names items that were deleted, which an export leaves out of it.</summary>
    internal static void Deleted(string projectDir, IReadOnlyList<string> gone, ModFileOutcome outcome)
    {
        foreach (string id in gone.Select(IdOf).OfType<string>().Distinct())
            if (!OwnItems.Ids(projectDir).Contains(id) && Of(projectDir, id).Concat(OwnItemEvents.Named(projectDir, id)).Distinct().ToList() is { Count: > 0 } users)
                outcome.Add($"{string.Join(", ", users)} still name{(users.Count == 1 ? "s" : "")} it. An export leaves it out there: choose another item.", OwnItems.Shown(id));
    }

    /// <summary>The id of the item a file or a folder (with a <c>/</c> at its end) is, or null.</summary>
    static string? IdOf(string path) => path.Split('/') is [OwnItems.Folder, var id, OwnItems.File or ""] && OwnIds.Valid(id) ? id : null;
}
