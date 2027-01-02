using OcarinaForge.Import;
using static OcarinaForge.Project.OwnItemExport;

namespace OcarinaForge.Project;

/// <summary>The author's shape of a sword or a shield as a model of the mod's own.</summary>
/// <param name="Model">What makes it in the content module.</param>
/// <param name="Files">What that reads, by their paths in the mod.</param>
public sealed record GearBody(string Model, IReadOnlyList<(string Path, byte[] Data)> Files)
{
    /// <summary>What a module that is not of the swords and shields calls Longshot's <c>model</c>.</summary>
    public const string Word = "gearModel";

    /// <summary>Puts the files of some in the mod, each once, and hands back what they are for.</summary>
    public static T With<T>(List<(string Path, byte[] Data)> files, T of, IEnumerable<GearBody?> bodies)
    {
        foreach (var file in bodies.OfType<GearBody>().SelectMany(body => body.Files))
            if (!files.Any(had => had.Path == file.Path)) files.Add(file);
        return of;
    }
}

/// <summary>
/// The author's own swords, shields and tunics in a mod (<see cref="GearFacter"/>): each one of Longshot's <c>item()</c>, with a sheath of its own
/// where the author made or painted one, and an entry in the table of the Equipment page's squares for who wears it.
/// </summary>
public static class OwnGearExport
{
    /// <summary>What the player allows for the squares of the Equipment page, a table of the game's.</summary>
    public const string Permission = "content.patch";

    /// <summary>What a Longshot has that gives a copy its own numbers in a table of the game's.</summary>
    const string Tables = "content.item.gameParams";

    /// <summary>The shield whose model one of the author's takes the place of, where that of the one it is made from is in several pieces: both hang on the same bones.</summary>
    const string WholeShield = "Weapon_Shield_Hylian";

    /// <summary>The shield's model that a shape of the author's is put in.</summary>
    public static string ShieldModel(DumpFolder dump, string from) => GearModel.Of(dump, from) is { Shapes: > 1 } && GearModel.Of(dump, WholeShield) is not null ? WholeShield : from;

    /// <summary>The sheath's id and name in the game, for a sword with one of its own.</summary>
    static string SheathId(string projectDir, string id) => OwnItemDrops.CopyId(projectDir, "Sheath", id);

