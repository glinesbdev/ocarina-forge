using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What a mod's manifest has to say for the files the mod holds.</summary>
/// <param name="Own">The user's own manifest, used as it is in place of one Forge writes.</param>
/// <param name="Textures">The mod is a texture pack.</param>
/// <param name="Content">The content module Forge wrote, or null.</param>
/// <param name="Entry">The module of the user's own script the game starts from, or null.</param>
/// <param name="ScriptPermissions">What the user's scripts ask the player for.</param>
/// <param name="ForgePermissions">What the scripts Forge writes ask the player for (<see cref="ModOverlay.AddScript"/>).</param>
/// <param name="SaveFlags">The switches Forge's scripts keep with the save (mod.toml's <c>saveFlags</c>).</param>
public sealed record ModManifest(byte[]? Own = null, bool Textures = false, string? Content = null,
    string? Entry = null, IReadOnlyList<string>? ScriptPermissions = null,
    IReadOnlyList<string>? ForgePermissions = null, IReadOnlyList<string>? SaveFlags = null)
{
    public IReadOnlyList<string> Permissions =>
        [.. (Textures ? ["gfx.textures"] : Content is null ? Array.Empty<string>() : ["content.add"])
            .Concat(Entry is null ? [] : ScriptPermissions ?? [])
            .Concat(ForgePermissions ?? [])
            .Distinct().Order(StringComparer.Ordinal)];
}

/// <summary>
/// The project's own mod files, in <c>mod/</c>: hand-written patches, edited data files, replaced files and textures,
/// music, and anything else the mod is to hold. An export puts them in the mod.
/// </summary>
public static class ModOverlay
{
    public const string Folder = "mod";

    /// <summary>The content module Forge writes for music, and wrote for tree changes in an earlier version.</summary>
    public const string ContentModule = "src/forge-content.ts";
    const long MusicBytes = 16L << 20, ImageBytes = 64L << 20;

    public sealed record Result(List<(string Path, byte[] Data)> Files, ModManifest Manifest, List<string> Warnings)
    {
        /// <summary>Copies of the game's data files, for the edits no patch can say.</summary>
        public List<GameCopy> Copies { get; init; } = [];

        /// <summary>The flags the mod adds, by the hash of their names, with their kind.</summary>
        public Dictionary<uint, string> Flags { get; init; } = [];
    }

    public static string Path(string projectDir) => System.IO.Path.Combine(projectDir, Folder);

    /// <summary>Makes the folder and its parts, with a note on each. Files that are there stay.</summary>
    public static void Create(string projectDir)
    {
        string root = Path(projectDir);
        foreach (string part in new[] { "patches", DataEdits.Folder, "romfs", "textures", "music" })
            Directory.CreateDirectory(System.IO.Path.Combine(root, part));
        // Godot would import the images and sounds here, and these are the mod's, not the project's.
        Write(".gdignore", "");
        Write("README.md", """
            # Files of your mod

            `Export Longshot Mod` puts what is here into the mod. Put only your own work here: a mod never holds the
            game's files, or images made from them.

            - `patches/`: Longshot typed patches (`*.json`): `flow`, `flags`, `ops`, `rows`, `placements`, `texts`, `rails`.
            - `flags.json`: the on/off and number flags your mod adds ("Flags" in the dock writes it).
            - `flows/`: your changes to the game's conversations ("Talk" in the dock writes them).
            - `characters/`: your changes to what a game character does ("Character" tab, Behaviour section, writes them).
            - `data/`: copies of the game's data files to edit ("Edit a game file" in the dock). The mod gets only what
              you changed.
            - `romfs/`: whole files, or files inside a pack (`romfs/Pack/Actor/X.pack.zs/<path in the pack>`).
            - `textures/`: your PNG or KTX2 images, named `<texture>.png` or `<file without .bntx.zs>/<texture>.png`.
            - `music/`: `<stream>.ogg` or `.wav`, replacing the game's stream of that name.
            - `mod.toml`: your own manifest, used in place of the one Forge writes.
            - `src/`: your scripts (TypeScript or JavaScript). The Scripts tab writes them; the manifest names `src/main.ts` as its entry.
            - Any other file is copied into the mod as it is.

            """);

        void Write(string name, string text)
        {
            string file = System.IO.Path.Combine(root, name);
            if (File.Exists(file)) return;
            RunJournal.Writing(file);
            File.WriteAllText(file, text);
        }
    }

