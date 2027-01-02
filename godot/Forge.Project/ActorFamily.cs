using System.Text.Encodings.Web;
using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Makes the change of an actor hold in every pack that has the actor's files. An actor made from another
/// (<c>Obj_TBox_A_01_NoBake</c> from <c>Obj_TBox_A_01</c>) carries its parent's
/// <c>Actor/&lt;parent&gt;...ActorParam.bgyml</c>, and the game loads a file by its path once, from whichever pack it reads
/// first. <c>changeActor</c> writes the changed actor's own pack only, so where another pack was read first the change was
/// lost: the chests of the game runs of 2026-12-22. A typed patch goes into every pack that carries its target.
/// <para>What Longshot's merge does with both (its own code run on the game's packs, 2026-12-22): the patches come first,
/// so <c>add</c> from the actor itself no longer finds the component the patch names a copy of, and has to be from
/// another actor that still names the game's file; and the patched files are put over the pack <c>changeActor</c> made, so
/// a patched ActorParam loses whatever else <c>changeActor</c> set in it.</para>
/// <para>So nothing else is left to <c>changeActor</c> for such an actor: its game model, pictures, clips and changed
/// component files are first put as an own mesh's are, each a component changed in a copy (<see cref="Spread"/>).</para>
/// </summary>
public static class ActorFamily
{
    public const string PatchFolder = "patches/forge-actors";

    const string Model = "ModelInfo", ModelName = "ModelProjectName", Physics = "Physics", Animation = "Animation", Clips = "AnimationResources";

    static readonly string[] Followed = [Model, Physics, Animation, "AttentionSender"];

    /// <summary>The folders of the components a look, clips and a flag change: one file each, made from another by <c>$parent</c>.</summary>
    static readonly string[] Folders = ["Component/ModelInfo/", "Component/AnimationParam/", "Component/AttentionSenderParam/"];

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static readonly Dictionary<string, Index> Read = new(StringComparer.Ordinal);

    /// <summary>What every actor pack of a dump says of the others' files.</summary>
    sealed class Index
    {
        /// <summary>Each actor whose own file other actors' packs hold, and those actors.</summary>
        public readonly Dictionary<string, List<string>> Holders = new(StringComparer.Ordinal);

        /// <summary>The actors that end at a component's file and have it in their pack, by <c>&lt;component&gt; &lt;member&gt;</c>.</summary>
        public readonly Dictionary<string, List<string>> Users = new(StringComparer.Ordinal);

        /// <summary>The component files made from another, by that one, and the keys each has of its own.</summary>
        public readonly Dictionary<string, SortedDictionary<string, HashSet<string>>> Children = new(StringComparer.Ordinal);

        /// <summary>How many actors' packs hold each component file.</summary>
        public readonly Dictionary<string, int> Packs = new(StringComparer.Ordinal);
    }

    enum Route
    {
        /// <summary>In a copy in the actor's own pack: no other pack has the actor's file.</summary>
        Own,
        /// <summary>In a copy, named by every pack's ActorParam of the actor.</summary>
        EveryPack,
        /// <summary>In the component's file itself: by a patch in every pack, the collision in the one pack that has it.</summary>
        File,
        /// <summary>Not at all.</summary>
        Left,
    }

    public static string Member(string actor) => $"Actor/{actor}.engine__actor__ActorParam.bgyml";

    /// <summary>Each actor whose own file other actors' packs hold, and those actors. Every pack is read, once a dump (some seconds).</summary>
    public static IReadOnlyDictionary<string, List<string>> Holders(DumpFolder dump) => Look(dump).Holders;

