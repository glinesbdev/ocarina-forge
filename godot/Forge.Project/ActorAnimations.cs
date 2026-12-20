using System.Diagnostics;
using System.Text;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The clips a project makes for the game's actors, in Godot's own animation editor. Each actor's are one Godot
/// <c>AnimationLibrary</c>, <c>res://animations/&lt;actor&gt;.tres</c>, the library <c>mod</c> of the actor's model scene's
/// AnimationPlayer. An export writes them as glTF (Godot's own exporter), has Longshot's builder make the game's
/// animation files of them (<c>mod anim</c>), and gives the actor those files with <c>changeActor({ animations })</c>.
/// A clip is played in place of the game's clip of the same name; Longshot's state machine plays no other name.
/// </summary>
public static class ActorAnimations
{
    /// <summary>The project's folder of the libraries, by the actor's name.</summary>
    public const string Folder = "res://animations";

    /// <summary>The name of the library on the model scene's AnimationPlayer; the game's clips are the library "".</summary>
    public const string Library = "mod";

    /// <summary>Set on a clip copied from the game's: it holds the game's curves.</summary>
    public const string FromGameMeta = "forge_from_game";

    /// <summary>
    /// Set on a model's library of the game's clips, and on a clip copied from it: the frames a second it was read at.
    /// One without it was read at 30, before the game's rate was known, and plays at half speed once written at <see cref="Fps"/>.
    /// </summary>
    public const string FpsMeta = "forge_fps";

    /// <summary>The mod's folder of the animation files.</summary>
    public const string ModFolder = "anims";

    /// <summary>
    /// The longest clip Longshot's <c>mod anim</c> writes, in frames (17 s), and the rate the game plays a clip's frames at:
    /// 60 a second, as the game runs. A clip of real seconds written at 30 a second played twice as fast in the game
    /// (a game run, 2026-12-19), so the game's clips are read into Godot and Forge's written at this rate.
    /// </summary>
    public const int MostFrames = 1023, Fps = 60;

    /// <summary>The command that writes animation files, looked for in the builder before it is run.</summary>
    public const string Command = "mod anim";

    public static string LibraryPath(string actor) => $"{Folder}/{actor}.tres";

    /// <summary>A bone animation's flag: its rotation is a quaternion. Without it the game reads the rotation as Euler angles.</summary>
    public const uint QuaternionFlag = 1u << 20;

    /// <summary>
    /// The animation file with each bone whose rotation is a quaternion marked so (<see cref="QuaternionFlag"/>), as the
    /// game's own files mark theirs. Longshot's <c>mod anim</c> writes every rotation as a quaternion (the bone's byte at
    /// 0x2D is 4) without the mark until MagicBeanDev/Longshot#4344, so the game turned the bones as Euler angles and a
    /// character tipped over (a game run, 2026-12-19). A file already marked is returned as it is.
    /// </summary>
    public static byte[] MarkQuaternions(byte[] file)
    {
        const int Clip = 0x50, Bone = 0x38;
        if (file.Length < 0x68 || !file.AsSpan(0, 8).SequenceEqual("FRES    "u8)) return file;
        long array = BitConverter.ToInt64(file, 0x58);
        for (long at = array; at > 0 && at + Clip <= file.Length && file.AsSpan((int)at, 4).SequenceEqual("FSKA"u8); at += Clip)
        {
            long bones = BitConverter.ToInt64(file, (int)at + 0x28);
            int count = BitConverter.ToUInt16(file, (int)at + 0x4C);
            for (int i = 0; i < count; i++)
            {
                long bone = bones + (long)i * Bone;
                if (bone <= 0 || bone + Bone > file.Length) break;
                uint flags = BitConverter.ToUInt32(file, (int)bone + 0x28);
                if ((flags & 0x10) != 0 && file[bone + 0x2D] == 4)
                    BitConverter.TryWriteBytes(file.AsSpan((int)bone + 0x28, 4), flags | QuaternionFlag);
            }
        }
        return file;
    }