    /// <param name="format">The manifest the target build reads: <see cref="LongshotManifest.Toml"/> or Json.</param>
    /// <param name="gameFiles">Whether an edit no patch can say goes into a copy of the game's file.</param>
    public static Result Collect(DumpFolder dump, string projectDir, string format, string id, bool gameFiles = false)
    {
        var files = new List<(string Path, byte[] Data)>();
        var copies = new List<GameCopy>();
        var warnings = new List<string>();
        var manifest = new ModManifest();
        var patched = new Dictionary<uint, string>();
        var flows = new HashSet<string>(StringComparer.Ordinal);
        string root = Path(projectDir);
        if (!Directory.Exists(root)) return new Result(files, manifest, warnings);

        bool current = format == LongshotManifest.Toml;
        var textures = new List<(string Path, byte[] Data)>();
        var music = new List<(string Path, byte[] Data, string Stream)>();
        files.AddRange(DataEdits.Collect(dump, root, warnings, gameFiles ? copies : null));
        // The blocks' load-time changes of actors' data (most health, attack...): patches, and copies of the actor's file
        // for what a patch cannot say, which go into a pack by Longshot's pack-member rule (the current Longshot only).
        files.AddRange(BlockTunings.Collect(dump, projectDir, warnings, gameFiles && current ? copies : null));
        Blocks.ExportWarnings(projectDir, warnings);
        Cutscenes.ExportWarnings(projectDir, warnings);
        // A script that another version of Forge made from the blocks is brought up to date before it is copied.
        try { Blocks.Refresh(projectDir); }
        catch (InvalidOperationException) { } // (blocks this Forge cannot read: their script is copied as it is)
        try { Cutscenes.Refresh(projectDir); }
        catch (InvalidOperationException) { }
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
        {
            string path = System.IO.Path.GetRelativePath(root, file).Replace('\\', '/');
            string[] parts = path.Split('/');
            string shown = $"{Folder}/{path}";
            if (parts.Any(part => part.StartsWith('.')) || parts[0] == DataEdits.Folder || path == "README.md"
                || path.EndsWith(".import", StringComparison.Ordinal)
                || path.EndsWith(".uid", StringComparison.Ordinal)) continue;
            // Written as patches below.
            if (parts.Length == 2 && parts[0] == CharacterEdits.Folder && path.EndsWith(CharacterEdits.Suffix, StringComparison.Ordinal)
                && CharacterEdits.ValidName(parts[1][..^CharacterEdits.Suffix.Length])) continue;
            if (path == ProjectFlags.FileName || path == TextEdits.FileName || (parts.Length == 2 && parts[0] == Conversations.Folder
                    && path.EndsWith(Conversations.Suffix, StringComparison.Ordinal)
                    && Conversations.ValidName(parts[1][..^Conversations.Suffix.Length]))) continue;
            if (path is LongshotManifest.Toml or LongshotManifest.Json)
            {
                if (path != format)
                {
                    warnings.Add($"{shown}: the Longshot that reads this mods folder takes {format}, so it is not used.");
                    continue;
                }
                byte[] own = File.ReadAllBytes(file);
                if (!Regex.IsMatch(Encoding.UTF8.GetString(own),
                        $"\"?id\"?\\s*[=:]\\s*[\"']{Regex.Escape(id)}[\"']"))
                    warnings.Add($"{shown}: its id is not {id}, the mod ID of this export.");
                manifest = manifest with { Own = own };
                continue;
            }
            switch (parts[0])
            {
                case "patches":
                    if (parts.Length < 2 || !path.EndsWith(".json", StringComparison.Ordinal))
                    {
                        warnings.Add($"{shown}: not exported. A patch is a .json file.");
                        continue;
                    }
                    byte[] patch = File.ReadAllBytes(file);
                    var checkedPatch = PatchCheck.Check(dump, patch);
                    foreach (string why in checkedPatch.Refused)
                        warnings.Add($"{shown}: not exported, because Longshot would refuse it: {why}");
                    foreach (string why in checkedPatch.Warnings) warnings.Add($"{shown}: {why}");
                    if (checkedPatch.Refused.Count > 0) continue;
                    if (!current && checkedPatch.Kind is "flow" or "rails")
                    {
                        warnings.Add($"{shown}: not exported. The Longshot that reads this mods folder has no "
                            + $"{checkedPatch.Kind} patches.");
                        continue;
                    }
                    files.Add(($"patches/user/{string.Join('/', parts[1..])}", patch));
                    foreach (var (hash, kind) in PatchCheck.AddedFlags(patch)) patched.TryAdd(hash, kind);
                    if (checkedPatch is { Kind: "flow", Target: { } flow }) flows.Add(flow);
                    break;
                case Conversations.Folder:
                    warnings.Add($"{shown}: not exported. This folder holds a conversation's changes, as "
                        + $"<flow>{Conversations.Suffix}.");
                    break;
                case "romfs":
                    if (parts.Length < 2) continue;
                    byte[] replaced = File.ReadAllBytes(file);
                    if (IsGames(dump, string.Join('/', parts[1..]), replaced, shown, warnings)) continue;
                    files.Add((path, replaced));
                    break;
                case "textures":
                    if (Texture(dump, parts, file, shown, warnings) is { } image) textures.Add((path, image));
                    break;
                case "music":
                    string extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
                    string stream = System.IO.Path.GetFileNameWithoutExtension(path);
                    if (parts.Length != 2 || extension is not (".ogg" or ".wav"))
                        warnings.Add($"{shown}: not exported. Music is music/<stream>.ogg or .wav.");
                    else if (!dump.Exists($"Sound/Resource/Stream/{stream}.bwav"))
                        warnings.Add($"{shown}: not exported. The game has no stream called {stream}: its streams are "
                            + "the files of Sound/Resource/Stream.");
                    else if (new FileInfo(file).Length > MusicBytes)
                        warnings.Add($"{shown}: not exported. A sound is at most 16 MB.");
                    else music.Add((path, File.ReadAllBytes(file), stream));
                    break;
                default:
                    files.Add((path, File.ReadAllBytes(file)));
                    break;
            }
        }

        var declared = ProjectFlags.Read(projectDir);
        warnings.AddRange(declared.Problems);
        var flags = new Dictionary<uint, string>(patched);
        if (ProjectFlags.Patch(dump, declared.Flags, patched, warnings) is { } added)
        {
            files.Add(added);
            foreach (var (hash, kind) in PatchCheck.AddedFlags(added.Data)) flags.TryAdd(hash, kind);
        }

        // The Game texts page's words over the game's own texts (an area's name, a screen's text).
        files.AddRange(TextEdits.Collect(dump, projectDir, tags: current, warnings));

        if (current)
        {
            var talk = ConversationExport.Collect(dump, projectDir, id, flags, flows, warnings);
            files.AddRange(talk.Files);
            foreach (var (hash, kind) in talk.Flags) flags.TryAdd(hash, kind);
            var events = CutsceneEvents.Collect(dump, projectDir, warnings);
            files.AddRange(events.Files);
            foreach (var (hash, kind) in events.Flags) flags.TryAdd(hash, kind);
        }
        else if (Conversations.Changed(projectDir).Count > 0)
            warnings.Add($"{Folder}/{Conversations.Folder}: conversation changes are not exported. The Longshot that "
                + "reads this mods folder has no flow patches.");

        // The project's changes to actors' behaviour trees go in as changed files of the actors' packs, by Longshot's
        // pack-member rule. (An earlier export wrote them as a content module, which crashed the game: see docs/formats/behaviour-and-logic.md.)
        if (CharacterEdits.Changed(projectDir).Count > 0)
        {
            if (!current)
                warnings.Add($"{Folder}/{CharacterEdits.Folder}: changes to actors are not exported. The Longshot that "
                    + "reads this mods folder does not take a file by its place in a pack.");
            else if (!gameFiles)
                warnings.Add($"{Folder}/{CharacterEdits.Folder}: changes to actors are not exported, because Use game files "
                    + "where patches cannot is off. They are written as a changed copy of the game's behaviour tree.");
            else copies.AddRange(CharacterExport.Collect(dump, projectDir, warnings));
        }

        if (!current && (textures.Count > 0 || music.Count > 0))
        {
            warnings.Add($"{Folder}: textures and music are not exported. The Longshot that reads this mods folder "
                + "has neither.");
            return new Result(files, manifest, warnings) { Copies = copies, Flags = flags };
        }
        files.AddRange(textures);
        if (textures.Count > 0) manifest = manifest with { Textures = true };
        if (music.Count > 0)
        {
            if (textures.Count > 0)
                warnings.Add($"{Folder}/music: not exported. Longshot does not let one mod hold both textures and a "
                    + "content module: export the music as a mod of its own.");
            else if (manifest.Own is not null || files.Any(file => file.Path == ContentModule))
            {
                files.AddRange(music.Select(item => (item.Path, item.Data)));
                warnings.Add($"{Folder}/music: the files are copied, but with your own manifest or {ContentModule} "
                    + "your content module has to declare them with sound().");
            }
            else
            {
                files.AddRange(music.Select(item => (item.Path, item.Data)));
                var module = new StringBuilder("// Written by Ocarina Forge from the files of mod/music.\n")
                    .Append("import { sound } from \"longshot/content\";\n\n");
                foreach (var item in music)
                    module.Append($"sound({{ replace: \"{item.Stream}\", file: \"{item.Path}\" }});\n");
                files.Add((ContentModule, new UTF8Encoding(false).GetBytes(module.ToString())));
                manifest = manifest with { Content = ContentModule };
            }
        }
        if (manifest.Textures && manifest.Own is not null
            && !Encoding.UTF8.GetString(manifest.Own).Contains("gfx.textures", StringComparison.Ordinal))
            warnings.Add($"{Folder}/{format}: add the permission gfx.textures, or Longshot ignores the textures.");
        // The user's scripts: a mod.toml of their own says what they need, else Forge's manifest names the entry module
        // and the permissions ticked in the Scripts tab.
        if (current && manifest.Own is null && ModScripts.HasEntry(projectDir))
        {
            manifest = manifest with { Entry = ModScripts.Entry, ScriptPermissions = ModScripts.Permissions(projectDir) };
        }
        else if (!current && ModScripts.HasEntry(projectDir))
            warnings.Add($"{Folder}/{ModScripts.Folder}: the scripts are copied, but the Longshot that reads this mods "
                + "folder takes only mod.json, which has no scripts.");
        return new Result(files, manifest, warnings) { Copies = copies, Flags = flags };
    }

