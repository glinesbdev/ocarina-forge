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
/// </summary>
public static class ActorFamily
{
    public const string PatchFolder = "patches/forge-actors";

    const string Model = "ModelInfo", ModelName = "ModelProjectName";

    static readonly string[] Followed = [Model, "Physics"];

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static readonly Dictionary<string, Index> Read = new(StringComparer.Ordinal);

    /// <summary>What every actor pack of a dump says of the others' files.</summary>
    sealed class Index
    {
        /// <summary>Each actor whose own file other actors' packs hold, and those actors.</summary>
        public readonly Dictionary<string, List<string>> Holders = new(StringComparer.Ordinal);

        /// <summary>The actors that end at a component's file and have it in their pack, by <c>&lt;component&gt; &lt;member&gt;</c>.</summary>
        public readonly Dictionary<string, List<string>> Users = new(StringComparer.Ordinal);

        /// <summary>The ModelInfo files with no model name of their own, by the file they are made from.</summary>
        public readonly Dictionary<string, SortedSet<string>> Nameless = new(StringComparer.Ordinal);
    }

    enum Route
    {
        /// <summary>In a copy in the actor's own pack: no other pack has the actor's file.</summary>
        Own,
        /// <summary>In a copy, named by every pack's ActorParam of the actor.</summary>
        EveryPack,
        /// <summary>In the component's file itself: the ModelInfo by a patch in every pack, the collision in the one pack that has it.</summary>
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
                    var nameless = new List<(string Parent, string Child)>();
                    foreach (string name in pack.Names.Where(name => name.StartsWith("Component/ModelInfo/", StringComparison.Ordinal)))
                        if (File(pack, name) is { } info && !info.ContainsKey(ModelName) && info.GetValueOrDefault("$parent") is string parent)
                            nameless.Add((ActorBehaviour.Member(parent), name));
                    lock (index)
                    {
                        foreach (string other in held) Add(index.Holders, other, actor);
                        foreach (string used in users) Add(index.Users, used, actor);
                        foreach (var (parent, child) in nameless)
                        {
                            if (!index.Nameless.TryGetValue(parent, out var children)) index.Nameless[parent] = children = new(StringComparer.Ordinal);
                            children.Add(child);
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
    /// An export's actor changes, those with components changed in copies (<see cref="ActorChange.Copied"/>) made to hold in
    /// every pack, and the typed patches that takes. Call it with every change of the export: what else an actor is given
    /// decides how.
    /// </summary>
    public static (List<ActorChange> Changes, List<(string Path, byte[] Data)> Files) Settle(DumpFolder dump, IEnumerable<ActorChange> changes, List<string> warnings)
    {
        var all = changes.ToList();
        var copied = all.Where(change => change.Copied is not null).ToDictionary(change => change.Actor, StringComparer.Ordinal);
        if (copied.Count == 0) return (all, []);
        var index = Look(dump);
        // (what changes an actor's own file in its pack besides: a patch of that file would undo it)
        var more = all.Where(change => change.Model is not null || change.Skin is { Count: > 0 } || change.Clips is { Count: > 0 } || change.Components is { Count: > 0 })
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

        for (bool moved = true; moved;)
        {
            moved = false;
            var touched = routes.Where(pair => pair.Value == Route.EveryPack)
                .SelectMany(pair => Heirs(pair.Key.Actor, pair.Key.Component).Append(pair.Key.Actor)).ToHashSet(StringComparer.Ordinal);
            foreach (var ((actor, component), route) in routes.ToList())
            {
                var next = route;
                if (route == Route.Own && touched.Contains(actor) && games.ContainsKey((actor, component))) next = Route.EveryPack;
                else if (route == Route.EveryPack && (more.Contains(actor) || Source(actor, component) is null || Heirs(actor, component).Any(more.Contains)))
                    next = component == Model || Alone(dump, index, Of(actor), actor, games[(actor, component)], Users(actor, component).Any()) ? Route.File : Route.Left;
                if (next == route) continue;
                routes[(actor, component)] = next;
                moved = true;
            }
        }

        // (one model file cannot be two meshes: the second is left out, and the rest settled without it)
        foreach (var same in routes.Where(pair => pair.Value == Route.File && pair.Key.Component == Model)
            .GroupBy(pair => ActorBehaviour.Member(games[pair.Key]), StringComparer.Ordinal).Where(group => group.Count() > 1))
        {
            string first = same.First().Key.Actor, second = same.Skip(1).First().Key.Actor;
            warnings.Add($"{second}'s own mesh is left out: the game gives it and {first} one model file, and {first} has a mesh of yours. Give it to one of them.");
            return Settle(dump, all.Select(change => change.Actor == second && change.Copied is not null
                ? change with { Copied = null, Rows = null, Aliases = null } : change).Where(change => change != new ActorChange(change.Actor)), warnings);
        }

        var patches = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        void Set(string member, string path, string value)
        {
            if (!patches.TryGetValue(member, out var values)) patches[member] = values = new(StringComparer.Ordinal);
            values[path] = value;
        }
        var from = new Dictionary<string, SarcArchive>(StringComparer.Ordinal);
        var sources = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var settled = new Dictionary<string, ActorChange>(StringComparer.Ordinal);
        var rows = new List<object>();
        foreach (var ((actor, component), route) in routes)
        {
            var change = settled.GetValueOrDefault(actor) ?? copied[actor];
            var left = change.Copied!.Where(pair => pair.Key != component).ToDictionary(StringComparer.Ordinal);
            switch (route)
            {
                case Route.EveryPack:
                    string reference = games[(actor, component)], key = component + "Ref";
                    if (!sources.TryGetValue(actor, out var named)) sources[actor] = named = new(StringComparer.Ordinal);
                    named[component] = Source(actor, component)!;
                    from[Member(actor)] = Of(actor);
                    Set(Member(actor), $"Components/{key}", Copy(reference, actor, component));
                    foreach (string heir in Heirs(actor, component))
                    {
                        if (!ActorBehaviour.Components(Of(heir), heir).TryGetValue(key, out var its)) continue;
                        from[Member(heir)] = Of(heir);
                        Set(Member(heir), $"Components/{key}", its);
                    }
                    break;
                case Route.File when component == Model:
                    string member = ActorBehaviour.Member(games[(actor, component)]);
                    settled[actor] = change with { Copied = left };
                    foreach (var (path, value) in change.Copied![Model])
                        if (value is string text)
                        {
                            from[member] = Of(actor);
                            Set(member, path, text);
                        }
                    // (a file made from it with no model name of its own keeps the game's)
                    if (Named(Of(actor), member) is { } project)
                        foreach (string child in index.Nameless.GetValueOrDefault(member) ?? []) Set(child, ModelName, project);
                    var with = Users(actor, Model).Where(other => copied.GetValueOrDefault(other)?.Copied!.ContainsKey(Model) != true
                        && !all.Any(item => item.Actor == other && item.Model is not null)).ToList();
                    // (the row names the model too)
                    foreach (string other in with)
                        if (change.Rows?.GetValueOrDefault("ActorInfo") is { } info && ActorLooks.Row(dump, "ActorInfo", other) is { } row
                            && info.Where(pair => row.ContainsKey(pair.Key)).ToDictionary() is { Count: > 0 } fields)
                            rows.AddRange(fields.Select(field => new { op = "set", key = other, path = field.Key, value = field.Value }));
                    if (with.Count > 0)
                        warnings.Add($"{string.Join(", ", with)} wear{(with.Count == 1 ? "s" : "")} {actor}'s mesh too: the game gives them one model file, and "
                            + (more.Contains(actor) ? $"{actor}'s other changes (its clips, say) would be lost if it had one of its own." : "it cannot be parted here."));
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
        var made = all.Select(change => change.Copied is null ? change : (settled.GetValueOrDefault(change.Actor) ?? change) with { Sources = sources.GetValueOrDefault(change.Actor) })
            .Where(change => change != new ActorChange(change.Actor)).ToList();
        var files = patches.Select(patch => Patch(patch.Key, patch.Value, from.GetValueOrDefault(patch.Key))).ToList();
        // (not by changeActor: with rows alone Longshot has no pack to make, and says so as a failure; a game run, 2026-12-22)
        if (rows.Count > 0 && dump.Files("RSDB", "ActorInfo.*").Order(StringComparer.Ordinal).FirstOrDefault() is { } table && DataEdits.Find(dump, table) is { } found)
            files.Add(($"{PatchFolder}/rows-ActorInfo.json", JsonSerializer.SerializeToUtf8Bytes(new { target = found.Target, rows }, Json)));
        return (made, files);
    }

    /// <summary>A typed patch of a pack member: <c>set</c> where the game's file has the key, <c>add</c> where it has not.</summary>
    static (string Path, byte[] Data) Patch(string member, SortedDictionary<string, string> values, SarcArchive? pack)
    {
        var file = pack is null ? null : File(pack, member);
        var ops = new List<object>();
        if (values.Keys.All(path => path.StartsWith("Components/", StringComparison.Ordinal)) && file?.GetValueOrDefault("Components") is not Dictionary<string, object?>)
            ops.Add(new { op = "add", path = "Components", value = values.ToDictionary(pair => pair.Key["Components/".Length..], pair => pair.Value) });
        else
            foreach (var (path, value) in values)
            {
                var at = path.StartsWith("Components/", StringComparison.Ordinal) ? file!["Components"] as Dictionary<string, object?> : file;
                ops.Add(new { op = at?.ContainsKey(path[(path.LastIndexOf('/') + 1)..]) == true ? "set" : "add", path, value });
            }
        string name = member[(member.LastIndexOf('/') + 1)..], folder = member.StartsWith("Actor/", StringComparison.Ordinal) ? "" : ".model";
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

    /// <summary>The model a ModelInfo file names, its own or the one of the file it is made from.</summary>
    static string? Named(SarcArchive pack, string member)
    {
        for (int depth = 0; depth < 16 && File(pack, member) is { } info; depth++)
        {
            if (info.GetValueOrDefault(ModelName) is string name) return name;
            if (info.GetValueOrDefault("$parent") is not string parent) break;
            member = ActorBehaviour.Member(parent);
        }
        return null;
    }

    static SarcArchive Pack(DumpFolder dump, string actor) => new(dump.Read($"Pack/Actor/{actor}.pack.zs"));

    static Dictionary<string, object?>? File(SarcArchive pack, string member) =>
        pack.TryRead(member, out var bytes) ? Byml.Load(bytes) as Dictionary<string, object?> : null;
}