    /// <summary>The actors whose libraries the project has, by the files in <see cref="Folder"/>.</summary>
    public static List<string> Actors(string projectDir)
    {
        string folder = Path.Combine(projectDir, "animations");
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.tres").Select(file => Path.GetFileNameWithoutExtension(file))
            .Where(CharacterEdits.ValidName).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The mod's file of an actor's clips. Longshot's <c>--loop</c> marks every clip of a file, so the looping clips are
    /// one file and the others another.
    /// </summary>
    public static string ModFile(string actor, bool loop) => $"{ModFolder}/{actor}{(loop ? ".loop" : "")}.anim.bfres";

    /// <summary>
    /// The names a Godot skeleton gives the bones, in their order: <see cref="ProjectPaths.Safe"/>, and a number after a
    /// name met before. The generator names a model's bones so, and an export maps them back by their place.
    /// </summary>
    public static List<string> GodotBoneNames(IEnumerable<string> bones)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var names = new List<string>();
        foreach (string bone in bones)
        {
            string unique = ProjectPaths.Safe(bone);
            string candidate = unique;
            int n = 2;
            while (!used.Add(candidate)) candidate = unique + "_" + n++;
            names.Add(candidate);
        }
        return names;
    }

    /// <summary>The content module's declarations: each actor given its files, after the game's.</summary>
    public static string Module(IEnumerable<(string Actor, IReadOnlyList<string> Files)> actors)
    {
        var given = actors.Where(actor => actor.Files.Count > 0).OrderBy(actor => actor.Actor, StringComparer.Ordinal).ToList();
        if (given.Count == 0) return "";
        var module = new StringBuilder()
            .Append("\n// Clips made in Godot's animation editor (Forge's Character tab), each played in place of the game's\n")
            .Append("// clip of its name: the files come last in the actor's animation list, as the game plays the last clip of a\n")
            .Append("// name (a game run, 2026-12-19: put first, the game's own clip played).\n")
            .Append("import { changeActor } from \"longshot/content\";\n\n");
        foreach (var (actor, files) in given)
        {
            var list = string.Join(", ", files.Select(file => $"{{ file: \"{file}\", order: \"last\" }}"));
            module.Append($"changeActor({{ actor: \"{actor}\", animations: [{list}] }});\n");
        }
        return module.ToString();
    }

    /// <summary>
    /// Runs the builder's <c>mod anim</c> on a glTF. Returns the file it wrote, or null with what it said.
    /// </summary>
    public static byte[]? Write(string builder, string gltf, bool loop, out string said)
    {
        said = "";
        if (LongshotBuilder.Refusal(builder) is { } refusal) { said = refusal; return null; }
        string output = Path.ChangeExtension(gltf, null) + ".anim.bfres";
        string cache = Path.Combine(Path.GetTempPath(), "forge-anim-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var start = new ProcessStartInfo(builder)
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in new[] { "mod", "anim", gltf, "--out", output, "--fps", Fps.ToString() })
                start.ArgumentList.Add(argument);
            if (loop) start.ArgumentList.Add("--loop");
            // As for the API's types: the builder keeps nothing of this run.
            start.Environment["LONGSHOT_CACHE"] = cache;
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The builder did not start.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
            {
                process.Kill(true);
                said = "The builder did not finish in 60 seconds.";
                return null;
            }
            said = (stdout.Result + "\n" + stderr.Result).Trim();
            if (process.ExitCode != 0 || !File.Exists(output)) return null;
            return MarkQuaternions(File.ReadAllBytes(output));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            said = ex.Message;
            return null;
        }
        finally
        {
            try
            {
                if (Directory.Exists(cache)) Directory.Delete(cache, true);
                if (File.Exists(output)) File.Delete(output);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// What the written file does not hold of what was asked: each clip by its name, each with the bones it moves.
    /// Empty when it holds them all.
    /// </summary>
    public static List<string> Check(byte[] file, IReadOnlyDictionary<string, IReadOnlySet<string>> clips)
    {
        List<ImportedClip> read;
        try { read = FskaReader.ReadFile(file); }
        catch (ImportException exc) { return [$"the file Longshot wrote cannot be read back: {exc.Message}"]; }
        var problems = new List<string>();
        foreach (var (name, bones) in clips.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var clip = read.FirstOrDefault(item => item.Name == name);
            if (clip is null)
            {
                problems.Add($"it has no clip {name}");
                continue;
            }
            var moved = clip.Bones.Select(track => track.Bone).ToHashSet(StringComparer.Ordinal);
            var missing = bones.Where(bone => !moved.Contains(bone)).Order(StringComparer.Ordinal).ToList();
            if (missing.Count > 0) problems.Add($"its {name} does not move {string.Join(", ", missing.Take(6))}");
        }
        return problems;
    }
}