    /// <summary>The swords and shields in the content module, or nothing.</summary>
    /// <param name="files">Gets their icons, meshes and pictures.</param>
    /// <param name="requires">Gets what the Longshot has to have for them.</param>
    public static string Module(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnItem> gear, List<(string Path, byte[] Data)> files, List<string> warnings, ISet<string> requires)
    {
        var (lines, fromGame, entries) = (new List<string>(), new List<string>(), new List<string>());
        var first = new List<string>();
        var places = GearFacter.Places(dump, projectDir, gear.Values);
        foreach (var own in gear.Values.OrderBy(own => own.Id, StringComparer.Ordinal))
        {
            int had = files.Count, lined = lines.Count;
            string name = OwnItems.GameName(modId, own);
            try { Declare(own, name); }
            // (its file or a picture of it changed since it was read)
            catch (Exception e) when (e is IOException or InvalidDataException or ImportException)
            {
                files.RemoveRange(had, files.Count - had);
                lines.RemoveRange(lined, lines.Count - lined);
                warnings.Add($"Your item {own.Id} is as {own.From}: {e.Message.TrimEnd('.')}.");
                lines.Add($"ownGear({{ id: {Quote(own.Id)}, from: {Quote(own.From)}, name: {Said(OwnItemEdits.NameOf(own))} }});");
            }
            foreach (var place in places[own.Id]) Enter(own, place);
        }
        // A square with nothing Link may use shows the last thing in it that he has, in grey. One worn by both would be there so for the other
        // Link, beside the one he can put on. Last, so that the game's and the author's others come before it.
        foreach (var own in gear.Values.OrderBy(own => own.Id, StringComparer.Ordinal))
            foreach (var place in GearFacter.Spare(places[own.Id])) Enter(own, place);
        // (each goes in front of what is there, so the first of them is the last to go in)
        first.Reverse();
        entries.AddRange(first);
        if (fromGame.Count > 0) warnings.Add($"{string.Join(", ", fromGame)} began as the game's pictures painted over: do not share this mod.");
        if (lines.Count == 0) return "";
        string all = string.Join("\n", lines);
        string Use(string function, string name) => all.Contains(name + "(", StringComparison.Ordinal) ? $", {function} as {name}" : "";
        bool tunics = gear.Values.Any(own => GearFacter.KindOf(own.From) == GearKind.Tunic);
        return $"\n// The author's own {(tunics ? "swords, shields and tunics" : "swords and shields")}, each a copy of one of the game's.\n"
            + $"import {{ item as ownGear, patch as ownGearPatch{Use("actor", "ownGearActor")}{Use("model", "ownGearModel")}{Use("modelOf", "ownGearModelOf")} }} from \"longshot/content\";\n\n"
            + all + $"\n\n// The squares of the + menu's Equipment page: each shows the first thing in it that Link has and that his age may use, {(first.Count == 0 ? "so the game's own stay first" : "so those put in at 0 go before the game's own")}.\n"
            + $"ownGearPatch({{ target: {Quote(OwnItemFacter.Squares)}, ops: [\n{string.Concat(entries)}] }});\n";

        void Enter(OwnItem own, GearPlace place) =>
            (place.Before ? first : entries).Add($"  {{ op: \"add\", path: \"{GearFacter.Page}/{place.At}/Actor/{(place.Before ? "0" : "-")}\", value: {{ ActorShort: {Quote(OwnItems.GameName(modId, own))}{(place.Grown ? ", IsUsableAdult: true" : "")}{(place.Young ? ", IsUsableChild: true" : "")} }} }},\n");

        void Declare(OwnItem own, string name)
        {
            string shown = OwnItems.Shown(own.Id), from = own.From, folder = $"{OwnItems.Folder}/{own.Id}", self = Work(name);
            var facts = GearFacter.Read(dump, from)!;
            var item = OwnItemFacter.Read(dump, from);
            var edits = OwnItemEdits.Read(projectDir, own.Id, warnings);
            var mine = GearEdits.Read(projectDir, own.Id, warnings);
            void LeftOut(string what, string why) => warnings.Add($"{shown}: {what} is left out: {why}.");
            var components = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var rows = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var add = new List<string>();
            void Set(SortedDictionary<string, Dictionary<string, object>> groups, string group, string path, object value) =>
                (groups.TryGetValue(group, out var paths) ? paths : groups[group] = new(StringComparer.Ordinal))[path] = value;
            var fields = Texts(projectDir, own, edits, files, LeftOut);
            var pouch = new List<string>();

            // What says by name what Link gets would still say the game's.
            if (item.GivesItself) Set(components, "PouchContent", "PouchActor", self);
            if (item.Explained) Set(components, "PouchContent", OwnItemFacter.Card, false);
            if (facts.Worn) pouch.AddRange([$"ChildEquipment: {Quote(self)}", $"AdultEquipment: {Quote(self)}"]);
            if (facts.Table)
            {
                fields.Add($"gameParams: {{ PlayerEquipmentActor: {{ set: {{ Child: {Quote(self)}, Adult: {Quote(self)} }} }} }}");
                requires.Add(Tables);
            }

            if (facts.Kind == GearKind.Sword)
            {
                if (mine.Strength is { } strength && strength != facts.Strength)
                {
                    Set(components, "WeaponRef", "BaseAttack", strength);
                    pouch.Add($"EquipmentPerformance: {strength}");
                }
                if (mine.ReachOf(dump, projectDir, own.Id, facts) is { } reach && facts.Hit is { } hit && Math.Abs(reach - hit.Reach) > 0.001)
                {
                    foreach (var (path, value) in GearFacter.Reaching(hit, reach)) Set(components, "Physics", path, value);
                    Set(components, "WeaponRef", "Range", Math.Round(Math.Max(hit.Range + reach - hit.Reach, 0.1), 3));
                }
                else if (mine.Reach is not null && facts.Hit is null) LeftOut("its reach", $"{from}'s file says where it hits in a way Forge does not know");
            }
            else if (mine.Fits && facts.Large is { } large)
            {
                Set(components, "ShieldRef", large.Path, large.Other);
                pouch.Add($"WeaponSubType: {Quote(large.Kinds)}");
            }
            if (facts.Kind == GearKind.Tunic && GearTunic.Chosen(facts, mine) is { } does)
            {
                foreach (var (path, value) in does.Component) Set(components, GearTunic.Component, path, value);
                pouch.Add($"ArmorEffectType: {Quote(does.Row)}");
                if (does.Left is { } left) warnings.Add($"{shown}: {left}");
            }
            if (edits.BuyPrice is { } buy) pouch.Add($"BuyingPrice: {buy}");
            if (edits.SellPrice is { } sell) pouch.Add($"SellingPrice: {sell}");

            string body = facts.Kind == GearKind.Sword ? GearShape.Sword : GearShape.Shield;
            var shape = facts.Kind == GearKind.Tunic ? null : Shape(own.Id, body, LeftOut);
            string? model = edits.Look.Model is { } chosen && GearFacter.KindOf(chosen) == facts.Kind ? chosen : null;
            if (edits.Look.Model is not null && model is null) LeftOut("its look", $"{edits.Look.Model} is no {GearFacter.Word(facts.Kind)} that Forge knows");
            if (facts.Kind == GearKind.Tunic && model is null)
            {
                if (GearTunic.Skin(dump, projectDir, own, from, files, fromGame, warnings) is { Length: > 0 } skin) fields.Add($"skin: {skin}");
            }
            else if (shape is null) Look(dump, projectDir, own, model is null ? edits.Look with { Model = null } : edits.Look, "ownGearModelOf", fields, add, Set, components, rows, files, fromGame, warnings, LeftOut);
            else if (facts.Kind == GearKind.Sword)
            {
                fields.Add($"mesh: {{ file: {Quote(Put($"{folder}/sword.lsmesh", StaticMesh.Write(shape, stand: false)))}, shape: {Quote(GearModel.Of(dump, from)!.Shape)} }}");
                fields.Add($"skin: {Skin(own.Id, body, GearModel.Of(dump, from)!)}");
            }
            // (a shield turns on his arm, in a shop and as he holds it up, by a bone: put in the game's model it goes along, which a mesh alone does not)
            else if (Body(dump, projectDir, own, "Shape", "ownGearModel") is { } made)
            {
                GearBody.With(files, 0, [made]);
                fields.Add($"model: {made.Model}");
            }

            if (facts.Kind == GearKind.Sword)
            {
                var looks = model is null ? facts : GearFacter.Read(dump, model) ?? facts;
                string sheath = looks.Sheath;
                if (Shape(own.Id, GearShape.Sheath, LeftOut) is { } scabbard && GearFacter.Read(dump, GearFacter.PlainSword)?.Sheath is { Length: > 0 } plain && GearModel.Of(dump, plain) is { } game)
                {
                    sheath = $"Weapon_{GroundPickups.Word(modId)}_{SheathId(projectDir, own.Id)}";
                    lines.Add($"ownGearActor({{ id: {Quote(SheathId(projectDir, own.Id))}, from: {Quote(plain)}, "
                        + $"mesh: {{ file: {Quote(Put($"{folder}/sheath.lsmesh", StaticMesh.Write(scabbard, stand: false)))}, shape: {Quote(game.Shape)} }}, skin: {Skin(own.Id, GearShape.Sheath, game)} }});");
                    looks = facts;
                }
                else if (mine.Sheath.Skin.Count > 0 && ActorLooks.Pictures(dump, sheath, mine.Sheath, OwnItemEdits.Pictures(projectDir, own.Id), shown, folder, $"{own.Id}_sheath", files, fromGame, warnings) is { Count: > 0 } skin)
                {
                    lines.Add($"ownGearActor({{ id: {Quote(SheathId(projectDir, own.Id))}, from: {Quote(sheath)}, skin: {{ {string.Join(", ", skin.Select(picture => $"{Quote(picture.Texture)}: {Quote(picture.File)}"))} }} }});");
                    sheath = $"Weapon_{GroundPickups.Word(modId)}_{SheathId(projectDir, own.Id)}";
                }
                if (sheath != facts.Sheath && sheath.Length > 0)
                {
                    Set(components, "WeaponRef", "SheathName", Work(sheath));
                    pouch.Add($"WeaponSheathName: {Quote(Work(sheath))}");
                }
                if (looks != facts) foreach (var (path, value) in looks.Hangs) Set(components, "WeaponRef", path, value);
            }

            // (what of him a tunic hides belongs to how it looks)
            if (facts.Kind == GearKind.Tunic && model is not null)
                foreach (var (path, value) in GearTunic.Hiding(dump, from, model)) Set(components, GearTunic.Component, path, value);

            if (pouch.Count > 0) fields.Add($"pouch: {{ {string.Join(", ", pouch)} }}");
            if (components.Count > 0) fields.Add($"components: {Groups(components)}");
            if (add.Count > 0) fields.Add($"add: [{string.Join(", ", add)}]");
            if (rows.Count > 0) fields.Add($"rows: {Groups(rows)}");
            lines.Add($"ownGear({{ id: {Quote(own.Id)}, from: {Quote(from)}, {string.Join(", ", fields)} }});");
        }

        MeshGeometry? Shape(string id, string part, Action<string, string> leftOut)
        {
            if (!GearShape.Has(projectDir, id) || !File.Exists(GearShape.MeshFile(projectDir, id, part))) return null;
            // (one that cannot be read would else be the game's without a word)
            if (GearShape.Mesh(projectDir, id, part) is { } mesh) return mesh;
            leftOut($"the shape of its {part.ToLowerInvariant()}", "its file could not be read. Save the scene again");
            return null;
        }

        string Put(string path, byte[] data) => PutIn(files, path, data);
        string Skin(string id, string part, GearModel game) => SkinOf(projectDir, id, part, game, files);
    }

