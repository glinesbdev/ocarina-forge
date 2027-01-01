using OcarinaForge.Import;
using static OcarinaForge.Project.OwnItemExport;

namespace OcarinaForge.Project;

/// <summary>
/// What Link holds up as he gets a sword, a shield or a tunic of the author's own, out of a chest or from somebody. The game has a thing of its
/// own for that, which turns and gives him the real one: a weapon held up by itself stands still, its tip to the player. So where one is
/// handed over, the mod names a copy of the game's such thing, with the look of the author's, that gives the author's.
/// </summary>
public static class GearHeld
{
    /// <summary>What begins the settings of a placement that say what a chest gives, and what is seen in it.</summary>
    const string Drops = "Drop";

    /// <summary>Whether a setting of a placement names what Link is then handed. (A merchant's goods name the weapon, as the game's do.)</summary>
    public static bool Hands(string setting) => setting.StartsWith(Drops, StringComparison.Ordinal);

    /// <summary>The game's thing that is held up with the look of one of its swords or shields. The Master Sword comes out of no chest.</summary>
    static string Like(string look) => look switch
    {
        "Weapon_Shield_Deku" => "TBox_Shield_Deku",
        "Weapon_Shield_Hylian" => "TBox_Shield_Hylian",
        _ => OwnGearExport.Moving(look),
    };

    /// <summary>Which of the game's one has the model of: with a shape of the author's the one that is put in, else the chosen look, else what it is made from.</summary>
    internal static string LookOf(DumpFolder dump, string projectDir, OwnItem own)
    {
        if (GearFacter.KindOf(own.From) is not { } kind) return own.From;
        if (kind != GearKind.Tunic && GearShape.Mesh(projectDir, own.Id, kind == GearKind.Sword ? GearShape.Sword : GearShape.Shield) is not null)
            return kind == GearKind.Sword ? GearFacter.PlainSword : OwnGearExport.ShieldModel(dump, own.From);
        return OwnItemEdits.Read(projectDir, own.Id).Look.Model is { } other && GearFacter.KindOf(other) == kind && ActorLooks.Fit(dump, own.From, other).Fits ? other : own.From;
    }

    /// <summary>The id of what is held up for one. The scene that shows it reads no long name.</summary>
    internal static string CopyId(string projectDir, string id) => HandedItems.Short(OwnItemDrops.CopyId(projectDir, "Held", id), "Item_");

    /// <summary>The name in the game of what is held up for one, or null for what is no sword, shield or tunic, and where the game has no such thing.</summary>
    public static string? Name(DumpFolder dump, string projectDir, string modId, OwnItem own) =>
        GearFacter.Read(dump, own.From) is not null && Like(LookOf(dump, projectDir, own)) is var like && GroundPickups.Pack(dump, like) is not null
            ? OwnFolders.GameName(modId, like, CopyId(projectDir, own.Id)) : null;

    /// <summary>The name an item has where Link is handed it: that of what he holds up, or of the item itself. Null for one the mod does not have.</summary>
    /// <param name="named">As the author's files name it: <c>:MoonBlade</c>, or one of the game's.</param>
    /// <param name="used">Gets the ids of those the mod then needs such a thing for.</param>
    public static string? InGame(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnItem> items, string named, ICollection<string> used)
    {
        if (OwnItems.IdOf(named) is not { } id || !items.TryGetValue(id, out var own) || Name(dump, projectDir, modId, own) is not { } held) return ItemChoices.InGame(modId, items, named);
        if (!used.Contains(id)) used.Add(id);
        return held;
    }

    /// <summary>
    /// The name that a conversation gives the game's scene for an item: that of what Link holds up. For one of the game's that is often
    /// another than the item's own (<see cref="HandedItems"/>). What looks for an item in the bag names the item (<see cref="ItemChoices.InGame"/>).
    /// </summary>
    public static string? Handed(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnItem> items, string named, ICollection<string> used) =>
        OwnItems.IdOf(named) is null ? HandedItems.Of(dump, named)?.Name : InGame(dump, projectDir, modId, items, named, used);

