using OcarinaForge.Import;
using static OcarinaForge.Project.OwnItemExport;

namespace OcarinaForge.Project;

/// <summary>One thing a tunic does for Link, or that can happen to it.</summary>
/// <param name="Key">What an item's file has for it (<see cref="OwnItems.File"/>).</param>
/// <param name="Word">The game's name for it: in the bag's table as it is, in the tunic's own file as its hash.</param>
/// <param name="Label">What the Inspector calls it.</param>
/// <param name="Says">What one that does it is said to do.</param>
public sealed record TunicEffect(string Key, string Word, string Label, string Says)
{
    public uint Hash => Murmur3.Hash32(Word);
}

/// <summary>What a mod says of what one of its tunics does.</summary>
/// <param name="Component">Paths and values in the tunic's own file.</param>
/// <param name="Row">The word in its row of the bag's table.</param>
/// <param name="Left">What could not be said there, and what comes of it, or null.</param>
public sealed record TunicChoice(IReadOnlyDictionary<string, object> Component, string Row, string? Left);

/// <summary>
/// The author's own tunics, made from the game's two (<see cref="GearFacter"/>): what they do, the colour of their cloth, and how they look
/// where Link does not wear them.
/// </summary>
public static class GearTunic
{
    public const string Goron = "Armor_Adult_Goron", Zora = "Armor_Adult_Zora";

    /// <summary>The part of a tunic's files that says what it does and what of Link it hides.</summary>
    internal const string Component = "ArmorRef";

    const string List = "ArmorEffect", Nothing = "None";

    /// <summary>What a tunic can do, in the order they are kept when not all find room.</summary>
    public static readonly IReadOnlyList<TunicEffect> Effects =
    [
        new("keepsOutHeat", "HeatResistant", "Keeps out the heat", "It keeps out the heat."),
        new("breathesUnderWater", "UnderwaterBreathing", "Lets him breathe under water", "Link can breathe under water in it."),
        new("likeLikeTakesIt", "CanEat", "A Like Like can take it", "A Like Like can take it."),
    ];

    /// <summary>What a tunic's own file says that it does, and how many things it has room for.</summary>
    internal static (IReadOnlyList<string> Effects, int Places) Read(Dictionary<string, object?>? armor)
    {
        var hashes = (armor?.GetValueOrDefault(List) as List<object?> ?? []).Select(value => value switch { BymlU32 hash => hash.Value, uint hash => hash, int hash => (uint)hash, _ => 0u }).ToList();
        return ([.. Effects.Where(effect => hashes.Contains(effect.Hash)).Select(effect => effect.Key)], hashes.Count);
    }

    /// <summary>What it does, in a sentence or two.</summary>
    public static string Does(IReadOnlyCollection<string> effects) =>
        effects.Count == 0 ? "It does nothing but dress him." : string.Join(" ", Effects.Where(effect => effects.Contains(effect.Key)).Select(effect => effect.Says));

    /// <summary>What one of the author's own does, by <see cref="TunicEffect.Key"/>.</summary>
    public static IReadOnlyList<string> Of(GearFacts facts, GearEdits edits) =>
        [.. Effects.Where(effect => edits.Effects.TryGetValue(effect.Key, out bool so) ? so : facts.Effects.Contains(effect.Key)).Select(effect => effect.Key)];

    /// <summary>What one of the author's own does in the game: what finds no room in its file is not in it.</summary>
    public static IReadOnlyList<string> Kept(GearFacts facts, GearEdits edits)
    {
        var wanted = Of(facts, edits);
        return wanted.Count > facts.Places ? [.. wanted.Take(Math.Max(facts.Places, 1))] : wanted;
    }

    /// <summary>What to change for a tunic that does other things than the one it is made from, or null for one that does the same.</summary>
    public static TunicChoice? Chosen(GearFacts facts, GearEdits edits)
    {
        var wanted = Of(facts, edits);
        if (wanted.Order(StringComparer.Ordinal).SequenceEqual(facts.Effects.Order(StringComparer.Ordinal))) return null;
        // (the first of what it does for him: the game's two say no more there, though a Like Like takes both)
        string row = Effects.FirstOrDefault(effect => effect.Key != Eaten && wanted.Contains(effect.Key))?.Word ?? Nothing;
        if (wanted.Count == 0) return new TunicChoice(new Dictionary<string, object> { [List] = Array.Empty<string>() }, row, null);
        // Longshot changes what the list has in the kind of number the game has there, and adds to it only in others. So it stays as
        // long as it is: with less to say it says one thing twice.
        var said = Effects.Where(effect => wanted.Contains(effect.Key)).Take(Math.Max(facts.Places, 1)).ToList();
        var component = new Dictionary<string, object>(StringComparer.Ordinal);
        for (int at = 0; at < facts.Places; at++) component[$"{List}/{at}"] = said[Math.Min(at, said.Count - 1)].Hash;
        return new TunicChoice(component, row, TooMany(facts, wanted));
    }

    const string Eaten = "likeLikeTakesIt";