    /// <summary>
    /// Why the mod cannot also name game files for Longshot to copy (<c>alias</c>), which needs Forge's content module,
    /// or null when it can.
    /// </summary>
    public static string? WhyNoAliases(Result overlay)
    {
        if (overlay.Manifest.Own is not null)
            return $"your own {Folder}/{LongshotManifest.Toml} would have to name Forge's content module";
        if (overlay.Manifest.Textures)
            return "Longshot does not let one mod hold both textures and a content module";
        if (overlay.Manifest.Content is null && overlay.Files.Any(file => file.Path == ContentModule))
            return $"{Folder}/{ContentModule} is your own content module, which Forge does not write into";
        return null;
    }

    /// <summary>
    /// Names game files that Longshot copies on the player's PC to other paths (<c>alias</c>), in Forge's content
    /// module, made or added to. Returns the manifest naming the module.
    /// </summary>
    public static ModManifest AddAliases(List<(string Path, byte[] Data)> files, ModManifest manifest,
        IReadOnlyList<(string From, string To)> aliases)
    {
        if (aliases.Count == 0) return manifest;
        var module = new StringBuilder();
        module.Append("\n// The game's files of the new maps, under their names: Longshot copies each from the player's own\n")
            .Append("// game, so the mod holds none of them.\n")
            .Append("import { alias } from \"longshot/content\";\n\n")
            .Append("const newMapFiles: [string, string][] = [\n");
        foreach (var (from, to) in aliases) module.Append($"  [\"{from}\", \"{to}\"],\n");
        module.Append("];\nfor (const [from, to] of newMapFiles) alias({ from, to });\n");
        return AddContent(files, manifest, module.ToString());
    }

