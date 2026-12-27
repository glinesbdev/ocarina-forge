using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The rows of an item of the author's own in the Inspector, when its <c>item.json</c> is selected or opened.</summary>
[Tool]
public partial class ItemSettings : FileSettings
{
    const string Item = "Item";

    private protected override IEnumerable<InspectorField> Rows()
    {
        var own = OwnItems.Read(Project, File.Name);
        yield return InspectorField.Fixed(Item, "from", "Made from", own.From, "The game's item it is a copy of, and is used like.");
        yield return new InspectorField(Item, "name", "Name", "What the player reads as its name. Empty: as the one it is made from.")
        {
            Get = () => own.Name,
            Set = value => Set("Change name", OwnItems.Name, value.AsString().Trim()),
            Revert = () => Set("Change name", OwnItems.Name, null),
            Changed = () => own.Name.Length > 0,
        };
    }

    void Set(string action, string key, System.Text.Json.Nodes.JsonNode? value) => Keep(action, () => OwnItems.Set(Project, File.Name, key, value));
}