    /// <summary>A picture of one colour, as large as those seen on a sword in the game.</summary>
    static byte[] Plain(byte r, byte g, byte b) => PngImage.Encode([.. Enumerable.Repeat(new byte[] { r, g, b, 255 }, 16 * 16).SelectMany(pixel => pixel)], 16, 16);

    static string PutIn(List<(string Path, byte[] Data)> files, string path, byte[] data)
    {
        if (!files.Any(file => file.Path == path)) files.Add((path, data));
        return path;
    }

    /// <summary>The author's pictures in place of those of the game's material. What he has none of is plain: the game's own are drawn for another shape.</summary>
    static string SkinOf(string projectDir, string id, string part, GearModel game, List<(string Path, byte[] Data)> files)
    {
        string folder = $"{OwnItems.Folder}/{id}/{part.ToLowerInvariant()}";
        var skin = new List<string>();
        foreach (string texture in game.Textures)
        {
            (string Name, byte[] Png)? picture = ActorLooks.Kind(texture) switch
            {
                "colour" => ($"{folder}_colour.png", Made(GearShape.Colour) ?? Plain(188, 188, 188)),
                "roughness" => ($"{folder}_rough.png", Made(GearShape.Rough) ?? Plain(150, 150, 150)),
                "metal" => ($"{folder}_metal.png", Made(GearShape.Metal) ?? Plain(0, 0, 0)),
                "bumps" => ($"{folder}_flat.png", Plain(128, 128, 255)),
                "shading" => ($"{folder}_white.png", Plain(255, 255, 255)),
                _ => null,
            };
            if (picture is { } own) skin.Add($"{Quote(texture)}: {Quote(PutIn(files, own.Name, own.Png))}");
        }
        return $"{{ {string.Join(", ", skin)} }}";

        byte[]? Made(string picture) => File.Exists(GearShape.PictureFile(projectDir, id, part, picture)) ? File.ReadAllBytes(GearShape.PictureFile(projectDir, id, part, picture)) : null;
    }

