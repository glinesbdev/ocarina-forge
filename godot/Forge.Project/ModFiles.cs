namespace OcarinaForge.Project;

/// <summary>What a file of the author's work is, which says which of Forge's editors opens it.</summary>
public enum ModFileKind
{
    /// <summary>Changes to one of the game's conversations: the Forge tab.</summary>
    Conversation,
    /// <summary>A conversation of the author's own: the Forge tab.</summary>
    Talk,
    /// <summary>Changes to what an actor of the game does: the Character tab.</summary>
    Character,
    /// <summary>How an actor of the game looks: the Character tab.</summary>
    Look,
    /// <summary>What is different of an actor of the author's own: its scene.</summary>
    Actor,
    /// <summary>An item of the author's own: the Inspector.</summary>
    Item,
    /// <summary>A quest of the author's own: the Inspector.</summary>
    Quest,
    /// <summary>Changes to what one of the game's shops sells: the Inspector.</summary>
    Shop,
    /// <summary>A light of the author's own: the Inspector.</summary>
    Light,
    /// <summary>How Link looks: the Inspector.</summary>
    LinkLook,
    /// <summary>A script of the mod: the Forge tab.</summary>
    Script,
    /// <summary>A script Forge makes from the mod's blocks: Blocks, in the Forge tab.</summary>
    Blocks,
    /// <summary>A script Forge makes from the mod's cutscenes: the Cutscenes tab.</summary>
    Cutscenes,
    /// <summary>The Flags dock.</summary>
    Flags,
    /// <summary>The game's texts, in the Forge tab.</summary>
    Texts,
    /// <summary>A building's recipe: the Game Library dock.</summary>
    Prefab,
    /// <summary>A text file of the mod with no editor of its own: the Forge tab.</summary>
    TextFile,
}

/// <summary>A file of the author's work.</summary>
/// <param name="Path">Where it is below the project's folder, such as <c>mod/flows/Npc_Saria.edit.json</c>.</param>
/// <param name="Name">What its name says: the flow or the actor it changes, or the recipe. Of a script or a text file, its path below <c>mod/</c>.</param>
public sealed record ModFile(ModFileKind Kind, string Path, string Name)
{
    public string File => Path[(Path.LastIndexOf('/') + 1)..];
}

/// <summary>
/// The files of the author's work as Godot's FileSystem dock shows them. What a file is follows from its path alone, so
/// nothing is read to list them. The dock's icons come from the same rules in the add-on's
/// <c>files/forge_file_loader.gd</c>, and a test compares the two.
/// </summary>
public static class ModFiles
{
    /// <summary>
    /// The folders of <c>mod/</c> that Godot is kept out of. It would import the pictures, sounds and models of
    /// <c>romfs</c>, <c>textures</c> and <c>music</c>, which are the mod's and not the project's; <c>patches</c> and
    /// <c>data</c> are files Forge has no editor for.
    /// </summary>
    public static readonly string[] Hidden = ["patches", DataEdits.Folder, "romfs", "textures", MusicPart.Folder];

    /// <summary>The folders of <c>mod/</c> that Forge's editors write, which are never hidden.</summary>
    static readonly string[] Shown = [ModScripts.Folder, Conversations.Folder, CharacterEdits.Folder, OwnTalks.Folder, Quests, Shops.Folder];

    /// <summary>The author's own quests, in <c>mod/</c>: <c>&lt;id&gt;.json</c> each.</summary>
    public const string Quests = "quests";

    /// <summary>What Godot itself takes for text.</summary>
    static readonly string[] Texts = [".json", ".md", ".txt", ".toml", ".cfg", ".ini", ".log", ".yml", ".yaml", ".xml"];

