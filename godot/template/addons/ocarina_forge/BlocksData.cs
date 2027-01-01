using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What the Blocks list reads from outside the project, away from the editor's thread: the API's palette (from the
/// builder's generated types) and the names of the game's flags (from the dump). Both are kept for the editor session.
/// </summary>
public partial class BlocksData : Node
{
    static FlagCatalog? s_catalog;
    static string s_catalogFor = "";
    static List<ApiMember>? s_members;
    static string s_note = "";

    FlagCatalog _base = FlagCatalog.Empty;
    FlagCatalog? _merged;
    DateTime _flagsSeen;

    /// <summary>
    /// The game's flags (kept for the session) with the project's own flags as they are now: those are read from
    /// <c>mod/flags.json</c> each time it changes, so a flag made in the Flags dock is offered at once.
    /// </summary>
    public FlagCatalog Catalog
    {
        get
        {
            if (_project.Length == 0 || ReferenceEquals(_base, FlagCatalog.Empty)) return _base;
            string file = ProjectFlags.File(_project);
            var stamp = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
            if (_merged is null || stamp != _flagsSeen)
            {
                _flagsSeen = stamp;
                var mine = ProjectFlags.Read(_project).Flags.Select(flag => new GameFlag(flag.Name, flag.Number ? "int" : "bool", "this mod", true)).ToList();
                var names = mine.Select(flag => flag.Name).ToHashSet();
                _merged = _base with { Flags = [.. mine.OrderBy(flag => flag.Name, StringComparer.Ordinal), .. _base.Flags.Where(flag => flag.Group != "this mod" && !names.Contains(flag.Name))] };
            }
            return _merged;
        }
        private set { _base = value; _merged = null; }
    }
    public bool CatalogReady { get; private set; }

    /// <summary>
    /// The game's maps by the names the game gives them (<c>KokiriForest_Child</c>), each with the words to show beside it
    /// (<c>Kokiri Forest · child</c>), read from the dump's banc files, after the maps the author made; empty until read, or
    /// when there is no dump.
    /// </summary>
    public IReadOnlyList<(string Name, string Note)> Maps
    {
        get
        {
            if (!MapsReady) return [];
            // A map can be made or deleted while this tab is open.
            var since = File.GetLastWriteTimeUtc(ProjectPaths.Disk(_project, ProjectPaths.Request));
            if (_maps is not null && since == _mapsSince) return _maps;
            _mapsSince = since;
            IReadOnlyList<(string Name, string Note)> own = [];
            try { own = NewMaps.Named(ManifestStore.LoadRequest(_project)); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Text.Json.JsonException) { }
            return _maps = [.. own, .. _gameMaps];
        }
    }
    IReadOnlyList<(string Name, string Note)> _gameMaps = [];
    IReadOnlyList<(string Name, string Note)>? _maps;
    DateTime _mapsSince;
    public bool MapsReady { get; private set; }

    /// <summary>
    /// The game's items by the name the mod API takes (<c>Item_Bomb</c>), each with its words (<c>Bomb</c>), read from the
    /// dump's actor packs with the maps; empty until read, or when there is no dump.
    /// </summary>
    public IReadOnlyList<(string Name, string Note)> Items { get; private set; } = [];
    /// <summary>The item names alone, for looking one up.</summary>
    public IReadOnlySet<string> ItemNames { get; private set; } = new HashSet<string>();
    /// <summary>
    /// The actors the spawn list offers (enemies, characters, objects, items …), each with its kind; and every actor's name,
    /// for telling a typed name the game has from one it has not. Read from the dump's actor packs with the maps.
    /// </summary>
    public IReadOnlyList<(string Name, string Note)> Actors { get; private set; } = [];
    public IReadOnlySet<string> ActorNames { get; private set; } = new HashSet<string>();
    static List<(string Name, string Note)>? s_maps, s_items, s_actors;
    static HashSet<string>? s_actorNames;
    static string s_mapsFor = "";
    public IReadOnlyList<PaletteEntry> Entries { get; private set; } = [];
    public bool PaletteReady { get; private set; }
    /// <summary>Why the palette is the short built-in one, or what it was checked against.</summary>
    public string PaletteNote { get; private set; } = "";

    public event Action? Changed;

    static Dictionary<string, ActorFacts>? s_facts;
    static string s_factsFor = "";
    DumpFolder? _dump;

    /// <summary>Which items the game shows as Link gets them. Null until the lists are read, which reads its table too, and without a dump.</summary>
    public GameGifts? Gifts => MapsReady && _dump is { } dump ? new GameGifts(dump, _project) : null;

    /// <summary>What each actor the lists offer has that a block can change (its life, attack...), read from the dump.</summary>
    public IReadOnlyDictionary<string, ActorFacts> Facts { get; private set; } = new Dictionary<string, ActorFacts>();
    public bool FactsReady { get; private set; }

    /// <summary>
    /// The mod's own actors and objects as the blocks name them (<c>:PaleWolf</c>), each with what it is made from. They are read
    /// again each time, so one made while the panel is open is offered at once.
    /// </summary>
    public IReadOnlyList<(string Name, string Note)> Own => _project.Length == 0 ? []
        : [.. Blocks.OwnNames(_project).Select(own => (":" + own.Id, "this mod's · " + (own.Name.Length > 0 ? own.Name : own.From)))];

    /// <summary>The game's actor to read about for a name: for one of the mod's own, the one it is made from.</summary>
    string Real(string actor) => !Blocks.IsOwn(actor, out string id) ? actor : Blocks.OwnNames(_project).FirstOrDefault(own => own.Id == id).From ?? "";

    /// <summary>The facts of one actor: from the list read, else read now from its pack. Null without a dump.</summary>
    public ActorFacts? FactsOf(string actor)
    {
        actor = Real(actor);
        if (Facts.TryGetValue(actor, out var facts)) return facts;
        if (_dump is null || !CharacterEdits.ValidName(actor)) return null;
        try { return ActorFacter.Read(_dump, actor); }
        catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException) { return null; }
    }

    /// <summary>The animations an actor's own behaviour asks for by name, read from its pack when asked. Empty without a dump.</summary>
    public IReadOnlyList<string> AnimationsOf(string actor)
    {
        actor = Real(actor);
        if (_dump is null || !CharacterEdits.ValidName(actor)) return [];
        try { return PlayedAnimations.Of(_dump, actor); }
        catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException) { return []; }
    }

    /// <summary>
    /// The actors of the list that have <paramref name="property"/> (with a damage rate's weapon), each with its value now. The mod's
    /// own come first, where a rule can change them (<paramref name="own"/>), by what the one each is made from has.
    /// </summary>
    public IEnumerable<(string Name, string Note)> ActorsWith(string property, string arg = "", bool own = false) =>
        (own ? Own.Where(actor => !Facts.TryGetValue(Real(actor.Name), out var facts) || BlockProperties.Missing(facts, property, arg) is null) : [])
        .Concat(Actors.Where(actor => !Facts.TryGetValue(actor.Name, out var facts) || BlockProperties.Missing(facts, property, arg) is null)
            .Select(actor => Facts.TryGetValue(actor.Name, out var facts) && BlockProperties.Now(facts, property, arg) is { } now
                ? (actor.Name, $"{actor.Note} · {now.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}") : actor));

    string _project = "";

    public void Load(string project)
    {
        _project = project;
        string dumpPath = "";
        try { dumpPath = ManifestStore.LoadRequest(project).Dump; }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ImportException) { }
        try { _dump = dumpPath.Length > 0 ? DumpFolder.Open(dumpPath) : null; }
        catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException or UnauthorizedAccessException) { _dump = null; }
        LoadMaps(dumpPath);
        if (s_catalog is not null && s_catalogFor == dumpPath && s_members is not null)
        {
            Apply(s_members, s_note);
            Catalog = s_catalog;
            CatalogReady = true;
            Changed?.Invoke();
            return;
        }
        string entered = BuilderSetting.Entered(project);
        var work = Task.Run(() =>
        {
            string builder = entered;
            if (builder.Length == 0)
                builder = LongshotBuilder.Find(accept: found => LongshotBuilder.Has(found, "mod check"))?.Program ?? "";
            string? types = null;
            string why = builder.Length == 0 ? "Longshot's builder was not found, so the palette is the short built-in one." : "";
            if (builder.Length > 0) types = ApiPalette.Generate(builder, out why);
            var members = types is null ? [] : ApiPalette.Read(types);
            var documented = ApiPalette.FallbackFlags.Concat(types is null ? [] : ApiPalette.DocumentedFlags(types)).Distinct().ToList();
            string note = types is null ? why + " " : "";
            if (members.Count > 0 && ApiPalette.Verify(members) is { Count: > 0 } mismatches)
                note += "The blocks do not match this Longshot: " + string.Join(" ", mismatches);
            return (Members: members, Note: note.Trim(), Documented: documented);
        });
        work.ContinueWith(done => Callable.From(() => Palette(done, dumpPath)).CallDeferred());
    }

    void Palette(Task<(List<ApiMember> Members, string Note, List<string> Documented)> done, string dumpPath)
    {
        if (done.IsFaulted) { PaletteNote = "The palette could not be read: " + done.Exception?.GetBaseException().Message; PaletteReady = true; Changed?.Invoke(); return; }
        var (members, note, documented) = done.Result;
        Apply(members, note);
        s_members = members;
        s_note = note;
        Changed?.Invoke();
        string project = _project;
        var catalog = Task.Run(() =>
        {
            try { return GameFlagCatalog.Build(DumpFolder.Open(dumpPath), project, documented); }
            catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException)
            {
                return new FlagCatalog([.. documented.Select(name => new GameFlag(name, "int", name.Contains('.', StringComparison.Ordinal) ? name[..name.IndexOf('.', StringComparison.Ordinal)] : "game", true))],
                    new Dictionary<string, int>(), 0, 0);
            }
        });
        catalog.ContinueWith(task => Callable.From(() =>
        {
            if (task.IsFaulted) return;
            Catalog = s_catalog = task.Result;
            s_catalogFor = dumpPath;
            CatalogReady = true;
            Changed?.Invoke();
        }).CallDeferred());
    }

    void LoadMaps(string dumpPath)
    {
        if (s_maps is not null && s_items is not null && s_actors is not null && s_actorNames is not null && s_mapsFor == dumpPath)
        {
            UseNames(s_maps, s_items, s_actors, s_actorNames);
            LoadFacts(dumpPath, s_actors);
            return;
        }
        var work = Task.Run(() =>
        {
            try
            {
                var dump = DumpFolder.Open(dumpPath);
                var maps = MapSelection.Discover(dump)
                    .Select(choice => (Name: Blocks.GameMapName(choice.Banc), Note: $"{choice.Name} · {choice.Age}"))
                    .DistinctBy(map => map.Name).OrderBy(map => map.Name, StringComparer.Ordinal).ToList();
                var packs = dump.Files("Pack/Actor", "*.pack*").ToList();
                var items = Blocks.GameItemNames(packs)
                    .Select(item => (Name: item, Note: Blocks.ItemWords(item))).ToList();
                // (kept once read, so that a card does not wait for it)
                new GameGifts(dump).Shows("Item_Bomb");
                var every = Blocks.GameActorNames(packs);
                var actors = every.Where(name => Blocks.SpawnKind(name) is not null)
                    .Select(name => (Name: name, Note: Blocks.SpawnKind(name)!)).ToList();
                return ((List<(string Name, string Note)> Maps, List<(string Name, string Note)> Items, List<(string Name, string Note)> Actors,
                    HashSet<string> Every)?)(maps, items, actors, every.ToHashSet(StringComparer.Ordinal));
            }
            catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException or UnauthorizedAccessException) { return null; }
        });
        work.ContinueWith(done => Callable.From(() =>
        {
            if (done.IsFaulted || done.Result is not { } read) return;
            (s_maps, s_items, s_actors, s_actorNames) = (read.Maps, read.Items, read.Actors, read.Every);
            s_mapsFor = dumpPath;
            UseNames(read.Maps, read.Items, read.Actors, read.Every);
            Changed?.Invoke();
            LoadFacts(dumpPath, read.Actors);
        }).CallDeferred());
    }

    void LoadFacts(string dumpPath, List<(string Name, string Note)> actors)
    {
        if (s_facts is not null && s_factsFor == dumpPath)
        {
            Facts = s_facts;
            FactsReady = true;
            return;
        }
        var work = Task.Run(() =>
        {
            try
            {
                var dump = DumpFolder.Open(dumpPath);
                return actors.ToDictionary(actor => actor.Name, actor => ActorFacter.Read(dump, actor.Name), StringComparer.Ordinal);
            }
            catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException or UnauthorizedAccessException) { return null; }
        });
        work.ContinueWith(done => Callable.From(() =>
        {
            if (done.IsFaulted || done.Result is not { } read) return;
            s_facts = read;
            s_factsFor = dumpPath;
            Facts = read;
            FactsReady = true;
            Changed?.Invoke();
        }).CallDeferred());
    }

    void UseNames(List<(string Name, string Note)> maps, List<(string Name, string Note)> items, List<(string Name, string Note)> actors,
        HashSet<string> every)
    {
        Actors = actors;
        ActorNames = every;
        (_gameMaps, _maps) = (maps, null);
        Items = items;
        ItemNames = items.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        MapsReady = true;
    }

    void Apply(List<ApiMember> members, string note)
    {
        Entries = members.Count > 0 ? ApiPalette.Entries(members) : [];
        PaletteNote = note;
        PaletteReady = true;
    }
}
