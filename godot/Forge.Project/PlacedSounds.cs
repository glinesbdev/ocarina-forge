using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A sound with a place in a map, in the map's metres.</summary>
/// <param name="Name">Its node's, by which a script plays it.</param>
/// <param name="Map">The map by the game's own name for it.</param>
/// <param name="Source">The author's file (<c>res://</c>).</param>
/// <param name="Volume">1 is as the file has it.</param>
/// <param name="Near">Heard at its full volume up to so far from the camera.</param>
/// <param name="Far">Not heard from so far on.</param>
/// <param name="Starts">It plays as the map opens. Else a script has to play it.</param>
/// <param name="Seconds">How long the file is.</param>
public sealed record PlacedSound(string Name, string Map, double X, double Y, double Z, string Source, double Volume, double Pitch,
    double Near, double Far, bool Loops, bool Starts, double Seconds);

/// <summary>
/// The sounds with a place in the project's maps. They are nodes in the maps' scenes, Godot's own <c>AudioStreamPlayer3D</c>;
/// what is kept here is a list of them, which the editor writes as it saves a map. From the list comes
/// <see cref="Generated"/>, a script that plays them where they are and stops them as the map is left.
/// </summary>
public static class PlacedSounds
{
    public const string Folder = ".sounds", FileName = "main.json", Generated = "sounds.generated.ts";
    public const string Marker = "// Written by Ocarina Forge from the sounds in your maps. Do not edit: change them in the maps.";
    public const int Format = 1;

    /// <summary>Longshot's own limits (<c>longshot/audio</c>).</summary>
    public const double Loudest = 2, LowestPitch = 0.25, HighestPitch = 4, Nearest = 0.1, Farthest = 10000;
    public const int MostVoices = 32, MostStreamed = 8;
    const int MostBytes = 16 << 20, MostStreamedBytes = 32 << 20;

    /// <summary>From so many seconds on, an .ogg file is read as it plays, as whole ones share 32 MB.</summary>
    internal const double Long = 20;

