using System.Globalization;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>A placement of the game's, as a recipe names it.</summary>
public class PrefabSource
{
    /// <summary>Its placement file.</summary>
    public string Bank { get; set; } = "";
    /// <summary>Its hash, as sixteen hex digits.</summary>
    public string Hash { get; set; } = "";
    /// <summary>The actor it places, to notice a dump that differs.</summary>
    public string Actor { get; set; } = "";
}

public sealed class PrefabPart : PrefabSource
{
    /// <summary>A <see cref="PrefabLayer"/>, in lower case.</summary>
    public string Layer { get; set; } = "";
    /// <summary>Whether the part is placed with the prefab.</summary>
    public bool On { get; set; }
}

/// <summary>A logic group with members among the parts.</summary>
public sealed class PrefabGroup
{
    public string Bank { get; set; } = "";
    public string Hash { get; set; } = "";
    public string Logic { get; set; } = "";
    /// <summary>
    /// Whether the group comes with the prefab. Only one with every member chosen can. One whose logic module is not
    /// a <c>Common_</c> one starts off.
    /// </summary>
    public bool On { get; set; }
}

/// <summary>The building as one age of its map has it.</summary>
public sealed class PrefabVariant
{
    /// <summary><c>child</c>, <c>adult</c>, or empty for a map without ages.</summary>
    public string Age { get; set; } = "";
    /// <summary>The path the map's placement files share.</summary>
    public string Map { get; set; } = "";
    /// <summary>The placement the building was found around. The prefab's origin is where it stands.</summary>
    public PrefabSource Origin { get; set; } = new();
    public List<PrefabPart> Parts { get; set; } = [];
    public List<PrefabGroup> Groups { get; set; } = [];
}

/// <summary>
/// Which of the game's placements make up a prefab. A recipe names them and holds none of the game's data: positions,
/// settings, and models are read from the dump when it is used.
/// </summary>
public sealed class PrefabRecipe
{
    public const int CurrentFormat = 1;

    public int Format { get; set; } = CurrentFormat;
    public string Name { get; set; } = "";
    public List<PrefabVariant> Variants { get; set; } = [];
}

/// <param name="Local">Its transform beside the prefab's origin, which has no scale: a row-major 4 by 4 matrix.</param>
public sealed record ResolvedPart(PrefabPart Part, ActorPlacement Actor, double[] Local)
{
    /// <summary>The story condition the game gives the placement (<c>Presence</c>), or null.</summary>
    public IReadOnlyDictionary<string, object?>? Presence =>
        Actor.SourceRecord?.GetValueOrDefault("Presence") as IReadOnlyDictionary<string, object?>;
}

/// <param name="Problems">The parts the dump does not have as the recipe names them.</param>
public sealed record ResolvedPrefab(ActorPlacement Origin, IReadOnlyList<ResolvedPart> Parts,
    IReadOnlyList<string> Problems);

/// <summary>The dump's placements, by the file and hash a recipe or an instance names them with.</summary>
public sealed class PrefabPlacements(DumpFolder dump)
{
    readonly Dictionary<string, Dictionary<ulong, ActorPlacement>> _files = new(StringComparer.Ordinal);

    /// <summary>The placement, or null with the reason when the dump does not have it as it is named.</summary>
    /// <param name="actor">The actor it should place.</param>
    public ActorPlacement? Find(string bank, ulong hash, string actor, out string? why)
    {
        why = null;
        if (!_files.TryGetValue(bank, out var placements))
        {
            placements = PrefabRecipes.IsPlacementFile(dump, bank) && dump.Exists(bank)
                ? ActorList.Read(dump.ReadByml(bank), bank)
                    .GroupBy(item => item.Hash).ToDictionary(group => group.Key, group => group.First())
                : [];
            _files.Add(bank, placements);
        }
        if (!placements.TryGetValue(hash, out var found))
            why = $"{actor}: no placement 0x{PrefabRecipes.Text(hash)} in {bank}";
        else if (found.Gyaml != actor)
            why = $"{actor}: placement 0x{PrefabRecipes.Text(hash)} of {bank} is {found.Gyaml}";
        else return found;
        return null;
    }
}

/// <summary>Makes, keeps, and reads back recipes, in a project's <c>prefabs/</c> folder.</summary>
public static class PrefabRecipes
{
    public const string Folder = "prefabs";

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>A recipe with a variant for each building given, the first being the one asked for.</summary>
    public static PrefabRecipe From(string name, IEnumerable<Building> buildings) => new()
    {
        Name = name,
        Variants = buildings.Select(Variant).ToList(),
    };

