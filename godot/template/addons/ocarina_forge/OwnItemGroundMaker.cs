using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Makes the scene in an own item's folder that is placed in maps, where it lies on the ground to be picked up (<see cref="OwnItemGround"/>).</summary>
public static class OwnItemGroundMaker
{
    static string Disk(string project, string id) => OwnItems.Disk(project, id, id + ".tscn");

    /// <summary>
    /// Writes the scene, with the model the item looks like, converted first if the project does not have it. Returns why it could
    /// not be, or null: an item needs none to be given by a chest or a shop.
    /// </summary>
    public static string? Make(string project, string id)
    {
        try
        {
            // (a sword or a shield with a shape of the author's own is that)
            var body = GearShapes.Body(project, id) ?? OwnActorMaker.Model(GearTunic.Lying(OwnItemEdits.Read(project, id).Look.Model ?? OwnItems.Read(project, id).From));
            var root = new Node3D { Name = id };
            try
            {
                root.AddChild(body);
                body.Owner = root;
                RunJournal.Writing(Disk(project, id));
                using var packed = new PackedScene();
                if (packed.Pack(root) is not Error.Ok and var why || (why = ResourceSaver.Save(packed, OwnItemGround.Scene(id))) != Error.Ok)
                    return $"{OwnItemGround.Scene(id)} could not be written ({why})";
            }
            finally { root.Free(); }
            return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return ex.Message.TrimEnd('.');
        }
    }

    /// <summary>Puts one in the open map, as a step to undo, before the camera. Returns what to tell the author.</summary>
    /// <exception cref="InvalidOperationException">It cannot be, and why.</exception>
    public static string Place(string project, string id, EditorUndoRedoManager? undo)
    {
        if (AssetLibraryDock.OpenMap() is null) throw new InvalidOperationException("Open a map scene under maps/ first.");
        bool made = !File.Exists(Disk(project, id));
        if (made && Make(project, id) is { } why) throw new InvalidOperationException($"{id} cannot be shown in a map: {why}.");
        string said = AssetLibraryDock.Place(OwnItemGround.Scene(id), id, undo);
        // (Godot finds a new file only when it looks)
        if (made) EditorInterface.Singleton.GetResourceFilesystem().Scan();
        return said;
    }
}