    /// <summary>The game's thing that lies, turns and is held up with the same bones as one made from <paramref name="from"/>: whose animations a pickup of it has.</summary>
    internal static string Moving(string from) => from switch
    {
        "Weapon_Shield_Deku" => "Obj_Shield_Deku",
        "Weapon_Shield_Hylian" => "Obj_Shield_Hylian",
        "Weapon_Shield_Mirror" => "Item_Shield_Mirror",
        "Weapon_Sword_Biggoron" => "Item_Sword_Biggoron",
        GearTunic.Goron => "Obj_Armor_Goron",
        GearTunic.Zora => "Obj_Armor_Zora",
        _ => "Item_Sword_Kokiri",
    };

    /// <summary>
    /// The author's shape in the game's model of a sword or a shield, as Longshot's <c>model({ gltf })</c> has it: it moves with the bone the
    /// game turns the thing by, on his arm, in a shop or on the ground. Null for one without a shape of its own.
    /// </summary>
    /// <param name="kind">What the model is for, for its id.</param>
    internal static GearBody? Body(DumpFolder dump, string projectDir, OwnItem own, string kind, string word = GearBody.Word)
    {
        if (GearFacter.KindOf(own.From) is not { } gear || gear == GearKind.Tunic) return null;
        string part = gear == GearKind.Sword ? GearShape.Sword : GearShape.Shield, like = gear == GearKind.Sword ? GearFacter.PlainSword : ShieldModel(dump, own.From);
        if (GearShape.Mesh(projectDir, own.Id, part) is not { } mesh || GearModel.Of(dump, like) is not { } game) return null;
        var files = new List<(string Path, byte[] Data)>();
        string file = PutIn(files, $"{OwnItems.Folder}/{own.Id}/{part.ToLowerInvariant()}.glb", GlbMesh.Write(mesh));
        return new GearBody($"{word}({{ id: {Quote(OwnItemDrops.CopyId(projectDir, kind, own.Id))}, gltf: {Quote(file)}, from: {Quote(like)}, skin: {SkinOf(projectDir, own.Id, part, game, files)} }})", files);
    }