    /// <summary>
    /// Adds declarations to Forge's content module, made or added to. Returns the manifest naming the module, or the
    /// one given when there is nothing to add.
    /// </summary>
    public static ModManifest AddContent(List<(string Path, byte[] Data)> files, ModManifest manifest, string text)
    {
        if (text.Length == 0) return manifest;
        int at = files.FindIndex(file => file.Path == ContentModule);
        var data = new UTF8Encoding(false).GetBytes(
            (at < 0 ? "// Written by Ocarina Forge.\n" : Encoding.UTF8.GetString(files[at].Data)) + text);
        if (at < 0) files.Add((ContentModule, data));
        else files[at] = (ContentModule, data);
        return manifest with { Content = ContentModule };
    }

    /// <summary>
    /// Adds a script Forge writes (<c>src/forge-pickups.ts</c>) to the mod: the entry the game starts from when the
    /// user has no script of their own, else imported by theirs (in the mod's copy of it, as the Scripts tab imports a
    /// script beside the entry). Returns the manifest with its permissions and save flags, or the one given when there
    /// is no script.
    /// </summary>
    public static ModManifest AddScript(List<(string Path, byte[] Data)> files, ModManifest manifest, string path,
        string text, IReadOnlyList<string> permissions, IReadOnlyList<string> saveFlags)
    {
        if (text.Length == 0) return manifest;
        files.RemoveAll(file => file.Path == path);
        files.Add((path, new UTF8Encoding(false).GetBytes(text)));
        int entry = manifest.Entry is null ? -1 : files.FindIndex(file => file.Path == manifest.Entry);
        if (entry >= 0)
        {
            string line = $"import \"./{System.IO.Path.GetFileName(path)}\";";
            string own = Encoding.UTF8.GetString(files[entry].Data);
            if (!own.Contains(line, StringComparison.Ordinal))
                files[entry] = (files[entry].Path, new UTF8Encoding(false).GetBytes(line + "\n" + own));
        }
        return manifest with
        {
            Entry = entry >= 0 ? manifest.Entry : path,
            ForgePermissions = [.. (manifest.ForgePermissions ?? []).Concat(permissions).Distinct()],
            SaveFlags = [.. (manifest.SaveFlags ?? []).Concat(saveFlags).Distinct()],
        };
    }

