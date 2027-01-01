using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// What the generated code needs to know of the project it is for.
/// </summary>
/// <param name="Kept">The mod's flags that are kept in the save (<see cref="KeptFlags"/>).</param>
/// <param name="Own">The mod's own actors, objects and items by their id, with the first word of their name in the game (<c>Enemy</c>).</param>
public sealed partial record BlockProject(IReadOnlyCollection<string> Kept, IReadOnlyDictionary<string, string> Own)
{
    /// <summary>The mod's own conversations, looked at only when a rule names one. Null when the project is not known, and then nothing is said of them.</summary>
    public Lazy<IReadOnlyDictionary<string, BlockTalk>>? Talks { get; init; }

    /// <summary>The mod has cutscenes of its own, which count as one in what the game is doing (<see cref="GameDoing"/>).</summary>
    public bool Plays { get; init; }

    public static readonly BlockProject None = new([], new Dictionary<string, string>());

    /// <summary>What a project has now. A file of it that cannot be read counts for nothing here: its own editor says so.</summary>
    public static BlockProject Of(string projectDir)
    {
        var kept = new List<string>();
        try { kept.AddRange(KeptFlags.Of(projectDir).Select(flag => flag.Name)); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { }
        var own = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string id, string from) => own.TryAdd(id, from.Split('_') is { Length: > 1 } parts ? parts[0] : "Mod");
        foreach (var (id, from, _) in Blocks.OwnNames(projectDir)) Add(id, from);
        var items = OwnItems.Ids(projectDir).Where(id => !own.ContainsKey(id)).ToHashSet(StringComparer.Ordinal);
        var mine = OwnItems.All(projectDir);
        foreach (var item in mine) Add(item.Id, item.From);
        return new BlockProject(kept, own)
        {
            Gear = BlockProject.GearOf(mine), Talks = new(() => BlockTalk.Of(projectDir)), Quests = new(() => TalkWorld.QuestsOf(projectDir)), Screens = new(() => OwnScreens.ByName(projectDir)), Items = items, ItemCopies = new(() => CopiesOf(projectDir, items)), ItemProblem = ItemProblems(projectDir),
            Plays = Cutscenes.Names(projectDir).Count > 0, ItemFaces = new(() => OwnScreens.ItemFaces(projectDir)),
            Used = new(() => OwnItemUse.Ids(projectDir)), OwnMost = new(() => OwnItemUse.Counted(projectDir, DumpOf(projectDir))),
            Gifts = new(() => DumpOf(projectDir) is { } dump ? new GameGifts(dump, projectDir) : null), AsksGave = new(() => OwnScreens.AsksGave(projectDir)),
            Areas = new(() => AreasOf(projectDir)), LongSound = source => Blocks.SecondsOf(projectDir, source) >= PlacedSounds.Long,
        };
    }
}

/// <summary>
/// The mod's own actors, objects and items in blocks. The file keeps one as <c>:PaleWolf</c>, the way Longshot's content files name a
/// thing of the mod itself. Its name in the game has a word made of the mod's id, which the code works out when it runs, so a mod
/// can change its id without its rules breaking.
/// </summary>
public static partial class Blocks
{
    /// <summary>An actor by the game's name for it, or one of the mod's own by its id with a colon.</summary>
    static readonly Regex ActorName = new(@"^(?::[A-Za-z][A-Za-z0-9]{0,23}|[A-Za-z0-9_]{1,63})$", RegexOptions.Compiled);
    static readonly Regex OwnCall = new(@"(?<![\w.])own\(""(\w+)""\)", RegexOptions.Compiled);

    /// <summary>Whether a name is one of the mod's own (<c>:PaleWolf</c>), and its id.</summary>
    public static bool IsOwn(string name, out string id)
    {
        id = name.Trim() is [':', .. var rest] ? rest : "";
        return id.Length > 0;
    }

    /// <summary>A name as a sentence shows it: one of the mod's own without its colon.</summary>
    public static string Shown(string name) => IsOwn(name, out string id) ? id : name.Trim();

