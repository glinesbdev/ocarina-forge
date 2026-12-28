using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Has the scenes that only Godot can change follow an own item to its new id (<see cref="OwnItemUsers"/>): those the editor
/// has open, and a map's in Godot's binary form.
/// </summary>
internal static class OwnItemFiles
{
    public static HashSet<string> OpenScenes() => [.. EditorInterface.Singleton.GetOpenScenes()];

    /// <summary>Changes what those scenes' placements hold. Returns the scenes that were changed.</summary>
    public static List<string> Follow(string from, string to, IReadOnlySet<string> open)
    {
        string project = ProjectSettings.GlobalizePath("res://"), was = OwnItems.Named(from), now = OwnItems.Named(to);
        var changed = new List<string>();
        foreach (string file in OwnItemUsers.BinaryScenes(project, from).Select(scene => "res://" + scene).Where(scene => !open.Contains(scene)).ToList())
        {
            using var packed = ResourceLoader.Load<PackedScene>(file, cacheMode: ResourceLoader.CacheMode.Ignore) ?? throw new IOException($"{file} could not be read.");
            var root = packed.Instantiate(PackedScene.GenEditState.Main);
            try
            {
                if (Change(root, was, now) == 0) continue;
                using var again = new PackedScene();
                RunJournal.Writing(ProjectSettings.GlobalizePath(file));
                if (again.Pack(root) is not Error.Ok and var why || (why = ResourceSaver.Save(again, file, ResourceSaver.SaverFlags.Compress)) != Error.Ok)
                    throw new IOException($"{file} could not be written ({why}).");
                changed.Add(file["res://".Length..]);
            }
            finally { root.Free(); }
        }
        changed.AddRange(InOpen("Follow your item's name", root => Change(root, was, now) + ChangeShown(root, root, from, to) > 0));
        return changed;
    }

    /// <summary>Changes the scenes the editor has open and saves them. Returns those that were changed, below the project.</summary>
    /// <param name="change">Changes one, and says whether it did.</param>
    public static List<string> InOpen(string step, Func<Node, bool> change)
    {
        var changed = new List<string>();
        var undo = EditorInterface.Singleton.GetEditorUndoRedo();
        foreach (var root in EditorInterface.Singleton.GetOpenSceneRoots())
        {
            if (!change(root)) continue;
            // Godot saves only the scenes that have a step it does not know to be saved, as it does itself after a rename.
            undo.CreateAction(step, Godot.UndoRedo.MergeMode.Disable, root);
            undo.AddDoMethod(root, Node.MethodName.UpdateConfigurationWarnings);
            undo.CommitAction();
            changed.Add(root.SceneFilePath["res://".Length..]);
        }
        if (changed.Count > 0) EditorInterface.Singleton.SaveAllScenes();
        return changed;
    }

    /// <summary>Changes an item's name in what a screen's nodes show of it. What is in a scene that stands in this one is that scene's.</summary>
    static int ChangeShown(Node node, Node root, string from, string to)
    {
        int count = 0;
        if (node == root || node.Owner == root)
        {
            foreach (var key in node.GetMetaList())
                if (key.ToString().StartsWith(OwnScreens.Metas, StringComparison.Ordinal) && node.GetMeta(key) is { VariantType: Variant.Type.String } kept
                    && ScreenValues.NamesItem(kept.AsString(), from))
                {
                    node.SetMeta(key, ScreenValues.WithItem(kept.AsString(), from, to));
                    count++;
                }
            if (node is Label or Button && node.Get("text").AsString() is var text && ScreenValues.NamesItem(text, from))
            {
                node.Set("text", ScreenValues.WithItem(text, from, to));
                count++;
            }
        }
        foreach (var child in node.GetChildren()) count += ChangeShown(child, root, from, to);
        return count;
    }

    /// <summary>Changes a name in everything Forge keeps on a scene's nodes. Returns how many had it.</summary>
    internal static int Change(Node node, string was, string now)
    {
        int count = 0;
        foreach (var key in node.GetMetaList())
            if (key.ToString().StartsWith("ocarina_", StringComparison.Ordinal) && Renamed(node.GetMeta(key), was, now) is { } value)
            {
                node.SetMeta(key, value);
                count++;
            }
        foreach (var child in node.GetChildren()) count += Change(child, was, now);
        return count;
    }

    /// <summary>A value with the new name in place of the old, or null when it has none.</summary>
    static Variant? Renamed(Variant value, string was, string now)
    {
        switch (value.VariantType)
        {
            case Variant.Type.String or Variant.Type.StringName:
                return value.AsString() == was ? (Variant?)Variant.From(now) : null;
            case Variant.Type.Dictionary:
                // (a copy: the scene's own is shared with what was read from the disk)
                var map = value.AsGodotDictionary().Duplicate();
                bool any = false;
                foreach (var key in map.Keys.ToList())
                    if (Renamed(map[key], was, now) is { } inner) { map[key] = inner; any = true; }
                return any ? (Variant?)Variant.From(map) : null;
            case Variant.Type.Array:
                var list = value.AsGodotArray().Duplicate();
                bool some = false;
                for (int i = 0; i < list.Count; i++)
                    if (Renamed(list[i], was, now) is { } inner) { list[i] = inner; some = true; }
                return some ? (Variant?)Variant.From(list) : null;
            default:
                return null;
        }
    }
}