    /// <summary>Whether a replacement file is the game's own, which a mod must not hold.</summary>
    static bool IsGames(DumpFolder dump, string path, byte[] data, string shown, List<string> warnings)
    {
        string raw = System.IO.Path.Combine(dump.Romfs, path.Replace('/', System.IO.Path.DirectorySeparatorChar));
        bool same = false;
        try
        {
            if (File.Exists(raw))
                same = new FileInfo(raw).Length == data.Length && File.ReadAllBytes(raw).AsSpan().SequenceEqual(data)
                    || path.EndsWith(".zs", StringComparison.Ordinal) && dump.Read(path).AsSpan().SequenceEqual(data);
            else if (DataEdits.Find(dump, path) is { } member)
                same = member.Data.AsSpan().SequenceEqual(data);
        }
        catch (ImportException ex)
        {
            warnings.Add($"{shown}: could not be compared with the game's file. {ex.Message}");
        }
        if (same) warnings.Add($"{shown}: not exported. It is the game's own file, which a mod must not hold.");
        return same;
    }

    static byte[]? Texture(DumpFolder dump, string[] parts, string file, string shown, List<string> warnings)
    {
        string extension = System.IO.Path.GetExtension(file).ToLowerInvariant();
        if (parts.Length < 2 || extension is not (".png" or ".ktx2"))
        {
            warnings.Add($"{shown}: not exported. A texture is a .png or .ktx2 image.");
            return null;
        }
        if (new FileInfo(file).Length > ImageBytes)
        {
            warnings.Add($"{shown}: not exported. An image is at most 64 MB.");
            return null;
        }
        byte[] data = File.ReadAllBytes(file);
        if (extension == ".png")
        {
            if (data.Length < 33 || !data.AsSpan(0, 8).SequenceEqual((ReadOnlySpan<byte>)
                    [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]))
            {
                warnings.Add($"{shown}: not exported. It is not a PNG image.");
                return null;
            }
            uint width = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(16)),
                height = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(20));
            if (width is 0 or > 8192 || height is 0 or > 8192 || data[28] != 0
                || (data[24] == 16 && Math.Max(width, height) > 4096))
            {
                warnings.Add($"{shown}: not exported. A PNG is at most 8192 pixels a side (4096 with 16 bits a "
                    + "channel), and not interlaced.");
                return null;
            }
        }
        // The game's textures are named by their file, or by their name alone when one file has it.
        string name = System.IO.Path.GetFileNameWithoutExtension(file);
        string[] candidates = parts.Length == 2
            ? [$"Tex/{name}.bntx.zs", $"Tex/{name}/{name}.bntx.zs"]
            : [string.Join('/', parts[1..^1]) + ".bntx.zs"];
        if (candidates.FirstOrDefault(dump.Exists) is not { } found)
        {
            warnings.Add($"{shown}: Forge could not find the game's texture it replaces, so check the name in "
                + "Longshot's log.");
            return data;
        }
        if (parts.Length > 2)
        {
            try
            {
                if (!BntxReader.Read(dump.Read(found)).Any(texture =>
                        texture.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    warnings.Add($"{shown}: {found} has no texture called {name}.");
            }
            catch (ImportException ex)
            {
                warnings.Add($"{shown}: {found} could not be read to check the name. {ex.Message}");
            }
        }
        return data;
    }
}
