using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The rows of the file for how Link looks: a section for him young, for him grown up and for his two other tunics, each with the colour
/// of its cloth, and one below it with its pictures. What is not set is as in the game.
/// </summary>
[Tool]
public partial class LinkLookSettings : FileSettings
{
    /// <summary>"Link's Look" in the Create New menu: makes the file, or shows the one that is there.</summary>
    internal static void Open()
    {
        string path = "res://" + LinkLooks.Shown;
        try { LinkLooks.Create(Project); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorInterface.Singleton.GetEditorToaster().PushToast(ex.Message, EditorToaster.Severity.Error);
            return;
        }
        var files = EditorInterface.Singleton.GetResourceFilesystem();
        // (a folder that is new is found by a look at all of the project)
        if (files.GetFilesystemPath(path.GetBaseDir()) is null) files.Scan();
        else
        {
            files.UpdateFile(path);
            EditorInterface.Singleton.SelectFile(path);
        }
        EditorInterface.Singleton.EditResource(ResourceLoader.Load(path));
    }

    private protected override IEnumerable<InspectorField> Rows()
    {
        var fields = new List<InspectorField>();
        var notes = new List<string>();
        var looks = LinkLooks.Read(Project, notes);
        string first = LinkLooks.Young.Label;
        for (int at = 0; at < notes.Count; at++) fields.Add(Note(first, $"unread_{at}", notes[at], warning: true));
        if (Dump is null)
        {
            fields.Add(Note(first, "dump", "The game dump cannot be read, so how Link looks is not shown. What the file has stays as it is.", warning: true));
            return fields;
        }
        foreach (var part in LinkLooks.Parts) AddPart(fields, part, looks.GetValueOrDefault(part.Key) ?? LinkLook.None, Dump);
        return fields;
    }

    void AddPart(List<InspectorField> fields, LinkPart part, LinkLook look, DumpFolder dump)
    {
        string section = part.Label, pictures = $"{part.Label}'s pictures";
        bool link = part == LinkLooks.Young || part == LinkLooks.Grown;
        var models = LinkGame.WearableOf(dump, part, Project);
        // (the model to draw is an actor's: the file has the model's own name)
        if (link && Thumbnails.CanDraw && LinkPortrait.Of(dump, part, look, look.Model is null ? part.Actor : models?.FirstOrDefault(model => model.Model == look.Model)?.Actor, Project) is { } shown)
            fields.Add(new InspectorField(section, "portrait", "", "") { Show = shown });
        if (part.Model) AddModel(fields, section, part, look, models, dump);
        else if (link) fields.Add(Note(section, "no_model", "He cannot look like another of the game's people: none has all the bones that his movements use."));
        if (look.Model is not null)
        {
            fields.Add(Note(section, "hidden", "With another model, his colours and his pictures are not used. They stay in the file, for when you choose his own again."));
            AddRefused(fields, section);
            return;
        }
        if (LinkGame.Of(dump, part) is not { } game)
        {
            fields.Add(Note(section, "reading", "Reading it from the game..."));
            return;
        }
        if (game.Textures.Count == 0)
        {
            fields.Add(Note(section, "nothing", $"The dump has no model of {part.Actor}, so nothing of it can be changed.", warning: true));
            return;
        }
        var rows = new ClothRows(dump, part, LinkLooks.Folder(part), look.Colours, look.Skin, (texture, colour) => Keep($"Change colour of {texture}", () => LinkLooks.SetColour(Project, part, texture, colour)),
            (texture, png, fromGame) => Keep("Change picture", () => LinkLooks.SetPicture(Project, part, texture, png, fromGame)), texture => Keep("Change picture", () => LinkLooks.DropPicture(Project, part, texture)));
        fields.AddRange(rows.Colour(section, game));
        if (!link) fields.Add(Note(section, "icon", "Its picture in the + menu stays as in the game. A tunic of your own can have any."));
        AddRefused(fields, section);
        fields.AddRange(rows.Pictures(pictures, game));
        AddRefused(fields, pictures);
    }

    void AddModel(List<InspectorField> fields, string section, LinkPart part, LinkLook look, IReadOnlyList<LinkModel>? models, DumpFolder dump)
    {
        const string usual = "As in the game";
        string Called(LinkModel model) => model.Name;
        // (one the file has that is none of them is shown by its own name)
        string now = look.Model is null ? usual : models?.FirstOrDefault(model => model.Model == look.Model) is { } known ? Called(known) : look.Model;
        fields.Add(new InspectorField(section, "looks_like", "Looks like", "Another of the game's models, with its own colours. Only one with all the bones that Link's movements use can be chosen.")
        {
            Choices = [("", [usual]), ("Another of the game's models", [.. (models ?? []).Select(Called)])],
            Get = () => now,
            Set = value => Keep("Change look", () => LinkLooks.SetModel(Project, part, models?.FirstOrDefault(model => Called(model) == value.AsString())?.Model)),
            Revert = () => Keep("Change look", () => LinkLooks.SetModel(Project, part, null)),
            Changed = () => look.Model is not null,
        });
        if (models is null) fields.Add(Note(section, "searching", "Forge is looking for the game's models that have all of his bones. It takes half a minute, once."));
        else if (look.Model is not null && models.All(model => model.Model != look.Model))
            fields.Add(Note(section, "no_such", $"{look.Model} is none of the game's models that he can have, so he looks as in the game.", warning: true));
    }
}
