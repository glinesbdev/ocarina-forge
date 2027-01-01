using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The scene with the author's own shape of a sword or a shield (<see cref="GearShape"/>): it is made here, with the game's own beside to line
/// up with, and read here as it is saved and at each export. What is under its nodes is then one mesh with one picture in the mod. How far
/// the sword hits is a shape in it too, whose handles change the number in the item's file.
/// </summary>
internal static class GearShapes
{
    public const string Hand = "Hand", Reach = "Reach", Guide = "TheGames";

    /// <summary>What Forge last set the reach to in an open scene: one that differs was moved by the author.</summary>
    const string SetMeta = "ocarina_reach";

    /// <summary>What was said of each as it was last read, for the Inspector.</summary>
    static readonly Dictionary<string, List<string>> Said = new(StringComparer.Ordinal);

    static string Project => ProjectSettings.GlobalizePath("res://");

    public static IReadOnlyList<string> SaidOf(string id) => Said.GetValueOrDefault(id) ?? [];

    static GearKind KindOf(string project, string id) => GearFacter.KindOf(OwnItems.Read(project, id).From)
        ?? throw new InvalidOperationException($"{OwnItems.Shown(id)} is no sword and no shield, so it has no shape of its own");

    // ---- made

    /// <summary>Writes the scene with nothing of the author's in it yet.</summary>
    /// <exception cref="InvalidOperationException">It cannot be, and why.</exception>
    public static void Make(string project, string id, DumpFolder? dump)
    {
        var kind = KindOf(project, id);
        string from = OwnItems.Read(project, id).From;
        var facts = dump is null ? null : GearFacter.Read(dump, from);
        var root = new Node3D { Name = id };
        try
        {
            foreach (string part in GearShape.Parts(kind))
                Add(new Node3D { Name = part, Position = part == GearShape.Shield && Middle(dump, from) is { } middle ? new Vector3((float)middle.X, (float)middle.Y, (float)middle.Z) : Vector3.Zero, EditorDescription = part switch
                {
                    GearShape.Sword => "Put the meshes of the sword under this node: files from FileSystem, or MeshInstance3D nodes. The blade goes along +Z (blue), from Link's hand at the middle of the scene.",
                    GearShape.Sheath => "Put the meshes of its sheath under this node, around the sword as if it were in it. With nothing here it has the game's.",
                    _ => "Put the meshes of the shield under this node, which is where the game turns a shield and hangs it on Link's back: the middle of yours belongs here, beside his hand. Its front looks along +Y (green), and its top is at +Z (blue).",
                } }, root);
            Add(new Marker3D { Name = Hand, GizmoExtents = 0.08f, EditorDescription = "Where Link's hand is." }, root);
            if (facts?.Hit is { } hit)
            {
                var area = new Area3D { Name = Reach, Monitoring = false, Monitorable = false, EditorDescription = "Where the sword hits. Pull the far end of its shape by the handle, and save: the number in the Inspector follows." };
                Add(area, root);
                Add(new CollisionShape3D { Name = "Shape", Shape = new CapsuleShape3D() }, area);
                Reaches(root, hit, GearEdits.Read(project, id).ReachOf(dump!, project, id, facts) ?? hit.Reach);
            }
            if (dump is not null)
            {
                var guide = new Node3D { Name = Guide, EditorDescription = "The game's own, to line yours up with. It is never in your mod. Hide it with the eye." };
                Add(guide, root);
                guide.SetMeta("_edit_lock_", true);
                foreach (var (part, actor) in new[] { (GearShape.Parts(kind)[0], from), (GearShape.Sheath, facts?.Sheath ?? "") })
                {
                    if (actor.Length == 0) continue;
                    Node model;
                    try { model = OwnActorMaker.Model(actor); }
                    // (the author's shape does without)
                    catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException) { GD.PushWarning($"{actor} is not in {GearShape.Scene(id)}: {ex.Message}"); continue; }
                    model.Name = part;
                    Add(model, guide);
                    model.SetMeta("_edit_lock_", true);
                }
            }
            Save(project, id, root);
            GearShape.KeepReach(project, id, ReachOf(root));
        }
        finally { root.Free(); }

