using System.Text;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>
/// What a project changes of one of the game's actors through Longshot's <c>changeActor</c>: its look (another game
/// model, or the mod's pictures on its own: <see cref="ActorLooks"/>) and its clips (<see cref="ActorAnimations"/>).
/// </summary>
/// <param name="Model">A game model by an actor's or model's name (<c>modelOf</c>), or null.</param>
/// <param name="Skin">Texture names of the actor's own model and the mod's PNG in their place, or null.</param>
/// <param name="Clips">The mod's animation files, played after the game's, or null.</param>
/// <param name="Components">Paths in the actor's component files and their values (<c>components</c>), by component.</param>
/// <param name="Rows">Paths in the actor's rows and their values (<c>rows</c>), by table (<c>ActorInfo</c>, <c>GameActorInfo</c>).</param>
/// <param name="Aliases">Game files Longshot copies to other paths for the actor (<c>alias</c>): its own mesh's model, and the
/// files the game finds by that model's name.</param>
/// <param name="Copied">As <paramref name="Components"/>, but changed in copies under names no other actor's pack has
/// (<c>add</c> from the actor itself). The game loads a file by its path once, from whichever pack it reads first, and
/// <c>components</c> changes a file that has the actor's name already where it is: the chest <c>Obj_TBox_A_01</c>, whose
/// own file is in eleven other chests' packs, kept the game's model (game runs, 2026-12-22; <see cref="ActorFamily"/>).</param>
/// <param name="Sources">The actor each <paramref name="Copied"/> component is copied from where that is not the actor itself, by component.</param>
/// <param name="Files">Files of the mod that are for this change alone, besides those of <paramref name="Skin"/> and <paramref name="Clips"/>.</param>
/// <param name="Sounds">Another actor whose sounds it has (<c>sounds</c>), or null.</param>
/// <param name="Made">Animation files the mod's content makes of clips of the game's (<c>made</c>), for what the actor's own lack, or null.</param>
public sealed record ActorChange(string Actor, string? Model = null, IReadOnlyList<(string Texture, string File)>? Skin = null,
    IReadOnlyList<string>? Clips = null, IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>>? Components = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>>? Rows = null, IReadOnlyList<(string From, string To)>? Aliases = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>>? Copied = null, IReadOnlyDictionary<string, string>? Sources = null,
    IReadOnlyList<string>? Files = null, ActorSound? Sounds = null, IReadOnlyList<string>? Made = null);