    /// <summary>What to say where a tunic is to do more than its file has room for, or null.</summary>
    public static string? TooMany(GearFacts facts, IReadOnlyCollection<string> wanted) => wanted.Count <= facts.Places ? null
        : $"The game's tunics have room for {(facts.Places == 2 ? "two" : facts.Places)} of these, so \"{Effects.Last(effect => wanted.Contains(effect.Key)).Label}\" is left out: "
            + (wanted.Contains(Eaten) ? "a Like Like leaves this one to him." : "it does the others.");

    /// <summary>Where the files of another tunic say that other parts of Link are hidden, by their paths in <see cref="Component"/>.</summary>
    internal static Dictionary<string, object> Hiding(DumpFolder dump, string from, string look)
    {
        var paths = new Dictionary<string, object>(StringComparer.Ordinal);
        if (from == look || Armor(dump, from) is not { } own || Armor(dump, look) is not { } other) return paths;
        foreach (string key in new[] { "HiddenMaterialGroupList", "HideMaterialGroupNameList" }) Walk(key, own.GetValueOrDefault(key), other.GetValueOrDefault(key));
        return paths;

        void Walk(string path, object? was, object? now)
        {
            switch (was, now)
            {
                case (List<object?> a, List<object?> b) when a.Count == b.Count:
                    for (int at = 0; at < a.Count; at++) Walk($"{path}/{at}", a[at], b[at]);
                    break;
                case (Dictionary<string, object?> a, Dictionary<string, object?> b) when b.Keys.All(a.ContainsKey):
                    foreach (var (key, value) in b) Walk($"{path}/{key}", a[key], value);
                    break;
                case (_, string text) when was as string != text: paths[path] = text; break;
                case (_, List<object?> list) when list.All(value => value is string): paths[path] = list; break;
            }
        }
    }

    static Dictionary<string, object?>? Armor(DumpFolder dump, string tunic) => GroundPickups.Pack(dump, tunic) is { } files
        && ActorBehaviour.Components(files, tunic).GetValueOrDefault(Component) is { } reference ? ActorFacter.Load(files, dump, reference) : null;

    /// <summary>The game's thing that lies on the ground for something: a tunic folded, and anything else as it is.</summary>
    public static string Lying(string actor) => GearFacter.KindOf(actor) == GearKind.Tunic ? OwnGearExport.Moving(actor) : actor;

    /// <summary>The pictures of the game's tunic that a colour can be given to.</summary>
    public static IReadOnlyList<string> Cloth(DumpFolder dump, string from) => [.. ActorLooks.TexturesOf(dump, from).Where(ClothPicture.Is)];

    /// <summary>The colours of a tunic that are in the mod: a picture of the author's wins over a colour, and with another tunic's look there is none of either.</summary>
    public static IReadOnlyDictionary<string, string> ColoursOf(string projectDir, string id) => OwnItemEdits.Read(projectDir, id).Look is var look && look.Model is not null ? new Dictionary<string, string>()
        : GearEdits.Read(projectDir, id).Colours.Where(pair => !look.Skin.ContainsKey(pair.Key)).ToDictionary(StringComparer.Ordinal);

    /// <summary>The author's pictures and colours of a tunic as a <c>skin</c> has them, for a model of the game's, or empty.</summary>
    /// <param name="on">The game's thing whose model they go on: the tunic he wears, or the one that lies and is held up, which has most of the same.</param>
    internal static string Skin(DumpFolder dump, string projectDir, OwnItem own, string on, List<(string Path, byte[] Data)> files, List<string> fromGame, List<string> warnings)
    {
        string shown = OwnItems.Shown(own.Id);
        var look = OwnItemEdits.Read(projectDir, own.Id).Look;
        var has = ActorLooks.TexturesOf(dump, on);
        var made = new List<(string Path, byte[] Data)>();
        // (what the model he wears has is said of that one)
        var skin = look.Skin.Count == 0 ? [] : ActorLooks.Pictures(dump, own.From, look, OwnItemEdits.Pictures(projectDir, own.Id), shown, $"{OwnItems.Folder}/{own.Id}", own.Id, made, fromGame, warnings);
        foreach (var (texture, colour) in ColoursOf(projectDir, own.Id))
            if (!Cloth(dump, own.From).Contains(texture)) warnings.Add($"{shown}: the colour of {texture} is left out: {own.From} has no cloth of that name.");
            else
            {
                string path = ActorLooks.ModFile(own.Id, texture);
                made.Add((path, ClothPicture.Png(ClothPicture.Parse(colour)!.Value, ClothPicture.OfTunic)));
                skin.Add((texture, path));
            }
        skin = [.. skin.Where(picture => has.Contains(picture.Texture)).OrderBy(picture => picture.Texture, StringComparer.Ordinal)];
        files.AddRange(made.Where(file => skin.Any(picture => picture.File == file.Path) && !files.Any(had => had.Path == file.Path)));
        return skin.Count == 0 ? "" : $"{{ {string.Join(", ", skin.Select(picture => $"{Quote(picture.Texture)}: {Quote(picture.File)}"))} }}";
    }

