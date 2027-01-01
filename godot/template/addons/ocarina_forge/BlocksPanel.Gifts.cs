using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The Blocks panel's side of what a rule gives to Link: the tick that has it shown where the game does not, and the screen that shows it.</summary>
public partial class BlocksPanel : HSplitContainer
{
    /// <summary>What the screen that shows what was given is called when a tick makes it.</summary>
    const string GivenScreen = "Given";

    const string GameShowsIt = "The game shows this one over Link as he gets it, with how many he has now.";

    /// <summary>What the last change did for a gift, said once under the cards.</summary>
    string _giftSaid = "";

    /// <summary>The tick of an action that gives something. It is there only while the game does not show what its box names.</summary>
    CheckBox GiftTick(BlockAction action, ActionHost host)
    {
        var tick = new CheckBox { Name = "ShowGiven", Text = "show it", ButtonPressed = action.Show == true, TooltipText = "The game shows nothing as Link gets this. On, the player sees its picture and its name over him, once he has it. "
            + $"It is a screen of your mod, which this makes if there is none: {OwnScreens.Folder}/{GivenScreen}.tscn, to change as you like." };
        tick.FocusEntered += () => host.Focus();
        tick.Toggled += _ => Try(host.Commit);
        return tick;
    }

    /// <summary>A gift with its tick as it is now. One whose item has just been chosen has it from the start.</summary>
    BlockAction WithTick(BlockAction made, BlockAction was, ActionView item)
    {
        if (!Blocks.GivesItem(made)) return made;
        // (one that never was ticked is no "no": its author was not asked)
        bool? said = !Blocks.GivesItem(was) || item.Show is not { } tick ? null : tick.ButtonPressed ? true : was.Show is null ? null : false;
        return Blocks.WithGiftShown(made with { Show = said }, was, _data.Gifts);
    }

    /// <summary>Makes the screen for a gift that was not shown before, when the mod has none, and says so. A change is kept only after this, so that the rule's script finds it.</summary>
    void ShowNewGifts(IEnumerable<BlockAction> before, IEnumerable<BlockAction> after)
    {
        var shown = after.Where(Blocks.ShowsGiven).ToList();
        if (shown.Count <= before.Count(Blocks.ShowsGiven)) return;
        string? made = MakeScreen(GivenScreen, "given", screen => screen.ByGiving, "shows what is given to Link");
        _giftSaid = $"\n\"show it\" is on: the game has no picture for such a gift, so {(made is null ? "a screen of your mod shows it" : $"{made}, just made, does")}.";
    }

    string TakeGiftSaid()
    {
        string said = _giftSaid;
        _giftSaid = "";
        return said;
    }

    /// <summary>The ticks as the rules have them now, each there only for what the game does not show.</summary>
    void ShowGiftTicks()
    {
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) ShowGiftTicks(_views[i].Actions, _rows[i].Then);
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) ShowGiftTicks(_ruleViews[j].Actions, _rules[j].AllThen);
    }

    void ShowGiftTicks(List<ActionView> views, IReadOnlyList<BlockAction> then)
    {
        for (int k = 0; k < views.Count && k < then.Count; k++)
        {
            if (!Blocks.GivesItem(then[k]) || views[k].Show is not { } tick) continue;
            tick.Visible = Blocks.CanShowGiven(then[k], _data.Gifts);
            tick.SetPressedNoSignal(then[k].Show == true);
            views[k].Name.TooltipText = _data.Gifts?.Shows(then[k].Name) == true ? GameShowsIt : views[k].NameTip;
        }
    }
}