    /// <summary>Those things in the content module, or nothing.</summary>
    /// <param name="files">Gets their meshes and pictures, where the mod does not have them yet.</param>
    public static string Module(DumpFolder dump, string projectDir, string modId, IEnumerable<OwnItem> held, List<(string Path, byte[] Data)> files)
    {
        var gear = held.ToList();
        var lines = new List<string>();
        foreach (var own in gear.OrderBy(own => own.Id, StringComparer.Ordinal))
        {
            if (Name(dump, projectDir, modId, own) is null) continue;
            string look = LookOf(dump, projectDir, own), like = Like(look), from = like, gives = OwnItems.GameName(modId, own), id = CopyId(projectDir, own.Id);
            // (the one thing held up with another's look: the Kokiri Sword's is there for the Master Sword too)
            bool other = look != GearFacter.PlainSword && like == Like(GearFacter.PlainSword);
            string body = "";
            if (OwnGearExport.Body(dump, projectDir, own, "HeldShape", "heldGearModel") is { } shape)
            {
                GearBody.With(files, 0, [shape]);
                body = $", model: {shape.Model}";
            }
            else if (GearFacter.KindOf(own.From) == GearKind.Tunic)
            {
                if (GearTunic.SkinOff(dump, projectDir, own, files) is { } cloth) body = $", skin: {cloth}";
            }
            else if (look == own.From && Pictures(own) is { Count: > 0 } skin)
            {
                // (Longshot paints only the model a thing has already, so one that gets another has it from a copy before it)
                if (other)
                {
                    string first = OwnItemDrops.CopyId(projectDir, "HeldBase", own.Id);
                    lines.Add($"heldGear({{ id: {Quote(first)}, from: {Quote(like)}, model: heldGearModelOf({Quote(look)}) }});");
                    from = OwnFolders.GameName(modId, like, first);
                }
                body = $", skin: {{ {string.Join(", ", skin.Select(picture => $"{Quote(picture.Texture)}: {Quote(picture.File)}"))} }}";
            }
            else if (other) body = $", model: heldGearModelOf({Quote(look)})";

            // The game's say what they give in up to three places, and name the weapon itself in each. Its name and its text are the weapon's too.
            bool tunic = GearFacter.KindOf(own.From) == GearKind.Tunic;
            string weapon = Quote(Work(gives)), card = OwnItemFacter.Explains(dump, like) ? $", {OwnItemFacter.Card}: false" : "";
            lines.Add($"heldGear({{ id: {Quote(id)}, from: {Quote(from)}{body}, components: {{ PouchContent: {{ PouchActor: {weapon}{card} }} }}, rows: {{ ActorInfo: {{ ActorName: {Quote(gives)} }} }}, "
                + $"pouch: {{ {(tunic ? "" : $"ChildEquipment: {weapon}, ")}AdultEquipment: {weapon} }}, gameParams: {{ PlayerEquipmentActor: {{ set: {{ {(tunic ? "" : $"Child: {weapon}, ")}Adult: {weapon} }} }} }} }});");
        }
        if (lines.Count == 0) return "";
        string all = string.Join("\n", lines);
        string Use(string function, string name) => all.Contains(name + "(", StringComparison.Ordinal) ? $", {function} as {name}" : "";
        return $"\n// What Link holds up as he gets one of them out of a chest or from somebody: it turns, and gives him the {(gear.Any(own => GearFacter.KindOf(own.From) == GearKind.Tunic) ? "thing" : "sword or the shield")} itself.\n"
            + $"import {{ item as heldGear{Use("model", "heldGearModel")}{Use("modelOf", "heldGearModelOf")} }} from \"longshot/content\";\n\n{all}\n";

        // (what is wrong with one of them was said of the sword or the shield itself)
        List<(string Texture, string File)> Pictures(OwnItem own)
        {
            var look = OwnItemEdits.Read(projectDir, own.Id).Look;
            if (look.Skin.Count == 0) return [];
            var made = new List<(string Path, byte[] Data)>();
            try
            {
                var skin = ActorLooks.Pictures(dump, own.From, look, OwnItemEdits.Pictures(projectDir, own.Id), "", "", own.Id, made, [], []);
                files.AddRange(made.Where(file => !files.Any(had => had.Path == file.Path)));
                return skin;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ImportException) { return []; }
        }
    }
}
