using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// Puts a dock's controls in a scroll container. The editor makes its side column as tall as the tallest dock in it,
/// shown or not, so a tall dock would push the bottom panel, with Output, off the screen.
/// </summary>
public static class DockScroll
{
    /// <summary>The control to add as the dock. It takes the page's name, which the editor shows on the tab.</summary>
    public static ScrollContainer Around(Control page)
    {
        var scroll = new ScrollContainer
        {
            Name = page.Name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        // Where there is room, the page fills the dock and its lists grow as they would without the container.
        page.SizeFlagsHorizontal = page.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        scroll.AddChild(page);
        return scroll;
    }
}