    static Index Look(DumpFolder dump)
    {
        lock (Read)
        {
            if (Read.TryGetValue(dump.Root, out var had)) return had;
            var index = new Index();
            const string end = ".pack.zs", start = "Actor/", type = ".engine__actor__ActorParam.bgyml";
            string folder = Path.Combine(dump.Romfs, "Pack", "Actor");
            static void Add(Dictionary<string, List<string>> to, string key, string actor)
            {
                if (!to.TryGetValue(key, out var list)) to[key] = list = [];
                list.Add(actor);
            }
            Parallel.ForEach(Directory.Exists(folder) ? Directory.GetFiles(folder, "*" + end) : [], new ParallelOptions { MaxDegreeOfParallelism = 4 }, file =>
            {
                string actor = Path.GetFileName(file)[..^end.Length];
                try
                {
                    var pack = Pack(dump, actor);
                    var components = ActorBehaviour.Components(pack, actor);
                    var users = Followed.Where(component => components.TryGetValue(component + "Ref", out var reference)
                        && pack.Names.Contains(ActorBehaviour.Member(reference))).Select(component => $"{component} {ActorBehaviour.Member(components[component + "Ref"])}").ToList();
                    var held = pack.Names.Where(name => name.StartsWith(start, StringComparison.Ordinal) && name.EndsWith(type, StringComparison.Ordinal))
                        .Select(name => name[start.Length..^type.Length]).Where(other => other != actor).ToList();
                    var files = pack.Names.Where(name => Folders.Any(at => name.StartsWith(at, StringComparison.Ordinal))).ToList();
                    var made = new List<(string Parent, string Child, HashSet<string> Keys)>();
                    foreach (string name in files)
                        if (File(pack, name) is { } own && own.GetValueOrDefault("$parent") is string { Length: > 0 } parent)
                            made.Add((ActorBehaviour.Member(parent), name, own.Keys.ToHashSet(StringComparer.Ordinal)));
                    lock (index)
                    {
                        foreach (string other in held) Add(index.Holders, other, actor);
                        foreach (string used in users) Add(index.Users, used, actor);
                        foreach (string name in files) index.Packs[name] = index.Packs.GetValueOrDefault(name) + 1;
                        foreach (var (parent, child, keys) in made)
                        {
                            if (!index.Children.TryGetValue(parent, out var children)) index.Children[parent] = children = new(StringComparer.Ordinal);
                            children[child] = keys;
                        }
                    }
                }
                catch (Exception e) when (e is ImportException or IOException or InvalidDataException) { }
            });
            foreach (var list in index.Holders.Values.Concat(index.Users.Values)) list.Sort(StringComparer.Ordinal);
            return Read[dump.Root] = index;
        }
    }

    /// <summary>The reference to the copy <c>changeActor</c>'s <c>add</c> makes of a component's file: its folder and type, <c>&lt;actor&gt;_&lt;component&gt;</c>.</summary>
    public static string Copy(string reference, string actor, string component)
    {
        int name = reference.LastIndexOf('/') + 1, dot = reference.IndexOf('.', name);
        return dot < 0 ? reference : $"{reference[..name]}{actor}_{component}{reference[dot..]}";
    }

    /// <summary>
    /// An export's actor changes, made to hold in every pack that has the actors' files, and the typed patches that takes.
    /// Call it with every change of the export: what else is changed decides how.
    /// </summary>
    /// <param name="mod">The mod's files, the pictures and clips the changes name among them: those shipped another way
    /// are taken out and the files that take their place put in.</param>
    /// <param name="seed">The mod's id: the names of its textures are made of it.</param>
    /// <param name="alone">Actors that are left to <c>changeActor</c> though others are made from one of them, since every one of those is
    /// changed too: Link's figures (<see cref="LinkLooks"/>), which were seen in the game that way. Not one that gets clips as well.</param>
    public static (List<ActorChange> Changes, List<(string Path, byte[] Data)> Files) Settle(DumpFolder dump, IEnumerable<ActorChange> changes,
        List<string> warnings, List<(string Path, byte[] Data)>? mod = null, string seed = "", IReadOnlySet<string>? alone = null)
    {
        var all = ActorChanges.Merged(changes).Values.ToList();
        if (all.Count == 0) return ([], []);
        mod ??= [];
        return Settled(dump, Spread(dump, all, warnings, mod, seed, alone), warnings, mod);
    }

    /// <summary>
    /// The changes with each actor whose files other packs hold (or that is made from one changed) given its model,
    /// pictures, clips and component changes as components changed in copies, and its rows with them. What cannot be put
    /// so stays as it was.
    /// </summary>
    static List<ActorChange> Spread(DumpFolder dump, List<ActorChange> all, List<string> warnings, List<(string Path, byte[] Data)> mod, string seed, IReadOnlySet<string>? alone)
    {
        var index = Look(dump);
        // (a component file of the actor's own name is changed where it is, and other packs may have it though not the actor's)
        bool Elsewhere(ActorChange change)
        {
            if (alone?.Contains(change.Actor) == true && !Moves(change)) return false;
            if (index.Holders.ContainsKey(change.Actor)) return true;
            if (!dump.Exists($"Pack/Actor/{change.Actor}.pack.zs")) return false;
            var changed = (change.Components?.Keys ?? []).ToHashSet(StringComparer.Ordinal);
            if (change.Model is not null || change.Skin is { Count: > 0 }) changed.Add(Model);
            if (Moves(change)) changed.Add(Animation);
            return changed.Count > 0 && ActorBehaviour.Components(Pack(dump, change.Actor), change.Actor)
                .Where(pair => changed.Contains(pair.Key[..^(pair.Key.EndsWith("Ref", StringComparison.Ordinal) ? 3 : 0)])).Select(pair => ActorBehaviour.Member(pair.Value))
                .Any(member => Path.GetFileName(member).Split('.')[0] == change.Actor && index.Packs.GetValueOrDefault(member) > 1);
        }
        var held = all.Where(Elsewhere).Select(change => change.Actor).ToHashSet(StringComparer.Ordinal);
        bool Kin(string actor) => held.Any(other => index.Holders.GetValueOrDefault(other)?.Contains(actor) == true);
        var repainted = new List<string>();
        var spread = all.Select(change => (held.Contains(change.Actor) || Kin(change.Actor)) && dump.Exists($"Pack/Actor/{change.Actor}.pack.zs")
            ? Copies(dump, change, warnings, mod, seed, repainted) : change).ToList();
        if (repainted.Count > 0)
            warnings.Add($"The pictures of {string.Join(", ", repainted)} are put on a copy of the model, as its files are in other actors' packs "
                + "too. That needs a Longshot from 2026-12-18 on (nightly-1759, or v4.2.0 and later).");
        return spread;
    }

