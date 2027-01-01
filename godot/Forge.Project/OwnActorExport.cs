using System.Globalization;
using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// The author's own actors (<see cref="OwnActors"/>) in a mod: each is one of Longshot's <c>actor()</c>, a copy of the
/// game's it is made from, with what is different. Every one that can be made is in the mod, placed or not: a script or a
/// block makes one appear by its name, and one that nothing names costs the game only its files.
/// </summary>
public static class OwnActorExport
{
    /// <summary>The kinds of a thing dropped, as the game's drop tables number them: rupees, and everything else it names an actor for.</summary>
    const uint RupeeDrop = 995674644, ActorDrop = 126134492;

    /// <summary>The project's own actors that can be made, by their ids. Why another cannot is said, and it is then nowhere in the mod.</summary>
    public static SortedDictionary<string, OwnActor> Usable(DumpFolder dump, string projectDir, ICollection<string>? warnings)
    {
        var usable = new SortedDictionary<string, OwnActor>(StringComparer.Ordinal);
        foreach (var (folder, id) in OwnActorPlaces.Misnamed(projectDir, OwnActors.Files))
            warnings?.Add($"Your actor in {OwnActors.Folder}/{folder} is left out: a folder's name is its actor's id, of letters and digits with a letter first, {OwnIds.Longest} at most. Rename it, to {id} for example.");
        foreach (string id in OwnActors.Ids(projectDir))
            try
            {
                var own = OwnActors.Read(projectDir, id);
                if (OwnActorFacter.Read(dump, own.From).Problem is { } problem) warnings?.Add($"Your actor {id} is left out, wherever you placed it: {problem}.");
                else usable[id] = own;
            }
            catch (InvalidDataException e) { warnings?.Add($"Your actor {id} is left out, wherever you placed it: {e.Message.TrimEnd('.')}."); }
        return usable;
    }

    /// <summary>
    /// Gives the new placements of own actors their names in the game. Until then each is a placement of what it is made
    /// from, so all an export does for that kind of actor is done for them too.
    /// </summary>
    /// <param name="own">The actors, by the placements' hashes.</param>
    /// <param name="modId">The mod's id in its manifest (<see cref="ModManifest.IdOr"/>).</param>
    public static void Rename(IReadOnlyDictionary<string, List<PlacementAddition>> additions, IReadOnlyDictionary<ulong, OwnActor> own, string modId)
    {
        if (own.Count == 0) return;
        foreach (var placed in additions.Values)
            for (int i = 0; i < placed.Count; i++)
                if (own.TryGetValue(placed[i].Hash, out var actor)) placed[i] = placed[i] with { Gyaml = OwnActors.GameName(modId, actor) };
    }

