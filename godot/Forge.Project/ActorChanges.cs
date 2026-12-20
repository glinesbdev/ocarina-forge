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
public sealed record ActorChange(string Actor, string? Model = null, IReadOnlyList<(string Texture, string File)>? Skin = null,
    IReadOnlyList<string>? Clips = null);

/// <summary>
/// The content module's <c>changeActor</c> lines. Longshot takes one <c>changeActor</c> an actor a mod, so what the Look
/// section and the clips change of one actor goes into one call.
/// </summary>
public static class ActorChanges
{
    public static string Module(IEnumerable<ActorChange> changes)
    {
        var merged = new SortedDictionary<string, ActorChange>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            merged.TryGetValue(change.Actor, out var had);
            merged[change.Actor] = new ActorChange(change.Actor, change.Model ?? had?.Model,
                Join(had?.Skin, change.Skin), Join(had?.Clips, change.Clips));
        }
        var lines = merged.Values.Select(Line).Where(line => line.Length > 0).ToList();
        if (lines.Count == 0) return "";
        bool model = merged.Values.Any(change => change.Model is not null);
        bool clips = merged.Values.Any(change => change.Clips is { Count: > 0 });
        var module = new StringBuilder();
        if (clips)
            module.Append("\n// Clips made in Godot's animation editor (Forge's Character tab), each played in place of the game's\n")
                .Append("// clip of its name: the files come last in the actor's animation list, as the game plays the last clip of a\n")
                .Append("// name (a game run, 2026-12-19: put first, the game's own clip played).\n");
        if (merged.Values.Any(change => change.Model is not null || change.Skin is { Count: > 0 }))
            module.Append("\n// The Look section of Forge's Character tab: another game model, or the mod's pictures on the actor's own\n")
                .Append("// model (Longshot takes one or the other), on every one of the actor the game places.\n");
        // (under another name: the ground pickups' lines in the same module import modelOf too)
        module.Append($"import {{ changeActor{(model ? ", modelOf as gameModel" : "")} }} from \"longshot/content\";\n\n");
        foreach (string line in lines) module.Append(line).Append('\n');
        return module.ToString();
    }

    static IReadOnlyList<T>? Join<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b) =>
        a is null ? b : b is null ? a : [.. a, .. b];

    static string Line(ActorChange change)
    {
        var fields = new List<string>();
        if (change.Model is not null) fields.Add($"model: gameModel({Quote(change.Model)})");
        else if (change.Skin is { Count: > 0 } skin)
            fields.Add("skin: { " + string.Join(", ", skin.Select(item => $"{Quote(item.Texture)}: {Quote(item.File)}")) + " }");
        if (change.Clips is { Count: > 0 } clips)
            fields.Add("animations: [" + string.Join(", ", clips.Select(file => $"{{ file: {Quote(file)}, order: \"last\" }}")) + "]");
        return fields.Count == 0 ? "" : $"changeActor({{ actor: {Quote(change.Actor)}, {string.Join(", ", fields)} }});";
    }

    static string Quote(string text) => JsonSerializer.Serialize(text);
}
