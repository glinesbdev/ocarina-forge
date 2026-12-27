using Godot;

namespace OcarinaForge.Generated;

/// <summary>What the Forge tab shows while no document is open: the ways to one.</summary>
[Tool]
internal partial class ForgeStartPage : CenterContainer
{
    /// <summary>One of the buttons was pressed: the item of the tab's File menu that does the same.</summary>
    public event Action<int>? Chosen;

    internal Func<string, Texture2D>? Icons { get; init; }

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "StartPage";
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(ForgeUi.Px(300), 0) };
        column.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        column.AddChild(Head("Make something new"));
        column.AddChild(Way(ForgeWorkspace.NewTalkId, "New conversation...", "talk", "NewConversation", "A conversation of your own, for any character"));
        column.AddChild(Way(ForgeWorkspace.NewScriptId, "New script...", "script", "NewScript", "A script that the game runs, from a starting point"));
        column.AddChild(Way(ForgeWorkspace.BlocksId, "Blocks", "blocks", "OpenBlocks", "Rules made of sentences: when a flag changes, give an item"));
        column.AddChild(Head("Change the game's own"));
        column.AddChild(Way(ForgeWorkspace.FindId, "Find a conversation", "conversation", "FindConversation", "By its name, or by a character of the open map"));
        column.AddChild(Way(ForgeWorkspace.TextsId, "Game texts", "texts", "OpenTexts", "The names of areas, and the texts of the game's screens"));
        var hint = ForgeUi.Hint("A file of your mod opens with a double click in FileSystem.");
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(hint);
        AddChild(column);
    }

    static Label Head(string text) => new() { Text = text, HorizontalAlignment = HorizontalAlignment.Center, Modulate = ForgeUi.Muted };

    Button Way(int id, string text, string icon, string name, string tip)
    {
        var button = new Button { Name = name, Text = text, Icon = Icons?.Invoke(icon), TooltipText = tip, Alignment = HorizontalAlignment.Left };
        button.Pressed += new NotKept(() => Chosen?.Invoke(id)).Do;
        return button;
    }
}
