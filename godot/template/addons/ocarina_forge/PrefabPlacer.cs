using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Places a prefab recipe in a map as ordinary nodes: one node for the prefab, standing at the middle of the building,
/// with an actor's model for each part, or a marker for a part that has none.
/// </summary>
internal static class PrefabPlacer
{
    /// <summary>On the node that holds a prefab's parts: the recipe's name.</summary>
    internal const string NameMeta = "ocarina_prefab";
    /// <summary>On that node: the game's logic groups the mod is to add for its parts.</summary>
    internal const string GroupsMeta = "ocarina_prefab_groups";
    /// <summary>On a part: the placement it is made from, as its file and hash.</summary>
    internal const string SourceMeta = "ocarina_prefab_source";
    /// <summary>On a part: the actor that placement places.</summary>
    internal const string ActorMeta = "ocarina_prefab_actor";
    /// <summary>On a part: the story condition the exported placement has, as the game's <c>Presence</c>.</summary>
    internal const string PresenceMeta = "ocarina_presence";

    /// <param name="Radius">How far the parts reach sideways from the node, in metres.</param>
    internal sealed record Built(Node3D Node, double Radius, string Report);

    /// <summary>What placing a recipe will make, before its models are imported.</summary>
    /// <param name="Age">The age asked for, or else the map's.</param>
    internal sealed record Prepared(PrefabRecipe Recipe, string Age, PrefabStamp Plan)
    {
        /// <summary>The actors whose models are to be imported.</summary>
        public IReadOnlyList<string> Models => Plan.Parts.Where(part => part.Actor.Draw)
            .Select(part => part.Actor.Gyaml).Distinct().Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>Reads a recipe's chosen parts from the dump.</summary>
    /// <param name="chosen"><c>child</c> or <c>adult</c>, or empty for the age of the map.</param>
    internal static Prepared Prepare(string projectDir, Node map, PrefabRecipe recipe, bool indoorAreas,
        string chosen = "")
    {
        var dump = NewMaps.Open(ManifestStore.LoadRequest(projectDir));
        // A map both ages share has no age of its own.
        string age = chosen.Length > 0 ? chosen : map.GetMeta("ocarina_age", "").AsString();
        var variant = PrefabStamps.Variant(recipe, age);
        return new Prepared(recipe, age, PrefabStamps.Plan(dump, variant, ModelBoxes.Read(dump), indoorAreas));
    }

    /// <summary>
    /// The nodes of a recipe, with the models they need imported. They are not in the map yet.
    /// </summary>
    /// <param name="conditions">Keep the story conditions the game gives the placements.</param>
    /// <param name="chosen"><c>child</c> or <c>adult</c>, or empty for the age of the map.</param>
    internal static Built Build(string projectDir, Node map, string recipeFile, bool conditions, bool indoorAreas,
        string chosen = "")
    {
        var prepared = Prepare(projectDir, map, PrefabRecipes.Load(recipeFile), indoorAreas, chosen);
        return Assemble(prepared, ProjectEmitter.ImportActors(prepared.Models), conditions);
    }

