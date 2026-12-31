using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The sounds with a place in the maps' scenes: Godot's own <c>AudioStreamPlayer3D</c>, kept in the project's list of them
/// (<see cref="PlacedSounds"/>) as a scene is saved and before an export.
/// </summary>
internal static class PlacedSoundMaps
{
    const string Maps = "res://maps/";

    static bool Is(Node node) => node is AudioStreamPlayer3D;

    /// <summary>A new one, as most are: it plays with the map, and a room is what hears it.</summary>
    public static Node3D New() => new AudioStreamPlayer3D { Name = "New sound", Autoplay = true, UnitSize = 4, MaxDistance = 40, Position = Vector3.Up };

    /// <summary>What the game plays of a node, in every map its scene is of.</summary>
    public static IEnumerable<PlacedSound> Of(AudioStreamPlayer3D player, Transform3D at, IReadOnlyList<string> maps)
    {
        var (near, far) = PlacedSounds.Distances(player.UnitSize, player.MaxDistance);
        // (Max dB is as loud as Godot has it however near the camera is)
        double volume = Mathf.DbToLinear(Math.Min(player.VolumeDb, player.MaxDb));
        return maps.Select(map => new PlacedSound(player.Name, map, Math.Round(at.Origin.X, 3), Math.Round(at.Origin.Y, 3), Math.Round(at.Origin.Z, 3),
            player.Stream?.ResourcePath ?? "", Math.Round(volume, 4), Math.Round(player.PitchScale, 4), Math.Round(near, 3), Math.Round(far, 3),
            Loops(player.Stream), player.Autoplay, Math.Round(player.Stream?.GetLength() ?? 0, 2)));
    }

    /// <summary>Whether the loop of Godot's Import tab is on.</summary>
    public static bool Loops(AudioStream? stream) => stream switch
    {
        AudioStreamWav wav => wav.LoopMode != AudioStreamWav.LoopModeEnum.Disabled,
        AudioStreamOggVorbis ogg => ogg.Loop,
        AudioStreamMP3 mp3 => mp3.Loop,
        _ => false,
    };

    static List<PlacedSound> Of(Node root, IReadOnlyList<string> maps) =>
        [.. TriggerAreaMaps.Held(root, Is).SelectMany(found => Of((AudioStreamPlayer3D)found.Node, found.At, maps))];

    /// <summary>A scene was saved: its sounds go in the list, if it is a map's.</summary>
    public static void Saved(string path)
    {
        if (!path.StartsWith(Maps, StringComparison.Ordinal)) return;
        var root = EditorInterface.Singleton.GetOpenSceneRoots().FirstOrDefault(open => open.SceneFilePath == path);
        if (root is null) return;
        string projectDir = ProjectSettings.GlobalizePath("res://");
        try
        {
            // A save of a map without sounds, as nearly all are, reads no more than the list.
            if (!Any(root) && !PlacedSounds.Scenes(projectDir).Contains(path)) return;
            foreach (string said in PlacedSounds.Put(projectDir, path, Of(root, TriggerAreaMaps.MapsOf(projectDir, path)))) GD.PushWarning(said);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The sounds of {path} are not kept: {ex.Message}");
        }

        static bool Any(Node node) => Is(node)
            || (!node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal) && node.GetChildren().Any(Any));
    }

    /// <summary>
    /// Brings the list up to date with the saved maps, for an export, and makes the files the game's scripts cannot read as
    /// they are. Only scenes that name a sound are read.
    /// </summary>
    public static void Refresh(string projectDir, List<string> warnings)
    {
        try
        {
            string folder = ProjectPaths.Disk(projectDir, Maps);
            var bancs = ActorMaps.Bancs(projectDir).ToList();
            var held = new Dictionary<string, bool>(StringComparer.Ordinal);
            var with = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                    .Where(file => Path.GetExtension(file) is ".tscn" or ".scn")
                    .Select(file => Maps + Path.GetRelativePath(folder, file).Replace('\\', '/'))
                    .Where(scene => Named(scene, held) && TriggerAreaMaps.MapsOf(projectDir, scene, bancs).Count > 0).ToList() : [];
            foreach (string scene in PlacedSounds.Scenes(projectDir).Except(with, StringComparer.Ordinal).ToList())
                warnings.AddRange(PlacedSounds.Put(projectDir, scene, []));
            foreach (string scene in with.Order(StringComparer.Ordinal))
            {
                using var packed = ModelStubLoader.Load(scene)
                    ?? throw new InvalidOperationException($"{scene} could not be opened.");
                var root = packed.Instantiate();
                try { warnings.AddRange(PlacedSounds.Put(projectDir, scene, Of(root, TriggerAreaMaps.MapsOf(projectDir, scene, bancs)))); }
                finally { root.Free(); }
            }
            Prepare(projectDir);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            warnings.Add($"The sounds in the maps are as they were last kept: {ex.Message}");
        }
    }

    static void Prepare(string projectDir)
    {
        var used = new List<string>();
        // (the rules in Blocks play the project's files as well)
        foreach (string source in PlacedSounds.Read(projectDir).Select(sound => sound.Source).Concat(Blocks.SoundsOf(projectDir)).Distinct(StringComparer.Ordinal))
        {
            if (PlacedSounds.Made(projectDir, source) is not { } path) continue;
            used.Add(path);
            if (System.IO.File.Exists(path)) continue;
            string? why;
            try
            {
                if (MusicMaker.Read(new OwnPiece("", source, OwnMusic.Disk(projectDir, source), true), out why) is { } sound) OwnMusic.Keep(path, WavFile.Make(sound));
            }
            catch (Exception ex) when (ex is ImportException or IOException or UnauthorizedAccessException) { why = ex.Message.TrimEnd('.'); }
            if (why is not null) OwnMusic.Failed(path, why);
        }
        PlacedSounds.Tidy(projectDir, used);
    }

    /// <summary>Whether a scene, or one of the author's own inside it, names a sound file.</summary>
    static bool Named(string scene, Dictionary<string, bool> held)
    {
        if (held.TryGetValue(scene, out bool known)) return known;
        held[scene] = false;
        foreach (string dependency in ResourceLoader.GetDependencies(scene))
        {
            // (an id, a type and a path, or the path alone)
            string path = dependency[(dependency.LastIndexOf("::", StringComparison.Ordinal) is var at and >= 0 ? at + 2 : 0)..];
            if (OwnMusic.IsSound(path)) return held[scene] = true;
            if (path.GetExtension() is "tscn" or "scn" && !path.StartsWith("res://models/", StringComparison.Ordinal)
                && !path.StartsWith(Maps, StringComparison.Ordinal) && ResourceLoader.Exists(path) && Named(path, held))
                return held[scene] = true;
        }
        return false;
    }
}