        void Add(Node node, Node parent)
        {
            parent.AddChild(node);
            node.Owner = root;
        }
    }

    static void Save(string project, string id, Node root)
    {
        string scene = GearShape.Scene(id);
        RunJournal.Writing(OwnItems.Disk(project, id, GearShape.File));
        using var packed = new PackedScene();
        if (packed.Pack(root) is not Error.Ok and var why || (why = ResourceSaver.Save(packed, scene)) != Error.Ok)
            throw new InvalidOperationException($"{scene} could not be written ({why})");
    }

    /// <summary>The scene as it is on the disk, as nodes to read or to change. The caller frees them.</summary>
    static Node Open(string id, PackedScene.GenEditState state = PackedScene.GenEditState.Disabled)
    {
        string scene = GearShape.Scene(id);
        using var packed = ResourceLoader.Load<PackedScene>(scene, cacheMode: ResourceLoader.CacheMode.Ignore);
        return packed?.Instantiate(state) ?? throw new InvalidOperationException($"{scene} could not be read");
    }

    // ---- the reach

    static CollisionShape3D? Capsule(Node root) => (root.GetNodeOrNull(Reach)?.FindChildren("*", nameof(CollisionShape3D), true, false) ?? []).OfType<CollisionShape3D>().FirstOrDefault(node => node.Shape is CapsuleShape3D);

    /// <summary>Has the scene's reach show a number: from behind Link's hand, as the game's, to that far along the blade.</summary>
    static void Reaches(Node root, GearHit hit, double reach)
    {
        if (root.GetNodeOrNull(Reach) is not Node3D area || Capsule(root) is not { Shape: CapsuleShape3D shape } node) return;
        double near = hit.From - hit.Radius;
        area.Transform = Transform3D.Identity;
        (shape.Radius, shape.Height) = ((float)hit.Radius, (float)Math.Max(reach - near, hit.Radius * 2));
        // (a capsule stands along Y)
        node.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), new Vector3(0, 0, (float)((reach + near) / 2)));
        root.SetMeta(SetMeta, reach);
    }

    /// <summary>How far along the blade the scene's reach goes, or null for a scene without one.</summary>
    static double? ReachOf(Node root)
    {
        if (Capsule(root) is not { Shape: CapsuleShape3D shape } node) return null;
        var at = Within(node, root);
        return Math.Round(new[] { 1, -1 }.Max(end => (at * new Vector3(0, end * shape.Height / 2, 0)).Z), 3);
    }

    /// <summary>A node's place from the scene's root, which a scene that is in no tree has too.</summary>
    static Transform3D Within(Node3D node, Node root)
    {
        var at = Transform3D.Identity;
        for (Node? up = node; up is not null && up != root; up = up.GetParent())
            if (up is Node3D placed) at = placed.Transform * at;
        return at;
    }

    /// <summary>Has the open scene show the reach the item has now, unless it does: one the author moved and has not saved stays.</summary>
    public static void Follow(string project, string id, DumpFolder? dump, bool saved = false)
    {
        if (OpenRoot(id) is { } root) Follow(root, project, id, dump, saved);
    }

    static void Follow(Node root, string project, string id, DumpFolder? dump, bool saved)
    {
        if (dump is null || Capsule(root) is null) return;
        try
        {
            if (GearFacter.Read(dump, OwnItems.Read(project, id).From) is not { Hit: { } hit } facts || GearEdits.Read(project, id).ReachOf(dump, project, id, facts) is not { } reach) return;
            if (!saved && root.HasMeta(SetMeta) && Math.Abs(root.GetMeta(SetMeta).AsDouble() - reach) < 0.0005) return;
            Reaches(root, hit, reach);
        }
        catch (InvalidDataException) { }
    }

    public static Node? OpenRoot(string id) => EditorInterface.Singleton.GetOpenSceneRoots().FirstOrDefault(root => root.SceneFilePath == GearShape.Scene(id));

    /// <summary>A scene is shown in the editor: the game's own is see-through in it, and the reach is the number in the item's file.</summary>
    public static void Opened(Node? root)
    {
        if (root is null || GearShape.IdOf(root.SceneFilePath) is not { } id) return;
        if (root.GetNodeOrNull(Guide) is { } guide)
        {
            var glass = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.75f, 1, 0.3f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Back };
            foreach (var mesh in guide.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
                (mesh.MaterialOverride, mesh.CastShadow) = (glass, GeometryInstance3D.ShadowCastingSetting.Off);
        }
        Follow(root, Project, id, ModFilePanel.Dump(Project), saved: false);
    }

    // ---- read

    /// <summary>A scene was saved in the editor.</summary>
    public static void Saved(string path)
    {
        if (GearShape.IdOf(path) is not { } id || !GearShape.Has(Project, id)) return;
        var dump = ModFilePanel.Dump(Project);
        foreach (string said in Take(Project, id, dump)) ModFileWatch.Tell($"{id}: {said}");
        Follow(Project, id, dump, saved: true);
        if (ModFileWatch.Current is { } watch)
            foreach (var rows in ModFileWatch.Users(watch).OfType<FieldsPanel>()) rows.Later();
    }

    /// <summary>Makes what goes in the mod of every shape as its scene is on the disk, for an export. One that cannot be made is not in it.</summary>
    public static void Refresh(string project, DumpFolder dump, List<string> warnings)
    {
        foreach (var own in OwnItems.All(project))
            if (GearShape.Has(project, own.Id) && GearFacter.KindOf(own.From) is not null)
                warnings.AddRange(Take(project, own.Id, dump).Select(said => $"{own.Id}: {said}"));
    }

    /// <summary>Makes the meshes and pictures of what is in the scene now, and takes over a reach that was moved in it. Returns what the author should know.</summary>
    public static List<string> Take(string project, string id, DumpFolder? dump)
    {
        var said = new List<string>();
        var none = GearShape.Parts(GearKind.Sword).Append(GearShape.Shield).ToDictionary(part => part, _ => ((byte[], IReadOnlyDictionary<string, byte[]>)?)null);
        try
        {
            var kind = KindOf(project, id);
            var root = Open(id);
            double? reach;
            try
            {
                var parts = new Dictionary<string, (byte[] Mesh, IReadOnlyDictionary<string, byte[]> Pictures)?>(StringComparer.Ordinal);
                var paints = new GearPaints(said);
                foreach (string part in GearShape.Parts(kind))
                {
                    parts[part] = null;
                    if (root.GetNodeOrNull(part) is not Node3D node)
                    {
                        said.Add($"Its scene has no node {part} any more, so its {part.ToLowerInvariant()} is the game's. Add a Node3D of that name to have your own.");
                        continue;
                    }
                    if (GearMeshes.Of(node, root, paints, said) is not { Count: > 0 } surfaces)
                    {
                        // (a sheath of the game's is what most have)
                        if (part != GearShape.Sheath) said.Add($"There is no mesh under {part} in its scene, so it looks like the game's.");
                        continue;
                    }
                    var (mesh, pictures) = GearAtlas.Make(surfaces, said);
                    parts[part] = (StaticMesh.Write(mesh, stand: false), pictures);
                    if (GearShape.Odd(kind, part, mesh.Min, mesh.Max, part == GearShape.Shield ? Middle(dump, OwnItems.Read(project, id).From) : null) is { } odd) said.Add(part == GearShape.Sheath ? $"Its sheath: {odd}" : odd);
                    if (pictures.ContainsKey(GearShape.Metal) && dump is not null && Worn(dump, project, id, part) is { KnowsMetal: false })
                        said.Add($"The {part.ToLowerInvariant()} has metal in Godot, and no metal in the game: that of the game's it is made from has none.");
                }
                GearShape.Keep(project, id, parts);
                reach = ReachOf(root);
            }
            finally { root.Free(); }
            if (reach is { } now && GearShape.LastReach(project, id) is { } last && Math.Abs(now - last) > 0.005 && Current(project, id, dump) is var had && (had is null || Math.Abs(now - had.Value) > 0.005))
            {
                double kept = Math.Round(Math.Clamp(now, GearEdits.LeastReach, GearEdits.MostReach), 2);
                OwnItems.Set(project, id, GearEdits.ReachKey, kept);
                if (Math.Abs(kept - now) > 0.01) said.Add(FormattableString.Invariant($"It hits from {GearEdits.LeastReach} m to {GearEdits.MostReach} m from his hand at most, so its reach is {kept} m."));
            }
            GearShape.KeepReach(project, id, reach);
            Show(project, id);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ImportException or IOException or UnauthorizedAccessException)
        {
            // What was made of an earlier scene is not what the author has now.
            said.Add($"{ex.Message.TrimEnd('.')}. Its shape is the game's until this is put right.");
            try
            {
                GearShape.Keep(project, id, none);
                GearShape.KeepReach(project, id, GearShape.LastReach(project, id));
                Show(project, id);
            }
            catch (Exception more) when (more is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException) { said.Add(more.Message); }
        }
        Said[id] = said;
        return said;
    }

    static double? Current(string project, string id, DumpFolder? dump) => dump is not null && GearFacter.Read(dump, OwnItems.Read(project, id).From) is { } facts
        ? GearEdits.Read(project, id).ReachOf(dump, project, id, facts) : GearEdits.Read(project, id).Reach;

    /// <summary>Where the game turns a shield made from one of its own, or null without the game's files.</summary>
    static Vec3? Middle(DumpFolder? dump, string from) => dump is null ? null : GearModel.Of(dump, OwnGearExport.ShieldModel(dump, from))?.Middle;

    /// <summary>The game's model whose material a part of the author's has in the mod.</summary>
    static GearModel? Worn(DumpFolder dump, string project, string id, string part)
    {
        string from = OwnItems.Read(project, id).From;
        return part switch
        {
            GearShape.Shield => GearModel.Of(dump, OwnGearExport.ShieldModel(dump, from)),
            GearShape.Sheath => GearFacter.Read(dump, GearFacter.PlainSword)?.Sheath is { Length: > 0 } plain ? GearModel.Of(dump, plain) : null,
            _ => GearModel.Of(dump, from),
        };
    }

    /// <summary>Makes of a scene that an undo or another program changed what goes in the mod, and has the item lie on the ground as it is now.</summary>
    public static void Renew(string project, string id, DumpFolder? dump)
    {
        if (GearShape.Stale(project, id)) Take(project, id, dump);
        else if (!GearShape.Has(project, id) && Shown(project, id) is var shown && File.Exists(ProjectPaths.Disk(project, shown)))
        {
            File.Delete(ProjectPaths.Disk(project, shown));
            Said.Remove(id);
            Lie(project, id);
        }
    }

    // ---- shown in Godot

    static string Shown(string project, string id) => $"res://{OwnItems.Folder}/{id}/{GearShape.Made}/{GearShape.Shown}";

    /// <summary>The author's shape as a node to be seen, or null for one with the game's.</summary>
    public static MeshInstance3D? Body(string project, string id) => File.Exists(ProjectPaths.Disk(project, Shown(project, id))) && GearShape.Has(project, id)
        && ResourceLoader.Load<Mesh>(Shown(project, id)) is { } mesh ? new MeshInstance3D { Name = OwnActorMaker.Body, Mesh = mesh } : null;

    /// <summary>Keeps what is seen of it in maps as it is in the mod.</summary>
    static void Show(string project, string id)
    {
        string part = GearShape.Parts(KindOf(project, id))[0], shown = Shown(project, id), disk = ProjectPaths.Disk(project, shown);
        bool had = File.Exists(disk);
        if (GearShape.Mesh(project, id, part) is null)
        {
            if (!had) return;
            File.Delete(disk);
        }
        else
        {
            GearShape.Hidden(OwnItems.Disk(project, id, GearShape.Made));
            PropMaker.Keep(shown, File.ReadAllBytes(GearShape.MeshFile(project, id, part)), picture => GearShape.PictureFile(project, id, part, picture switch
                { "basecolor" => GearShape.Colour, "roughness" => GearShape.Rough, "metallic" => GearShape.Metal, _ => picture }));
            if (had) return;
        }
        Lie(project, id);
    }

    static void Lie(string project, string id)
    {
        if (File.Exists(OwnItems.Disk(project, id, id + ".tscn")) && OwnItemGroundMaker.Make(project, id) is { } why) GD.PushWarning($"{id} on the ground: {why}");
    }

    // ---- a mesh file

    /// <summary>Puts a mesh file of the author's in the scene in place of what a part has, as a step to undo. Returns what to tell him.</summary>
    /// <param name="file">On the disk. One from outside the project is copied into the item's folder.</param>
    /// <exception cref="InvalidOperationException">It cannot be, and why.</exception>
    public static async Task<string> Choose(string project, string id, string part, string file, DumpFolder? dump, EditorUndoRedoManager? undo)
    {
        string path = await Imported(project, id, file);
        if (OpenRoot(id) is { } open && undo is not null)
        {
            var parent = open.GetNodeOrNull(part) ?? throw new InvalidOperationException($"The open scene has no node {part}");
            var node = Placed(path);
            undo.CreateAction($"Choose a mesh for {part}", Godot.UndoRedo.MergeMode.Disable, open);
            foreach (var old in parent.GetChildren())
            {
                undo.AddDoMethod(parent, Node.MethodName.RemoveChild, old);
                undo.AddUndoMethod(parent, Node.MethodName.AddChild, old, true);
                undo.AddUndoProperty(old, Node.PropertyName.Owner, open);
                undo.AddUndoReference(old);
            }
            undo.AddDoMethod(parent, Node.MethodName.AddChild, node, true);
            undo.AddDoProperty(node, Node.PropertyName.Owner, open);
            undo.AddDoReference(node);
            undo.AddUndoMethod(parent, Node.MethodName.RemoveChild, node);
            undo.CommitAction();
            EditorInterface.Singleton.OpenSceneFromPath(GearShape.Scene(id));
            return $"{Path.GetFileName(path)} is under {part} in the scene, which is open. Save it to have it in your mod.";
        }
        ModFileWatch.Step(undo, $"Choose a mesh for {part}: {id}", $"{OwnItems.Folder}/{id}/{GearShape.File}", () =>
        {
            if (!GearShape.Has(project, id)) Make(project, id, dump);
            var root = Open(id, PackedScene.GenEditState.Main);
            try
            {
                var parent = root.GetNodeOrNull(part) ?? throw new InvalidOperationException($"{GearShape.Scene(id)} has no node {part}");
                foreach (var old in parent.GetChildren())
                {
                    parent.RemoveChild(old);
                    old.Free();
                }
                var node = Placed(path);
                parent.AddChild(node);
                node.Owner = root;
                Save(project, id, root);
            }
            finally { root.Free(); }
        });
        var said = Take(project, id, dump);
        return string.Join(" ", said.Prepend($"{Path.GetFileName(path)} is its {part.ToLowerInvariant()}."));
    }

    /// <summary>The file in the project, imported by Godot.</summary>
    static async Task<string> Imported(string project, string id, string file)
    {
        string path = ProjectSettings.LocalizePath(file.Replace('\\', '/'));
        var files = EditorInterface.Singleton.GetResourceFilesystem();
        if (!path.StartsWith("res://", StringComparison.Ordinal))
        {
            string from = Path.GetDirectoryName(file)!, to = Path.Combine(OwnItems.Disk(project, id, "mesh"));
            foreach (string name in MeshFiles.Beside(file).Append(Path.GetFileName(file)))
            {
                string target = Path.Combine(to, name);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                RunJournal.Writing(target);
                File.Copy(Path.Combine(from, name), target, overwrite: true);
            }
            path = $"res://{OwnItems.Folder}/{id}/mesh/{Path.GetFileName(file)}";
            // (in a folder Godot does not know yet, so it has to look for what is new, which it does in its own time)
            var tree = EditorInterface.Singleton.GetBaseControl().GetTree();
            while (files.IsScanning()) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            files.Scan();
            // (it says that it is done a moment before it knows the file)
            for (int waited = 0; waited < 300; waited += files.IsScanning() || files.IsImporting() ? 0 : 1)
            {
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                if (waited > 1 && files.GetFilesystemPath(path.GetBaseDir()) is { } folder && folder.FindFileIndex(Path.GetFileName(path)) >= 0) break;
            }
            // One that took the place of an older copy of the same name.
            files.ReimportFiles([path]);
        }
        else if (!ResourceLoader.Exists(path)) files.ReimportFiles([path]);
        return ResourceLoader.Exists(path) ? path : throw new InvalidOperationException($"Godot could not import {Path.GetFileName(file)}: Output says why");
    }

    static Node Placed(string path)
    {
        var node = ResourceLoader.Load(path) switch
        {
            PackedScene scene => scene.Instantiate(PackedScene.GenEditState.Instance),
            Mesh mesh => new MeshInstance3D { Mesh = mesh },
            _ => throw new InvalidOperationException($"{Path.GetFileName(path)} is imported as neither a scene nor a mesh: change that in Godot's Import dock"),
        };
        if (node is not Node3D)
        {
            node.Free();
            throw new InvalidOperationException($"{Path.GetFileName(path)} has nothing in 3D in it");
        }
        node.Name = Path.GetFileNameWithoutExtension(path).ValidateNodeName();
        return node;
    }
}
