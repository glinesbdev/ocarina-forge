using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What a mod's manifest has to say for the files the mod holds.</summary>
/// <param name="Own">The user's own manifest, used in place of one Forge writes.</param>
/// <param name="Textures">The mod is a texture pack.</param>
/// <param name="Content">The content module the manifest names: the one Forge wrote, or null.</param>
/// <param name="Entry">The module of the user's own script the game starts from, or null.</param>
/// <param name="ScriptPermissions">What the user's scripts ask the player for.</param>
/// <param name="ForgePermissions">What the scripts Forge writes ask the player for (<see cref="ModOverlay.AddScript"/>).</param>
/// <param name="SaveFlags">The switches Forge's scripts keep with the save (mod.toml's <c>saveFlags</c>).</param>
/// <param name="OwnRead">What <paramref name="Own"/> says, when it is a <c>mod.toml</c>: the mod's copy gets what Forge's parts need.</param>
/// <param name="Theirs">The user's own content module, which Forge's imports: a mod has one, so theirs runs through it. Or null.</param>
/// <param name="Requires">The features of Longshot's that a part of the mod cannot do without, beside what <see cref="LongshotNeeds.Of"/> reads from the files.</param>
/// <param name="Longshot">What the mod asks of the Longshot that runs it. An export fills it in once it has all the files.</param>
/// <param name="Module">Where Forge's content module goes: another file than <see cref="ModOverlay.ContentModule"/> when the user has that one.</param>
public sealed record ModManifest(byte[]? Own = null, bool Textures = false, string? Content = null,
    string? Entry = null, IReadOnlyList<string>? ScriptPermissions = null,
    IReadOnlyList<string>? ForgePermissions = null, IReadOnlyList<string>? SaveFlags = null,
    OwnManifest? OwnRead = null, string? Theirs = null, string Module = ModOverlay.ContentModule,
    IReadOnlyList<string>? Requires = null, LongshotNeeds? Longshot = null)
{
    public IReadOnlyList<string> Permissions =>
        [.. (Textures ? ["gfx.textures"] : Content is null ? Array.Empty<string>() : ["content.add"])
            .Concat(Entry is null && Theirs is null ? [] : ScriptPermissions ?? [])
            .Concat(ForgePermissions ?? [])
            .Distinct().Order(StringComparer.Ordinal)];

    /// <summary>The id Longshot knows the mod by, of which it makes the names of its actors: the author's own manifest's, or the one it is exported under.</summary>
    public string IdOr(string exported) => OwnRead?.Id ?? exported;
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

    /// <summary>Forge's content module in a mod whose author has <see cref="ContentModule"/> already.</summary>
    public const string OtherContentModule = "src/forge-content-lines.ts";
    const long ImageBytes = 64L << 20;

    public sealed record Result(List<(string Path, byte[] Data)> Files, ModManifest Manifest, List<string> Warnings)
    {
        /// <summary>Copies of the game's data files, for the edits no patch can say.</summary>
        public List<GameCopy> Copies { get; init; } = [];

        /// <summary>The flags the mod adds, by the hash of their names, with their kind.</summary>
        public Dictionary<uint, string> Flags { get; init; } = [];

        /// <summary>The mod's own conversations (<see cref="ModBuild.Talks"/>).</summary>
        public Dictionary<string, string> Talks { get; init; } = [];

        /// <summary>The author's swords and shields that are handed to Link in one (<see cref="ModBuild.HeldUp"/>).</summary>
        public SortedSet<string> HeldUp { get; init; } = [];
    }

    public static string Path(string projectDir) => System.IO.Path.Combine(projectDir, Folder);

    /// <summary>The files in a folder and below it, each with its path from there, in an order that is the same on every system.</summary>
    public static IEnumerable<(string Path, string File)> Sorted(string folder, string pattern) =>
        Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories)
            .Select(file => (Path: System.IO.Path.GetRelativePath(folder, file).Replace('\\', '/'), File: file))
            .OrderBy(file => file.Path, StringComparer.Ordinal);

    /// <summary>Makes the folder and its parts, with a note on each. Files that are there stay.</summary>
    public static void Create(string projectDir)
    {
        string root = Path(projectDir);
        foreach (string part in ModFiles.Hidden) Directory.CreateDirectory(System.IO.Path.Combine(root, part));
        ModFiles.Show(projectDir);
        Write("README.md", """
            # Files of your mod

            An export (Project > Export) puts what is here into the mod. Put only your own work here: a mod never holds the
            game's files, or images made from them.

            Godot's FileSystem dock shows this folder, and a double click opens a file in the Forge editor it belongs to.
            It does not show `patches/`, `data/`, `romfs/`, `textures/` and `music/`: a file `.gdignore` in each keeps
            Godot from importing what they hold. Use your computer's own file manager for those.

            - `patches/`: Longshot typed patches (`*.json`): `flow`, `flags`, `ops`, `rows`, `placements`, `texts`, `rails`.
            - `flags.json`: the on/off and number flags your mod adds ("Flags" in the dock writes it).
            - `flows/`: your changes to the game's conversations (the Forge tab writes them).
            - `talks/`: conversations of your own (the Forge tab writes them).
            - `quests/`: quests of your own (the Inspector writes them).
            - `characters/`: your changes to what a game character does ("Character" tab, Behaviour section, writes them).
            - `data/`: copies of the game's data files to edit ("Edit a game file" in the dock). The mod gets only what
              you changed.
            - `romfs/`: whole files, or files inside a pack (`romfs/Pack/Actor/X.pack.zs/<path in the pack>`).
            - `textures/`: your PNG or KTX2 images, named `<texture>.png` or `<file without .bntx.zs>/<texture>.png`.
            - `music/`: `<stream>.ogg`, `.wav` or `.mp3`, replacing the game's stream of that name.
            - `mod.toml`: your own manifest, used in place of the one Forge writes. The mod's copy of it also gets what
              Forge's parts of the mod need, and the export says what. This file is never changed.
            - `src/`: your scripts (TypeScript or JavaScript). The Forge tab writes them; the manifest names `src/main.ts` as its entry.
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
        bool current = format == LongshotManifest.Toml;
        var mod = new ModBuild(dump, projectDir, id, current, files, warnings) { Copies = gameFiles ? copies : null };
        var patched = new Dictionary<uint, string>();
        var flows = new HashSet<string>(StringComparer.Ordinal);
        string root = Path(projectDir);
        if (!Directory.Exists(root)) return new Result(files, mod.Manifest, warnings);

        var textures = new List<(string Path, byte[] Data)>();
        ModParts.Add(mod, ModTurn.BeforeOwnFiles);
        Blocks.ExportWarnings(projectDir, warnings);
        Cutscenes.ExportWarnings(projectDir, warnings);
        OwnScreens.ExportWarnings(projectDir, warnings);
        // A script that another version of Forge made from the blocks is brought up to date before it is copied.
        try { Blocks.Refresh(projectDir); }
        catch (InvalidOperationException) { } // (blocks this Forge cannot read: their script is copied as it is)
        try { Cutscenes.Refresh(projectDir); }
        catch (InvalidOperationException) { }
        try { TriggerAreas.Refresh(projectDir); }
        catch (InvalidOperationException) { }
        try { PlacedSounds.Refresh(projectDir); }
        catch (InvalidOperationException) { }
        try { OwnScreens.Refresh(projectDir); }
        catch (InvalidOperationException ex) { warnings.Add(ex.Message); }
        OwnQuestScript.Refresh(projectDir);
        NewGameScript.Refresh(projectDir);
        OwnTalkScript.Refresh(projectDir);
        KeptFlags.Refresh(projectDir);
        OwnItemEvents.Refresh(projectDir);
        foreach (var (path, file) in Sorted(root, "*"))
        {
            string[] parts = path.Split('/');
            string shown = $"{Folder}/{path}";
            if (ModFiles.IsSideFile(path) || parts[0] == DataEdits.Folder || path == "README.md") continue;
            // Written as patches below.
            if (parts.Length == 2 && parts[0] == CharacterEdits.Folder && path.EndsWith(CharacterEdits.Suffix, StringComparison.Ordinal)
                && CharacterEdits.ValidName(parts[1][..^CharacterEdits.Suffix.Length])) continue;
            if (path == ProjectFlags.FileName || path == TextEdits.FileName || path == NewGame.FileName || (parts.Length == 2 && parts[0] == Conversations.Folder
                    && path.EndsWith(Conversations.Suffix, StringComparison.Ordinal)
                    && Conversations.ValidName(parts[1][..^Conversations.Suffix.Length]))) continue;
            if (OwnTalks.IdOf(path) is not null || OwnQuests.IdOf(path) is not null || Shops.IdOf(path) is not null) continue;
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
                mod.Manifest = mod.Manifest with { Own = own };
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
                case OwnTalks.Folder:
                    warnings.Add($"{shown}: not exported. This folder holds your own conversations, as <name>{OwnTalks.Suffix}, with "
                        + $"a name of letters and digits, a letter first, at most {OwnIds.Longest}.");
                    break;
                case OwnQuests.Folder:
                    warnings.Add($"{shown}: not exported. This folder holds your own quests, as <name>{OwnQuests.Suffix}, with "
                        + $"a name of letters and digits, a letter first, at most {OwnIds.Longest}.");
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
                case MusicPart.Folder:
                    // (what can be used is added after the conversations)
                    if (MusicPart.Problem(dump, path) is { } unusable) warnings.Add($"{shown}: not exported. {unusable}");
                    break;
                default:
                    byte[] other = File.ReadAllBytes(file);
                    if (GameIcons.Is(other)) warnings.Add($"{shown}: not exported. {char.ToUpperInvariant(GameIcons.NotYours[0])}{GameIcons.NotYours[1..]}.");
                    else if (GameFonts.Is(projectDir, other)) warnings.Add($"{shown}: not exported. It is one of the game's own fonts, which a mod must not hold. Longshot writes a mod's texts with them without it.");
                    else files.Add((path, other));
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

        if (current) foreach (var (flag, _) in OwnQuests.Conditions(projectDir)) flags.TryAdd(Murmur3.Hash32(flag), "bool");
        ModParts.Add(mod, ModTurn.AfterOwnFiles);

        if (current)
        {
            var talk = ConversationExport.Collect(dump, projectDir, id, flags, flows, warnings, mod);
            files.AddRange(talk.Files);
            foreach (var (hash, kind) in talk.Flags) flags.TryAdd(hash, kind);
            var events = CutsceneEvents.Collect(dump, projectDir, warnings);
            files.AddRange(events.Files);
            foreach (var (hash, kind) in events.Flags) flags.TryAdd(hash, kind);
        }
        else if (Conversations.Changed(projectDir).Count > 0)
            warnings.Add($"{Folder}/{Conversations.Folder}: conversation changes are not exported. The Longshot that "
                + "reads this mods folder has no flow patches.");

        if (current && textures.Count > 0)
        {
            files.AddRange(textures);
            mod.Manifest = mod.Manifest with { Textures = true };
        }
        if (current) mod.Manifest = Modules(files, mod.Manifest, warnings);
        ModParts.Add(mod, ModTurn.AfterTalk);
        if (!current && (textures.Count > 0 || OwnMusic.All(projectDir).Count > 0))
        {
            warnings.Add($"{Folder}: textures and music are not exported. The Longshot that reads this mods folder "
                + "has neither.");
            return new Result(files, mod.Manifest, warnings) { Copies = copies, Flags = flags, Talks = mod.Talks, HeldUp = mod.HeldUp };
        }
        if (mod.Manifest.Textures && mod.Manifest.Own is not null
            && !Encoding.UTF8.GetString(mod.Manifest.Own).Contains("gfx.textures", StringComparison.Ordinal))
            warnings.Add($"{Folder}/{format}: add the permission gfx.textures, or Longshot ignores the textures.");
        // The user's scripts: a mod.toml of their own says what they need, else Forge's manifest names the entry module
        // and the permissions ticked in the Forge tab.
        if (current) mod.Manifest = Scripts(projectDir, files, mod.Manifest, warnings);
        else if (!current && ModScripts.HasEntry(projectDir))
            warnings.Add($"{Folder}/{ModScripts.Folder}: the scripts are copied, but the Longshot that reads this mods "
                + "folder takes only mod.json, which has no scripts.");
        return new Result(files, mod.Manifest, warnings) { Copies = copies, Flags = flags, Talks = mod.Talks, HeldUp = mod.HeldUp };
    }

    const string NoRoom = "Longshot does not let one mod hold both textures and a content module";

    /// <summary>
    /// The content modules of a mod for a current Longshot: the user's own, and where Forge's goes. A manifest of theirs
    /// says which file is theirs; without one it is <see cref="ContentModule"/>, the name Forge would write.
    /// </summary>
    static ModManifest Modules(List<(string Path, byte[] Data)> files, ModManifest manifest, List<string> warnings)
    {
        bool Has(string path) => files.Any(file => file.Path == path);
        string? theirs = null;
        if (manifest.Own is { } own)
        {
            var read = new OwnManifest(own);
            manifest = manifest with { OwnRead = read };
            if (read.Problem is { } problem)
                warnings.Add($"{OwnManifest.Shown}: Forge does not understand it ({problem}), so it is copied as it is, with nothing of Forge's added.");
            theirs = read.Content;
            if (theirs is not null && !Has(theirs))
            {
                warnings.Add($"{OwnManifest.Shown}: it names the content module {theirs}, which {Folder}/ does not have.");
                theirs = null;
            }
        }
        else if (Has(ContentModule))
        {
            theirs = ContentModule;
            if (manifest.Textures) warnings.Add($"{Folder}/{ContentModule}: your content module is copied but does not run: {NoRoom}.");
        }
        string module = ContentModule;
        for (int i = 1; Has(module); i++) module = i == 1 ? OtherContentModule : OtherContentModule.Replace(".ts", $"-{i}.ts");
        return manifest with { Theirs = manifest.Textures ? null : theirs, Module = module };
    }

    /// <summary>
    /// The scripts of a mod for a current Longshot. With a manifest of the user's own, the scripts Forge generated get the
    /// permissions they need and it does not ask for; what the user's own scripts seem to need, and what the user took back
    /// in the Forge tab, is only said.
    /// </summary>
    internal static ModManifest Scripts(string projectDir, IReadOnlyList<(string Path, byte[] Data)> files, ModManifest manifest,
        List<string> warnings)
    {
        if (manifest.Own is null)
        {
            bool entry = ModScripts.HasEntry(projectDir);
            return entry || manifest.Theirs is not null
                ? manifest with { Entry = entry ? ModScripts.Entry : null, ScriptPermissions = ModScripts.Permissions(projectDir) } : manifest;
        }
        if (manifest.OwnRead is { Problem: null, Entry: null } && ModScripts.HasEntry(projectDir))
            warnings.Add($"{OwnManifest.Shown}: it has no entry, so {ModScripts.Entry} does not run, nor the blocks and cutscenes it imports. "
                + $"Add entry = \"{ModScripts.Entry}\".");
        if (manifest.OwnRead is not { Problem: null, Entry: { } start } own) return manifest;
        var needed = new List<string>();
        var declined = ModScripts.Declined(projectDir);
        foreach (var (path, code) in OwnContent.Reached(files, start))
        {
            bool forges = GeneratedScripts.Has(path);
            var asks = new List<string>();
            foreach (string permission in ModScripts.Detect(code).Except(own.Permissions))
                if (own.OptionalPermissions.Contains(permission))
                {
                    if (forges) warnings.Add($"{OwnManifest.Shown}: {path} needs {permission}, which is in optionalPermissions: "
                        + "it does not work until the player allows it.");
                }
                else if (!forges || declined.Contains(permission) || own.Local && OwnManifest.Shared.Contains(permission)) asks.Add(permission);
                else if (!needed.Contains(permission)) needed.Add(permission);
            if (asks.Count > 0)
                warnings.Add($"{OwnManifest.Shown}: {path} seems to need {string.Join(", ", asks)}, which the permissions there do not have"
                    + (!forges ? "." : own.Local && asks.Any(OwnManifest.Shared.Contains)
                        ? ". Forge does not add what a mod with multiplayer = \"local\" cannot ask for (write \"all\" or \"host\")."
                        : ". Forge does not add what you took back in the Forge tab."));
        }
        return manifest with { Entry = start, ForgePermissions = needed };
    }

    /// <summary>
    /// Why the mod cannot also name game files for Longshot to copy (<c>alias</c>), or anything else that needs Forge's
    /// content module, or null when it can.
    /// </summary>
    public static string? WhyNoAliases(Result overlay) => WhyNoContent(overlay.Manifest);

    static string? WhyNoContent(ModManifest manifest) => manifest.Textures ? NoRoom
        // (a mod.toml that was not read is one Forge adds nothing to)
        : manifest.Own is null ? null : manifest.OwnRead is { } own ? own.WhyNoContent : $"Forge cannot add to your own {OwnManifest.Shown}";

    /// <summary>
    /// Why the mod cannot have a script of Forge's beside the user's (<see cref="AddScript"/>) that asks for these
    /// permissions, or null when it can.
    /// </summary>
    public static string? WhyNoScript(Result overlay, IReadOnlyList<string> permissions) => WhyNoScript(overlay.Files, overlay.Manifest, permissions);

    /// <param name="files">The mod's files so far, with the author's own.</param>
    /// <param name="manifest">What the mod's manifest says so far.</param>
    public static string? WhyNoScript(IReadOnlyList<(string Path, byte[] Data)> files, ModManifest manifest, IReadOnlyList<string> permissions) =>
        WhyNoContent(manifest) is { } why ? why
        : manifest.OwnRead is not { } own ? null
        : own.Entry is { } entry && !files.Any(file => file.Path == entry)
            ? $"your own {OwnManifest.Shown} names the entry {entry}, which {Folder}/ does not have"
        : own.OptionalPermissions.Intersect(permissions).ToList() is { Count: > 0 } optional
            ? $"your own {OwnManifest.Shown} has {string.Join(", ", optional)} in optionalPermissions, and Forge's script needs it in permissions" : null;

    /// <summary>
    /// The manifest with nothing more to come, and a line for the user on what of their own is run or added to: their
    /// content module, and the mod's copy of their <c>mod.toml</c>.
    /// </summary>
    public static ModManifest Finish(ModManifest manifest, List<string> warnings)
    {
        if (manifest.Theirs is { } theirs && manifest.Own is null)
        {
            warnings.Add($"{Folder}/{theirs}: your own content module runs in the mod (an earlier Forge only copied it)"
                + (manifest.Content is null ? "." : $". Forge's own lines are in {manifest.Content}, which runs yours first."));
            manifest = manifest with { Content = manifest.Content ?? theirs };
        }
        var added = new List<string>();
        manifest.OwnRead?.With(manifest, added);
        if (added.Count > 0)
            warnings.Add($"{OwnManifest.Shown}: the mod's copy also has what Forge's parts need: {string.Join("; ", added)}. Your own file is not changed.");
        return manifest;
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
    /// <param name="text">Imports, and declarations that each start a line and end one: <c>sound({ ... });</c>.</param>
    /// <param name="first">The module's first line, when it is made now.</param>
    public static ModManifest AddContent(List<(string Path, byte[] Data)> files, ModManifest manifest, string text,
        string first = "// Written by Ocarina Forge.\n")
    {
        if (text.Length == 0) return manifest;
        int at = files.FindIndex(file => file.Path == manifest.Module);
        if (manifest.Theirs is { } theirs)
        {
            // (Longshot refuses the second declaration of one thing, and one refused is the end of the whole module)
            text = Declaration.Replace(text, "$1add(() => $2);");
            first += $$"""
                // Your own content module runs first. What it declares is yours: a line of Forge's for the same thing is left
                // out, and the log says so.
                {{OwnContent.Import(manifest.Module, theirs)}}
                import log from "longshot/log";

                function add(line: () => unknown) {
                  try {
                    line();
                  } catch (error) {
                    log.warn(`Ocarina Forge: a line of its content module is left out: ${error}`);
                  }
                }

                """.ReplaceLineEndings("\n");
        }
        var data = new UTF8Encoding(false).GetBytes((at < 0 ? first : Encoding.UTF8.GetString(files[at].Data)) + text);
        if (at < 0) files.Add((manifest.Module, data));
        else files[at] = (manifest.Module, data);
        return manifest with { Content = manifest.Module };
    }

    /// <summary>A declaration in what Forge writes for its content module, one a line or over several, and a loop before it.</summary>
    static readonly Regex Declaration = new(@"^(for \([^\n]*?\) )?(\w+\(\{.*?\}\));$", RegexOptions.Multiline | RegexOptions.Singleline);

    /// <summary>
    /// Adds a script Forge writes (<c>src/forge-pickups.ts</c>) to the mod: the entry the game starts from when the
    /// user has no script of their own, else imported by theirs (in the mod's copy of it, as the Forge tab imports a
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
            string line = OwnContent.Import(manifest.Entry!, path);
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
        if (GameIcons.Is(data))
        {
            warnings.Add($"{shown}: not exported. {char.ToUpperInvariant(GameIcons.NotYours[0])}{GameIcons.NotYours[1..]}.");
            return null;
        }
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