    static ActorChange Copies(DumpFolder dump, ActorChange change, List<string> warnings, List<(string Path, byte[] Data)> mod, string seed, List<string> repainted)
    {
        string actor = change.Actor;
        var pack = Pack(dump, actor);
        var references = ActorBehaviour.Components(pack, actor);
        // (a component whose file is not in the pack, a shared one, has no copy to be made of here)
        string? Reference(string component) => references.TryGetValue(component + "Ref", out var reference)
            && pack.Names.Contains(ActorBehaviour.Member(reference)) ? reference : null;
        var copied = Editable(change.Copied);
        var plain = Editable(change.Components);
        var rows = Editable(change.Rows);
        void Give(string component, IEnumerable<KeyValuePair<string, object>> values)
        {
            if (!copied.TryGetValue(component, out var had)) copied[component] = had = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var (path, value) in values) ((Dictionary<string, object>)had)[path] = value;
        }
        void Name(string field, object value)
        {
            // (only a field the row has: Longshot sets a row's fields where it has them)
            if (ActorLooks.Row(dump, "ActorInfo", actor)?.ContainsKey(field) != true) return;
            if (!rows.TryGetValue("ActorInfo", out var row)) rows["ActorInfo"] = row = new Dictionary<string, object>(StringComparer.Ordinal);
            ((Dictionary<string, object>)row)[field] = value;
        }
        byte[]? Shipped(string path) => mod.Where(file => file.Path == path).Select(file => file.Data).FirstOrDefault();

