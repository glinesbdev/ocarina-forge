using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Finds changes to generated model scenes. A mod export holds placements and text, so these are only reported.
/// A generated model scene is regular: a root, a skeleton, an animation player, and one node for each mesh the
/// manifest lists, drawing its own model's mesh. Edits to mesh and material files are not found.
/// </summary>
public static partial class ModelEdits
{
    /// <summary>What the generator sets on a mesh node.</summary>
    static readonly HashSet<string> MeshProperties = new(StringComparer.Ordinal)
    {
        "mesh", "material_override", "cast_shadow", "skin", "skeleton", "visibility_range_begin", "visibility_range_end",
    };

    const int Shown = 4;

    sealed class Node(string name, string type)
    {
        public string Name { get; } = name;
        public string Type { get; } = type;
        public Dictionary<string, string> Properties { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>One warning for each model scene that was changed.</summary>
    public static List<string> Check(string projectDir, ManifestDocument manifest)
    {
        var warnings = new List<string>();
        var meshes = manifest.Files.Where(pair => pair.Value.Kind == "mesh").Select(pair => pair.Key).ToList();
        foreach (var (scene, entry) in manifest.Files.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (entry.Kind != "model") continue;
            string path = ProjectPaths.Disk(projectDir, scene);
            if (!File.Exists(path)) continue;
            string folder = scene[..(scene.LastIndexOf('/') + 1)];
            var own = meshes.Where(mesh => mesh.StartsWith(folder + "meshes/", StringComparison.Ordinal));
            var found = Inspect(File.ReadLines(path), folder, own);
            if (found.Count == 0) continue;
            string more = found.Count > Shown ? $"; and {found.Count - Shown} more" : "";
            warnings.Add($"{scene} has edits the mod does not include: {string.Join("; ", found.Take(Shown))}{more}. "
                + "An export changes where actors stand and what the text says, not what a model looks like.");
        }
        return warnings;
    }

    /// <summary>The ways the lines of a model's <c>.tscn</c> differ from what the generator writes.</summary>
    static List<string> Inspect(IEnumerable<string> lines, string folder, IEnumerable<string> ownMeshes)
    {
        var resources = new Dictionary<string, string>(StringComparer.Ordinal);
        var nodes = new List<Node>();
        Node? node = null;
        foreach (string line in lines)
        {
            if (line.StartsWith('[') && line.Contains(' '))
            {
                node = null;
                var attributes = Attribute().Matches(line)
                    .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value, StringComparer.Ordinal);
                if (line.StartsWith("[ext_resource ", StringComparison.Ordinal)
                    && attributes.TryGetValue("id", out var id) && attributes.TryGetValue("path", out var resource))
                    resources[id] = resource;
                else if (line.StartsWith("[node ", StringComparison.Ordinal))
                {
                    string type = line.Contains(" instance=", StringComparison.Ordinal) ? "instanced scene"
                        : attributes.GetValueOrDefault("type", "overridden node");
                    nodes.Add(node = new Node(attributes.GetValueOrDefault("name", "?"), type));
                }
            }
            else if (node is not null && Property().Match(line) is { Success: true } property)
                node.Properties[property.Groups[1].Value] = property.Groups[2].Value;
        }

        var found = new List<string>();
        var drawn = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (item, index) in nodes.Select((item, index) => (item, index)))
        {
            if (index == 0 || item.Type == "AnimationPlayer") continue;
            if (item.Type == "Skeleton3D" && item.Name == "Skeleton")
            {
                var moved = item.Properties.Keys.Where(key => key is "transform" or "visible").ToArray();
                if (moved.Length > 0) found.Add($"the skeleton's {string.Join(" and ", moved)} changed");
                continue;
            }
            if (item.Type != "MeshInstance3D")
            {
                found.Add($"{item.Name} was added ({item.Type})");
                continue;
            }
            string mesh = Referenced(item, "mesh");
            if (!mesh.StartsWith(folder + "meshes/", StringComparison.Ordinal))
            {
                found.Add(mesh.Length == 0 ? $"{item.Name} draws a mesh built in the editor"
                    : $"{item.Name} draws the mesh {mesh}");
                continue;
            }
            drawn.Add(mesh);
            if (!GeneratedName(item.Name, mesh)) found.Add($"{item.Name} was added or renamed");
            string material = Referenced(item, "material_override");
            if (material != ProjectPaths.WaterMaterial
                && !material.StartsWith(folder + "materials/", StringComparison.Ordinal))
                found.Add($"{item.Name} has another material");
            var changed = item.Properties.Keys.Where(key => !MeshProperties.Contains(key)).ToArray();
            if (changed.Length > 0) found.Add($"{item.Name} changed ({string.Join(", ", changed)})");
        }
        found.AddRange(ownMeshes.Where(mesh => !drawn.Contains(mesh)).Order(StringComparer.Ordinal)
            .Select(mesh => $"the node drawing {Path.GetFileName(mesh)} was removed"));
        return found;

        string Referenced(Node item, string property) =>
            item.Properties.TryGetValue(property, out var value) && Reference().Match(value) is { Success: true } match
                ? resources.GetValueOrDefault(match.Groups[1].Value, "") : "";
    }

    /// <summary>
    /// A mesh file is <c>part_lodN.res</c>. Its node is <c>part</c>, or <c>part_lodN</c> past the first level, with a
    /// number after it when two parts share a name.
    /// </summary>
    static bool GeneratedName(string name, string mesh)
    {
        string stem = Path.GetFileNameWithoutExtension(mesh);
        if (stem.EndsWith("_lod0", StringComparison.Ordinal)) stem = stem[..^5];
        if (name == stem) return true;
        return name.StartsWith(stem + "_", StringComparison.Ordinal) && name[(stem.Length + 1)..].All(char.IsAsciiDigit);
    }

    [GeneratedRegex(@"(\w+)=""([^""]*)""")]
    private static partial Regex Attribute();

    [GeneratedRegex(@"^([A-Za-z_][A-Za-z0-9_/]*) = (.*)$")]
    private static partial Regex Property();

    [GeneratedRegex(@"^ExtResource\(""([^""]+)""\)")]
    private static partial Regex Reference();
}