    /// <summary>The content module's declarations, for <see cref="ModOverlay.AddContent"/>.</summary>
    /// <param name="modId">The mod's id in its manifest (<see cref="ModManifest.IdOr"/>).</param>
    /// <param name="talks">The mod's conversations, with the row that starts each (<see cref="ModBuild.Talks"/>).</param>
    /// <param name="files">Gets the actors' pictures.</param>
    /// <param name="shops">What those of them sell that keep a shop.</param>
    /// <param name="days">Those with a day, each with the file of the clips of walking it is lent, or null.</param>
    public static string Module(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnActor> actors,
        IReadOnlyDictionary<string, string> talks, List<(string Path, byte[] Data)> files, List<string> warnings, ShopPlan? shops = null,
        IReadOnlyDictionary<string, string?>? days = null)
    {
        var taken = actors.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fromGame = new List<string>();
        var lines = new List<string>();
        foreach (var own in actors.Values)
        {
            try { Declare(own); }
            // (the pictures of one, or its file changed since it was read)
            catch (Exception e) when (e is IOException or InvalidDataException or ImportException)
            {
                warnings.Add($"Your actor {own.Id} is as {own.From}: {e.Message.TrimEnd('.')}.");
                lines.Add($"ownActor({{ id: {Quote(own.Id)}, from: {Quote(own.From)} }});");
            }
        }
        if (fromGame.Count > 0)
            warnings.Add($"{string.Join(", ", fromGame)} began as the game's pictures painted over: do not share this mod.");
        if (lines.Count == 0) return "";
        string Used(string function, string name) => lines.Any(line => line.Contains(name + "(", StringComparison.Ordinal)) ? $", {function} as {name}" : "";
        return "\n// The author's own actors, each a copy of one of the game's. The maps' patches place them by the names Longshot\n"
            + "// gives them.\n"
            // (under other names: other parts of this module import the same functions)
            + $"import {{ actor as ownActor{Used("text", "ownActorText")}{Used("modelOf", "ownActorModel")} }} from \"longshot/content\";\n\n"
            + string.Join("\n", lines) + "\n";

        void Declare(OwnActor own)
        {
            string shown = $"{OwnActors.Folder}/{own.Id}/{OwnActors.File}", game = OwnActors.GameName(modId, own), from = own.From;
            var edits = OwnActorEdits.Read(projectDir, own.Id, warnings);
            var facts = OwnActorFacter.Read(dump, own.From);
            void LeftOut(string what, string why) => warnings.Add($"{shown}: {what} is left out: {why}.");
            var fields = new List<string>();
            var components = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var rows = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var add = new List<string>();
            var after = new List<string>();
            void Set(SortedDictionary<string, Dictionary<string, object>> groups, string group, string path, object value) =>
                (groups.TryGetValue(group, out var paths) ? paths : groups[group] = new(StringComparer.Ordinal))[path] = value;

            // Its name.
            string? kept = ActorLooks.Row(dump, "ActorInfo", own.From)?.GetValueOrDefault("ActorName") as string;
            if (own.Name.Length > 0 && facts.Named is null) LeftOut("its name", $"the player never reads the name of a copy of {own.From}");
            else if (own.Name.Length > 0 && facts.Named == OwnActorNaming.Character) fields.Add($"name: {OwnItemExport.Said(own.Name)}");
            else if (own.Name.Length > 0)
            {
                after.Add($"ownActorText({{ file: {Quote(OwnActorFacter.EnemyFile)}, label: {Quote(game + "_Name")}, text: {OwnItemExport.Said(own.Name)} }});");
                // (the row of a variant names the enemy it is a variant of, and its copy's would too)
                if (kept is not null && kept != own.From) Set(rows, "ActorInfo", "ActorName", game);
            }
            // Longshot names the copy in the copied row, and the game has no text of that name.
            else if (kept == own.From) Set(rows, "ActorInfo", "ActorName", kept);

            // Its health is in two places, and which one the game reads has not been told apart.
            if (edits.Health is { } health)
                if (facts.Health is null) LeftOut("its health", $"{own.From} has none of its own to change");
                else
                {
                    Set(components, "Life", "LifeParameters/MaxLife", health);
                    Set(rows, "GameActorInfo", "MaxLife", health);
                }

            // The file of its attack is found through a table, and Longshot names a copied file for the copy only where the
            // table is the copy's own. So one copy gets the table, and the actor is a copy of that one.
            if (edits.Attack is { } attack)
                if (facts.Attack is null || AttackFile(dump, own.From) is not { } table) LeftOut("its attack power", $"{own.From} has none of its own to change");
                else
                {
                    string first = OwnIds.New(own.Id[..Math.Min(own.Id.Length, OwnIds.Longest - 4)] + "Base", "Actor", taken.Contains);
                    taken.Add(first);
                    from = OwnActors.GameName(modId, own with { Id = first });
                    lines.Add($"ownActor({{ id: {Quote(first)}, from: {Quote(own.From)}, components: {{ GameParameterTable: {{ "
                        + $"{Quote(facts.AttackAt)}: {Quote(table)}, {Quote(facts.AttackAt + "/BaseAttackPower")}: {attack} }} }} }});");
                    Set(components, "GameParameterTable", facts.AttackAt, $"?GameBalance/AttackParam/{from}.game__gamebalance__AttackParam.bgyml");
                }

            // (an item of the author's takes it out, and says who can lift it)
            if (OwnItemUse.GradeOf(projectDir, own.Id) is { } grade && LiftableThings.Of(dump, own.From) is not null) Set(components, "Liftable", "LiftGrade", LiftableThings.Hash(grade));

            if (edits.Drops.Length > 0)
                if (facts.DropItems is not { } items) LeftOut("what it drops", $"{own.From} has no list of drops of its own to change");
                else if (edits.Drops != OwnActorEdits.Nothing && Dropped(dump, projectDir, edits.Drops) is { } no) LeftOut("what it drops", no);
                else
                {
                    for (int item = 0; item < items; item++)
                        Set(components, "Drop", $"{facts.DropsAt}/{item}/DropProbability", item == 0 && edits.Drops != OwnActorEdits.Nothing ? 100 : 0);
                    if (edits.Drops != OwnActorEdits.Nothing)
                    {
                        string item = facts.DropsAt + "/0/";
                        Set(components, "Drop", item + "DropActorName", $"Work/Actor/{(OwnItems.IdOf(edits.Drops) is { } mine ? OwnItemDrops.PickupName(projectDir, modId, mine) : edits.Drops)}.engine__actor__ActorParam.gyml");
                        Set(components, "Drop", item + "DropCreateCount", edits.DropCount);
                        Set(components, "Drop", item + "Type", edits.Drops.StartsWith("Obj_Rupee_", StringComparison.Ordinal) ? RupeeDrop : ActorDrop);
                    }
                }

            if (own.Talk.Length > 0)
                if (facts.Schedules is null) LeftOut("its conversation", $"the player cannot talk to {own.From}, or its schedule is one it shares with others");
                else if (!talks.TryGetValue(own.Talk, out var row))
                    warnings.Add($"{shown}: your mod has no conversation {own.Talk}, so {own.Id} says what {own.From} says.");
                // (its day is a change of the same component, which Longshot takes from one of the two)
                else if (days?.ContainsKey(own.Id) == true) fields.Add($"talk: {Quote(row)}");
                else
                    foreach (string schedule in facts.Schedules)
                        Set(components, "AISchedule", schedule + "/EventEntry", Talk(row));

            // Longshot's actor() has no sounds of another as changeActor() has, so its link to its sounds names the other's.
            if (ActorSounds.OfOwn(projectDir, own.Id) is { } like)
                if (ActorSounds.Why(dump, own.From, like) is { } why) LeftOut("what it sounds like", why);
                else if (ActorSounds.SetOf(dump, like) is { } set && set != ActorSounds.SetOf(dump, own.From)) Set(components, "SLink", "UserName", set);

            // A flag its own map's logic sets decides whether some characters can be talked to at all.
            if (AttentionFlags.Gated(dump, own.From) is { Paths.Count: > 0 } gated)
                foreach (var (path, value) in gated.Paths) Set(components, "AttentionSender", path, value);

            foreach (var (path, value) in shops?.GoodsOf(own.Id) ?? new Dictionary<string, object>()) Set(components, "Shop", path, value);

            if (edits.Range is { } range) fields.Add($"range: {range}");
            if (days?.GetValueOrDefault(own.Id) is { } lent) fields.Add($"animations: [{{ made: {Quote(lent)} }}]");

            if (edits.Right is not null || edits.Left is not null)
                if (!facts.Person) LeftOut("what it holds", "only characters hold something");
                else
                {
                    var hands = OwnActorFacter.Hands(dump, edits.Look.Model ?? own.From);
                    var held = new List<string>();
                    // (what is said of one hand leaves the other as it is in the game, where Longshot would empty it)
                    foreach (var (side, actor, has) in new[] { ("right", edits.Right ?? facts.Right, hands.Right), ("left", edits.Left ?? facts.Left, hands.Left) })
                        if (actor is "" or OwnActorEdits.Nothing) continue;
                        else if (!has) LeftOut($"what it holds in its {side} hand", $"{edits.Look.Model ?? own.From}'s model has no such hand (the bone Weapon_{(side == "right" ? "R" : "L")})");
                        else if (!actor.StartsWith("Npc_Equipment_", StringComparison.Ordinal) || OwnActorFacter.Read(dump, actor).Problem is not null)
                            LeftOut($"what it holds in its {side} hand", $"{actor} is not one of the game's things for a hand (Npc_Equipment_...)");
                        else held.Add($"{side}: {Quote(actor)}");
                    if (held.Count > 0) fields.Add($"holds: {{ {string.Join(", ", held)} }}");
                    else if (EmptyHands(facts, edits) is { } why) LeftOut("empty hands", why);
                }

            if (edits.Look.Model is { } model)
            {
                var fit = ActorLooks.Fit(dump, own.From, model);
                if (!fit.Fits) LeftOut("its look", fit.Lacks(own.From).TrimEnd('.'));
                else if (ActorLooks.SameModel(dump, own.From, model) && ActorLooks.ModelInfo(dump, model) is not null)
                {
                    // One body in other colours: the other's component says them, as seen in the game with a Wolfos.
                    add.Add($"{{ ref: \"ModelInfoRef\", from: {Quote(model)} }}");
                    Colours(ActorLooks.Variation(dump, own.From, model, copy: true), withComponents: false);
                }
                else
                {
                    fields.Add($"model: ownActorModel({Quote(model)})");
                    Colours(ActorLooks.Variation(dump, own.From, model, copy: true), withComponents: true);
                }
            }
            else if (edits.Look.Skin.Count > 0)
            {
                string folder = $"{OwnActors.Folder}/{own.Id}";
                var skin = ActorLooks.Pictures(dump, own.From, edits.Look, OwnActorEdits.Pictures(projectDir, own.Id), shown, folder, own.Id,
                    files, fromGame, warnings);
                if (skin.Count > 0) fields.Add($"skin: {{ {string.Join(", ", skin.Select(item => $"{Quote(item.Texture)}: {Quote(item.File)}"))} }}");
            }

            if (facts.Floor is { } floor) add.Add($"{{ ref: \"PhysicsRef\", file: {Quote(floor)} }}");
            else if (facts.Falls is { } falls) warnings.Add($"{shown}: {falls}");

            if (components.Count > 0) fields.Add($"components: {Groups(components)}");
            if (add.Count > 0) fields.Add($"add: [{string.Join(", ", add)}]");
            if (rows.Count > 0) fields.Add($"rows: {Groups(rows)}");
            lines.Add($"ownActor({{ id: {Quote(own.Id)}, from: {Quote(from)}{string.Concat(fields.Select(field => ", " + field))} }});");
            lines.AddRange(after);

            void Colours((Dictionary<string, IReadOnlyDictionary<string, object>> Components, Dictionary<string, IReadOnlyDictionary<string, object>> Rows,
                List<string> Notes) variation, bool withComponents)
            {
                foreach (var (group, paths) in withComponents ? variation.Components : [])
                    foreach (var (path, value) in paths) Set(components, group, path, value);
                foreach (var (group, paths) in variation.Rows)
                    foreach (var (path, value) in paths) Set(rows, group, path, value);
                if (withComponents) foreach (string note in variation.Notes) warnings.Add($"{shown}: {note}.");
            }
        }
    }