    static readonly JsonSerializerOptions Json = new()
        { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    sealed record Placed(string Scene, List<PlacedSound> Sounds);

    /// <param name="Written">The hash of the script as Forge last wrote it, which tells whether it was changed by hand.</param>
    sealed record Kept(int Format, List<Placed> Scenes, string? Written = null);

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, FileName);
    static string ScriptPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), Generated);

    /// <summary>
    /// How near and how far a sound is heard, of what Godot has for it. Godot's grows quieter with the distance as Longshot's
    /// does, but without an end when it has none set, where Longshot needs one: ten times as far as it is at its loudest,
    /// where a tenth is left of it.
    /// </summary>
    /// <param name="unit">Godot's Unit Size.</param>
    /// <param name="most">Godot's Max Distance, or 0 for none.</param>
    public static (double Near, double Far) Distances(double unit, double most)
    {
        double far = Math.Clamp(most > 0 ? most : 10 * unit, 2 * Nearest, Farthest);
        return (Math.Clamp(unit, Nearest, 0.9 * far), far);
    }

    /// <summary>Why a file cannot be played in the game, in words that follow its name; null when it can.</summary>
    public static string? NotPlayed(string source) => source.Length == 0 ? "it has no sound. Drag one of your files onto Stream"
        : !source.StartsWith("res://", StringComparison.Ordinal) || source.Contains("::", StringComparison.Ordinal) ? "its sound is not a file of the project. Save it as one, or choose a .wav, .ogg or .mp3 file"
        : !OwnMusic.IsSound(source) ? $"{System.IO.Path.GetFileName(source)} is of a kind that is not played in the game. Use a .wav, .ogg or .mp3 file" : null;

    /// <summary>The path a file has in the mod: its own in the project, below a folder that no other file of the mod is in.</summary>
    public static string InMod(string source)
    {
        string path = source.StartsWith("res://", StringComparison.Ordinal) ? source["res://".Length..] : source;
        // An .mp3 file is made into a .wav one, as Longshot reads no other kinds than that and .ogg.
        if (!path.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase)) path = path[..^System.IO.Path.GetExtension(path).Length] + ".wav";
        return "sounds/maps/" + string.Join('/', path.Split('/').Select(ProjectPaths.Safe));
    }

    static bool Streamed(PlacedSound sound) => sound.Seconds >= Long && InMod(sound.Source).EndsWith(".ogg", StringComparison.OrdinalIgnoreCase);

    /// <exception cref="InvalidOperationException">The list is there and is not one this Forge can read.</exception>
    public static List<PlacedSound> Read(string projectDir) => [.. ReadKept(projectDir).Scenes.SelectMany(scene => scene.Sounds)];

    /// <summary>The scenes that have sounds in the list.</summary>
    /// <exception cref="InvalidOperationException">The list is there and is not one this Forge can read.</exception>
    public static List<string> Scenes(string projectDir) => [.. ReadKept(projectDir).Scenes.Select(scene => scene.Scene)];

    /// <summary>The sounds' names, each once: what a list to choose from shows. None when the list cannot be read.</summary>
    public static List<string> Names(string projectDir)
    {
        try { return [.. Read(projectDir).Select(sound => sound.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)]; }
        catch (InvalidOperationException) { return []; }
    }

    static Kept ReadKept(string projectDir)
    {
        string file = Path(projectDir);
        if (!File.Exists(file)) return new Kept(Format, []);
        Kept? kept;
        try { kept = JsonSerializer.Deserialize<Kept>(File.ReadAllText(file), Json); }
        catch (JsonException ex) { throw new InvalidOperationException($"mod/{Folder}/{FileName} could not be read: {ex.Message}"); }
        if (kept?.Scenes is null || kept.Scenes.Any(scene => scene?.Sounds is null || scene.Sounds.Any(sound => sound?.Name is null || sound.Map is null || sound.Source is null)))
            throw new InvalidOperationException($"mod/{Folder}/{FileName} is not a list of sounds.");
        if (kept.Format > Format) throw new InvalidOperationException($"mod/{Folder}/{FileName} was written by a newer Forge (format {kept.Format}).");
        return kept;
    }

    /// <summary>Keeps the sounds of one scene in place of the ones it had, and writes the script. A scene that is gone has none.</summary>
    /// <returns>What the author is told: what was left out, and what the game will not do.</returns>
    public static List<string> Put(string projectDir, string scene, IReadOnlyList<PlacedSound> sounds)
    {
        var kept = ReadKept(projectDir);
        var said = new List<string>();
        var whole = new List<PlacedSound>();
        foreach (var sound in sounds)
            if (NotPlayed(sound.Source) is { } why) said.Add($"The sound {sound.Name} in {scene} is not in the mod: {why}.");
            else whole.Add(sound);
        var scenes = kept.Scenes.Where(item => item.Scene != scene).ToList();
        if (whole.Count > 0) scenes.Add(new Placed(scene, whole));
        scenes.Sort((one, other) => string.CompareOrdinal(one.Scene, other.Scene));
        if (scenes.Count == 0 && kept.Scenes.Count == 0) return said;
        if (!Write(projectDir, kept with { Scenes = scenes }))
            said.Add($"{ModScripts.Folder}/{Generated} was changed by hand, so it was not overwritten and the game does not have these sounds. Delete it to have Forge write it again.");
        foreach (var map in scenes.SelectMany(item => item.Sounds).Where(sound => sound.Starts).GroupBy(sound => sound.Map))
        {
            if (whole.All(sound => sound.Map != map.Key)) continue;
            if (map.Count() > MostVoices) said.Add($"{map.Key} has {map.Count()} sounds that start with it, and a mod can play {MostVoices} at once: the others are not heard.");
            if (map.Count(Streamed) > MostStreamed)
                said.Add($"{map.Key} has {map.Count(Streamed)} sounds of {Long:0} seconds or more that start with it, and a mod can play {MostStreamed} so long ones at once: the others are not heard.");
        }
        return said;
    }

    /// <summary>
    /// Writes the script when something imports it and it is not there, since a script that is not there stops the whole mod,
    /// or when another version of Forge wrote it. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir, bool needed = false)
    {
        string script = ScriptPath(projectDir);
        if (!File.Exists(script) && !needed) return false;
        var kept = ReadKept(projectDir);
        return (!File.Exists(script) || File.ReadAllText(script) != Compile(All(kept))) && Write(projectDir, kept);
    }

    static List<PlacedSound> All(Kept kept) => [.. kept.Scenes.SelectMany(scene => scene.Sounds)];

    static bool Write(string projectDir, Kept kept)
    {
        string script = ScriptPath(projectDir), code = Compile(All(kept));
        bool there = File.Exists(script), mine = Blocks.ChangedByHand(script, Marker, kept.Written);
        if (!mine) Put(script, code);
        Put(Path(projectDir), JsonSerializer.Serialize(kept with { Format = Format, Written = mine ? kept.Written : Blocks.Hash(code) }, Json).ReplaceLineEndings("\n") + "\n");
        if (mine) return false;
        // (who takes the import out of the entry module has done so on purpose, so it is only put there with a new script)
        if (!there && kept.Scenes.Count > 0) ModScripts.AddImported(projectDir, Generated);
        else if (ModScripts.HasEntry(projectDir)) ModScripts.AddNeeded(projectDir);
        return true;
    }

    static void Put(string file, string text)
    {
        if (File.Exists(file) && File.ReadAllText(file) == text) return;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        File.WriteAllText(file, text);
    }

    // ---- the files ----

    /// <summary>
    /// Where the .wav file made of one is kept, for one that the game's scripts cannot read as it is; null when it can go
    /// into the mod as it is, or is not there.
    /// </summary>
    public static string? Made(string projectDir, string source)
    {
        var piece = new OwnPiece("", source, OwnMusic.Disk(projectDir, source), true);
        if (!File.Exists(piece.File) || AsItIs(piece.File)) return null;
        return OwnMusic.Made(projectDir, piece, 0) is { } path ? System.IO.Path.Combine(Cache(projectDir), System.IO.Path.GetFileNameWithoutExtension(path) + ".wav") : null;
    }

    static string Cache(string projectDir) => System.IO.Path.Combine(projectDir, ".ocarina", "sounds");

    static bool AsItIs(string file)
    {
        switch (System.IO.Path.GetExtension(file).ToLowerInvariant())
        {
            case ".ogg": return true;
            case ".wav": break;
            default: return false;
        }
        // (what a file is stands at its start; a sound's samples are not read for it)
        using var stream = File.OpenRead(file);
        var start = new byte[(int)Math.Min(stream.Length, 1 << 16)];
        stream.ReadExactly(start);
        return WavFile.IsPlain(start);
    }

    /// <summary>Forgets what was made of sounds that no map has any more.</summary>
    public static void Tidy(string projectDir, IReadOnlyCollection<string> used)
    {
        string folder = Cache(projectDir);
        if (!Directory.Exists(folder)) return;
        var keep = used.SelectMany(path => new[] { path, OwnMusic.Why(path) }).Select(System.IO.Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(folder).Where(file => !keep.Contains(System.IO.Path.GetFileName(file))).ToList())
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The file for the mod, or null with why there is none.</summary>
    internal static byte[]? Data(string projectDir, PlacedSound sound, out string? why)
    {
        string file = OwnMusic.Disk(projectDir, sound.Source);
        why = null;
        if (!File.Exists(file)) { why = "the file is not there"; return null; }
        if (!AsItIs(file))
        {
            if (Made(projectDir, sound.Source) is not { } made) { why = "Godot has not imported it as a sound yet. Open the project in Godot once"; return null; }
            if (!File.Exists(made)) { why = OwnMusic.WhyNotMade(made); return null; }
            file = made;
        }
        bool streamed = Streamed(sound);
        long size = new FileInfo(file).Length, most = streamed ? MostStreamedBytes : MostBytes;
        if (size <= most) return File.ReadAllBytes(file);
        why = $"it is {size >> 20} MB as the game's scripts read it, and they play files up to {most >> 20} MB. " + (streamed ? "Make it shorter" : "Save it as an .ogg file");
        return null;
    }

    // ---- the script ----

    /// <summary>
    /// The script: the sounds that start with their map do, and all of them stop as the map goes. <c>sounds.play(name)</c>,
    /// <c>sounds.stop(name)</c> and <c>sounds.isPlaying(name)</c> are for the others.
    /// </summary>
    public static string Compile(IReadOnlyCollection<PlacedSound> sounds)
    {
        static string Number(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture) is var text && text == "-0" ? "0" : text;
        static string Quote(string text) => JsonSerializer.Serialize(text);
        static string Yes(bool value) => value ? "true" : "false";
        var list = new StringBuilder();
        foreach (var sound in sounds)
            list.Append($"  {{ name: {Quote(sound.Name)}, map: {Quote(sound.Map)}, file: {Quote(InMod(sound.Source))}, at: {{ x: {Number(sound.X)}, y: {Number(sound.Y)}, z: {Number(sound.Z)} }}, ")
                .Append($"options: {{ volume: {Number(Math.Clamp(sound.Volume, 0, Loudest))}, pitch: {Number(Math.Clamp(sound.Pitch, LowestPitch, HighestPitch))}, near: {Number(sound.Near)}, far: {Number(sound.Far)}, loop: {Yes(sound.Loops)} }}, ")
                .Append($"starts: {Yes(sound.Starts)}, long: {Yes(Streamed(sound))} }},\n");
        // (a mod whose maps have no sounds any more does not ask to play any)
        return Marker + "\n" + (sounds.Count == 0 ? None : Code.Replace("//SOUNDS\n", list.ToString()));
    }

    const string None = """
        export const sounds = {
          play(name: string): void {},
          stop(name: string): void {},
          isPlaying(name: string): boolean { return false; },
        };

        """;

    const string Code = """
        // In a script: import { sounds } from "./sounds.generated.ts"; then sounds.play("Bell");
        import audio, { type Sound, type Voice } from "longshot/audio";
        import { state, update } from "longshot/game";
        import log from "longshot/log";

        /** A sound and where it is, in the map's metres. */
        type Placed = {
          name: string; map: string; file: string; at: { x: number; y: number; z: number };
          options: { volume: number; pitch: number; near: number; far: number; loop: boolean };
          starts: boolean; long: boolean;
        };

        const placed: readonly Placed[] = [
        //SOUNDS
        ];

        // What the map Link is in has loaded, and what of it plays. What the one before it had is let go a frame later, once it is silent.
        const files = new Map<string, Sound>(), voices = new Map<Placed, Voice>();
        const old: Sound[] = [];
        let where = "";

        function start(one: Placed): void {
          try {
            let file = files.get(one.file);
            if (!file) {
              file = one.long ? audio.load(one.file, { stream: true }) : audio.load(one.file);
              files.set(one.file, file);
            }
            voices.get(one)?.stop();
            voices.set(one, file.playAt(one.at, one.options));
          } catch (error) { log.error(`The sound "${one.name}" of the map: ${error}`); }
        }

        function leave(): void {
          for (const voice of voices.values()) voice.stop();
          voices.clear();
          old.push(...files.values());
          files.clear();
        }

        if (placed.length > 0) update.on(() => {
          const game = state(), map = game.mode === "loading" ? "" : game.map ?? "";
          for (const file of old.splice(0)) file.release();
          if (map === where) return;
          leave();
          where = map;
          for (const one of placed) if (one.starts && one.map === map) start(one);
        });

        function here(name: string): Placed[] {
          const found = placed.filter((one) => one.name === name && one.map === where);
          if (found.length === 0) log.warn(`This map has no sound called "${name}".`);
          return found;
        }

        export const sounds = {
          /** Plays the sound of that name in the map Link is in, from its start. Nothing when he is elsewhere. */
          play(name: string): void { for (const one of here(name)) start(one); },
          /** Stops it. */
          stop(name: string): void { for (const one of here(name)) voices.get(one)?.stop(); },
          /** Whether it plays now: not when he is elsewhere. */
          isPlaying(name: string): boolean { return placed.some((one) => one.name === name && one.map === where && voices.get(one)?.playing() === true); },
        };

        """;
}

/// <summary>The files of the sounds in the maps. The script that plays them is among the mod's own.</summary>
sealed class PlacedSoundsPart : IModPart
{
    public ModTurn Turn => ModTurn.AfterTalk;
    public bool Any(string projectDir) => File.Exists(PlacedSounds.Path(projectDir));

    public void Add(ModBuild mod)
    {
        List<PlacedSound> sounds;
        try { sounds = PlacedSounds.Read(mod.ProjectDir); }
        catch (InvalidOperationException ex) { mod.Warnings.Add(ex.Message + " The sounds in the maps are not exported."); return; }
        foreach (var file in sounds.GroupBy(sound => PlacedSounds.InMod(sound.Source), StringComparer.OrdinalIgnoreCase))
            if (PlacedSounds.Data(mod.ProjectDir, file.First(), out string? why) is { } data) mod.Files.Add((file.Key, data));
            else mod.Warnings.Add($"{file.First().Source}: not heard in {string.Join(", ", file.Select(sound => sound.Map).Distinct())}: {why}.");
    }
}
