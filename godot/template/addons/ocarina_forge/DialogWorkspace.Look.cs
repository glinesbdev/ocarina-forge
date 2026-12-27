using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// How a conversation looks, in the shared design language (docs/research/editor-design-language.md): a card of the game's
/// flow is a <see cref="ForgeCard"/> (kind icon and name in the header, a badge for who owns it, a hover and selected
/// border), a change of the project's wears the same header, the "+" insert points are small icon buttons, and the side
/// groups are cards. This file holds all the drawing so that the files that hold the behaviour (DialogWorkspace.cs,
/// DialogWorkspace.Editing.cs, DialogWorkspace.Texts.cs) change as little as possible.
///
/// What a card reads as follows the roles of the Blocks tab: what a step says is the blue When colour, what it checks is
/// the amber If colour, what it does is the green Then colour; structure (goes on, ends, waits) is muted.
/// </summary>
public partial class DialogWorkspace
{
    /// <summary>The role a kind of card is drawn in, or null for structure.</summary>
    static ForgeRole? RoleOf(CardKind kind) => kind switch
    {
        CardKind.Say or CardKind.Ask or CardKind.Balloon => ForgeRole.When,
        CardKind.CheckFlag or CardKind.Switch => ForgeRole.If,
        CardKind.SetFlag or CardKind.Call or CardKind.Action => ForgeRole.Then,
        _ => null,
    };

    /// <summary>The colour of a card's kind: its role's, or the muted structure colour.</summary>
    static Color KindColor(CardKind kind) => RoleOf(kind) is { } role ? ForgeUi.Role(role) : ForgeUi.Muted;

    /// <summary>The editor icon of a card. A text balloon of the game (by its title) has its own.</summary>
    static string KindIcon(DialogCard card) => card.Title == "Text balloon" ? "Notification" : card.Kind switch
    {
        CardKind.Say => "Label",
        CardKind.Ask => "Help",
        CardKind.Balloon => "Notification",
        CardKind.CheckFlag or CardKind.Switch => "VcsBranches",
        CardKind.SetFlag => "Edit",
        CardKind.Call or CardKind.Action => "Play",
        CardKind.Fork or CardKind.Join => "Groups",
        CardKind.Goto => "ArrowRight",
        CardKind.Return => "ArrowLeft",
        CardKind.End => "Stop",
        _ => "Node",
    };

    /// <summary>A card of the game's flow, drawn as a shared card. The step's behaviour is attached by the caller.</summary>
    ForgeCard GameCard(DialogCard card)
    {
        var shown = new ForgeCard(card.Title, editable: false)
        {
            Name = "FlowCard", CustomMinimumSize = new Vector2(ForgeUi.Px(CardWidth), 0), MouseFilter = MouseFilterEnum.Stop,
            Tint = RoleOf(card.Kind) is { } role ? ForgeUi.Role(role) : null,
            Edge = card.Changes > 0 ? ForgeUi.Accent with { A = 0.7f } : null,
            Hoverable = true,
        };
        shown.SetIcon(KindIcon(card), KindColor(card.Kind));
        // A long title is cut with an ellipsis, so that cards keep one width; the whole title is the card's tooltip and the
        // detail on the right.
        var name = shown.NameLabel!;
        name.RemoveThemeFontSizeOverride("font_size");
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.CustomMinimumSize = new Vector2(ForgeUi.Px(60), 0);
        name.AddThemeColorOverride("font_color", RoleOf(card.Kind) is null ? ForgeUi.ThemeColor("font_color", Colors.White) with { A = 1f } : KindColor(card.Kind));
        if (card.Kind is CardKind.End)
        {
            shown.Badge.Visible = false;
        }
        else if (card.Kind is CardKind.Goto)
            shown.Badge.Set(ForgeStatus.Muted, "Jump", "Double-click to go to " + card.Target, "ArrowRight");
        else if (card.Changes > 0)
            shown.Badge.Set(ForgeStatus.Documented, $"{card.Changes} yours",
                $"{card.Changes} of your changes are at this step. They show above it.", "Edit");
        else
            shown.Badge.Set(ForgeStatus.Muted, "Game", "From the game, locked: your changes go in with a + above a step.", "Lock");
        if (card.Text.Length > 0)
            shown.Body.AddChild(new Label
            {
                Text = card.Text, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore,
                CustomMinimumSize = new Vector2(ForgeUi.Px(CardWidth - 44), 0),
            });
        else
            shown.Body.Visible = false;
        shown.Body.GetParent<Control>().Visible = card.Text.Length > 0;
        return shown;
    }