    /// <summary>What Godot 4.7 imports: it writes an <c>.import</c> file beside each, and a copy of its own of what is in it.</summary>
    static readonly HashSet<string> Imported = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bmp", ".dds", ".exr", ".hdr", ".jpg", ".jpeg", ".ktx", ".ktx2", ".png", ".svg", ".tga", ".webp",
        ".wav", ".ogg", ".mp3", ".glb", ".gltf", ".fbx", ".dae", ".obj", ".blend", ".csv", ".glsl",
        ".ttf", ".ttc", ".otf", ".otc", ".woff", ".woff2", ".pfb", ".pfm", ".fnt", ".font",
    };

    /// <summary>What a file is, by its path in the project (<c>res://</c> or below its folder), or null when it is none of the author's work.</summary>
    public static ModFile? Of(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (path.StartsWith("res://", StringComparison.Ordinal)) path = path["res://".Length..];
        string[] parts = path.Split('/');
        string file = parts[^1], ending = System.IO.Path.GetExtension(file);
        ModFile Is(ModFileKind kind, string name) => new(kind, path, name);
        if (parts.Length == 2 && ending == ".json" && file.Length > ending.Length)
        {
            string name = file[..^ending.Length];
            if (path == LinkLooks.Shown) return Is(ModFileKind.LinkLook, name);
            if (parts[0] == ActorLooks.Folder) return Is(ModFileKind.Look, name);
            if (parts[0] == PrefabRecipes.Folder) return Is(ModFileKind.Prefab, name);
        }
        if (parts is [OwnActors.Folder, var actor, OwnActors.File] && OwnIds.Valid(actor)) return Is(ModFileKind.Actor, actor);
        if (parts is [OwnItems.Folder, var item, OwnItems.File] && OwnIds.Valid(item)) return Is(ModFileKind.Item, item);
        if (OwnLights.IdOf(path) is { } light) return Is(ModFileKind.Light, light);
        if (parts[0] != ModOverlay.Folder || parts.Length < 2) return null;
        if (parts.Length == 2)
            switch (file)
            {
                case ProjectFlags.FileName: return Is(ModFileKind.Flags, file);
                case TextEdits.FileName: return Is(ModFileKind.Texts, file);
            }
        if (parts.Length == 3)
        {
            if (parts[1] == Conversations.Folder && file.EndsWith(Conversations.Suffix, StringComparison.Ordinal))
                return Is(ModFileKind.Conversation, file[..^Conversations.Suffix.Length]);
            if (OwnTalks.IdOf(string.Join('/', parts[1..])) is { } talk) return Is(ModFileKind.Talk, talk);
            if (Shops.IdOf(string.Join('/', parts[1..])) is { } shop) return Is(ModFileKind.Shop, shop);
            if (parts[1] == Quests && ending == ".json" && OwnIds.Valid(file[..^ending.Length])) return Is(ModFileKind.Quest, file[..^ending.Length]);
            if (parts[1] == CharacterEdits.Folder && file.EndsWith(CharacterEdits.Suffix, StringComparison.Ordinal))
                return Is(ModFileKind.Character, file[..^CharacterEdits.Suffix.Length]);
            if (parts[1] == ModScripts.Folder && file is Blocks.Generated or Blocks.GeneratedHelpers) return Is(ModFileKind.Blocks, file);
            if (parts[1] == ModScripts.Folder && file is Cutscenes.Generated or Cutscenes.GeneratedPlayer) return Is(ModFileKind.Cutscenes, file);
        }
        string below = string.Join('/', parts[1..]);
        return ModScripts.Extensions.Contains(ending) ? Is(ModFileKind.Script, below) : Texts.Contains(ending) ? Is(ModFileKind.TextFile, below) : null;
    }

    /// <summary>The main tab that opens conversations, texts, scripts and blocks.</summary>
    public const string ForgeTab = "Forge";

    /// <summary>What the editor that opens a file is called.</summary>
    public static string EditorOf(ModFileKind kind) => kind switch
    {
        ModFileKind.Character or ModFileKind.Look => "Character",
        ModFileKind.Actor => "3D",
        ModFileKind.Item or ModFileKind.Quest or ModFileKind.Shop or ModFileKind.Light or ModFileKind.LinkLook => "Inspector",
        ModFileKind.Cutscenes => "Cutscenes",
        ModFileKind.Flags => "Flags",
        ModFileKind.Prefab => "Game Library",
        _ => ForgeTab,
    };

    /// <summary>The class in the add-on's <c>files/</c> whose icon the FileSystem dock shows for a file.</summary>
    public static string ClassOf(ModFile file) => "Forge" + (file.Kind == ModFileKind.Look ? ModFileKind.Character : file.Kind);

    /// <summary>
    /// Whether a file below <c>mod/</c> is Godot's, git's or Forge's own and never the mod's: anything whose name, or whose
    /// folder's, starts with a dot, and what Godot writes beside a file it has seen or imported.
    /// </summary>
    /// <param name="path">Below <c>mod/</c>, with <c>/</c>.</param>
    public static bool IsSideFile(string path) => path.Split('/').Any(part => part.StartsWith('.'))
        || path.EndsWith(".import", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".uid", StringComparison.OrdinalIgnoreCase)
        // (made of a table of texts, a .csv)
        || path.EndsWith(".translation", StringComparison.OrdinalIgnoreCase);

    // ---- what Godot and git see of mod/ ----

    /// <summary>
    /// Shows <c>mod/</c> in Godot's FileSystem dock: an earlier Forge hid all of it with a <c>.gdignore</c>, and puts that
    /// back when it opens the project again. The folders of <see cref="Hidden"/> get one of their own instead. As the
    /// folder is shown, so does one Forge does not know that holds something Godot would import. Nothing is moved.
    /// </summary>
    /// <returns>Whether the folder was hidden until now, so that an open editor has to look for its files.</returns>
    public static bool Show(string projectDir)
    {
        string root = ModOverlay.Path(projectDir);
        if (!Directory.Exists(root)) return false;
        KeepInGit(root);
        string all = Path.Combine(root, Ignore);
        bool hidden = File.Exists(all);
        foreach (var folder in new DirectoryInfo(root).EnumerateDirectories().OrderBy(folder => folder.Name, StringComparer.Ordinal))
            if (Hidden.Contains(folder.Name) || hidden && !folder.Name.StartsWith('.') && !Shown.Contains(folder.Name) && Imports(folder))
                WriteNew(Path.Combine(folder.FullName, Ignore), "");
        if (!hidden) return false;
        // Last: stopped before this, the folder is as it was, and the next time does it all.
        RunJournal.Writing(all);
        File.Delete(all);
        return true;
    }

    const string Ignore = ".gdignore";

    /// <summary>Whether Godot would import something of a folder it has not seen. (One it has seen, the author made there.)</summary>
    static bool Imports(DirectoryInfo folder)
    {
        var files = folder.EnumerateFiles("*", SearchOption.AllDirectories).Select(file => file.Extension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return files.Overlaps(Imported) && !files.Contains(".import");
    }

    /// <summary>
    /// The project's <c>.gitignore</c> leaves out <c>textures/</c>, <c>models/</c>, <c>materials/</c> and <c>maps/</c> wherever
    /// they are, as the ones Forge generates hold the game's files. Those in <c>mod/</c> are the author's, but for the
    /// copies of the game's data files.
    /// </summary>
    static void KeepInGit(string root) => WriteNew(Path.Combine(root, ".gitignore"), """
        # What is in this folder is your own work, so git keeps it. (The project's own .gitignore leaves out every folder
        # called textures, models, materials or maps, since the ones Forge makes hold the game's files.)
        !*
        *.uid
        # Not the copies of the game's data files: they must not be shared. Your changes in them are not in git then, so keep
        # a copy of your own, or take this line out if nobody else can see the repository.
        /data/

        """.ReplaceLineEndings("\n"));

    static void WriteNew(string file, string text)
    {
        if (File.Exists(file)) return;
        RunJournal.Writing(file);
        File.WriteAllText(file, text);
    }
}