    /// <summary>Why both hands of an actor cannot be empty, or null when they need not be, or are in the game.</summary>
    public static string? EmptyHands(OwnActorFacts facts, OwnActorEdits edits) => facts.Right.Length + facts.Left.Length > 0
        && (edits.Right ?? facts.Right) is "" or OwnActorEdits.Nothing && (edits.Left ?? facts.Left) is "" or OwnActorEdits.Nothing
            ? $"Longshot changes what a character holds and cannot take all of it away, so it holds what {facts.From} holds" : null;

    /// <summary>Why an actor cannot be what another drops, or null.</summary>
    public static string? Dropped(DumpFolder dump, string projectDir, string actor) => OwnItems.IdOf(actor) is { } own ? OwnItemExport.Problem(dump, projectDir, own)
        : GroundPickups.ChestOnly(actor)
        ? $"only chests give {actor} (a placed one can drop it: choose it there, under Contents)"
        : OwnActorFacter.Read(dump, actor).Problem;

    /// <summary>The file of an actor's attack power, as its table names it.</summary>
    static string? AttackFile(DumpFolder dump, string actor)
    {
        string? member = ActorFacter.Read(dump, actor).AttackFile;
        // (a file is named by its source where a table names it: gyml, below Work/)
        return member is null ? null : "Work/" + (member.EndsWith(".bgyml", StringComparison.Ordinal) ? member[..^".bgyml".Length] + ".gyml" : member);
    }

