using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>One of those that the file for Link dresses: him young, him grown up, and his two other tunics.</summary>
/// <param name="Key">Its name in the file, and the folder of its pictures.</param>
/// <param name="Label">What the author reads of it.</param>
/// <param name="Actor">The game's actor whose model stands for all of it: what its pictures are listed by, and what is drawn.</param>
/// <param name="Models">The game's models that are this one's. Every actor with one of them gets what is set.</param>
/// <param name="Alpha">What the game's picture of this cloth has for alpha.</param>
/// <param name="Model">Whether it can have another of the game's models.</param>
public sealed record LinkPart(string Key, string Label, string Actor, IReadOnlyList<string> Models, byte Alpha, bool Model = false);

/// <summary>What the file says of one of them. It keeps colours and pictures beside another model, for when the author goes back.</summary>
/// <param name="Colours">A texture's name, and the colour of the cloth in its place (<see cref="ClothPicture"/>).</param>
/// <param name="Skin">A texture's name, and the PNG's in the part's folder.</param>
/// <param name="FromGame">As in <see cref="ActorLook.FromGame"/>.</param>
public sealed record LinkLook(string? Model, IReadOnlyDictionary<string, string> Colours, IReadOnlyDictionary<string, string> Skin, IReadOnlyDictionary<string, string> FromGame)
{
    static readonly Dictionary<string, string> Nothing = [];

    public static readonly LinkLook None = new(null, Nothing, Nothing, Nothing);

    public bool IsEmpty => Model is null && Colours.Count == 0 && Skin.Count == 0;
}

/// <summary>Another of the game's models that Link can have.</summary>
/// <param name="Model">The model's name, which the file has.</param>
/// <param name="Actor">One that has it in the game.</param>
/// <param name="Name">What the player reads of that one, or the model's name.</param>
public sealed record LinkModel(string Model, string Actor, string Name);

/// <summary>
/// How Link looks in the mod, <c>res://looks/Link.json</c> with the author's PNGs in <c>res://looks/Link/</c>: the colour of his clothes,
/// pictures in place of the game's, and another of the game's models for the grown-up. An export gives each to all of his figures: the one
/// that is played, the one in the + menu, the one of the opening.
/// </summary>
public static class LinkLooks
{
    public const string Name = "Link";

    /// <summary>Below the project's folder.</summary>
    public const string Shown = $"{ActorLooks.Folder}/{Name}.json";

    const string ColoursKey = "colours", SkinKey = "skin", FromGameKey = "fromGame", ModelKey = "model";

    public static readonly LinkPart
        Young = new("young", "Young Link", "Player_Child", ["Player_Child", "Player_Child_Op", "Dm_Obj_ChildHat_A_01"], ClothPicture.OfLink),
        Grown = new("grownUp", "Grown-up Link", "Player_Adult", ["Player_Adult"], ClothPicture.OfLink, Model: true),
        Goron = new("goronTunic", "His Goron Tunic", GearTunic.Goron, [GearTunic.Goron, "Obj_Armor_Goron"], ClothPicture.OfTunic),
        Zora = new("zoraTunic", "His Zora Tunic", GearTunic.Zora, [GearTunic.Zora, "Obj_Armor_Zora"], ClothPicture.OfTunic);

    public static readonly IReadOnlyList<LinkPart> Parts = [Young, Grown, Goron, Zora];

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string Disk(string projectDir) => ActorLooks.File(projectDir, Name);

    public static bool Has(string projectDir) => File.Exists(Disk(projectDir));

    /// <summary>Whether an export has something to do with it: it says something, or cannot be read.</summary>
    public static bool Any(string projectDir)
    {
        try { return Read(projectDir, []) is var looks && looks.Values.Any(look => !look.IsEmpty); }
        catch (InvalidDataException) { return true; }
    }

    /// <summary>The folder of a part's pictures, below the project's folder.</summary>
    public static string Folder(LinkPart part) => $"{ActorLooks.Folder}/{Name}/{part.Key}";

    static string Images(string projectDir, LinkPart part) => Path.Combine(ActorLooks.Images(projectDir, Name), part.Key);

    /// <summary>Makes the file, which says nothing yet. One that is there stays as it is.</summary>
    /// <returns>Whether it was made.</returns>
    public static bool Create(string projectDir)
    {
        if (Has(projectDir)) return false;
        Save(projectDir, new Dictionary<string, LinkLook>());
        return true;
    }