    /// <summary>Marks a card of the game's flow selected or not (its border and header), as the Blocks cards are.</summary>
    static void Mark(PanelContainer panel, bool selected)
    {
        if (panel is ForgeCard card) card.Selected = selected;
    }

    /// <summary>
    /// The "+" before a step becomes the shared small icon button: an Add icon, no text, a tooltip (the one the editing code
    /// gave it). The menu it opens and what it does are the editing code's.
    /// </summary>
    static void StyleInserts(VBoxContainer box)
    {
        foreach (var child in box.GetChildren())
        {
            if (child is not MenuButton { Text: "+" } insert) continue;
            insert.Text = "";
            insert.Name = "Insert";
            insert.Flat = true;
            insert.Icon = ForgeUi.Icon("Add");
            insert.CustomMinimumSize = new Vector2(ForgeUi.Px(30), ForgeUi.Px(22));
            insert.AddThemeColorOverride("icon_normal_color", ForgeUi.Muted);
            insert.AddThemeColorOverride("icon_hover_color", ForgeUi.Accent);
            insert.AddThemeColorOverride("icon_pressed_color", ForgeUi.Accent);
        }
    }

    /// <summary>
    /// Gives a change of the project's the header of a shared card: its kind (Says, Text balloon, Sets a flag) with the
    /// kind's icon and role colour, and a "Yours" badge; its first line then says only when it applies. Reads the kind
    /// from what the card already says, so it does not depend on how the editing code words it.
    /// </summary>
    static PanelContainer Dress(PanelContainer panel, ConversationChange change)
    {
        if (panel.GetChildCount() == 0 || panel.GetChild(0) is not VBoxContainer inside || inside.GetChildCount() == 0
            || inside.GetChild(0) is not Label first) return panel;
        bool flagOnly = DialogEditing.SetsOnly(change);
        string kind = flagOnly ? "Sets a flag" : first.Text.Contains("text balloon", StringComparison.OrdinalIgnoreCase) ? "Text balloon" : "Says";
        var role = flagOnly ? ForgeRole.Then : ForgeRole.When;
        first.Text = change.When is null ? "Always" : $"While {change.When.Flag} is {(change.When.On ? "on" : "off")}";
        first.Modulate = ForgeUi.Muted;
        var head = new HBoxContainer { Name = "Header", MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        head.AddChild(new TextureRect
        {
            Texture = ForgeUi.Icon(kind == "Text balloon" ? "Notification" : flagOnly ? "Edit" : "Label"), Modulate = ForgeUi.Role(role),
            CustomMinimumSize = new Vector2(ForgeUi.Px(18), ForgeUi.Px(18)), MouseFilter = Control.MouseFilterEnum.Ignore,
            StretchMode = TextureRect.StretchModeEnum.KeepCentered, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        });
        var title = new Label { Text = kind, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        title.AddThemeColorOverride("font_color", ForgeUi.Role(role));
        head.AddChild(title);
        var yours = new ForgeBadge { MouseFilter = Control.MouseFilterEnum.Ignore };
        yours.Set(ForgeStatus.Documented, "Yours", "A change of your project's. Click it to edit it on the right.", "Edit");
        head.AddChild(yours);
        inside.AddChild(head);
        inside.MoveChild(head, 0);
        return panel;
    }

    /// <summary>
    /// Puts a group of the side column in a card with the group's title, and keeps the card shown only while the group is.
    /// The group's own separator and title line (which the card's header now says) are taken out.
    /// </summary>
    static void Carded(VBoxContainer column, Control group, string title)
    {
        int at = group.GetIndex();
        foreach (var child in group.GetChildren())
        {
            if (child is not HSeparator && !(child is Label label && label.Text == title)) continue;
            group.RemoveChild(child);
            child.QueueFree();
        }
        column.RemoveChild(group);
        var card = new ForgeCard(title, editable: false) { Name = title.Replace(' ', '_') };
        card.Body.AddChild(group);
        // The editing code shows and hides the group; the card follows (the group's own flag, so there is no loop).
        card.Visible = group.Visible;
        group.VisibilityChanged += new NotKept(() => card.Visible = group.Visible).Do;
        column.AddChild(card);
        column.MoveChild(card, at);
    }
}