    /// <summary>The one thing a schedule starts: the author's conversation when the player talks to it.</summary>
    static object Talk(string row) => new[]
    {
        new Dictionary<string, string>
        {
            ["$parent"] = "Work/AISchedule/OnPlayerTalk/OnPlayerTalkBase.game__aischedule__OnPlayerTalk.gyml",
            ["$type"] = "game__aischedule__OnPlayerTalk",
            ["EventName"] = $"Work/Event/EventSetting/{row}.engine__event__EventSettingParam.gyml",
        },
    };

    static string Groups(SortedDictionary<string, Dictionary<string, object>> groups) => "{ " + string.Join(", ", groups.Select(group =>
        $"{group.Key}: {{ {string.Join(", ", group.Value.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{Quote(pair.Key)}: {Value(pair.Value)}"))} }}")) + " }";

    static string Value(object value) => value is double number ? number.ToString("R", CultureInfo.InvariantCulture) : JsonSerializer.Serialize(value);

    static string Quote(string text) => JsonSerializer.Serialize(text);
}

/// <summary>The part of an export the own actors are.</summary>
sealed class OwnActorPart : IModPart
{
    public string NeedsContentAs => $"Your own actors ({OwnActors.Folder})";
    public bool Any(string projectDir) => OwnActors.Ids(projectDir).Count > 0;
    public bool Any(ModBuild mod) => mod.OwnShops.Count > 0 || Any(mod.ProjectDir);