/// <summary>
/// The content module's <c>changeActor</c> lines. Longshot takes one <c>changeActor</c> an actor a mod, so what the Look
/// section and the clips change of one actor goes into one call.
/// </summary>
public static class ActorChanges
{
    /// <summary>One change an actor: what several say of it put together, by the actors' names.</summary>
    public static SortedDictionary<string, ActorChange> Merged(IEnumerable<ActorChange> changes)
    {
        var merged = new SortedDictionary<string, ActorChange>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            merged.TryGetValue(change.Actor, out var had);
            merged[change.Actor] = new ActorChange(change.Actor, change.Model ?? had?.Model,
                Join(had?.Skin, change.Skin), Join(had?.Clips, change.Clips),
                Merge(had?.Components, change.Components), Merge(had?.Rows, change.Rows), change.Aliases ?? had?.Aliases,
                Merge(had?.Copied, change.Copied), change.Sources ?? had?.Sources, Join(had?.Files, change.Files), change.Sounds ?? had?.Sounds, Join(had?.Made, change.Made));
        }
        return merged;
    }

    public static string Module(IEnumerable<ActorChange> changes)
    {
        var merged = Merged(changes);
        var lines = merged.Values.Select(Line).Where(line => line.Length > 0).ToList();
        bool model = merged.Values.Any(change => change.Model is not null);
        bool clips = merged.Values.Any(change => change.Clips is { Count: > 0 });
        bool aliases = merged.Values.Any(change => change.Aliases is { Count: > 0 });
        // (an actor changed by typed patches alone still has its model copied)
        if (lines.Count == 0 && !aliases) return "";
        var module = new StringBuilder();
        if (clips)
            module.Append("\n// Clips made in Godot's animation editor (Forge's Character tab), each played in place of the game's\n")
                .Append("// clip of its name: the files come last in the actor's animation list, as the game plays the last clip of a\n")
                .Append("// name (a game run, 2026-12-19: put first, the game's own clip played).\n");
        if (merged.Values.Any(change => change.Model is not null || change.Skin is { Count: > 0 } || change.Aliases is { Count: > 0 }))
            module.Append("\n// The Look section of Forge's Character tab: another game model, the mod's pictures on the actor's own\n")
                .Append("// model, or the author's own mesh (one of the three), on every one of the actor the game places.\n");
        if (aliases)
            module.Append("// An own mesh, or pictures on an actor other actors' packs hold: Longshot copies the actor's model from the\n")
                .Append("// player's game to the mod's model name, the mod's asset patch beside it in romfs/ changes the copy, and the\n")
                .Append("// actor names the copy.\n");
        // (under other names: the ground pickups' lines import modelOf, and the new maps' lines alias, in the same module)
        module.Append($"import {{ changeActor{(model ? ", modelOf as gameModel" : "")}{(aliases ? ", alias as modelCopy" : "")} }} "
            + "from \"longshot/content\";\n\n");
        foreach (var change in merged.Values)
            foreach (var copy in change.Aliases ?? []) module.Append($"modelCopy({{ from: {Quote(copy.From)}, to: {Quote(copy.To)} }});\n");
        foreach (string line in lines) module.Append(line).Append('\n');
        return module.ToString();
    }

    static IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>>? Merge(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>>? a, IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>>? b)
    {
        if (a is null || b is null) return a ?? b;
        var merged = a.ToDictionary(pair => pair.Key, pair => (IReadOnlyDictionary<string, object>)pair.Value.ToDictionary());
        foreach (var (key, paths) in b)
            merged[key] = merged.TryGetValue(key, out var had) ? had.Concat(paths).GroupBy(pair => pair.Key)
                .ToDictionary(group => group.Key, group => group.Last().Value) : paths;
        return merged;
    }

    static IReadOnlyList<T>? Join<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b) =>
        a is null ? b : b is null ? a : [.. a, .. b];

    static string Line(ActorChange change)
    {
        var fields = new List<string>();
        if (change.Model is not null) fields.Add($"model: gameModel({Quote(change.Model)})");
        else if (change.Skin is { Count: > 0 } skin)
            fields.Add("skin: { " + string.Join(", ", skin.Select(item => $"{Quote(item.Texture)}: {Quote(item.File)}")) + " }");
        if (Fields(change.Components) is { } components) fields.Add($"components: {components}");
        var copied = (change.Copied ?? new Dictionary<string, IReadOnlyDictionary<string, object>>())
            .Where(group => group.Value.Count > 0).OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{{ ref: {Quote(group.Key + "Ref")}, from: {Quote(change.Sources?.GetValueOrDefault(group.Key) ?? change.Actor)}, set: {Paths(group.Value)} }}").ToList();
        if (copied.Count > 0) fields.Add($"add: [{string.Join(", ", copied)}]");
        if (Fields(change.Rows) is { } rows) fields.Add($"rows: {rows}");
        // (what is lent goes before the author's own, which play in place of it)
        if (change.Clips is { Count: > 0 } || change.Made is { Count: > 0 })
            fields.Add("animations: [" + string.Join(", ", (change.Made ?? []).Select(name => $"{{ made: {Quote(name)}, order: \"last\" }}")
                .Concat((change.Clips ?? []).Select(file => $"{{ file: {Quote(file)}, order: \"last\" }}"))) + "]");
        if (change.Sounds is { } sounds) fields.Add("sounds: " + (sounds.OwnVoice ? Quote(sounds.Like) : $"{{ use: {Quote(sounds.Like)}, voices: \"theirs\" }}"));
        return fields.Count == 0 ? "" : $"changeActor({{ actor: {Quote(change.Actor)}, {string.Join(", ", fields)} }});";
    }

    static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <summary><c>{ ModelInfo: { "ModelVariationAnims/0/Frame": 1 } }</c>, in the names' order, or null when empty.</summary>
    static string? Fields(IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>>? groups)
    {
        var parts = (groups ?? new Dictionary<string, IReadOnlyDictionary<string, object>>())
            .Where(group => group.Value.Count > 0).OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Key}: {Paths(group.Value)}").ToList();
        return parts.Count == 0 ? null : "{ " + string.Join(", ", parts) + " }";
    }

    static string Paths(IReadOnlyDictionary<string, object> paths) => "{ " + string.Join(", ", paths
        .OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{Quote(pair.Key)}: {JsonSerializer.Serialize(pair.Value)}")) + " }";
}
