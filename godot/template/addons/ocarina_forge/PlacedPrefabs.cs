using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Carries the prefabs a person placed in a map across a build that writes the map's scenes again. A prefab is a node
/// with <see cref="PrefabPlacer.NameMeta"/>, in the map scene (under its <c>Actors</c> instance) or in the map's
/// <c>Actors.scn</c>. It is taken from the old file with its transform and children, and put back, under the same
/// parent, in the file written in its place.
/// </summary>
internal static class PlacedPrefabs
{
    /// <param name="Parent">Its parent's path from the scene's root.</param>
    /// <param name="Owned">The nodes the scene saves: the prefab and its parts, not the insides of their models.</param>
    internal sealed record Piece(string Name, string Parent, Node Node, Node[] Owned);

    /// <summary>The prefabs taken from one scene file.</summary>
    internal sealed record Held(string Scene, List<Piece> Pieces);

    /// <summary>What happened to a map's placed prefabs.</summary>
    internal sealed record Outcome(List<string> Kept, List<string> Lost, List<string> Problems);

    /// <summary>
    /// Takes the placed prefabs out of a map's scenes on disk, before they are written again. A scene that cannot be
    /// read is named in <paramref name="problems"/>.
    /// </summary>
    internal static List<Held> Take(MapPaths paths, List<string> problems)
    {
        var held = new List<Held>();
        foreach (string scene in new[] { paths.Scene, paths.Actors })
        {
            try
            {
                if (TakeFrom(scene) is { Pieces.Count: > 0 } taken) held.Add(taken);
            }
            catch (Exception ex)
            {
                problems.Add($"{scene} could not be read for placed prefabs: {ex.Message}");
            }
        }
        return held;
    }

    static Held? TakeFrom(string scene)
    {
        string disk = ProjectSettings.GlobalizePath(scene);
        if (!File.Exists(disk) || !MayHold(disk)) return null;
        using var packed = ResourceLoader.Load<PackedScene>(scene, cacheMode: ResourceLoader.CacheMode.Ignore)
            ?? throw new InvalidOperationException("it is not a scene Godot can load");
        // The edit state keeps the parts as instances of their models when the scene is saved again.
        var root = packed.Instantiate(PackedScene.GenEditState.Main);
        try
        {
            var found = In(root);
            var pieces = new List<Piece>(found.Count);
            foreach (var node in found)
            {
                var parent = node.GetParent();
                var owned = Subtree(node).Where(item => item.Owner == root).Prepend(node).Distinct().ToArray();
                pieces.Add(new Piece(node.Name.ToString(), root.GetPathTo(parent).ToString(), node, owned));
                parent.RemoveChild(node);
            }
            return new Held(scene, pieces);
        }
        finally
        {
            root.Free();
        }
    }

    /// <summary>The prefabs placed in a scene, outermost first.</summary>
    internal static List<Node> In(Node root)
    {
        var found = new List<Node>();
        Find(root, root, found);
        return found;
    }

    /// <summary>The prefabs the scene itself saves, not those inside another scene's instance.</summary>
    static void Find(Node root, Node node, List<Node> found)
    {
        foreach (var child in node.GetChildren())
        {
            if (child.Owner != root) continue;
            if (child.HasMeta(PrefabPlacer.NameMeta)) found.Add(child);
            else Find(root, child, found);
        }
    }

    static IEnumerable<Node> Subtree(Node node) =>
        node.GetChildren().SelectMany(child => Subtree(child).Prepend(child));

