using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What the days of an export ask of the actors that have them.</summary>
public static class DayActors
{
    /// <summary>The bodies that lack clips of walking and find them on another, by the actor that has the day.</summary>
    /// <remarks>A character that always skips the walk does not walk, and needs none.</remarks>
    public static IReadOnlyDictionary<string, WalkingBody> Lent(DumpFolder dump, IEnumerable<PlacedDay> days) => days
        .Where(day => day.Day.All.Any(item => !item.Part.AtOnce)).DistinctBy(day => day.Actor)
        .Select(day => (day.Actor, Body: WalkingBody.Of(dump, day.From))).Where(item => item.Body.Lent.Count > 0)
        .ToDictionary(item => item.Actor, item => item.Body, StringComparer.Ordinal);

    /// <summary>What Longshot calls the features a mod with days cannot do without. Those a release has are in <see cref="LongshotNeeds"/>.</summary>
    public const string MadeAnimations = "content.actor.madeAnimations", Talk = "content.actor.talk";
}

/// <summary>The clips of walking that the bodies of characters with a day lack. Before the actors: an own one names them.</summary>
sealed class LentWalkPart : IModPart
{
    public string NeedsContentAs => DaysPart.Named;
    public bool Any(string projectDir) => false;
    public bool Any(ModBuild mod) => mod.Days.Count > 0;

    public void Add(ModBuild mod)
    {
        var lent = DayActors.Lent(mod.Dump, mod.Days);
        if (lent.Count == 0) return;
        string id = mod.Manifest.IdOr(mod.Id);
        mod.Manifest = ModOverlay.AddContent(mod.Files, mod.Manifest, DayContent.LentModule(lent.Values));
        mod.Manifest = mod.Manifest with { Requires = [.. (mod.Manifest.Requires ?? []).Append(DayActors.MadeAnimations).Distinct()] };
        var own = OwnActorPart.Names(mod);
        foreach (var (actor, body) in lent.Where(item => !own.ContainsKey(item.Key))) mod.Actors.Add(new ActorChange(actor, Made: [DayContent.Lent(id, body)!]));
    }
}

/// <summary>Characters' days (<see cref="CharacterDay"/>), which the maps' scenes have. After the actors, whose names they use.</summary>
sealed class DaysPart : IModPart
{
    public const string Named = "The days of your characters (Day in the Inspector)";

    public string NeedsContentAs => Named;
    public bool Any(string projectDir) => false;
    public bool Any(ModBuild mod) => mod.Days.Count > 0;

    public void Add(ModBuild mod)
    {
        mod.Manifest = ModOverlay.AddContent(mod.Files, mod.Manifest, DayContent.Module(mod.Manifest.IdOr(mod.Id), mod.Days, mod.Warnings));
        mod.Files.AddRange(DayContent.Patches(mod.Days));
    }
}
