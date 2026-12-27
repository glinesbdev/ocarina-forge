using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>
/// What is different of an actor of the author's own beside its name and its conversation (<see cref="OwnActor"/>). A value
/// that is null, or empty, is as the game's actor has it.
/// </summary>
/// <param name="Drops">The actor that falls when it is defeated, an item of the author's own (<c>:MoonDisc</c>), or <see cref="Nothing"/>.</param>
/// <param name="DropCount">How many fall at once.</param>
/// <param name="Range">How near the player must be for it to be there.</param>
/// <param name="Right">The actor in its right hand, or <see cref="Nothing"/>.</param>
/// <param name="Left">The actor in its left hand, or <see cref="Nothing"/>.</param>
/// <param name="Look">Another game model, or the author's pictures, which lie in the actor's folder.</param>
public sealed record OwnActorEdits(int? Health, int? Attack, string Drops, int DropCount, int? Range, string? Right, string? Left, ActorLook Look)
{
    /// <summary>The keys of <see cref="OwnActors.File"/>.</summary>
    public const string HealthKey = "health", AttackKey = "attack", DropsKey = "drops", DropCountKey = "dropCount", RangeKey = "range",
        RightKey = "right", LeftKey = "left", LookKey = "look";

    /// <summary>What <see cref="Drops"/> says when nothing is to fall, and a hand that is empty.</summary>
    public const string Nothing = "None";

    public const int MostHealth = 9999, MostAttack = 999, MostDrops = 20, MostRange = 2000;

    public static readonly OwnActorEdits None = new(null, null, "", 1, null, null, null, ActorLook.None);

    /// <summary>What the file of an actor says. A value that cannot be is as if it were not there, and is said.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static OwnActorEdits Read(string projectDir, string id, ICollection<string>? warnings = null)
    {
        var root = OwnActors.Root(projectDir, id);
        int? Whole(string key, int least, int most)
        {
            if (root[key] is not { } node) return null;
            if (node is JsonValue value && value.TryGetValue<double>(out var number) && number == Math.Floor(number) && number >= least && number <= most)
                return (int)number;
            warnings?.Add($"{OwnActors.Folder}/{id}/{OwnActors.File}: \"{key}\" is no whole number from {least} to {most}, so it is left out.");
            return null;
        }
        string? Name(string key)
        {
            if (root[key] is not JsonValue value || !value.TryGetValue<string>(out var text)) return null;
            text = text.Trim();
            if (text.Length == 0) return null;
            if (ActorLooks.ValidName(text) || key == DropsKey && OwnItems.IdOf(text) is not null) return text;
            warnings?.Add($"{OwnActors.Folder}/{id}/{OwnActors.File}: \"{key}\" names no actor, so it is left out.");
            return null;
        }
        return new OwnActorEdits(Whole(HealthKey, 1, MostHealth), Whole(AttackKey, 0, MostAttack), Name(DropsKey) ?? "",
            Whole(DropCountKey, 1, MostDrops) ?? 1, Whole(RangeKey, 1, MostRange), Name(RightKey), Name(LeftKey),
            root[LookKey] is JsonObject look ? ActorLooks.Parse(look) with { Mesh = null } : ActorLook.None);
    }

    /// <summary>The folder of an actor's pictures: its own.</summary>
    public static string Pictures(string projectDir, string id) => Path.Combine(projectDir, OwnActors.Folder, id);

    /// <summary>What <see cref="LookKey"/> says of a look, or null for the game's.</summary>
    public static JsonNode? LookNode(ActorLook look) => look.IsEmpty ? null : ActorLooks.Json(look);

    /// <summary>
    /// The look with a PNG in place of a texture, copied into the actor's folder.
    /// </summary>
    /// <param name="fromGame">The PNG is one Forge saved from the game: left out until it is painted over, and the mod is then not to share.</param>
    /// <exception cref="InvalidOperationException">Longshot does not take the picture.</exception>
    public static ActorLook Painted(string projectDir, string id, string texture, string png, bool fromGame) =>
        ActorLooks.Painted(Read(projectDir, id).Look, Pictures(projectDir, id), texture, png, fromGame, out _);
}
