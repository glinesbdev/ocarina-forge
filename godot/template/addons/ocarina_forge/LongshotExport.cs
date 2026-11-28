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
    internal sealed record Result(int Changes, int Banks, List<string> Warnings);

    public static Result Export(string projectDir, string output, string id)
    {
        if (!ValidId(id)) throw new InvalidOperationException("Use a Longshot mod ID such as local/my-map-mod.");
        var request = ManifestStore.LoadRequest(projectDir);
        var manifest = ManifestStore.Load(projectDir);
        string[] maps = manifest?.Files.Where(pair => pair.Value.Kind == "map").Select(pair => pair.Key)
            .Order(StringComparer.Ordinal).ToArray() ?? [];
        if (request.ModelsOnly || maps.Length == 0)
            throw new InvalidOperationException("Generate a map before exporting a placement mod.");

        var dump = DumpFolder.Open(request.Dump);
        var edits = new Dictionary<string, List<PlacementEdit>>(StringComparer.Ordinal);
        var additions = new Dictionary<string, List<PlacementAddition>>(StringComparer.Ordinal);
        var warnings = new List<string>();
        foreach (string path in maps)
        {
            // Read the just-saved shared and age-specific scenes even when the editor has older instances open.
            using var packed = ResourceLoader.Load<PackedScene>(path, cacheMode: ResourceLoader.CacheMode.IgnoreDeep);
            if (packed is null) throw new InvalidOperationException($"Could not load generated map {path}.");
            var map = packed.Instantiate<Node3D>();
            try
            {
                string banc = map.GetMeta("ocarina_banc", "").AsString();
                if (!IsBankPath(banc) || (path != MapPaths.ForBanc(banc).Scene && path != ProjectPaths.LegacyMapScene)
                    || !dump.Exists(banc))
                    throw new InvalidOperationException($"Could not find the original placement bank for {path}.");
                Collect(dump, banc, map, manifest!, id, edits, additions, warnings);
            }
            finally
            {
                map.Free();
            }
        }
        int count = edits.Values.Sum(list => list.Count) + additions.Values.Sum(list => list.Count);
        Write(output, id, id.Split('/')[1].Replace('-', ' '), edits, additions);
        return new Result(count, edits.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key).Union(additions.Keys).Count(), warnings);
    }

    sealed record Instance(Node3D Node, Transform3D Transform, string Path);

    static void Collect(DumpFolder dump, string banc, Node3D map, ManifestDocument manifest, string modId,
        Dictionary<string, List<PlacementEdit>> edits, Dictionary<string, List<PlacementAddition>> additions, List<string> warnings)
    {
        var actors = map.GetNodeOrNull<Node3D>("Actors")
            ?? throw new InvalidOperationException($"{map.SceneFilePath} has no Actors node.");
        string age = MapPaths.ForBanc(banc).Age;
        var originals = FieldLoader.PlacementSources(dump, banc)
            .SelectMany(source => ActorList.Read(dump.ReadByml(source.Path), source.Kind)
                .Where(actor => actor.Draw && actor.Hash != 0).Select(actor => (actor, source.Path)))
            .ToLookup(item => item.actor.Hash);
        var edited = new Dictionary<ulong, List<Instance>>();
        var used = originals.Select(group => group.Key).ToHashSet();
        Visit(actors, Transform3D.Identity, "Actors");

        foreach (var (hash, instances) in edited.OrderBy(pair => pair.Key))
        {
            var matched = originals[hash];
            if (matched.Count() != 1)
            {
                warnings.Add($"{age}: placement 0x{hash:x16} is missing from the dump or has ambiguous identity.");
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
                    AddDuplicate(copy, actor, target);
            }
            if (!edits.TryGetValue(target, out var list)) edits.Add(target, list = []);
            AddPoseChanges(original.Node.Name.ToString(), actor, original.Transform, list, warnings);
        }
        int missing = originals.Count(group => !edited.ContainsKey(group.Key)
            && group.Any(item => manifest.Files.ContainsKey(ProjectPaths.ModelScene(item.actor.Gyaml))));
        if (missing > 0)
            warnings.Add($"{banc}: {missing} original placements are absent. Removing actors is not exported.");

        bool OriginalName(Node3D node, ActorPlacement actor)
        {
            string canonical = node.GetMeta("ocarina_child_hash", "").AsString().TrimStart('0');
            if (canonical.Length == 0) canonical = $"{actor.Hash:x}";
            return node.Name == $"{ProjectPaths.Safe(actor.Gyaml)}_{canonical}";
        }

        void AddDuplicate(Instance instance, ActorPlacement actor, string target)
        {
            if (!TryPose(instance.Transform, actor, out var angles, out var scale))
            {
                warnings.Add($"{instance.Path}: the duplicated actor has an unsupported transform.");
                return;
            }
            ulong hash;
            int retry = 0;
            do
            {
                byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes($"{modId}\n{target}\n{instance.Path}\n{retry++}"));
                hash = (BinaryPrimitives.ReadUInt64LittleEndian(digest) & ((1UL << 62) - 1)) | (1UL << 62);
            } while (!used.Add(hash));
            if (!additions.TryGetValue(target, out var list)) additions.Add(target, list = []);
            list.Add(new PlacementAddition(hash, actor.Gyaml, Vector(instance.Transform.Origin), Vector(angles), Vector(scale)));
            if (actor.SourceRecord?.ContainsKey("Phive") == true)
                warnings.Add($"{instance.Path}: duplicate exported with actor defaults. Baked collision is not copied.");
        }

        void Visit(Node node, Transform3D parent, string path)
        {
            var transform = node is Node3D spatial ? spatial.TopLevel ? spatial.Transform : parent * spatial.Transform : parent;
            if (node is Node3D actorNode && node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal))
            {
                ulong hash = PlacementHash(actorNode, age);
                if (hash == 0)
                    warnings.Add($"{node.Name}: no original placement identity. Added or renamed actors are not exported.");
                else
                {
                    if (!edited.TryGetValue(hash, out var instances)) edited.Add(hash, instances = []);
                    instances.Add(new Instance(actorNode, transform, path));
                }
                return;
            }
            foreach (var child in node.GetChildren()) Visit(child, transform, $"{path}/{child.Name}");
        }
    }

    static ulong PlacementHash(Node3D node, string age)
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
        if (edits.Count != start && actor.SourceRecord?.ContainsKey("Phive") == true)
            warnings.Add($"{name}: transform exported. Any baked collision stays at its original position.");

        void Add(string field, Vector3 current, Vector3 previous)
        {
            bool same = field == "Translate"
                ? current.DistanceTo(previous) <= 0.00005f + 0.0000002f * previous.Length()
                : Close(current, previous);
            if (same) return;
            bool addsField = actor.SourceRecord?.ContainsKey(field) == false;
            edits.Add(new PlacementEdit(actor.Hash, field, [current.X, current.Y, current.Z], addsField));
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
        angles = Same(rotation, unscaled.Basis)
            ? new Vector3((float)actor.Rx, (float)actor.Ry, (float)actor.Rz) : rotation.GetEuler(EulerOrder.Zyx);
        var rebuilt = ProjectEmitter.ToTransform(BindPose.Matrix(0, 0, 0, angles.X, angles.Y, angles.Z, scale.X, scale.Y, scale.Z));
        return Same(rebuilt.Basis, b);
    }

    static bool Same(Basis a, Basis b) => Close(a.X, b.X) && Close(a.Y, b.Y) && Close(a.Z, b.Z);
    static bool Close(Vector3 a, Vector3 b) => a.DistanceTo(b) <= 0.00001f * Math.Max(1, Math.Max(a.Length(), b.Length()));
}