    /// <summary>
    /// Puts held prefabs back in the scenes written in their place, each under its old parent (or the scene's
    /// <c>Actors</c> branch, or its root, if that parent is gone). Frees every held node, put back or not.
    /// </summary>
    internal static Outcome Restore(IEnumerable<Held> held, Action<Resource, string, ResourceSaver.SaverFlags> save)
    {
        var outcome = new Outcome([], [], []);
        foreach (var file in held)
        {
            try
            {
                RestoreInto(file, save);
                outcome.Kept.AddRange(file.Pieces.Select(piece => piece.Name));
            }
            catch (Exception ex)
            {
                outcome.Lost.AddRange(file.Pieces.Select(piece => piece.Name));
                outcome.Problems.Add($"the prefabs could not be put back in {file.Scene}: {ex.Message}");
            }
            finally
            {
                Free(file);
            }
        }
        return outcome;
    }

    static void RestoreInto(Held file, Action<Resource, string, ResourceSaver.SaverFlags> save)
    {
        using var packed = ResourceLoader.Load<PackedScene>(file.Scene, cacheMode: ResourceLoader.CacheMode.Ignore)
            ?? throw new InvalidOperationException("the new scene could not be loaded");
        var root = packed.Instantiate(PackedScene.GenEditState.Main);
        try
        {
            foreach (var piece in file.Pieces)
            {
                var parent = root.GetNodeOrNull(piece.Parent) ?? root.GetNodeOrNull("Actors") ?? root;
                // A name the new scene already uses gets a number, as the editor does.
                parent.AddChild(piece.Node, true);
                foreach (var node in piece.Owned) node.Owner = root;
            }
            using var saved = new PackedScene();
            if (saved.Pack(root) != Error.Ok) throw new InvalidOperationException("it could not be packed");
            save(saved, file.Scene, file.Scene.EndsWith(".scn", StringComparison.OrdinalIgnoreCase)
                ? ResourceSaver.SaverFlags.Compress : ResourceSaver.SaverFlags.None);
        }
        finally
        {
            // The prefabs are now the root's, so they go with it.
            root.Free();
        }
    }

    /// <summary>Frees the held nodes that were not put back in a scene.</summary>
    internal static void Free(Held file)
    {
        foreach (var piece in file.Pieces)
            if (GodotObject.IsInstanceValid(piece.Node) && piece.Node.GetParent() is null) piece.Node.Free();
    }

    /// <summary>
    /// Whether a scene file may hold a placed prefab, read without loading the models it uses. A file this cannot
    /// read is assumed to hold one, so that it is loaded and looked at.
    /// </summary>
    internal static bool MayHold(string disk)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(disk);
            if (bytes.Length >= 4 && bytes[0] == 'R' && bytes[1] == 'S' && bytes[2] == 'C' && bytes[3] == 'C')
                bytes = Unpack(bytes);
            return bytes.AsSpan().IndexOf(Marker) >= 0;
        }
        catch (Exception)
        {
            return true;
        }
    }

    static readonly byte[] Marker = System.Text.Encoding.UTF8.GetBytes(PrefabPlacer.NameMeta);

    /// <summary>
    /// The bytes of a scene Godot saved compressed (<c>RSCC</c>): the mode, the block size, the whole size, each
    /// block's compressed size (one block more than whole blocks), then the blocks.
    /// </summary>
    static byte[] Unpack(byte[] file)
    {
        var mode = (Godot.FileAccess.CompressionMode)BitConverter.ToUInt32(file, 4);
        long block = BitConverter.ToUInt32(file, 8);
        long total = BitConverter.ToUInt32(file, 12);
        if (block <= 0) throw new InvalidDataException("no block size");
        long blocks = total / block + 1;
        int at = 16 + (int)blocks * 4;
        var output = new byte[total];
        long written = 0;
        for (long index = 0; index < blocks; index++)
        {
            int size = (int)BitConverter.ToUInt32(file, 16 + (int)index * 4);
            long expected = index == blocks - 1 ? total % block : block;
            if (expected > 0)
            {
                byte[] unpacked = GD.Decompress(file[at..(at + size)], expected, mode);
                if (unpacked.Length != expected) throw new InvalidDataException("a block did not unpack");
                Array.Copy(unpacked, 0, output, written, expected);
                written += expected;
            }
            at += size;
        }
        return output;
    }
}