    /// <summary>The nodes of a prepared recipe. They are not in the map yet.</summary>
    /// <param name="scenes">The model scene of each actor that has one; the others get markers.</param>
    internal static Built Assemble(Prepared prepared, IReadOnlyDictionary<string, string> scenes, bool conditions)
    {
        var (recipe, age, plan) = prepared;
        var root = new Node3D { Name = $"Prefab_{ProjectPaths.Safe(recipe.Name)}" };
        root.SetMeta(NameMeta, recipe.Name);
        root.SetMeta(GroupsMeta, plan.Groups.ToArray());
        var layers = new Dictionary<string, Node3D>(StringComparer.Ordinal);
        var loaded = new Dictionary<string, PackedScene?>(StringComparer.Ordinal);
        var unread = new SortedSet<string>(StringComparer.Ordinal);
        var flags = new SortedSet<string>(StringComparer.Ordinal);
        var used = new HashSet<ulong>();
        int markers = 0, conditional = 0;
        try
        {
            foreach (var part in plan.Parts)
            {
                string actor = part.Actor.Gyaml;
                Node3D? node = null;
                if (scenes.TryGetValue(actor, out string? scene))
                {
                    if (!loaded.TryGetValue(scene, out var packed))
                        loaded.Add(scene, packed = ResourceLoader.Load<PackedScene>(scene));
                    node = packed?.Instantiate<Node3D>(PackedScene.GenEditState.Instance);
                }
                if (node is null)
                {
                    // Anchors, areas, and plants have nothing to show, and are placements all the same.
                    node = new Marker3D { GizmoExtents = 0.25f };
                    markers++;
                    if (part.Actor.Draw) unread.Add(actor);
                }
                ulong hash;
                do hash = PrefabStamps.NewHash();
                while (!used.Add(hash));
                node.Name = $"{ProjectPaths.Safe(actor)}_{hash:x}";
                node.Transform = ProjectEmitter.ToTransform(part.Local);
                node.SetMeta(LongshotExport.NewHashMeta, $"{hash:x16}");
                node.SetMeta(SourceMeta, PrefabStamps.Source(part.Part.Bank, part.Part.Hash));
                node.SetMeta(ActorMeta, actor);
                if (part.Presence is { } presence)
                {
                    conditional++;
                    flags.Add(presence.GetValueOrDefault("FlagName") as string ?? "?");
                    if (conditions) node.SetMeta(PresenceMeta, MapEdits.ToVariant(presence));
                }
                // A branch for each layer, so that one can be hidden, such as the walls, or deleted.
                string layer = part.Part.Layer.Length == 0 ? "Parts"
                    : ProjectPaths.Safe(char.ToUpperInvariant(part.Part.Layer[0]) + part.Part.Layer[1..]);
                if (!layers.TryGetValue(layer, out var branch))
                {
                    layers.Add(layer, branch = new Node3D { Name = layer });
                    root.AddChild(branch);
                }
                branch.AddChild(node);
            }
        }
        catch
        {
            root.Free();
            throw;
        }

        var lines = new List<string>
        {
            $"{recipe.Name}: {plan.Parts.Count} parts"
                + (plan.Age.Length > 0 ? $" of the {plan.Age} variant" : "")
                + $", {markers} of them markers without a model.",
        };
        if (age is "child" or "adult" && plan.Age.Length > 0 && plan.Age != age)
            lines.Add($"The recipe has no {age} variant, so the {plan.Age} one is used.");
        else if (age is not ("child" or "adult") && recipe.Variants.Count > 1)
            lines.Add($"This map is not of one age, so the {plan.Age} variant is used. Another can be chosen.");
        if (unread.Count > 0)
            lines.Add($"No model could be read for {string.Join(", ", unread)}. The game still places them.");
        if (conditional > 0)
            lines.Add($"Parts that depend on story flags: {conditional} ({string.Join(", ", flags)}). " + (conditions
                ? "That condition is kept, so the game may not show them."
                : "The condition is dropped, so parts the game shows in turns are all there at once."));
        if (plan.Problems.Count > 0)
            lines.Add($"Left out, because the dump differs from the recipe: {string.Join("; ", plan.Problems)}.");
        return new Built(root, plan.Radius, string.Join("\n", lines));
    }

    /// <summary>Makes the map the owner of a prefab's nodes, so that saving the map keeps them.</summary>
    internal static IEnumerable<Node> Owned(Node3D prefab) =>
        new Node[] { prefab }.Concat(prefab.GetChildren())
            .Concat(prefab.GetChildren().SelectMany(branch => branch.GetChildren()));

    /// <summary>
    /// Places a recipe in a saved map scene, or a map's <c>Actors.scn</c>, outside the editor. The scene as it was is kept under
    /// <c>.ocarina/backups/</c>. Close the scene in an open editor first, or the editor saves over the change.
    /// </summary>
    /// <param name="recipe">A recipe's name in the project, or its file.</param>
    /// <returns>What was placed.</returns>
    internal static string PlaceInScene(string projectDir, string scene, string recipe, Vector3 at, bool conditions,
        bool indoorAreas, string age = "")
    {
        string file = File.Exists(recipe) ? recipe : PrefabRecipes.PathOf(projectDir, recipe);
        using var packed = ResourceLoader.Load<PackedScene>(scene, cacheMode: ResourceLoader.CacheMode.Ignore)
            ?? throw new InvalidOperationException($"{scene} could not be loaded.");
        // The edit state keeps the actors as instances when the scene is saved again.
        var map = packed.Instantiate<Node3D>(PackedScene.GenEditState.Main);
        try
        {
            // A map's own scene, or the scene of its actors, which the prefab dock places in when it is open.
            bool actors = scene.StartsWith("res://maps/", StringComparison.Ordinal)
                && scene.EndsWith("/Actors.scn", StringComparison.Ordinal);
            if (!map.HasMeta("ocarina_banc") && !actors)
                throw new InvalidOperationException($"{scene} is not a map scene under maps/.");
            var built = Build(projectDir, map, file, conditions, indoorAreas, age);
            var parent = map.GetNodeOrNull("Actors") ?? map;
            parent.AddChild(built.Node, true);
            built.Node.Position = at;
            foreach (var node in Owned(built.Node)) node.Owner = map;
            using var saved = new PackedScene();
            if (saved.Pack(map) != Error.Ok) throw new InvalidOperationException($"{scene} could not be packed.");
            string disk = ProjectSettings.GlobalizePath(scene);
            string backup = Path.Combine(projectDir, Backups.Folder,
                DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture),
                Path.GetRelativePath(Path.GetFullPath(projectDir), Path.GetFullPath(disk)));
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            File.Copy(disk, backup);
            Error error = ResourceSaver.Save(saved, scene);
            if (error != Error.Ok) throw new InvalidOperationException($"save {scene} returned {error}");
            return built.Report;
        }
        finally
        {
            map.Free();
        }
    }
}
