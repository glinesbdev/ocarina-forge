using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Generated;

internal static class LongshotExport
{
    /// <summary>The hash chosen for an actor added from the asset library. It becomes the placement's hash.</summary>
    internal const string NewHashMeta = "ocarina_new_hash";

    internal sealed record Result(int Changes, int Banks, int TextLines, int Languages, int ModFiles,
        List<string> Warnings, string Output)
    {
        /// <summary>Whether there was anything to put in a mod.</summary>
        public bool Wrote => Changes > 0 || TextLines > 0 || ModFiles > 0;
    }

    /// <summary>
    /// Exports into Longshot's mods folder <paramref name="output"/>, or into one package file when it ends in .lsmod.
    /// </summary>
    /// <param name="removeActors">Overrides the project's choice to take deleted actors out of the game.</param>
    /// <param name="moveCollision">Overrides the project's choice to move baked collision with its actors.</param>
    public static Result Export(string projectDir, string output, string id, bool? removeActors = null,
        bool? moveCollision = null)
    {
        if (!ValidId(id)) throw new InvalidOperationException("Use a Longshot mod ID such as local/my-map-mod.");
        var request = ManifestStore.LoadRequest(projectDir);
        request.RemoveActors = removeActors ?? request.RemoveActors;
        request.MoveCollision = moveCollision ?? request.MoveCollision;
        var manifest = ManifestStore.Load(projectDir);
        string[] maps = manifest?.Files.Where(pair => pair.Value.Kind == "map").Select(pair => pair.Key)
            .Order(StringComparer.Ordinal).ToArray() ?? [];
        if (request.ModelsOnly || maps.Length == 0)
            throw new InvalidOperationException("Generate a map before exporting a placement mod.");

        var dump = DumpFolder.Open(request.Dump);
        var edits = new Dictionary<string, List<PlacementEdit>>(StringComparer.Ordinal);
        var additions = new Dictionary<string, List<PlacementAddition>>(StringComparer.Ordinal);
        var warnings = new List<string>();
        var known = new List<Original>();
        var used = new HashSet<ulong>();
        var foreign = new List<ForeignCopy>();
        var changes = new MapEdits(dump, request.RemoveActors, id, warnings);
        using var parts = new PartCheck();
        var collision = new Collision(dump, request.MoveCollision, warnings);
        foreach (string path in maps)
        {
            // Read the just-saved shared and age-specific scenes even when the editor has older instances open.
            // Models stand in as empty nodes unless the map changes something inside one.
            using var packed = ModelStubLoader.Load(path);
            if (packed is null) throw new InvalidOperationException($"Could not load generated map {path}.");
            var map = packed.Instantiate<Node3D>();
            try
            {
                string banc = map.GetMeta("ocarina_banc", "").AsString();
                if (!IsBankPath(banc) || (path != MapPaths.ForBanc(banc).Scene && path != ProjectPaths.LegacyMapScene)
                    || !dump.Exists(banc))
                    throw new InvalidOperationException($"Could not find the original placement bank for {path}.");
                Collect(dump, banc, map, manifest!, id, edits, additions, known, used, foreign, parts, changes,
                    collision, warnings);
            }
            finally
            {
                map.Free();
            }
        }
        // A copy can come from a map that is read later, so match these after every bank is known.
        AddForeignCopies(dump, request, id, known, used, foreign, additions, changes, warnings);
        changes.Finish();
        warnings.AddRange(ModelEdits.Check(projectDir, manifest!));
        var text = GameTextEdits.Collect(dump, manifest!, projectDir);
        warnings.AddRange(text.Warnings);
        if (text.Tagged > 0)
            warnings.Add($"{text.Tagged} changed lines hold control tags or braces. A Longshot build from before "
                + "text tag support shows them as written.");
        bool package = Path.GetExtension(output).Equals(".lsmod", StringComparison.OrdinalIgnoreCase);
        var overlay = ModOverlay.Collect(dump, projectDir,
            package ? LongshotManifest.Toml : LongshotManifest.For(output), id);
        warnings.AddRange(overlay.Warnings);
        var files = text.Files.Concat(overlay.Files).ToList();
        files.AddRange(collision.Files(files.Select(file => file.Path), package ? null : ModFolder(output, id)));
        int count = edits.Values.Sum(list => list.Count) + additions.Values.Sum(list => list.Count)
            + changes.Banks.Values.Sum(bank => bank.Count);
        string name = id.Split('/')[1].Replace('-', ' ');
        if (package) Write(output, id, name, edits, additions, files, warnings, changes.Banks, overlay.Manifest);
        else WriteFolder(output, id, name, edits, additions, files, warnings, changes.Banks, overlay.Manifest);
        int banks = edits.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key).Union(additions.Keys)
            .Union(changes.Banks.Where(pair => pair.Value.Any).Select(pair => pair.Key)).Count();
        // A shared actor scene is read once for each map that holds it.
        return new Result(count, banks, text.Lines, text.Languages,
            overlay.Files.Count + (overlay.Manifest.Own is null ? 0 : 1), [.. warnings.Distinct()],
            package ? Path.GetFullPath(output) : ModFolder(output, id));
    }

    sealed record Instance(Node3D Node, Transform3D Transform, string Path, string Key);

    /// <summary>The moved actors whose collision is baked into their map, and the changed map files for them.</summary>
    sealed class Collision(DumpFolder dump, bool move, List<string> warnings)
    {
        readonly Dictionary<string, HashSet<ulong>> _solid = new(StringComparer.Ordinal);
        readonly Dictionary<(string Bank, ulong Hash), CollisionMove> _moves = [];

        /// <param name="changed">The placement's changed position, rotation, and scale.</param>
        public void Moved(string bank, string name, ActorPlacement actor, IReadOnlyList<PlacementEdit> changed)
        {
            // Most actors make their own collision, which goes where they do.
            if (changed.Count == 0) return;
            if (!_solid.TryGetValue(bank, out var solid))
                _solid.Add(bank, solid = BakedCollision.Placements(dump, bank));
            if (!solid.Contains(actor.Hash)) return;
            if (!move)
            {
                warnings.Add($"{name}: its collision is baked into the map and stays where it was. Turn on "
                    + "\"Move baked collision\" to take it along.");
                return;
            }
            var from = CollisionPose.Of(actor);
            double[] Now(string field, double[] had) => changed.FirstOrDefault(edit => edit.Field == field) is { } found
                ? [found.Value[0], found.Value[1], found.Value[2]] : had;
            _moves[(bank, actor.Hash)] = new CollisionMove(bank, actor.Hash, name, from, new CollisionPose(
                Now("Translate", from.Translate), Now("Rotate", from.Rotate), Now("Scale", from.Scale)));
        }

        /// <summary>The changed collision files, as files of the mod.</summary>
        /// <param name="taken">The mod's other files. One of the user's own wins over Forge's.</param>
        /// <param name="folder">The mod's folder, or null for a package.</param>
        public IReadOnlyList<(string Path, byte[] Data)> Files(IEnumerable<string> taken, string? folder)
        {
            if (_moves.Count == 0) return [];
            var result = BakedCollisionMove.Build(dump, _moves.Values);
            foreach (var (item, why) in result.Failed)
                warnings.Add($"{item.Name}: its collision stays where it was, because Forge cannot move it ({why}).");
            var own = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var files = new List<(string Path, byte[] Data)>();
            foreach (var (path, data) in result.Files)
            {
                string inside = "romfs/" + path;
                if (own.Contains(inside))
                {
                    warnings.Add($"{inside}: your mod folder has this file, so the collision moves in it are not "
                        + "exported.");
                    continue;
                }
                files.Add((inside, data));
                if (folder is not null) Others(folder, inside);
            }
            if (files.Count > 0)
                warnings.Add($"Moved the baked collision of {result.Moved.Count} actor"
                    + $"{(result.Moved.Count == 1 ? "" : "s")}. The mod now holds a changed copy of "
                    + $"{string.Join(", ", files.Select(file => file.Path[(file.Path.LastIndexOf('/') + 1)..]))}, made "
                    + "from your game's files, so do not share this mod. Longshot uses one mod's copy of a file: "
                    + "another mod with the same file would replace this one, or be replaced.");
            return files;
        }

        /// <summary>Warns about another mod beside this one that has the same file.</summary>
        void Others(string folder, string file)
        {
            string? mods = System.IO.Path.GetDirectoryName(folder);
            if (mods is null || !Directory.Exists(mods)) return;
            foreach (string other in Directory.EnumerateDirectories(mods))
                if (!other.Equals(folder, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(System.IO.Path.Combine(other, file)))
                    warnings.Add($"{System.IO.Path.GetFileName(other)} also changes {file}. Only one of the two is "
                        + "used: the one lower in Longshot's list.");
        }
    }

    sealed record Original(ActorPlacement Actor, string Bank, string Age);

    /// <summary>An instance whose placement is not in its map's banks, and the banks that map can add to.</summary>
    /// <param name="Recorded">The instance carries a placement hash, rather than at most one guessed from its name.</param>
    /// <param name="Chosen">The hash a new actor was given, or zero. A duplicated instance carries it too.</param>
    /// <param name="Named">The instance is the one named after <paramref name="Chosen"/>.</param>
    sealed record ForeignCopy(ulong Hash, bool Recorded, string Scene, Transform3D Transform, string Path, string Age,
        (string Path, string Kind)[] Targets, ulong Chosen, bool Named, string Key,
        IReadOnlyDictionary<string, object?>? Parameters, bool Follows);

    static ForeignCopy Foreign(ulong hash, Node node, Transform3D transform, string path, string age,
        (string Path, string Kind)[] targets, string key, List<string> warnings)
    {
        ulong.TryParse(node.GetMeta(NewHashMeta, "").AsString(), NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out ulong chosen);
        return new ForeignCopy(hash, HasRecordedHash(node), node.SceneFilePath, transform, path, age, targets, chosen,
            node.Name.ToString().EndsWith($"_{chosen:x}", StringComparison.Ordinal), key,
            MapEdits.Parameters(node, age, path, warnings), node.HasMeta(MapEdits.RailMeta));
    }

    static void Collect(DumpFolder dump, string banc, Node3D map, ManifestDocument manifest, string modId,
        Dictionary<string, List<PlacementEdit>> edits, Dictionary<string, List<PlacementAddition>> additions,
        List<Original> known, HashSet<ulong> used, List<ForeignCopy> foreign, PartCheck parts, MapEdits changes,
        Collision collision, List<string> warnings)
    {
        if (map.GetNodeOrNull<Node3D>("Actors") is null)
            throw new InvalidOperationException($"{map.SceneFilePath} has no Actors node.");
        string age = MapPaths.ForBanc(banc).Age;
        var sources = FieldLoader.PlacementSources(dump, banc).ToArray();
        var originals = sources
            .SelectMany(source => ActorList.Read(dump.ReadByml(source.Path), source.Kind)
                .Where(actor => actor.Draw && actor.Hash != 0).Select(actor => (actor, source.Path)))
            .ToLookup(item => item.actor.Hash);
        foreach (var (actor, bank) in originals.SelectMany(group => group))
        {
            known.Add(new Original(actor, bank, age));
            used.Add(actor.Hash);
        }
        var edited = new Dictionary<ulong, List<Instance>>();
        // Actors still in the map in a form that is not exported.
        var local = new HashSet<ulong>();
        // Walk the whole map. An actor pasted onto the map root is as much a placement as one under Actors.
        foreach (var child in map.GetChildren()) Visit(child, Transform3D.Identity, child.Name.ToString());

        foreach (var (hash, instances) in edited.OrderBy(pair => pair.Key))
        {
            var matched = originals[hash];
            if (!matched.Any())
            {
                foreign.AddRange(instances.Select(instance => Foreign(hash, instance.Node, instance.Transform,
                    instance.Path, age, sources, instance.Key, warnings)));
                continue;
            }
            if (matched.Count() != 1)
            {
                warnings.Add($"{age}: placement 0x{hash:x16} has ambiguous identity in the dump.");
                continue;
            }
            var (actor, target) = matched.Single();
            var valid = instances.Where(instance => instance.Node.SceneFilePath == ProjectPaths.ModelScene(actor.Gyaml)).ToArray();
            if (valid.Length != instances.Count)
                warnings.Add($"{age}: replacing placement 0x{hash:x16} with a different model is not exported.");
            if (valid.Length == 0) continue;
            Instance original;
            if (valid.Length == 1) original = valid[0];
            else
            {
                var named = valid.Where(instance => OriginalName(instance.Node, actor)).ToArray();
                if (named.Length != 1)
                {
                    warnings.Add($"{age}: keep the original name when duplicating placement 0x{hash:x16}.");
                    continue;
                }
                original = named[0];
                foreach (var copy in valid.Where(instance => instance != original).OrderBy(instance => instance.Path, StringComparer.Ordinal))
                {
                    if (!AddCopy(modId, target, actor, copy.Transform, copy.Path, copy.Key,
                            MapEdits.Parameters(copy.Node, age, copy.Path, warnings), used, additions, changes,
                            warnings))
                        continue;
                    if (actor.SourceRecord?.ContainsKey("Phive") == true)
                        warnings.Add($"{copy.Path}: duplicate exported with its parameters. Baked collision "
                            + "and links are not copied.");
                }
            }
            if (!edits.TryGetValue(target, out var list)) edits.Add(target, list = []);
            int before = list.Count;
            AddPoseChanges(original.Node.Name.ToString(), actor, original.Transform, list, warnings);
            collision.Moved(target, original.Node.Name.ToString(), actor, list.Skip(before).ToArray());
            changes.Place(original.Key, target, actor.Hash, actor);
            changes.ChangeParameters(original.Node, actor, target, age, original.Path);
        }
        // Only an actor the map shows can have been deleted from it.
        foreach (var group in originals)
        {
            bool shown = group.Any(item => manifest.Files.ContainsKey(ProjectPaths.ModelScene(item.actor.Gyaml)));
            foreach (var (actor, bank) in group)
            {
                if (edited.ContainsKey(group.Key) || local.Contains(group.Key)) changes.Present(bank, actor.Hash);
                else if (shown && group.Count() == 1) changes.Absent(bank, actor);
            }
        }

        bool OriginalName(Node3D node, ActorPlacement actor)
        {
            string canonical = node.GetMeta("ocarina_child_hash", "").AsString().TrimStart('0');
            if (canonical.Length == 0) canonical = $"{actor.Hash:x}";
            return node.Name == $"{ProjectPaths.Safe(actor.Gyaml)}_{canonical}";
        }

        void Visit(Node node, Transform3D parent, string path)
        {
            var transform = node is Node3D spatial ? spatial.TopLevel ? spatial.Transform : parent * spatial.Transform : parent;
            if (node is Node3D actorNode && node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal))
            {
                ulong hash = PlacementHash(actorNode, age);
                if (hash == 0 && HasRecordedHash(actorNode))
                    warnings.Add($"{path}: its placement identity cannot be read, so it is not exported.");
                else if (hash == 0)
                    foreign.Add(Foreign(0, node, transform, path, age, sources, MapEdits.Key(map, node), warnings));
                else
                {
                    if (!edited.TryGetValue(hash, out var instances)) edited.Add(hash, instances = []);
                    instances.Add(new Instance(actorNode, transform, path, MapEdits.Key(map, node)));
                }
                changes.Links(map, actorNode, path);
                parts.Check(actorNode, path, warnings);
                return;
            }
            // A placed actor keeps its metadata after Make Local, but no longer says which model it is.
            if (node.HasMeta("ocarina_source") || node.HasMeta("ocarina_hash"))
            {
                if (node is Node3D kept && PlacementHash(kept, age) is var held && held != 0) local.Add(held);
                warnings.Add($"{path}: not an instance of its model scene, so it is not exported. "
                    + "Undo Make Local, or paste an instance of the actor again.");
                return;
            }
            // A part of a model pasted among the actors, or anywhere else in the map, places nothing in the game.
            if (node is MeshInstance3D loose && (path.StartsWith("Actors/", StringComparison.Ordinal)
                || loose.Mesh?.ResourcePath.StartsWith("res://models/", StringComparison.Ordinal) == true))
                warnings.Add($"{path}: a mesh on its own is not an actor and is not exported. "
                    + "Copy the whole actor that has it.");
            if (node is Path3D line) changes.Path(map, line, transform, path, sources);
            foreach (var child in node.GetChildren()) Visit(child, transform, $"{path}/{child.Name}");
        }
    }

    /// <summary>
    /// Warns about changes a map makes inside an actor: nodes added under it, and meshes changed through editable
    /// children. Changes to a model scene itself are found by <see cref="ModelEdits"/>.
    /// </summary>
    sealed class PartCheck : IDisposable
    {
        readonly Dictionary<string, Node> _models = new(StringComparer.Ordinal);

        public void Check(Node3D actor, string path, List<string> warnings)
        {
            // Nothing inside it, either untouched or standing in for a model the map leaves alone.
            if (actor.GetChildCount() == 0) return;
            if (!_models.TryGetValue(actor.SceneFilePath, out var model))
            {
                var packed = ResourceLoader.Load<PackedScene>(actor.SceneFilePath);
                if (packed is null) return;
                _models.Add(actor.SceneFilePath, model = packed.Instantiate());
            }
            Walk(actor);

            void Walk(Node node)
            {
                foreach (var child in node.GetChildren())
                {
                    string inside = actor.GetPathTo(child).ToString();
                    // A model's own nodes belong to the instance. A map owns the ones it added.
                    var owner = child.Owner;
                    if (owner is not null && owner != actor && !actor.IsAncestorOf(owner))
                    {
                        warnings.Add($"{path}/{inside}: added inside an actor. A mod cannot add parts to an actor.");
                        continue;
                    }
                    if (child is MeshInstance3D mesh && model.GetNodeOrNull(inside) is MeshInstance3D original
                        && Changed(mesh, original))
                        warnings.Add($"{path}/{inside}: this part of the actor was changed. "
                            + "A mod cannot change what an actor looks like.");
                    Walk(child);
                }
            }
        }

        static bool Changed(MeshInstance3D mesh, MeshInstance3D original) =>
            !mesh.Transform.IsEqualApprox(original.Transform) || mesh.Visible != original.Visible
            || (mesh.Mesh?.ResourcePath ?? "") != (original.Mesh?.ResourcePath ?? "")
            || (mesh.MaterialOverride?.ResourcePath ?? "") != (original.MaterialOverride?.ResourcePath ?? "");

        public void Dispose()
        {
            foreach (var model in _models.Values) model.Free();
        }
    }

    /// <summary>Whether Forge wrote a placement identity on this instance. A pasted or duplicated actor keeps it.</summary>
    static bool HasRecordedHash(Node node) => node.HasMeta("ocarina_hash") || node.HasMeta("ocarina_child_hash")
        || node.HasMeta("ocarina_adult_hash");

    /// <summary>
    /// Adds the actors that are not their map's own: those copied from another generated map, and new instances of an
    /// asset library or generated model.
    /// </summary>
    static void AddForeignCopies(DumpFolder dump, ProjectRequest request, string modId, List<Original> known,
        HashSet<ulong> used, List<ForeignCopy> copies, Dictionary<string, List<PlacementAddition>> additions,
        MapEdits changes, List<string> warnings)
    {
        var byHash = known.ToLookup(original => original.Actor.Hash);
        var created = new List<(ForeignCopy Instance, string Gyaml)>();
        var actors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string gyaml in known.Select(original => original.Actor.Gyaml).Concat(request.LibraryActors))
            actors[ProjectPaths.ModelScene(gyaml)] = gyaml;
        foreach (var copy in copies)
        {
            var matched = byHash[copy.Hash].ToArray();
            if (matched.Length == 0 && !copy.Recorded)
            {
                if (actors.TryGetValue(copy.Scene, out var gyaml)) created.Add((copy, gyaml));
                else warnings.Add($"{copy.Path}: not an actor from the asset library or a generated map, "
                    + "so it is not exported.");
                continue;
            }
            if (matched.Length == 0)
            {
                warnings.Add($"{copy.Age}: placement 0x{copy.Hash:x16} is not in any generated map's banks.");
                continue;
            }
            // A hash can appear in both ages of the source map. Take the destination's age when there is a choice.
            var source = matched.Where(original => ProjectPaths.ModelScene(original.Actor.Gyaml) == copy.Scene)
                .OrderBy(original => original.Age == copy.Age ? 0 : 1)
                .ThenBy(original => original.Bank, StringComparer.Ordinal)
                .FirstOrDefault();
            if (source is null)
            {
                warnings.Add($"{copy.Age}: replacing placement 0x{copy.Hash:x16} with a different model is not exported.");
                continue;
            }
            // Keep the static or dynamic kind the actor had. A map with one bank takes either.
            string kept = copy.Follows ? "static" : source.Actor.Source;
            string target = copy.Targets.OrderBy(item => item.Kind == kept ? 0 : 1).First().Path;
            if (!AddCopy(modId, target, source.Actor, copy.Transform, copy.Path, copy.Key, copy.Parameters, used,
                    additions, changes, warnings)) continue;
            warnings.Add($"{copy.Path}: copied from {source.Bank} into {target} with its parameters. "
                + "The game's links, rails, and baked collision are not copied.");
        }

        // A new actor goes in the kind of bank the game usually places it in.
        var kinds = known.GroupBy(original => original.Actor.Gyaml, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Actor.Source, StringComparer.Ordinal);
        var unknown = created.Select(item => item.Gyaml).Where(gyaml => !kinds.ContainsKey(gyaml))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var (gyaml, kind) in ActorLibrary.Placed(dump, [], unknown)) kinds[gyaml] = kind;
        // The instance that is named after a chosen hash takes it before any duplicate of it.
        foreach (var (instance, gyaml) in created.OrderBy(item => item.Instance.Named ? 0 : 1))
        {
            // Only an actor of the static file can follow a rail.
            string? kind = instance.Follows ? "static" : kinds.GetValueOrDefault(gyaml);
            string target = instance.Targets.OrderBy(item => item.Kind == kind ? 0 : 1).First().Path;
            if (!AddCopy(modId, target, new ActorPlacement { Gyaml = gyaml }, instance.Transform, instance.Path,
                    instance.Key, instance.Parameters, used, additions, changes, warnings, instance.Chosen)) continue;
            warnings.Add($"{instance.Path}: added {gyaml} to {target} as a new actor with "
                + (instance.Parameters is { Count: > 0 } ? "your parameters. " : "default settings. ")
                + (!kinds.ContainsKey(gyaml)
                    ? "No map in the dump places this actor, so it may not work."
                    : "Whether it works in this map is not checked."));
        }
    }

    static bool AddCopy(string modId, string target, ActorPlacement actor, Transform3D transform, string path,
        string key, IReadOnlyDictionary<string, object?>? edited, HashSet<ulong> used,
        Dictionary<string, List<PlacementAddition>> additions, MapEdits changes, List<string> warnings,
        ulong chosen = 0)
    {
        if (!TryPose(transform, actor, out var angles, out var scale))
        {
            warnings.Add($"{path}: the actor has an unsupported transform, such as a skew, and is not exported.");
            return false;
        }
        ulong hash = chosen;
        int retry = 0;
        while (hash == 0 || !used.Add(hash))
        {
            byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes($"{modId}\n{target}\n{path}\n{retry++}"));
            hash = (BinaryPrimitives.ReadUInt64LittleEndian(digest) & ((1UL << 62) - 1)) | (1UL << 62);
        }
        if (!additions.TryGetValue(target, out var list)) additions.Add(target, list = []);
        var original = PlacementParameters.Of(actor);
        var parameters = edited is null ? original : PlacementParameters.Typed(original, edited, path, warnings);
        list.Add(new PlacementAddition(hash, actor.Gyaml, Vector(transform.Origin), Vector(angles), Vector(scale),
            parameters));
        // A new placement has none of the game's links yet.
        changes.Place(key, target, hash, null);
        return true;
    }

    internal static ulong PlacementHash(Node3D node, string age)
    {
        string text = node.GetMeta($"ocarina_{age}_hash", "").AsString();
        if (text.Length == 0) text = node.GetMeta("ocarina_hash", "").AsString();
        if (text.Length == 0)
        {
            // Generated scenes before placement metadata included the hash in the instance name.
            string name = node.Name.ToString();
            string prefix = Path.GetFileNameWithoutExtension(node.SceneFilePath) + "_";
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                string suffix = name[prefix.Length..];
                int separator = suffix.IndexOf('_');
                text = separator >= 0 ? suffix[..separator] : suffix;
                // Godot can append a decimal duplicate suffix to a 16-digit bank hash.
                if (text.Length > 16 && text[16..].All(char.IsAsciiDigit)) text = text[..16];
            }
        }
        return ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hash) ? hash : 0;
    }

    static void AddPoseChanges(string name, ActorPlacement actor, Transform3D edited, List<PlacementEdit> edits, List<string> warnings)
    {
        var original = ProjectEmitter.ToTransform(actor.Matrix());
        if (!edited.IsFinite())
        {
            warnings.Add($"{name}: a non-finite transform cannot be exported.");
            return;
        }
        int start = edits.Count;
        Add("Translate", edited.Origin, original.Origin);
        if (!Same(edited.Basis, original.Basis))
        {
            if (!TryPose(edited, actor, out var angles, out var scale))
            {
                warnings.Add($"{name}: the edited basis cannot be represented as a placement rotation and scale.");
                edits.RemoveRange(start, edits.Count - start);
                return;
            }
            var sourceScale = new Vector3((float)actor.Sx, (float)actor.Sy, (float)actor.Sz);
            var sourceRotation = new Vector3((float)actor.Rx, (float)actor.Ry, (float)actor.Rz);
            Add("Rotate", angles, sourceRotation);
            Add("Scale", scale, sourceScale);
        }

        void Add(string field, Vector3 current, Vector3 previous)
        {
            bool same = field == "Translate"
                ? current.DistanceTo(previous) <= 0.00005f + 0.0000002f * previous.Length()
                : Close(current, previous);
            if (same) return;
            bool addsField = actor.SourceRecord?.ContainsKey(field) == false;
            edits.Add(new PlacementEdit(actor.Hash, field, [current.X, current.Y, current.Z], addsField, actor.Index));
        }
    }

    static float[] Vector(Vector3 value) => [value.X, value.Y, value.Z];

    static bool TryPose(Transform3D transform, ActorPlacement actor, out Vector3 angles, out Vector3 scale)
    {
        var b = transform.Basis;
        scale = new Vector3(
            MathF.CopySign(b.X.Length(), (float)actor.Sx),
            MathF.CopySign(b.Y.Length(), (float)actor.Sy),
            MathF.CopySign(b.Z.Length(), (float)actor.Sz));
        angles = default;
        float determinant = b.Determinant();
        if (!transform.IsFinite() || !float.IsFinite(determinant) || !scale.IsFinite() || determinant == 0
            || Math.Min(Math.Abs(scale.X), Math.Min(Math.Abs(scale.Y), Math.Abs(scale.Z))) < 1e-6f)
            return false;
        if ((determinant < 0) != ((scale.X < 0) ^ (scale.Y < 0) ^ (scale.Z < 0))) scale.X = -scale.X;
        var rotation = new Basis(b.X / scale.X, b.Y / scale.Y, b.Z / scale.Z);
        var unscaled = ProjectEmitter.ToTransform(BindPose.Matrix(0, 0, 0, actor.Rx, actor.Ry, actor.Rz, 1, 1, 1));
        if (Same(rotation, unscaled.Basis)) angles = new Vector3((float)actor.Rx, (float)actor.Ry, (float)actor.Rz);
        else
        {
            // Godot's own angles are too coarse next to a quarter turn about Y.
            var (x, y, z) = BindPose.Angles(rotation.X.X, rotation.X.Y, rotation.X.Z, rotation.Y.X, rotation.Y.Y,
                rotation.Z.X, rotation.Z.Y);
            angles = new Vector3((float)x, (float)y, (float)z);
        }
        var rebuilt = ProjectEmitter.ToTransform(BindPose.Matrix(0, 0, 0, angles.X, angles.Y, angles.Z, scale.X, scale.Y, scale.Z));
        return Same(rebuilt.Basis, b);
    }

    static bool Same(Basis a, Basis b) => Close(a.X, b.X) && Close(a.Y, b.Y) && Close(a.Z, b.Z);
    static bool Close(Vector3 a, Vector3 b) => a.DistanceTo(b) <= 0.00001f * Math.Max(1, Math.Max(a.Length(), b.Length()));
}
