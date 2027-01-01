using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>What a tunic of the author's own has in the Inspector: what it does for Link, the colour and the pictures of its cloth, and a picture for the bag. And a row that all he wears has: whether it is before the game's in its square.</summary>
public partial class ItemSettings
{
    void AddEffects(List<InspectorField> fields, string section, GearFacts facts, GearEdits gear, string name)
    {
        var wanted = GearTunic.Of(facts, gear);
        foreach (var effect in GearTunic.Effects)
        {
            bool game = facts.Effects.Contains(effect.Key);
            fields.Add(new InspectorField(section, effect.Key, effect.Label, $"{effect.Says} The {name} {(game ? "does this" : "does not")}.")
            {
                Type = Variant.Type.Bool, Get = () => wanted.Contains(effect.Key),
                Set = value => Set("Change what the tunic does", effect.Key, value.AsBool() == game ? null : value.AsBool()),
                Revert = () => Set("Change what the tunic does", effect.Key, null), Changed = () => gear.Effects.ContainsKey(effect.Key),
            });
        }
        if (GearTunic.TooMany(facts, wanted) is { } why) fields.Add(Note(section, "too_many", why, warning: true));
        if (GearTunic.Unseen(facts, gear) is { } unseen) fields.Add(Note(section, "preview", $"Preview: {unseen} was not seen in the game yet."));
    }

    /// <summary>Whether it comes before the game's in the square it is in. Where the game has nothing for him, there is nothing to be before.</summary>
    /// <param name="square">The square chosen for it, or null for one where the game has nothing.</param>
    void AddBefore(List<InspectorField> fields, GearEdits gear, GearSquare? square, bool grown, bool young)
    {
        if (square is null || !(grown && square.Grown || young && square.Young)) return;
        fields.Add(new InspectorField(Bag, "before", "Shown before the game's", "The square shows the first thing in it that Link has. Ticked, that is this one while he has both. Not ticked, it is the game's.")
        {
            Type = Variant.Type.Bool, Get = () => gear.Before,
            Set = value => Set("Change what its square shows first", GearEdits.BeforeKey, value.AsBool() ? true : null),
            Revert = () => Set("Change what its square shows first", GearEdits.BeforeKey, null), Changed = () => gear.Before,
        });
    }

    void AddTunicLook(List<InspectorField> fields, OwnItem own, OwnItemEdits edits, GearEdits gear, DumpFolder dump)
    {
        string usual = $"{InGame} ({Called(dump, own.From)})";
        var others = GearFacter.Donors(dump).Where(item => item != own.From && GearFacter.KindOf(item) == GearKind.Tunic).ToList();
        fields.Add(new InspectorField(Look, "looks_like", "Looks like", "The other tunic of the game's, with its colours. What it does stays as it is.")
        {
            Choices = [("", [usual]), ("The game's other tunic", [.. others.Select(item => Called(dump, item))])],
            Get = () => edits.Look.Model is { } model ? Called(dump, model) : usual,
            Set = value => Like(others.FirstOrDefault(item => Called(dump, item) == value.AsString())),
            Revert = () => Like(null),
            Changed = () => edits.Look.Model is not null,
        });
        if (edits.Look.Model is not null)
        {
            if (gear.Colours.Count > 0) fields.Add(Note(Look, "hidden", "With the other tunic's look its colour is not used. It stays in the file, for when you choose its own look again."));
            fields.Add(Note(Look, "look_preview", "Preview: a tunic with the other one's look was not seen in the game yet."));
            AddRefused(fields, Look);
            return;
        }
        var part = LinkLooks.Parts.First(part => part.Actor == own.From);
        if (LinkGame.Of(dump, part) is not { } game)
        {
            fields.Add(Note(Look, "reading", "Reading its pictures from the game..."));
            AddRefused(fields, Look);
            return;
        }
        var rows = new ClothRows(dump, part, $"{OwnItems.Folder}/{own.Id}", gear.Colours, edits.Look.Skin,
            (texture, colour) => Keep($"Change colour of {texture}", () => GearTunic.SetColour(Project, own.Id, texture, colour)),
            (texture, png, fromGame) => Keep("Change picture", () => GearTunic.SetPicture(Project, own.Id, texture, png, fromGame)),
            texture => KeepLook("Change picture", edits.Look with { Skin = edits.Look.Skin.Where(pair => pair.Key != texture).ToDictionary(StringComparer.Ordinal) }));
        fields.AddRange(rows.Colour(Look, game));
        AddRefused(fields, Look);
        fields.AddRange(rows.Pictures(Pictures, game));
        AddRefused(fields, Pictures);

        void Like(string? model) => ModFileWatch.Step(UndoRedo, $"Change look: {File.Name}", [File.Path, $"{OwnItems.Folder}/{own.Id}/{own.Id}.tscn"], () =>
        {
            OwnItems.Set(Project, own.Id, OwnItemEdits.LookKey, OwnItemEdits.LookNode(edits.Look with { Model = model }));
            if (System.IO.File.Exists(OwnItems.Disk(Project, own.Id, own.Id + ".tscn"))) OwnItemGroundMaker.Make(Project, own.Id);
        });
    }

    void DrawTunic(OwnItem own)
    {
        if (GearTunic.ColoursOf(Project, own.Id).OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => ClothPicture.Parse(pair.Value)).FirstOrDefault(colour => colour is not null) is not { } cloth)
            throw new InvalidOperationException("It has no colour of its own, and a picture of the game's tunic would be the game's art, which a mod must not hold. Choose a colour at Look, or give it a picture of yours.");
        string icon;
        try { icon = GearIcon.Keep(Project, own.Id, TunicIcon.Made(cloth)); }
        catch (UnauthorizedAccessException ex) { throw new IOException(ex.Message, ex); }
        Set("Change icon", OwnItemEdits.IconKey, icon);
        EditorInterface.Singleton.GetEditorToaster().PushToast($"{own.Id} has a picture in its colour.");
        Seen();
    }
}