    /// <summary>What the file says, by <see cref="LinkPart.Key"/>. What is wrong in it is left out and said.</summary>
    /// <exception cref="InvalidDataException">It cannot be read.</exception>
    public static Dictionary<string, LinkLook> Read(string projectDir, ICollection<string>? warnings = null)
    {
        var looks = new Dictionary<string, LinkLook>(StringComparer.Ordinal);
        string file = Disk(projectDir);
        if (!File.Exists(file)) return looks;
        JsonNode? root;
        try { root = JsonNode.Parse(File.ReadAllText(file), documentOptions: new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { throw new InvalidDataException($"{Shown} could not be read: {e.Message}", e); }
        if (root is not JsonObject all) throw new InvalidDataException($"{Shown} could not be read: it is no list of what Link wears.");
        foreach (var (key, node) in all)
        {
            if (Parts.FirstOrDefault(part => part.Key == key) is not { } part) warnings?.Add($"{Shown}: nothing of Link's is called {key}, so it is left out. There are {string.Join(", ", Parts.Select(one => one.Key))}.");
            else if (node is not JsonObject said) warnings?.Add($"{Shown}: {key} says nothing that can be read, so it is left out.");
            else
            {
                string? model = Text(said[ModelKey]);
                if (model is not null && !part.Model)
                {
                    warnings?.Add($"{Shown}: {part.Label} cannot have another model, so it is left out.");
                    model = null;
                }
                looks[key] = new LinkLook(model, ClothPicture.Read(said[ColoursKey], $"{Shown}, {key}", warnings), Texts(said[SkinKey], part, warnings), Texts(said[FromGameKey], part, warnings));
            }
        }
        return looks;

        static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) && text.Length > 0 ? text : null;

        static Dictionary<string, string> Texts(JsonNode? node, LinkPart part, ICollection<string>? warnings)
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (texture, value) in node as JsonObject ?? [])
                // (a file of its own folder, as Forge writes it)
                if (Text(value) is { } text && Path.GetFileName(text) == text) texts[texture] = text;
                else warnings?.Add($"{Shown}, {part.Key}: the picture of {texture} names no file in {Folder(part)}, so it is left out.");
            return texts;
        }
    }

    public static LinkLook Of(string projectDir, LinkPart part) => Read(projectDir).GetValueOrDefault(part.Key) ?? LinkLook.None;

    static void Save(string projectDir, IReadOnlyDictionary<string, LinkLook> looks)
    {
        var root = new JsonObject();
        foreach (var part in Parts)
        {
            if (!looks.TryGetValue(part.Key, out var look) || look.IsEmpty) continue;
            var node = new JsonObject();
            if (look.Model is not null) node[ModelKey] = look.Model;
            if (ClothPicture.Node(look.Colours) is { } colours) node[ColoursKey] = colours;
            if (ClothPicture.Texts(look.Skin) is { } skin) node[SkinKey] = skin;
            if (ClothPicture.Texts(look.FromGame.Where(pair => look.Skin.ContainsKey(pair.Key)).ToDictionary()) is { } fromGame) node[FromGameKey] = fromGame;
            root[part.Key] = node;
        }
        string file = Disk(projectDir);
        RunJournal.Writing(file);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, root.ToJsonString(Indented) + "\n");
    }

    static void Change(string projectDir, LinkPart part, Func<LinkLook, LinkLook> change)
    {
        var looks = Read(projectDir);
        looks[part.Key] = change(looks.GetValueOrDefault(part.Key) ?? LinkLook.None);
        Save(projectDir, looks);
    }

    /// <summary>Gives cloth a colour, or the game's picture back. A picture of the author's in its place is then no longer used; its file stays.</summary>
    public static void SetColour(string projectDir, LinkPart part, string texture, string? colour) => Change(projectDir, part, look =>
    {
        var colours = look.Colours.ToDictionary(StringComparer.Ordinal);
        if (colour is null) colours.Remove(texture);
        else colours[texture] = ClothPicture.Parse(colour) is { } rgb ? ClothPicture.Text(rgb.R, rgb.G, rgb.B) : throw new InvalidOperationException($"{colour} is no colour such as #6b3fa0.");
        return look with { Colours = colours, Skin = colour is null ? look.Skin : Without(look.Skin, texture) };
    });

    /// <summary>Puts a PNG in place of one of the game's pictures, copied into the part's folder. A colour it had there is then no longer used.</summary>
    /// <param name="fromGame">It is the game's picture, to be painted over.</param>
    public static void SetPicture(string projectDir, LinkPart part, string texture, string png, bool fromGame) => Change(projectDir, part, look =>
    {
        var painted = ActorLooks.Painted(new ActorLook(null, look.Skin, look.FromGame), Images(projectDir, part), texture, png, fromGame, out _);
        return look with { Skin = painted.Skin, FromGame = painted.FromGame, Colours = Without(look.Colours, texture) };
    });

    /// <summary>Has the game's picture again. The author's file stays in the folder.</summary>
    public static void DropPicture(string projectDir, LinkPart part, string texture) => Change(projectDir, part, look => look with { Skin = Without(look.Skin, texture) });

    public static void SetModel(string projectDir, LinkPart part, string? model)
    {
        if (!part.Model) throw new InvalidOperationException($"{part.Label} cannot have another model.");
        Change(projectDir, part, look => look with { Model = model });
    }

    static Dictionary<string, string> Without(IReadOnlyDictionary<string, string> map, string key) => map.Where(pair => pair.Key != key).ToDictionary(StringComparer.Ordinal);

    // ---- what the game has

    /// <summary>The game's actors that have one of a part's models, each with that model, by their names.</summary>
    public static IReadOnlyList<(string Actor, string Model)> Figures(DumpFolder dump, LinkPart part) =>
        [.. ActorLooks.Rows(dump, "ActorInfo").Select(row => (Actor: row.Key, Model: row.Value.GetValueOrDefault("FmdbName") as string ?? ""))
            .Where(row => part.Models.Contains(row.Model) && GroundPickups.Pack(dump, row.Actor) is not null).OrderBy(row => row.Actor, StringComparer.Ordinal)];

    /// <summary>The colour pictures of a part's models: the cloth first, then by their names.</summary>
    public static IReadOnlyList<string> Textures(DumpFolder dump, LinkPart part) =>
        [.. part.Models.SelectMany(model => ActorLooks.TexturesOf(dump, model)).Where(name => ActorLooks.Kind(name) == "colour").Distinct(StringComparer.Ordinal)
            .OrderBy(name => !ClothPicture.Is(name)).ThenBy(ClothPicture.IsShorts).ThenBy(name => name, StringComparer.Ordinal)];

    /// <summary>The ones of them that are cloth, and can have a colour.</summary>
    public static IReadOnlyList<string> Cloth(DumpFolder dump, LinkPart part) => [.. Textures(dump, part).Where(ClothPicture.Is)];

    static readonly Dictionary<(string Dump, string Actor), IReadOnlyList<LinkModel>> Others = [];

    /// <summary>
    /// The game's other models that have all of a part's bones. Reading his animations takes a good while, so this is not for the editor's
    /// own thread. The answer is kept for the session, and for the dump in the project's <c>.ocarina</c>.
    /// </summary>
    /// <param name="projectDir">Where the answer is kept, or null.</param>
    public static IReadOnlyList<LinkModel> Wearable(DumpFolder dump, LinkPart part, string? projectDir = null, CancellationToken cancel = default)
    {
        if (!part.Model) return [];
        lock (Others)
            if (Others.TryGetValue((dump.Root, part.Actor), out var known)) return known;
        var candidates = Candidates(dump, part);
        string? file = projectDir is null ? null : Path.Combine(projectDir, ".ocarina", "link-models.json");
        // (another dump, or another importer, which may read more of a model)
        string mark = $"{ProjectPlan.ImporterVersion} {dump.Root} {string.Join(' ', dump.Files("RSDB", "ActorInfo.*").Order(StringComparer.Ordinal))} {part.Actor}";
        var fits = file is null ? null : Kept(file, mark);
        if (fits is null)
        {
            fits = ActorLooks.Fitting(dump, part.Actor, candidates.Keys, cancel: cancel);
            if (file is not null)
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllText(file, new JsonObject { ["of"] = mark, ["models"] = new JsonArray([.. fits.Select(model => (JsonNode)model)]) }.ToJsonString());
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        IReadOnlyList<LinkModel> found = [.. fits.Where(candidates.ContainsKey).Select(model => new LinkModel(model, candidates[model],
            OwnActorFacter.Read(dump, candidates[model]).Name is { Length: > 0 } name ? name : model))];
        lock (Others) Others[(dump.Root, part.Actor)] = found;
        return found;
    }

    static List<string>? Kept(string file, string mark)
    {
        try
        {
            return File.Exists(file) && JsonNode.Parse(File.ReadAllText(file)) is JsonObject root && (string?)root["of"] == mark && root["models"] is JsonArray models
                ? [.. models.Select(model => (string?)model).OfType<string>()] : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>
    /// The models worth a look, each with an actor that has it: those the game calls one of the player's. None of the others has his bones
    /// (all of the game's were looked at once, on 2026-12-31), and reading them all takes minutes.
    /// </summary>
    static Dictionary<string, string> Candidates(DumpFolder dump, LinkPart part)
    {
        string first = part.Actor.Split('_')[0] + "_";
        return ActorLooks.Rows(dump, "ActorInfo").Select(row => (Actor: row.Key, Model: row.Value.GetValueOrDefault("FmdbName") as string ?? ""))
            .Where(row => row.Model.StartsWith(first, StringComparison.Ordinal) && !Parts.Any(one => one.Models.Contains(row.Model)) && GroundPickups.Pack(dump, row.Actor) is not null)
            .GroupBy(row => row.Model, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Actor).MinBy(actor => (actor.Length, actor))!, StringComparer.Ordinal);
    }

    // ---- the mod

    /// <summary>The game's actors that the file changes: what another file of the project's says of how one of these looks is left out.</summary>
    public static IReadOnlySet<string> Changed(DumpFolder dump, string projectDir)
    {
        try { return Read(projectDir).Where(look => !look.Value.IsEmpty).SelectMany(look => Figures(dump, Parts.First(part => part.Key == look.Key))).Select(figure => figure.Actor).ToHashSet(StringComparer.Ordinal); }
        catch (InvalidDataException) { return new HashSet<string>(); }
    }

    /// <summary>The mod's pictures of him and each figure's change, for an export. What cannot be in the game is left out and said.</summary>
    public static (List<(string Path, byte[] Data)> Files, List<ActorChange> Changes) Collect(DumpFolder dump, string projectDir, List<string> warnings)
    {
        var (files, changes, fromGame) = (new List<(string Path, byte[] Data)>(), new List<ActorChange>(), new List<string>());
        Dictionary<string, LinkLook> looks;
        try { looks = Read(projectDir, warnings); }
        catch (InvalidDataException e)
        {
            warnings.Add($"{e.Message.TrimEnd('.')}. It is left out.");
            return (files, changes);
        }
        foreach (var part in Parts)
        {
            if (!looks.TryGetValue(part.Key, out var look) || look.IsEmpty) continue;
            var figures = Figures(dump, part);
            if (figures.Count == 0) { warnings.Add($"{Shown}: {part.Label} is left out: the game has nobody with the model {part.Actor}."); continue; }
            if (look.Model is { } model) Wear(part, model, figures, look);
            else Paint(part, look, figures);
        }
        if (changes.Count > 0) warnings.Add($"{Shown}: Link looks so after the game's next start, in games that are already going on too.");
        if (fromGame.Count > 0) warnings.Add($"{string.Join(", ", fromGame)} began as the game's pictures painted over: do not share this mod.");
        return (files, changes);

        void Wear(LinkPart part, string model, IReadOnlyList<(string Actor, string Model)> figures, LinkLook look)
        {
            var fits = new List<string>();
            foreach (var (actor, _) in figures)
            {
                var fit = ActorLooks.Fit(dump, actor, model);
                if (!fit.Fits) { warnings.Add($"{Shown}: {actor} keeps its look. {fit.Lacks(actor)}"); continue; }
                var (components, rows, notes) = ActorLooks.Variation(dump, actor, model);
                foreach (string note in notes) warnings.Add($"{Shown}: {note}.");
                changes.Add(new ActorChange(actor, Model: model, Components: components.Count > 0 ? components : null, Rows: rows.Count > 0 ? rows : null));
                fits.Add(actor);
            }
            if (fits.Count > 0 && look.Colours.Count + look.Skin.Count > 0) warnings.Add($"{Shown}: {part.Label} looks like {model}, so his colours and pictures are left out. They stay in the file.");
        }

        void Paint(LinkPart part, LinkLook look, IReadOnlyList<(string Actor, string Model)> figures)
        {
            string at = $"{Shown}, {part.Key}";
            var names = part.Models.SelectMany(model => ActorLooks.TexturesOf(dump, model)).ToHashSet(StringComparer.Ordinal);
            var made = new List<(string Path, byte[] Data)>();
            var skin = ActorLooks.Pictures(dump, part.Label, new ActorLook(null, look.Skin, look.FromGame), Images(projectDir, part), at, Folder(part), $"{Name}/{part.Key}", made, fromGame, warnings, names);
            foreach (var (texture, colour) in look.Colours.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (look.Skin.ContainsKey(texture)) warnings.Add($"{at}: {texture} has a picture and a colour. The picture is used.");
                else if (!names.Contains(texture) || !ClothPicture.Is(texture)) warnings.Add($"{at}: the colour of {texture} is left out: {part.Label} has no cloth of that name.");
                else
                {
                    string path = ActorLooks.ModFile($"{Name}/{part.Key}", texture);
                    made.Add((path, ClothPicture.Png(ClothPicture.Parse(colour)!.Value, part.Alpha)));
                    skin.Add((texture, path));
                }
            }
            if (skin.Count > ActorLooks.MostTextures)
            {
                warnings.Add($"{at}: Longshot takes at most {ActorLooks.MostTextures} pictures for one of his figures, so only the first {ActorLooks.MostTextures} by name are used.");
                skin = [.. skin.OrderBy(picture => picture.Texture, StringComparer.Ordinal).Take(ActorLooks.MostTextures)];
            }
            foreach (var (actor, model) in figures)
            {
                var has = ActorLooks.TexturesOf(dump, model);
                var own = skin.Where(picture => has.Contains(picture.Texture)).OrderBy(picture => picture.Texture, StringComparer.Ordinal).ToList();
                if (own.Count > 0) changes.Add(new ActorChange(actor, Skin: own));
            }
            files.AddRange(made.Where(file => skin.Any(picture => picture.File == file.Path)));
        }
    }
}

/// <summary>What is in a picture of a model, in a word, from the parts of its name: the game names them alike (<c>Mt_Hairs_Player_Adult_Alb</c>).</summary>
public static class PictureWords
{
    static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hair"] = "Hair", ["Hairs"] = "Hair", ["Face"] = "Face", ["Skin"] = "Skin", ["Hand"] = "Hands", ["Hands"] = "Hands", ["Head"] = "Head", ["Body"] = "Body",
        ["Eyebrow"] = "Eyebrows", ["Eyebrows"] = "Eyebrows", ["Eyelash"] = "Eyelashes", ["Eyelashes"] = "Eyelashes", ["Eyeshadow"] = "Shadow at the eyes", ["Iris"] = "Eyes", ["Sclera"] = "White of the eyes",
        ["Teeth"] = "Teeth", ["Beard"] = "Beard", ["Boots"] = "Boots", ["Shoes"] = "Shoes", ["Glove"] = "Gloves", ["Gloves"] = "Gloves", ["Hat"] = "Hat", ["Cap"] = "Cap", ["Hood"] = "Hood", ["HoodAcs"] = "Trim of the hood",
        ["Inner"] = "Undershirt", ["Vest"] = "Vest", ["Leather"] = "Leather", ["Leater"] = "Leather", ["Belt"] = "Belt", ["Feather"] = "Feather", ["Beads"] = "Beads", ["Pants"] = "Shorts", ["PantsParts"] = "Trim of the shorts",
        ["Acs"] = "Trim", ["Parts"] = "Trim", ["Cloth"] = "Cloth", ["Angin"] = "Cloth", ["Blade"] = "Blade", ["Metal"] = "Metal",
    };

    /// <summary>The word, or null for a name that says nothing. The last part that says something is the closest (<c>Mt_Cloth_Parts</c>).</summary>
    public static string? Of(string texture) => ClothPicture.IsShorts(texture) ? "Cloth of the shorts"
        : texture.Split('_').Where(part => part is not ("Skin" or "Head") || texture.Split('_').Count(Words.ContainsKey) == 1).Select(part => Words.GetValueOrDefault(part)).LastOrDefault(word => word is not null);

    /// <summary>A picture's name as a row has it: the word in front of it.</summary>
    public static string Row(string texture) => Of(texture) is { } word ? $"{word} ({texture})" : texture;
}