    /// <summary>
    /// The project's own actors, then its own objects: the id, what it is made from, and the name the modder gave it.
    /// </summary>
    public static List<(string Id, string From, string Name)> OwnNames(string projectDir)
    {
        var names = new List<(string, string, string)>();
        try { names.AddRange(OwnActors.All(projectDir).Select(actor => (actor.Id, actor.From, actor.Name))); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { }
        try { names.AddRange(OwnProps.Ids(projectDir).Select(id => (id, "Obj_" + id, "your own object"))); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { }
        return names;
    }

    /// <summary>Whether a rule names an actor, an object or an item of the mod's own, by its colon or by its whole name in the game.</summary>
    public static bool NamesOwn(string projectDir, string id)
    {
        string file = Path(projectDir), text = File.Exists(file) ? File.ReadAllText(file) : "";
        if (Regex.IsMatch(text, $"_M[0-9a-f]{{8}}_{Regex.Escape(id)}(?![A-Za-z0-9])")) return true;
        try { return NamesOne(projectDir, "actor", ":" + id) || NamesOne(projectDir, "item", ":" + id); }
        catch (InvalidOperationException) { return Regex.IsMatch(text, $"[\", ]:{Regex.Escape(id)}(?![A-Za-z0-9])"); }
    }

    /// <summary>
    /// Has the mod's blocks say the new id of an own actor or object in every box that holds an actor, or of an own item in
    /// every box that holds an item. Null when none named it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The blocks cannot be read, and are left as they are.</exception>
    public static BlocksSync? RenameOwn(string projectDir, string from, string to) =>
        RenameIn(projectDir, KindsOf(projectDir, to), new Dictionary<string, string> { [":" + from] = ":" + to });

    /// <summary>The boxes a thing of the mod's own goes in, by what has its id now (both, when an actor and an item have the same one by mistake).</summary>
    static string[] KindsOf(string projectDir, string id) => !OwnItems.Ids(projectDir).Contains(id) ? ["actor"]
        : OwnNames(projectDir).Any(own => own.Id == id) ? ["actor", "item"] : ["item"];

    static string OwnCode(string name) => IsOwn(name, out string id) ? $"own({Quote(id)})"
        // (a sound of the project's, which the export puts in the mod)
        : Quote(name.StartsWith("res://", StringComparison.Ordinal) && PlacedSounds.NotPlayed(name) is null ? PlacedSounds.InMod(name) : name);

    /// <summary>The type an actor is made of: Longshot finds one of the mod's own by its id there.</summary>
    static string SpawnCode(string name) => IsOwn(name, out _) ? Quote(name.Trim()) : NameCode(name);

    static List<string> OwnNamesIn(IEnumerable<string> code) =>
        [.. code.SelectMany(line => OwnCall.Matches(line).Select(found => found.Groups[1].Value)).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>The function that makes the game's name of one of the mod's own, as Longshot does.</summary>
    internal static List<string> OwnHelper(IReadOnlyList<string> own, BlockProject project, List<string> warnings)
    {
        foreach (string id in own.Where(id => !project.Own.ContainsKey(id)))
            warnings.Add($"This mod has no actor of its own called {id}: a rule for it never runs.");
        return
        [
            "// This mod's own actors by the game's name for them: their first word, a word made of this mod's id, and their own name.",
            $"const firstWords: Record<string, string> = {{ {string.Join(", ", own.Select(id => $"{id}: {Quote(project.Own.GetValueOrDefault(id, "Mod"))}"))} }};",
            "function own(name: string): string {",
            "  let hash = 2166136261;",
            "  for (let i = 0; i < self.length; i++) hash = Math.imul(hash ^ self.charCodeAt(i), 16777619) >>> 0;",
            "  return `${firstWords[name]}_M${hash.toString(16).padStart(8, \"0\")}_${name}`;",
            "}",
            "",
        ];
    }
}