    public void Add(ModBuild mod)
    {
        // (why one of them is not in the mod is said when the maps are gone through, which leaves its placements out)
        var actors = OwnActorExport.Usable(mod.Dump, mod.ProjectDir, null);
        // The shopkeepers the author added to maps are actors of the mod's own too, which Forge makes.
        foreach (var shop in mod.OwnShops) actors.TryAdd(shop.Actor.Id, shop.Actor);
        string id = mod.Manifest.IdOr(mod.Id);
        var (names, lent) = (Names(mod), DayActors.Lent(mod.Dump, mod.Days));
        var days = mod.Days.Where(day => names.ContainsKey(day.Actor)).DistinctBy(day => day.Actor)
            .ToDictionary(day => names[day.Actor], day => lent.TryGetValue(day.Actor, out var body) ? DayContent.Lent(id, body) : null, StringComparer.Ordinal);
        string module = OwnActorExport.Module(mod.Dump, mod.ProjectDir, id, actors, mod.Talks, mod.Files, mod.Warnings, mod.Shops, days);
        mod.Manifest = ModOverlay.AddContent(mod.Files, mod.Manifest, module);
        if (actors.Values.Any(own => own.Talk.Length > 0 && days.ContainsKey(own.Id)))
            mod.Manifest = mod.Manifest with { Requires = [.. (mod.Manifest.Requires ?? []).Append(DayActors.Talk).Distinct()] };
    }

    /// <summary>The ids of the mod's own actors by their names in the game.</summary>
    internal static Dictionary<string, string> Names(ModBuild mod)
    {
        string id = mod.Manifest.IdOr(mod.Id);
        return OwnActors.All(mod.ProjectDir).Concat(mod.OwnShops.Select(shop => shop.Actor)).DistinctBy(own => own.Id)
            .ToDictionary(own => OwnActors.GameName(id, own), own => own.Id, StringComparer.Ordinal);
    }
}
