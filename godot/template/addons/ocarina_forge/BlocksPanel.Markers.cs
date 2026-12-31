using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The Blocks panel's side of the markers on the map: where one is, its picture and the words under it.</summary>
public partial class BlocksPanel : HSplitContainer
{
    // ---- the names ----

    /// <summary>The markers the rules put, so that another rule can move one or take it away.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> MarkerNames() => _rows.SelectMany(row => row.Then).Concat(_rules.SelectMany(rule => rule.AllThen))
        .Where(action => action.Kind == MapMarkers.Kind && action.Op != "remove" && action.Name.Trim().Length > 0).GroupBy(action => action.Name.Trim(), StringComparer.Ordinal)
        .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase).Select(group => (group.Key, group.Count() == 1 ? "a rule puts it" : $"{group.Count()} rules put it", false));

    /// <summary>The game's own pictures a marker can have: the map's first, then those of its menus.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> MarkerIcons() => GameIcons.Files(_project).Select(file => (Kind: file.Split('/')[^2], Name: file.GetFile().GetBaseName()))
        .Where(icon => icon.Kind is GameIcons.Map or GameIcons.Menus && !MapMarkers.IsShadow(icon.Name)).OrderBy(icon => icon.Kind == GameIcons.Map ? 0 : 1).ThenBy(icon => icon.Name, StringComparer.Ordinal)
        .Select(icon => (icon.Name, icon.Kind == GameIcons.Map ? "the map's" : "of the game's menus", false));

    /// <summary>What the box says for a picture dragged onto it: one of the game's by its name, one of the project's by its path. (Longshot has no items' pictures for a marker.)</summary>
    string? MarkerIconOf(string path) => !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? null
        : GameIcons.Of(_project, path) is { } icon ? icon.Kind == GameIcons.Items ? null : icon.Name : path;

    // ---- the boxes ----

    /// <summary>Makes the boxes for where a marker is put. One that is taken away has only its name.</summary>
    void AddMarker(ActionView item, BlockAction action, ActionHost host)
    {
        item.Text.Visible = false;
        FlagSuggest.AttachNames(item.Name, "MarkerList", MarkerNames, () => Try(host.Commit));
        if (action.Op == "remove") return;
        string at = action.Which ?? "";
        // Only what this trigger has is offered (one a rule kept from another trigger is shown, and says why it is not complete).
        item.Targets = [.. MapMarkers.PlacesFor(host.Kind).Union([at])];
        item.Which = Choice(item.Targets.Select(id => MapMarkers.Places.FirstOrDefault(place => place.Id == id).Words ?? id), Array.IndexOf(item.Targets, at),
            "Where it is put, once, when the rule runs: it does not go along with an actor or with Link. At a trigger area, it is on each map that has one of that name.");
        item.Which.Name = "MarkerAt";
        bool area = at == "area", actor = Blocks.MarksActor(action);
        if (!area && !actor) return;
        item.Text.Visible = true;
        item.Text.PlaceholderText = area ? "area's name" : at == "nearest" ? "actor type" : "any actor's file";
        item.Text.TooltipText = area ? "One of this mod's trigger areas: pick one from the list, or place one in a map's Actors scene."
            : at == "nearest" ? "The game's name for the actor, such as Enemy_Octorok, or one of your own, such as :Guide: pick one from the list. It has to be there when the rule runs."
            : "Empty: whichever it is. A file, such as Enemy_Wolfos: only when it is one of those.";
        FlagSuggest.AttachNames(item.Text, area ? "AreaList" : "ActorList", () => host.Inputs().Concat(area ? AreaNames() : ActorNames()), () => Try(host.Commit));
    }

    /// <summary>The rows under a marker that is put: the point picked in a map, where it is one, then its picture and its words.</summary>
    void BuildMarker(ForgeCard card, ActionView item, BlockAction action, ActionHost host, int index, bool joinNext)
    {
        if (action.Op == "remove") return;
        if (action.Which == "point")
        {
            var place = action.At ?? new BlockPlace("point");
            var where = new ForgeRow(ForgeRole.Then, "at") { JoinNext = true, Name = $"MarkerPoint{index + 1}" };
            where.Second.AddChild(new Label
            {
                Name = "Picked", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true,
                Text = place.Map.Trim().Length == 0 ? "nothing picked yet" : (place.Label.Length > 0 ? place.Label + " in " : "") + $"{place.Map} ({place.X}, {place.Y}, {place.Z})",
            });
            var use = ForgeUi.Button(ForgeButtonKind.Secondary, "Use the selected", "",
                "Select any node in a map's Actors scene (an actor, or a Marker3D you placed), then press this: its point is used.", "UseSelected");
            use.Pressed += () => Try(() => UseSelected(host, index, "point"));
            where.Second.AddChild(use);
            card.Body.AddChild(where);
        }
        var line = new ForgeRow(ForgeRole.Then, "with") { JoinNext = joinNext, Name = $"MarkerLook{index + 1}" };
        var shown = new TextureRect
        {
            Name = "Picture", CustomMinimumSize = new Vector2(ForgeUi.Px(26), ForgeUi.Px(26)), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        var icon = item.Icon = new LineEdit
        {
            Text = action.Icon ?? "", PlaceholderText = MapMarkers.UsualIcon, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Its picture: one of the game's own by its name, from the list, or a .png of your project, dragged here from FileSystem. Empty: the map's chest.",
        };
        var words = item.Caption = new LineEdit
        {
            Text = action.Caption ?? "", PlaceholderText = "words under it", SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = MapMarkers.LongestCaption,
            TooltipText = $"Shown under the marker on the map of the pause menu, at most {MapMarkers.LongestCaption} letters; not on the minimap, which is too small. Empty: the picture alone.",
        };
        void Show()
        {
            string name = icon.Text.Trim() is { Length: > 0 } typed ? typed : MapMarkers.UsualIcon;
            string? file = MapMarkers.OwnPicture(name) ? name : GameIcons.Find(_project, name);
            shown.Texture = file is not null && ResourceLoader.Exists(file, nameof(Texture2D)) ? GD.Load<Texture2D>(file) : null;
        }
        void Chosen() => Try(() => { host.Commit(); Show(); });
        Show();
        icon.TextChanged += _ => Show();
        FlagSuggest.AttachNames(icon, "MarkerIconList", MarkerIcons, Chosen);
        TakesFile(icon, MarkerIconOf, Chosen);
        line.First.AddChild(shown);
        line.Second.AddChild(icon);
        line.Second.AddChild(words);
        card.Body.AddChild(line);
    }

    /// <summary>A marker's action as its boxes say. Where one that is taken away was is kept, for when it is put again.</summary>
    static BlockAction ReadMarker(ActionView item, BlockAction old)
    {
        var made = old with { Name = item.Name.Text.Trim(), Op = WayOf(item, old.Kind) };
        if (item.Which is not { } which) return made;
        string at = item.Targets[Math.Clamp(which.Selected, 0, item.Targets.Length - 1)];
        return made with
        {
            Which = at,
            // (an area is no actor: what the box had goes with the choice)
            Text = at is "point" or "link" || (at == "area") != (old.Which == "area") ? "" : item.Text.Text.Trim(),
            Icon = item.Icon is { } icon ? icon.Text.Trim() is { Length: > 0 } picture ? picture : null : old.Icon,
            Caption = item.Caption is { } caption ? caption.Text.Trim() is { Length: > 0 } words ? words : null : old.Caption,
        };
    }

    // ---- the notes ----

    /// <summary>What a marker's name, place and picture have to be told about.</summary>
    string? MarkerNote(BlockAction action, string name)
    {
        if (action.Op == "remove")
            return name.Length == 0 || MarkerNames().Any(marker => marker.Name == name) ? null : $"Note: no rule puts a marker called {name}, so nothing is taken away. Pick one from the list.";
        if (action.Which == "area" && UnknownArea(action.Text) is { } area) return area.Replace("so Link is never in it", "so it is not put", StringComparison.Ordinal);
        if (Blocks.MarksActor(action) && action.Text.Trim() is { Length: > 0 } file && UnknownActor(file) is { } actor) return actor.Replace("so nothing would appear", "so it is not put", StringComparison.Ordinal);
        string icon = (action.Icon ?? "").Trim();
        if (icon.Length == 0 || MapMarkers.IconProblem(icon) is not null) return null;
        if (!MapMarkers.OwnPicture(icon))
            return GameIcons.Find(_project, icon) is null && MarkerIcons().Any() ? $"Note: the game has no picture called {icon}, so it is not put. Pick one from the list." : null;
        string disk = ProjectPaths.Disk(_project, icon);
        return !System.IO.File.Exists(disk) ? $"Note: this project has no file {icon}. Pick a picture from the list, or drag one here from FileSystem."
            : GameIcons.Is(disk) ? $"Note: {icon} is not put in the mod: {GameIcons.NotYours}. Pick it from the list by its name." : null;
    }
}
