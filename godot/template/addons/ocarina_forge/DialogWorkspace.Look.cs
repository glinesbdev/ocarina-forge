using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// How a conversation looks, in the shared design language (docs/research/editor-design-language.md): a card of the game's
/// flow is a <see cref="ForgeCard"/> (kind icon and name in the header, a badge for who owns it, a hover and selected
/// border), what the author puts into one is in a frame that says so, and the "+" insert points are small icon buttons.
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
            Edge = card.Altered || card.Replaced ? ForgeUi.Accent with { A = 0.7f } : null,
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
        else if (card.Altered || card.Replaced)
            shown.Badge.Set(ForgeStatus.Documented, "Changed", "A step of the game's with a text or values of yours. Click it to see them on the right.", "Edit");
        else
            shown.Badge.Set(ForgeStatus.Muted, "Game", "A step of the game's. Click it to change its text or what it does on the right.", "Lock");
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

    /// <summary>The frame what an author put in at one place of a conversation of the game's is in.</summary>
    static PanelContainer YoursFrame()
    {
        var frame = new StyleBoxFlat
        {
            BgColor = ForgeUi.Accent with { A = 0.08f }, BorderColor = ForgeUi.Accent with { A = 0.6f },
            ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 6, ContentMarginBottom = 6,
        };
        frame.SetBorderWidthAll(1);
        frame.SetCornerRadiusAll(ForgeUi.Px(ForgeUi.Radius + 2));
        var panel = new PanelContainer { Name = "Yours", SizeFlagsHorizontal = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(ForgeUi.Px(CardWidth), 0) };
        panel.AddThemeStyleboxOverride("panel", frame);
        return panel;
    }
}