        if (change.Model is { } model && Reference(Model) is not null && ActorLooks.ModelNames(dump, model) is var (project, fmdb))
        {
            Give(Model, new Dictionary<string, object> { [ModelName] = project, ["FmdbName"] = fmdb });
            Name(ModelName, project);
            Name("FmdbName", fmdb);
            change = change with { Model = null };
        }
        else if (change.Model is null && change.Skin is { Count: > 0 } skin && Reference(Model) is not null && skin.All(item => Shipped(item.File) is not null))
        {
            try
            {
                var made = ActorMeshes.Repaint(dump, actor, skin.Select(item => (item.Texture, Shipped(item.File)!)).ToList(), seed);
                Give(Model, new Dictionary<string, object> { [ModelName] = made.Project });
                Name(ModelName, made.Project);
                mod.RemoveAll(file => skin.Any(item => item.File == file.Path));
                mod.Add((made.PatchPath, made.Patch));
                mod.AddRange(made.Textures);
                change = change with { Skin = null, Aliases = [.. change.Aliases ?? [], .. made.Aliases] };
                repainted.Add(actor);
            }
            catch (Exception e) when (e is ImportException or IOException or InvalidDataException)
            {
                warnings.Add($"{actor}'s pictures may not show in every map: its files are in other actors' packs too, and Forge cannot change them there: {e.Message}.");
            }
        }
        if (Moves(change) && (change.Clips ?? []) is var clips && Reference(Animation) is { } animation && clips.All(file => Shipped(file) is not null))
        {
            // (the game's entries and the mod's after them: the game plays the last clip of a name)
            // (the lent clips are a file of this name, which Longshot makes from the game)
            var added = (change.Made ?? []).Select(name => (object)new Dictionary<string, object> { [ModelName] = name }).ToList();
            for (int i = 0; i < clips.Count; i++)
            {
                string name = $"{ClipsOf(actor)}{i}";
                mod.Add(($"romfs/Model/{name}.anim.bfres.zs", ZstdFrames.Compress(Shipped(clips[i])!)));
                added.Add(new Dictionary<string, object> { [ModelName] = name });
            }
            mod.RemoveAll(file => clips.Contains(file.Path));
            List<object> With(object? list) => [.. (list as List<object?> ?? []).Select(Plain), .. added];
            Give(Animation, new Dictionary<string, object> { [Clips] = With(ActorFacter.Load(pack, dump, animation)?.GetValueOrDefault(Clips)) });
            Name(Clips, With(ActorLooks.Row(dump, "ActorInfo", actor)?.GetValueOrDefault(Clips)));
            change = change with { Clips = null, Made = null };
        }
        foreach (var (component, values) in change.Components ?? new Dictionary<string, IReadOnlyDictionary<string, object>>())
        {
            // (a model or pictures left to changeActor take the changes of their component with them)
            if (component == Model && (change.Model is not null || change.Skin is { Count: > 0 }) || Reference(component) is not { } reference) continue;
            Give(component, Whole(dump, pack, reference, values));
            plain.Remove(component);
        }
        return change with { Copied = copied.Count > 0 ? copied : null, Components = plain.Count > 0 ? plain : null, Rows = rows.Count > 0 ? rows : null };
    }

    static string ClipsOf(string actor) => ActorMeshes.Project(actor) + "_Clips";

    static Dictionary<string, IReadOnlyDictionary<string, object>> Editable(IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>>? groups) =>
        (groups ?? new Dictionary<string, IReadOnlyDictionary<string, object>>()).ToDictionary(pair => pair.Key,
            pair => (IReadOnlyDictionary<string, object>)new Dictionary<string, object>(pair.Value, StringComparer.Ordinal), StringComparer.Ordinal);

    static string Top(string path) => path.Split('/')[0];

    /// <summary>
    /// A component's changed paths, those inside a list or dictionary only the file it is made from has as the whole of it,
    /// changed: a path is set where the file itself has it, unless <paramref name="all"/> are wanted whole.
    /// </summary>
    static Dictionary<string, object> Whole(DumpFolder dump, SarcArchive pack, string reference, IReadOnlyDictionary<string, object> values, bool all = false)
    {
        var own = File(pack, ActorBehaviour.Member(reference)) ?? [];
        var set = new Dictionary<string, object>(StringComparer.Ordinal);
        var wholes = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (path, value) in values)
        {
            var parts = path.Split('/');
            if (parts.Length == 1 || !all && own.ContainsKey(parts[0])) { set[path] = value; continue; }
            // (read anew: it is changed)
            if (!wholes.TryGetValue(parts[0], out var at))
            {
                if (ActorFacter.Load(pack, dump, reference)?.GetValueOrDefault(parts[0]) is not { } inherited) { set[path] = value; continue; }
                wholes[parts[0]] = at = inherited;
            }
            for (int i = 1; i < parts.Length; i++)
            {
                bool last = i == parts.Length - 1;
                object As(object? had) => had is float ? Convert.ToSingle(value, System.Globalization.CultureInfo.InvariantCulture) : value;
                if (at is Dictionary<string, object?> named && named.TryGetValue(parts[i], out var field))
                {
                    if (last) named[parts[i]] = As(field);
                    else at = field!;
                }
                else if (at is List<object?> list && int.TryParse(parts[i], out int n) && n >= 0 && n < list.Count)
                {
                    if (last) list[n] = As(list[n]);
                    else at = list[n]!;
                }
                else break;
            }
        }
        foreach (var (key, value) in wholes) set[key] = Plain(value);
        return set;
    }

    /// <summary>A BYML value as JSON says it, a float with its point: a whole number in a new value is read as an integer.</summary>
    static object Plain(object? value) => value switch
    {
        Dictionary<string, object?> named => named.ToDictionary(pair => pair.Key, pair => Plain(pair.Value)),
        List<object?> list => list.Select(Plain).ToList(),
        float number => Number(number.ToString("R", System.Globalization.CultureInfo.InvariantCulture)),
        double number => Number(number.ToString("R", System.Globalization.CultureInfo.InvariantCulture)),
        BymlU32 number => number.Value,
        null => JsonSerializer.SerializeToElement<object?>(null),
        _ => value,
    };

    static JsonElement Number(string text) => JsonSerializer.Deserialize<JsonElement>(text.Contains('.') || text.Contains('E') ? text : text + ".0");

    /// <summary>What of an ActorInfo row says the same as a component: its clips, or its model.</summary>
    static bool RowOf(string component, string field) => component == Animation ? field == Clips : component == Model && field != Clips;

    /// <summary>A change without a component's part of it.</summary>
    static ActorChange Without(ActorChange change, string component)
    {
        var rows = component is Model or Animation ? (change.Rows ?? new Dictionary<string, IReadOnlyDictionary<string, object>>())
            .Select(table => (table.Key, Value: (IReadOnlyDictionary<string, object>)table.Value.Where(field => !RowOf(component, field.Key)).ToDictionary()))
            .Where(table => table.Value.Count > 0).ToDictionary(table => table.Key, table => table.Value) : change.Rows;
        // (a mesh's collision is fitted to it)
        return change with { Copied = change.Copied!.Where(pair => pair.Key != component && !(component == Model && pair.Key == Physics)).ToDictionary(),
            Rows = rows, Aliases = component == Model ? null : change.Aliases };
    }

    /// <summary>
    /// Takes out of a mod Forge's changes of the actors the author's own content module changes: Longshot takes one
    /// <c>changeActor</c> an actor a mod. The whole change goes, its files too, as any part left would be half a change: a
    /// typed patch of the actor's file is put over the pack the author's <c>changeActor</c> makes and undoes it
    /// (<see cref="ActorFamily"/>), pictures and clips are nothing without the line that names them, and an asset patch
    /// has no file to change without its <c>alias</c>. So does the change of an actor whose patches would reach a file or
    /// a row of one of theirs. Call it with every change of the export, before <see cref="Settle"/>.
    /// </summary>
    /// <returns>The actors whose change is taken out.</returns>
    public static HashSet<string> GiveWay(DumpFolder dump, List<ActorChange> changes, List<(string Path, byte[] Data)> mod,
        OwnContent? theirs, List<string> warnings)
    {
        var left = new HashSet<string>(StringComparer.Ordinal);
        if (theirs?.ChangesActors != true) return left;
        foreach (var change in ActorChanges.Merged(changes).Values)
        {
            if (Meets(dump, change, theirs.Changes) is not { } actor) continue;
            left.Add(change.Actor);
            warnings.Add($"{change.Actor}: what Forge changes of it is left out, its files too: your own {theirs.Path} "
                + (actor == change.Actor ? "changes this actor, and Longshot takes one changeActor of an actor from a mod."
                    : $"changes {actor}, which shares files with it, and Forge's patches of them would undo part of yours."));
        }
        if (left.Count == 0) return left;
        static IEnumerable<string> Its(ActorChange change) =>
            (change.Skin ?? []).Select(item => item.File).Concat(change.Clips ?? []).Concat(change.Files ?? []);
        var gone = changes.Where(change => left.Contains(change.Actor)).SelectMany(Its).ToHashSet(StringComparer.Ordinal);
        changes.RemoveAll(change => left.Contains(change.Actor));
        gone.ExceptWith(changes.SelectMany(Its));
        mod.RemoveAll(file => gone.Contains(file.Path));
        return left;
    }

    /// <summary>The actor of theirs a change is of, or whose files or row its patches could change, or null.</summary>
    static string? Meets(DumpFolder dump, ActorChange change, Func<string, bool> theirs)
    {
        string actor = change.Actor;
        if (theirs(actor)) return actor;
        // (its sounds are in none of its files)
        if (Empty(change with { Sounds = null }) && change.Rows is null) return null;
        if (!dump.Exists($"Pack/Actor/{actor}.pack.zs")) return null;
        var index = Look(dump);
        var changed = new HashSet<string>((change.Components?.Keys ?? []).Concat(change.Copied?.Keys ?? []), StringComparer.Ordinal);
        if (change.Model is not null || change.Skin is { Count: > 0 }) changed.Add(Model);
        if (Moves(change)) changed.Add(Animation);
        var files = ActorBehaviour.Components(Pack(dump, actor), actor).Where(pair => pair.Key.EndsWith("Ref", StringComparison.Ordinal)
            && changed.Contains(pair.Key[..^3])).Select(pair => (Component: pair.Key[..^3], Member: ActorBehaviour.Member(pair.Value))).ToList();
        // (no other pack has the actor's files: no patches, its changeActor is all there is)
        if (!index.Holders.ContainsKey(actor) && !files.Any(file => index.Packs.GetValueOrDefault(file.Member) > 1)) return null;
        return (index.Holders.GetValueOrDefault(actor) ?? [])
            .Concat(files.SelectMany(file => index.Users.GetValueOrDefault($"{file.Component} {file.Member}") ?? []))
            .Concat(files.SelectMany(file => index.Children.GetValueOrDefault(file.Member)?.Keys ?? Enumerable.Empty<string>()).Select(Named))
            .Concat(files.Select(file => Named(file.Member))).FirstOrDefault(theirs);
    }

    /// <summary>The actor a component's file has the name of: <c>Component/ModelInfo/Obj_Tree.engine__...</c> is Obj_Tree's.</summary>
    static string Named(string member) => Path.GetFileName(member).Split('.')[0];

    /// <summary>It gives the actor animation files besides its own.</summary>
    static bool Moves(ActorChange change) => change.Clips is { Count: > 0 } || change.Made is { Count: > 0 };

    static bool Empty(ActorChange change) => change.Model is null && change.Skin is not { Count: > 0 } && !Moves(change)
        && change.Components is not { Count: > 0 } && change.Copied is not { Count: > 0 } && change.Sounds is null;

    static (List<ActorChange> Changes, List<(string Path, byte[] Data)> Files) Settled(DumpFolder dump, List<ActorChange> all, List<string> warnings,
        List<(string Path, byte[] Data)> mod)
    {
        var copied = all.Where(change => change.Copied is not null).ToDictionary(change => change.Actor, StringComparer.Ordinal);
        if (copied.Count == 0) return (all, []);
        var index = Look(dump);
        // (what is left to change an actor's own file in its pack besides: a patch of that file would undo it)
        var more = all.Where(change => change.Model is not null || change.Skin is { Count: > 0 } || Moves(change) || change.Components is { Count: > 0 })
            .Select(change => change.Actor).ToHashSet(StringComparer.Ordinal);
        var packs = new Dictionary<string, SarcArchive>(StringComparer.Ordinal);
        SarcArchive Of(string actor) => packs.TryGetValue(actor, out var had) ? had : packs[actor] = Pack(dump, actor);

        var routes = new SortedDictionary<(string Actor, string Component), Route>();
        var games = new Dictionary<(string Actor, string Component), string>();
        foreach (var (actor, change) in copied)
            foreach (string component in change.Copied!.Keys)
            {
                routes[(actor, component)] = index.Holders.ContainsKey(actor) ? Route.EveryPack : Route.Own;
                if (ActorBehaviour.Components(Of(actor), actor).TryGetValue(component + "Ref", out var reference)) games[(actor, component)] = reference;
                else routes[(actor, component)] = Route.Own;
            }
        bool Everywhere(string actor, string component) => routes.GetValueOrDefault((actor, component)) == Route.EveryPack;
        // (the actors that take a component from one changed in every pack, not from one between them)
        IEnumerable<string> Heirs(string actor, string component) => (index.Holders.GetValueOrDefault(actor) ?? [])
            .Where(other => !Everywhere(other, component) && From(Of(other), other, component + "Ref", at => Everywhere(at, component)) == actor);
        IEnumerable<string> Users(string actor, string component) =>
            (index.Users.GetValueOrDefault($"{component} {ActorBehaviour.Member(games[(actor, component)])}") ?? []).Where(other => other != actor);
        string? Source(string actor, string component) =>
            Users(actor, component).FirstOrDefault(other => copied.GetValueOrDefault(other)?.Copied!.ContainsKey(component) != true && !more.Contains(other));

        // (first what cannot be in every pack's ActorParam goes in the file itself, then what that leaves touched: an actor
        // no other pack holds keeps a copy of its own where the one it is made from ended in the file)
        for (bool moved = true; moved;)
        {
            moved = false;
            foreach (var ((actor, component), route) in routes.ToList())
            {
                if (route != Route.EveryPack || !(more.Contains(actor) || Source(actor, component) is null || Heirs(actor, component).Any(more.Contains))) continue;
                routes[(actor, component)] = component != Physics || Alone(dump, index, Of(actor), actor, games[(actor, component)], Users(actor, component).Any())
                    ? Route.File : Route.Left;
                moved = true;
            }
            if (moved) continue;
            var touched = routes.Where(pair => pair.Value == Route.EveryPack)
                .SelectMany(pair => Heirs(pair.Key.Actor, pair.Key.Component).Append(pair.Key.Actor)).ToHashSet(StringComparer.Ordinal);
            foreach (var ((actor, component), route) in routes.ToList())
                if (route == Route.Own && touched.Contains(actor) && games.ContainsKey((actor, component)))
                {
                    routes[(actor, component)] = Route.EveryPack;
                    moved = true;
                }
        }

        // (one file cannot be changed two ways: the second is left out, and the rest settled without it)
        string Said((string Actor, string Component) of) => JsonSerializer.Serialize(new SortedDictionary<string, object>(
            copied[of.Actor].Copied![of.Component].ToDictionary(), StringComparer.Ordinal));
        foreach (var same in routes.Where(pair => pair.Value == Route.File && pair.Key.Component != Physics).Select(pair => pair.Key)
            .GroupBy(key => ActorBehaviour.Member(games[key]), StringComparer.Ordinal))
        {
            var first = same.First();
            var (second, component) = same.FirstOrDefault(key => Said(key) != Said(first));
            if (second is null) continue;
            string what = component switch { Model => "look", Animation => "clips", _ => component };
            warnings.Add($"{second}'s own {what} {(component == Animation ? "are" : "is")} left out: the game gives it and {first.Actor} one file for that, "
                + $"and {first.Actor} has {what} of yours. Give {(component == Animation ? "them" : "it")} to one of them.");
            string prefix = component == Model ? $"romfs/Model/{ActorMeshes.Project(second)}." : $"romfs/Model/{ClipsOf(second)}";
            if (component is Model or Animation) mod.RemoveAll(file => file.Path.StartsWith(prefix, StringComparison.Ordinal));
            return Settled(dump, all.Select(change => change.Actor == second ? Without(change, component) : change)
                .Where(change => !Empty(change)).Select(change => change.Copied is { Count: 0 } ? change with { Copied = null } : change).ToList(), warnings, mod);
        }

        var patches = new SortedDictionary<string, SortedDictionary<string, object>>(StringComparer.Ordinal);
        var kept = new List<(string Member, string Key, object Value)>();
        void Set(string member, string path, object value)
        {
            if (!patches.TryGetValue(member, out var values)) patches[member] = values = new(StringComparer.Ordinal);
            values[path] = value;
        }
        var from = new Dictionary<string, SarcArchive>(StringComparer.Ordinal);
        var sources = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var settled = new Dictionary<string, ActorChange>(StringComparer.Ordinal);
        var rows = new SortedDictionary<string, List<object>>(StringComparer.Ordinal);
        void Row(string table, string actor, IEnumerable<KeyValuePair<string, object>> fields)
        {
            if (!rows.TryGetValue(table, out var ops)) rows[table] = ops = [];
            ops.AddRange(fields.Select(field => new { op = "set", key = actor, path = field.Key, value = field.Value }));
        }
        foreach (var ((actor, component), route) in routes)
        {
            var change = settled.GetValueOrDefault(actor) ?? copied[actor];
            var left = change.Copied!.Where(pair => pair.Key != component).ToDictionary(StringComparer.Ordinal);
            switch (route)
            {
                case Route.Own when component != Physics && games.TryGetValue((actor, component), out var its):
                    // (its copy is made of the file as another's change left it: what it does not change itself stays the game's)
                    var others = routes.Where(pair => pair.Value == Route.File && pair.Key.Component == component && games[pair.Key] == its)
                        .SelectMany(pair => copied[pair.Key.Actor].Copied![component].Keys.Select(Top)).ToHashSet(StringComparer.Ordinal);
                    others.ExceptWith(change.Copied![component].Keys.Where(path => !path.Contains('/')));
                    if (others.Count == 0) break;
                    var whole = ActorFacter.Load(Of(actor), dump, its) ?? [];
                    var full = change.Copied[component].Where(pair => !others.Contains(Top(pair.Key))).ToDictionary(StringComparer.Ordinal);
                    foreach (string top in others) if (whole.GetValueOrDefault(top) is { } value) full[top] = Plain(value);
                    foreach (var (path, value) in Whole(dump, Of(actor), its, change.Copied[component].Where(pair => others.Contains(Top(pair.Key))).ToDictionary(), all: true))
                        full[path] = value;
                    left[component] = full;
                    settled[actor] = change with { Copied = left };
                    break;
                case Route.EveryPack:
                    string reference = games[(actor, component)], key = component + "Ref";
                    if (!sources.TryGetValue(actor, out var named)) sources[actor] = named = new(StringComparer.Ordinal);
                    named[component] = Source(actor, component)!;
                    from[Member(actor)] = Of(actor);
                    Set(Member(actor), $"Components/{key}", Copy(reference, actor, component));
                    foreach (string heir in Heirs(actor, component))
                    {
                        if (!ActorBehaviour.Components(Of(heir), heir).TryGetValue(key, out var game)) continue;
                        from[Member(heir)] = Of(heir);
                        Set(Member(heir), $"Components/{key}", game);
                    }
                    break;
                case Route.File when component != Physics:
                    string member = ActorBehaviour.Member(games[(actor, component)]);
                    settled[actor] = change with { Copied = left };
                    from[member] = Of(actor);
                    foreach (var (path, set) in change.Copied![component]) Set(member, path, set);
                    // (a file made from it with no such value of its own keeps the game's)
                    var had = ActorFacter.Load(Of(actor), dump, games[(actor, component)]) ?? [];
                    foreach (string top in change.Copied![component].Keys.Select(Top).Distinct())
                        if (had.GetValueOrDefault(top) is { } value)
                            foreach (var (child, keys) in index.Children.GetValueOrDefault(member) ?? [])
                                if (!keys.Contains(top)) kept.Add((child, top, Plain(value)));
                    var with = Users(actor, component).Where(other => copied.GetValueOrDefault(other)?.Copied!.ContainsKey(component) != true
                        && !(component == Model && all.Any(item => item.Actor == other && item.Model is not null))).ToList();
                    // (the row says the same)
                    foreach (string other in with)
                        if (change.Rows?.GetValueOrDefault("ActorInfo") is { } info && ActorLooks.Row(dump, "ActorInfo", other) is { } row
                            && info.Where(pair => RowOf(component, pair.Key) && row.ContainsKey(pair.Key)).ToDictionary() is { Count: > 0 } fields)
                            Row("ActorInfo", other, fields);
                    if (with.Count > 0)
                        warnings.Add($"{string.Join(", ", with)} get{(with.Count == 1 ? "s" : "")} {actor}'s "
                            + $"{component switch { Model => "look", Animation => "clips", _ => component }} too: the game gives them one file for it, and "
                            + (more.Contains(actor) ? $"{actor}'s other changes would be lost if it had one of its own." : "it cannot be parted here."));
                    break;
                case Route.File:
                    settled[actor] = change with { Copied = left, Components = new Dictionary<string, IReadOnlyDictionary<string, object>> { [component] = change.Copied![component] } };
                    break;
                case Route.Left:
                    settled[actor] = change with { Copied = left };
                    warnings.Add($"{actor}'s collision stays the game's: its files are in other actors' packs too, where Forge cannot change them the same way.");
                    break;
            }
        }
        foreach (var (member, key, value) in kept)
            if (patches.GetValueOrDefault(member)?.ContainsKey(key) != true) Set(member, key, value);
        var made = new List<ActorChange>();
        foreach (var change in all)
        {
            var last = change.Copied is null ? change : (settled.GetValueOrDefault(change.Actor) ?? change) with { Sources = sources.GetValueOrDefault(change.Actor) };
            // (rows alone are a table patch: with nothing else Longshot has no pack to make, and says so as a failure; a game run, 2026-12-22)
            if (Empty(last))
            {
                foreach (var (table, fields) in last.Rows ?? new Dictionary<string, IReadOnlyDictionary<string, object>>()) Row(table, last.Actor, fields);
                if (last.Aliases is not { Count: > 0 }) continue;
                last = new ActorChange(last.Actor, Aliases: last.Aliases);
            }
            made.Add(last);
        }
        var files = patches.Select(patch => Patch(patch.Key, patch.Value, from.GetValueOrDefault(patch.Key))).ToList();
        foreach (var (table, ops) in rows)
            if (dump.Files("RSDB", table + ".*").Order(StringComparer.Ordinal).FirstOrDefault() is { } file && DataEdits.Find(dump, file) is { } found)
                files.Add(($"{PatchFolder}/rows-{table}.json", JsonSerializer.SerializeToUtf8Bytes(new { target = found.Target, rows = ops }, Json)));
        return (made, files);
    }

    /// <summary>A typed patch of a pack member: <c>set</c> where the game's file has the key, <c>add</c> where it has not.</summary>
    static (string Path, byte[] Data) Patch(string member, SortedDictionary<string, object> values, SarcArchive? pack)
    {
        var file = pack is null ? null : File(pack, member);
        var ops = new List<object>();
        if (values.Keys.All(path => path.StartsWith("Components/", StringComparison.Ordinal)) && file?.GetValueOrDefault("Components") is not Dictionary<string, object?>)
            ops.Add(new { op = "add", path = "Components", value = values.ToDictionary(pair => pair.Key["Components/".Length..], pair => pair.Value) });
        else
            foreach (var (path, value) in values)
            {
                bool component = path.StartsWith("Components/", StringComparison.Ordinal);
                var at = component ? file!["Components"] as Dictionary<string, object?> : file;
                ops.Add(new { op = at?.ContainsKey(component ? path["Components/".Length..] : Top(path)) == true ? "set" : "add", path, value });
            }
        string name = member[(member.LastIndexOf('/') + 1)..], folder = member.StartsWith("Actor/", StringComparison.Ordinal) ? ""
            : member.StartsWith(Folders[0], StringComparison.Ordinal) ? ".model" : member.StartsWith(Folders[1], StringComparison.Ordinal) ? ".clips" : ".attention";
        return ($"{PatchFolder}/{name[..name.IndexOf('.')]}{folder}.json", JsonSerializer.SerializeToUtf8Bytes(new { target = member, ops }, Json));
    }

    /// <summary>Whether a component can be changed where it is: it has the actor's name, no other actor uses it, and no other pack has a file of that name of it.</summary>
    static bool Alone(DumpFolder dump, Index index, SarcArchive pack, string actor, string reference, bool used)
    {
        string member = ActorBehaviour.Member(reference);
        static string Stem(string name) => Path.GetFileName(name).Split('.')[0];
        if (used || Stem(member) != actor) return false;
        // (the files the change goes through are the actor's own where they have its name)
        var own = pack.Names.Where(name => !name.StartsWith("Actor/", StringComparison.Ordinal) && Stem(name).StartsWith(actor, StringComparison.Ordinal)
            && (name.StartsWith("Component/Physics/", StringComparison.Ordinal) || name.StartsWith("Phive/", StringComparison.Ordinal))).ToList();
        return !(index.Holders.GetValueOrDefault(actor) ?? []).Any(other =>
        {
            var names = Pack(dump, other).Names;
            return own.Any(names.Contains);
        });
    }

    /// <summary>The actor a component comes to another from: the first of its parents that is changed, null when one before it has its own.</summary>
    static string? From(SarcArchive pack, string actor, string key, Func<string, bool> changed)
    {
        string? at = actor;
        for (int depth = 0; depth < 16 && at is not null; depth++)
        {
            if (changed(at)) return at;
            if (File(pack, Member(at)) is not { } parameters) return null;
            if ((parameters.GetValueOrDefault("Components") as Dictionary<string, object?>)?.ContainsKey(key) == true) return null;
            at = parameters.GetValueOrDefault("$parent") is string parent ? Path.GetFileName(ActorBehaviour.Member(parent)).Split('.')[0] : null;
        }
        return null;
    }

    static SarcArchive Pack(DumpFolder dump, string actor) => new(dump.Read($"Pack/Actor/{actor}.pack.zs"));

    static Dictionary<string, object?>? File(SarcArchive pack, string member) =>
        pack.TryRead(member, out var bytes) ? Byml.Load(bytes) as Dictionary<string, object?> : null;
}