    /// <summary>The same for the one that lies on the ground, stands in a shop and is held up, or null for one with the game's look.</summary>
    internal static string? SkinOff(DumpFolder dump, string projectDir, OwnItem own, List<(string Path, byte[] Data)> files)
    {
        // (what is wrong with a picture was said of the tunic itself)
        try { return GearHeld.LookOf(dump, projectDir, own) == own.From && Skin(dump, projectDir, own, OwnGearExport.Moving(own.From), files, [], []) is { Length: > 0 } skin ? skin : null; }
        catch (Exception e) when (e is IOException or InvalidDataException or ImportException) { return null; }
    }

    /// <summary>Gives a tunic's cloth a colour, or takes it away. A picture of the author's in the same place is then no longer used.</summary>
    public static void SetColour(string projectDir, string id, string texture, string? colour)
    {
        var colours = GearEdits.Read(projectDir, id).Colours.ToDictionary(StringComparer.Ordinal);
        if (colour is null) colours.Remove(texture);
        else
        {
            colours[texture] = colour;
            var look = OwnItemEdits.Read(projectDir, id).Look;
            if (look.Skin.ContainsKey(texture)) OwnItems.Set(projectDir, id, OwnItemEdits.LookKey, OwnItemEdits.LookNode(look with { Skin = look.Skin.Where(pair => pair.Key != texture).ToDictionary(StringComparer.Ordinal) }));
        }
        OwnItems.Set(projectDir, id, GearEdits.ColoursKey, ClothPicture.Node(colours));
    }

    /// <summary>Gives a tunic a picture of the author's in place of one of the game's. A colour it had there is then no longer used.</summary>
    public static void SetPicture(string projectDir, string id, string texture, string png, bool fromGame)
    {
        var look = ActorLooks.Painted(OwnItemEdits.Read(projectDir, id).Look, OwnItemEdits.Pictures(projectDir, id), texture, png, fromGame, out _);
        OwnItems.Set(projectDir, id, OwnItemEdits.LookKey, OwnItemEdits.LookNode(look));
        if (GearEdits.Read(projectDir, id).Colours.ContainsKey(texture)) SetColour(projectDir, id, texture, null);
    }

    /// <summary>What one of the author's own does that was not seen in the game yet, or null. (One that keeps out the heat and lets him breathe was: 2027-01-01.)</summary>
    public static string? Unseen(GearFacts facts, GearEdits edits)
    {
        if (Chosen(facts, edits) is null) return null;
        var kept = Kept(facts, edits);
        return kept.All(effect => effect == Eaten) ? "a tunic that only dresses him" : kept.Contains(Eaten) ? null : "a tunic that a Like Like leaves to him";
    }

    /// <summary>Says which of the tunics do what was not seen in the game yet.</summary>
    internal static void Preview(ModBuild mod, IEnumerable<OwnItem> gear)
    {
        var tunics = gear.OrderBy(own => own.Id, StringComparer.Ordinal).Select(own => (own.Id, Facts: GearFacter.Read(mod.Dump, own.From)!, Edits: GearEdits.Read(mod.ProjectDir, own.Id)))
            .Where(own => own.Facts.Kind == GearKind.Tunic).ToList();
        foreach (var some in tunics.GroupBy(own => Unseen(own.Facts, own.Edits)))
            if (some.Key is { } what) Said(some, what);
        Said(tunics.Where(own => OwnItemEdits.Read(mod.ProjectDir, own.Id).Look.Model is not null), "a tunic with the other one's look");
        Said(tunics.Where(own => mod.HeldUp.Contains(own.Id)), "a tunic of your own held up as he gets it");

        void Said(IEnumerable<(string Id, GearFacts, GearEdits)> some, string what)
        {
            if (some.Select(own => own.Id).ToList() is { Count: > 0 } ids) mod.Warnings.Add($"Preview: {string.Join(", ", ids)}: {what} was not seen in the game yet.");
        }
    }
}

/// <summary>The author's pictures and colours on a tunic that Link does not wear: one in a shop or on the ground.</summary>
/// <param name="Skin">What the content module says of them.</param>
/// <param name="Files">What that reads, by their paths in the mod.</param>
public sealed record GearCloth(string Skin, IReadOnlyList<(string Path, byte[] Data)> Files)
{
    /// <summary>Those of one of the author's own, or null for what is no tunic and for one with the game's look.</summary>
    internal static GearCloth? Of(DumpFolder dump, string projectDir, OwnItem? own)
    {
        var files = new List<(string Path, byte[] Data)>();
        return own is not null && GearFacter.KindOf(own.From) == GearKind.Tunic && GearTunic.SkinOff(dump, projectDir, own, files) is { } skin ? new GearCloth(skin, files) : null;
    }

    /// <summary>Puts the files of some in the mod, each once, and hands back what they are for.</summary>
    public static T With<T>(List<(string Path, byte[] Data)> files, T of, IEnumerable<GearCloth?> cloths)
    {
        foreach (var file in cloths.OfType<GearCloth>().SelectMany(cloth => cloth.Files))
            if (!files.Any(had => had.Path == file.Path)) files.Add(file);
        return of;
    }
}