    static PrefabVariant Variant(Building building)
    {
        return new PrefabVariant
        {
            Age = building.Map.Age,
            Map = building.Map.Name,
            Origin = new PrefabSource
            {
                Bank = building.Origin.Bank, Hash = Text(building.Origin.Actor.Hash),
                Actor = building.Origin.Actor.Gyaml,
            },
            Parts = building.Parts.Select(part => new PrefabPart
            {
                Bank = part.Placement.Bank, Hash = Text(part.Actor.Hash), Actor = part.Actor.Gyaml,
                Layer = part.Layer.ToString().ToLowerInvariant(), On = part.On,
            }).ToList(),
            Groups = building.Groups.Select(group => new PrefabGroup
            {
                Bank = group.Group.Bank, Hash = Text(group.Group.Hash), Logic = group.Group.Logic,
                On = group.On,
            }).ToList(),
        };
    }

    public static string PathOf(string projectDir, string name) =>
        Path.Combine(projectDir, Folder, ProjectPaths.Safe(name) + ".json");

    /// <summary>Writes a recipe into a project. A recipe of the same name is not replaced.</summary>
    /// <returns>The file written.</returns>
    public static string Save(string projectDir, PrefabRecipe recipe)
    {
        string path = PathOf(projectDir, recipe.Name);
        if (File.Exists(path))
            throw new InvalidOperationException($"{path} exists. Choose another name, or delete it.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(recipe, Json) + "\n");
        return path;
    }

    /// <summary>Writes a recipe in place of the file it was read from.</summary>
    public static void Replace(string path, PrefabRecipe recipe)
    {
        // Whole, or not at all: the old file stays until the new one is written.
        string staging = path + ".forge-tmp";
        File.WriteAllText(staging, JsonSerializer.Serialize(recipe, Json) + "\n");
        File.Move(staging, path, overwrite: true);
    }

    /// <summary>A recipe that can be changed without changing the one it was copied from.</summary>
    public static PrefabRecipe Copy(PrefabRecipe recipe) =>
        JsonSerializer.Deserialize<PrefabRecipe>(JsonSerializer.Serialize(recipe, Json), Json)!;

    public static PrefabRecipe Load(string path)
    {
        PrefabRecipe? recipe;
        try { recipe = JsonSerializer.Deserialize<PrefabRecipe>(File.ReadAllText(path), Json); }
        catch (JsonException exc) { throw new InvalidOperationException($"{path} is not a recipe: {exc.Message}"); }
        if (recipe is null) throw new InvalidOperationException($"{path} is not a recipe.");
        if (recipe.Format != PrefabRecipe.CurrentFormat)
            throw new InvalidOperationException($"{path} is a recipe of format {recipe.Format}. "
                + $"This Forge reads format {PrefabRecipe.CurrentFormat}.");
        return recipe;
    }

    /// <summary>Reads a variant's chosen parts from the dump.</summary>
    /// <param name="all">Also read the parts that are off.</param>
    /// <param name="also">Which of the parts that are off to read as well.</param>
    public static ResolvedPrefab Resolve(DumpFolder dump, PrefabVariant variant, bool all = false,
        Func<PrefabPart, bool>? also = null)
    {
        var placements = new PrefabPlacements(dump);
        var problems = new List<string>();
        var origin = Find(variant.Origin, out string? why)
            ?? throw new ImportException($"the prefab's origin cannot be read: {why}");
        var from = BindPose.Invert(BindPose.Matrix(origin.X, origin.Y, origin.Z, origin.Rx, origin.Ry, origin.Rz,
            1, 1, 1));
        var parts = new List<ResolvedPart>();
        foreach (var part in variant.Parts.Where(part => all || part.On || also?.Invoke(part) == true))
        {
            if (Find(part, out string? reason) is { } actor)
                parts.Add(new ResolvedPart(part, actor, BindPose.Multiply(from, actor.Matrix())));
            else problems.Add(reason!);
        }
        return new ResolvedPrefab(origin, parts, problems);

        ActorPlacement? Find(PrefabSource source, out string? why)
        {
            if (ulong.TryParse(source.Hash, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                    out ulong hash))
                return placements.Find(source.Bank, hash, source.Actor, out why);
            why = $"{source.Actor}: {source.Hash} is not a placement hash";
            return null;
        }
    }

    /// <summary>
    /// A recipe is a file anyone may have written, so it only has placement files of the dump read, whichever way its
    /// paths are spelled.
    /// </summary>
    internal static bool IsPlacementFile(DumpFolder dump, string bank)
    {
        if (!bank.EndsWith(".bcett.byml", StringComparison.Ordinal)
            && !bank.EndsWith(".bcett.byml.zs", StringComparison.Ordinal)) return false;
        string folder = Path.GetFullPath(Path.Combine(dump.Romfs, "Banc")) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(Path.Combine(dump.Romfs, bank)).StartsWith(folder, StringComparison.Ordinal);
    }

    public static string Text(ulong hash) => hash.ToString("x16", CultureInfo.InvariantCulture);
}
