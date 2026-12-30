using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's icons in the project: PNG files in <c>res://textures/icons</c>, read from the player's own dump, so that Godot shows
/// them and offers them wherever a picture goes. Each has the name Longshot knows it by. A mod never has the files: a screen says
/// the name, and Longshot shows what the player's game has. Each file says in a remark which icon it is, so a copy under another
/// name is still known.
/// </summary>
public static class GameIcons
{
    public const string Folder = "textures/icons";

    /// <summary>The folders in it, with what is in each: the items', the two kinds Longshot calls map icons, and the pieces of the menus' frames.</summary>
    public const string Items = "items", Map = "map", Menus = "menus", Frames = "frames";

    static readonly string[] Kinds = [Items, Map, Menus, Frames];

    /// <summary>What was read, so that it is read again only for another dump, or by a Forge that reads them another way. (Godot leaves out files that begin with a point.)</summary>
    const string Made = ".made";
    const int Version = 2;

    /// <summary>What is said of one in place of a picture of the author's.</summary>
    public const string NotYours = "it is one of the game's own pictures, which a mod must not hold";

    /// <summary>Writes the icons that are not there, or all of them when they are of another dump. Returns how many it wrote.</summary>
    /// <exception cref="ImportException">The dump's files cannot be read.</exception>
    /// <exception cref="IOException">The project's cannot be written.</exception>
    public static int Write(string projectDir, DumpFolder dump, CancellationToken cancel = default)
    {
        string folder = Path.Combine(projectDir, Folder), made = Path.Combine(folder, Made);
        var items = GameIconReader.ItemFiles(dump);
        string? menus = GameIconReader.MenuFile(dump);
        if (items.Count == 0 && menus is null) return 0;
        string of = $"{Version}\n{string.Join('\n', items.Append(menus).OfType<string>().Select(file => $"{file} {new FileInfo(Path.Combine(dump.Romfs, file)).Length}"))}\n";
        bool same = false;
        if (File.Exists(made) && File.ReadAllText(made) is var before && before.StartsWith(of, StringComparison.Ordinal))
        {
            same = true;
            if (int.TryParse(before[of.Length..], out int had) && Files(projectDir).Count() >= had) return 0;
        }

        int wrote = 0, all = 0;
        var most = new ParallelOptions { CancellationToken = cancel, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        foreach (string kind in Kinds) Directory.CreateDirectory(Path.Combine(folder, kind));
        try
        {
            Parallel.ForEach(items, most, file => Keep(Items, GameIconReader.ItemName(file), () => GameIconReader.Item(dump.Read(file), GameIconReader.ItemName(file))));
            if (menus is not null)
            {
                byte[] data = dump.Read(menus);
                Parallel.ForEach(GameIconReader.Menus(data), most, icon => Keep(icon.Name.StartsWith(GameIconReader.OfTheMap, StringComparison.Ordinal) ? Map : Menus, icon.Name, icon.Read));
                Parallel.ForEach(GameIconReader.Frames(data), most, piece => Keep(Frames, piece.Name, piece.Read));
            }
        }
        // (several may fail at once, and for the same reason)
        catch (AggregateException ex) when (ex.InnerExceptions[0] is IOException or UnauthorizedAccessException) { throw new IOException(ex.InnerExceptions[0].Message, ex); }
        Put(made, System.Text.Encoding.UTF8.GetBytes(of + all));
        return wrote;

        void Keep(string kind, string name, Func<GameIcon?> read)
        {
            string file = Path.Combine(folder, kind, name + ".png");
            if (!same || !File.Exists(file))
            {
                GameIcon? icon;
                try { icon = read(); }
                catch (ImportException) { return; } // (one in a format no icon had when this was written)
                if (icon is null) return;
                byte[] png = PngImage.Encode(icon.Rgba, icon.Width, icon.Height, $"{kind}/{name}");
                // (Godot imports a file again when it was written)
                if (!File.Exists(file) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(png))
                {
                    Put(file, png);
                    Interlocked.Increment(ref wrote);
                }
            }
            Interlocked.Increment(ref all);
        }

        static void Put(string file, byte[] data)
        {
            string part = $"{file}.{Guid.NewGuid():N}.part";
            File.WriteAllBytes(part, data);
            File.Move(part, file, overwrite: true);
        }
    }

    /// <summary>The icons that are there, as the project's paths.</summary>
    public static IEnumerable<string> Files(string projectDir) => Kinds
        .Select(kind => (Kind: kind, Disk: Path.Combine(projectDir, Folder, kind))).Where(kind => Directory.Exists(kind.Disk))
        .SelectMany(kind => Directory.EnumerateFiles(kind.Disk, "*.png").Select(file => $"res://{Folder}/{kind.Kind}/{Path.GetFileName(file)}"));

    /// <summary>The icon of this name, or null when the project has none. A piece of a frame that is an icon too is the icon, which is cut to what is drawn.</summary>
    public static string? Find(string projectDir, string name) => name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
        ? Kinds.Select(kind => $"{Folder}/{kind}/{name}.png").Where(file => File.Exists(Path.Combine(projectDir, file))).Select(file => "res://" + file).FirstOrDefault() : null;

    /// <summary>Which of the game's icons a picture of the project is, one of the files or a copy of one. Null for any other picture.</summary>
    /// <param name="path"><c>res://</c>.</param>
    public static (string Kind, string Name)? Of(string projectDir, string path)
    {
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || !path.StartsWith("res://", StringComparison.Ordinal)) return null;
        string start = $"res://{Folder}/";
        string? icon = path.StartsWith(start, StringComparison.Ordinal) ? path[start.Length..^".png".Length] : MarkOf(ProjectPaths.Disk(projectDir, path));
        return icon?.Split('/') is [Items or Map or Menus or Frames, { Length: > 0 } name] parts ? (parts[0], name) : null;
    }

    /// <summary>Whether a file is one of these or a copy of one, which no mod may have.</summary>
    public static bool Is(string file) => MarkOf(file) is not null;

    public static bool Is(byte[] png) => PngImage.MarkOf(new MemoryStream(png)) is not null;

    static string? MarkOf(string file)
    {
        if (!File.Exists(file)) return null;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return PngImage.MarkOf(stream);
        }
        catch (IOException) { return null; }
    }
}