    /// <summary>Puts the swords, shields and tunics in the mod, and says what the author should know of them. Returns the manifest.</summary>
    internal static ModManifest Add(ModBuild mod, IReadOnlyDictionary<string, OwnItem> gear)
    {
        if (gear.Count == 0) return mod.Manifest;
        var requires = new SortedSet<string>(StringComparer.Ordinal);
        var manifest = ModOverlay.AddContent(mod.Files, mod.Manifest, Module(mod.Dump, mod.ProjectDir, mod.Manifest.IdOr(mod.Id), gear, mod.Files, mod.Warnings, requires));
        if (GearHeld.Module(mod.Dump, mod.ProjectDir, mod.Manifest.IdOr(mod.Id), gear.Values.Where(own => mod.HeldUp.Contains(own.Id)), mod.Files) is { Length: > 0 } held)
        {
            manifest = ModOverlay.AddContent(mod.Files, manifest, held);
            requires.Add(Tables);
        }
        if (requires.Count > 0) manifest = manifest with { Requires = [.. (manifest.Requires ?? []).Concat(requires).Distinct()] };
        if (gear.Values.Where(own => !GearFacter.SeenCopied.Contains(own.From)).Select(own => own.Id).Order(StringComparer.Ordinal).ToList() is { Count: > 0 } unseen)
            mod.Warnings.Add($"Preview: {string.Join(", ", unseen)}: nothing made from the same sword or shield of the game's was seen in the game yet.");
        GearTunic.Preview(mod, gear.Values);
        var places = GearFacter.Places(mod.Dump, mod.ProjectDir, gear.Values);
        foreach (var own in gear.Values.OrderBy(own => own.Id, StringComparer.Ordinal))
        {
            var facts = GearFacter.Read(mod.Dump, own.From)!;
            // (a square the author chose himself can hide it)
            foreach (string said in GearFacter.Shown(mod.Dump, own.Id, facts.Kind, places).Where(said => (said.EndsWith("this one is not shown.", StringComparison.Ordinal) || said.EndsWith(GearFacter.Hidden + ".", StringComparison.Ordinal)) && !said.StartsWith("Your ", StringComparison.Ordinal))) mod.Warnings.Add($"{own.Id}: {said}");
            var edits = GearEdits.Read(mod.ProjectDir, own.Id);
            if (edits.Square.Length > 0 && !GearFacter.Squares(mod.Dump).Any(square => square.Kind == facts.Kind && square.Actors.Contains(edits.Square)))
                mod.Warnings.Add($"{OwnItems.Shown(own.Id)}: its square is left out: {edits.Square} is no {GearFacter.Word(facts.Kind)} of the game's. It has {(facts.Kind == GearKind.Tunic ? "that of the one it is made from" : "one where the game has nothing")}.");
        }
        mod.Warnings.AddRange(GearFacter.Crowded(mod.Dump, places));
        return manifest;
    }
}
