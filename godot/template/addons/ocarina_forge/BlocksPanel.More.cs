using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Blocks panel's side of trigger areas, time, songs, sounds, Navi, messages and travel, and of the mod's own actors: what
/// their boxes are called, what their lists offer, and the notes about a name the project has not got.
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    static readonly System.Globalization.CultureInfo Plain = System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>The words a new action's boxes show: its name box, then its number box; empty for a box it has not.</summary>
    static (string Name, string NameTip, string Number, string NumberTip) MoreFields(string kind) => kind switch
    {
        "wait" => ("", "", "seconds", $"Seconds of play until the actions under this one: 0.1 to {Blocks.LongestWait.ToString(Plain)}. Conversations, cutscenes, menus and loads do not count."),
        "navi" => ("Navi's line", "One of Navi's own lines: pick one from the list.", "", ""),
        "sound" => ("sound file", "A .wav or .ogg file of your mod, by its path in the mod folder, such as sounds/chime.ogg. Put the file there with the FileSystem dock.",
            "volume", "How loud, in percent: 0 to 200. Empty means 100."),
        "message" => ("", "", "seconds", "How many seconds it shows: 1 to 10. Empty means 3."),
        "travel" => ("map", "The game's name for a map, such as KokiriForest_Child: pick one from the list. Link stands where he starts in that map.", "", ""),
        "talk" => ("conversation's name", "One of this mod's conversations: pick one from the list, or make one with New conversation. It starts where Link is, "
            + "with nobody to talk to, in a map chosen for it there. The actions under this one are done when it is over; if it cannot start, they are not done and the log says why.", "", ""),
        "quest" => ("quest", QuestTip, "", ""),
        "screen" => ("screen", "One of this mod's screens: pick one from the list. To make one, right click in FileSystem, Create New, Screen...",
            "seconds", "How many seconds it stays. Empty: until a rule hides it, or the player closes it."),
        "hud" => ("part", "The whole of the game's own HUD, or a part: pick one from the list. " + GameHud.Limits,
            "seconds", "How many seconds of play it stays hidden. Empty: until a rule shows it again, or the player goes to the title screen."),
        _ => ("", "", "", ""),
    };

    /// <summary>What a text box is for: a line of the log, or a message on the screen.</summary>
    static (string Hint, string Tip) TextWords(string kind) => kind == "message"
        ? ("what the message says", $"Shown at the top of the screen, at most {Blocks.LongestMessage} letters. ")
        : ("what the line says", "");

    /// <summary>What an action does with what it names, in the box a value's change has: a sound is played or stopped, a screen or the game's HUD shown or hidden. Null for any other.</summary>
    static (string Op, string Words)[]? WaysOf(string kind) => kind switch { "sound" => GameBlocks.SoundWays, "screen" => ScreenBlocks.Ways, "hud" => GameHud.Ways, _ => null };

    /// <summary>Makes the choice of <see cref="WaysOf"/>. A sound that is stopped has no volume, and a screen that is hidden no seconds, nor a HUD that is shown again.</summary>
    static void SetWays(ActionView item, BlockAction action)
    {
        if (WaysOf(action.Kind) is not { } ways) return;
        item.Op.Clear();
        foreach (var (_, words) in ways) item.Op.AddItem(words);
        item.Op.Selected = Math.Max(0, Array.FindIndex(ways, entry => entry.Op == action.Op));
        item.Op.TooltipText = action.Kind switch
        {
            "sound" => "Once; or again and again, until a rule stops it or the player goes to the title screen.",
            "hud" => "Your own screens stay where they are. What one of them hides while it is there is not shown again by a rule.",
            _ => "A window takes the controller until it is closed. A HUD piece or a label that is always there can be hidden and shown again.",
        };
        item.Op.Visible = true;
        item.Number.Visible = action.Op is not ("stop" or "hide" or "show");
    }

    static string WayOf(ActionView item, string kind) => WaysOf(kind) is { } ways ? ways[Math.Clamp(item.Op.Selected, 0, ways.Length - 1)].Op : "";

    /// <summary>Gives a new action's name box its list.</summary>
    void AttachMore(ActionView item, BlockAction action, ActionHost host)
    {
        Func<IEnumerable<(string Name, string Note, bool Dim)>>? names = action.Kind switch
        {
            "navi" => () => GameBlocks.NaviLines.Select(line => (line.Name, line.Note, false)),
            "sound" => SoundNames,
            "travel" => () => _data.Maps.Select(map => (map.Name, map.Note, false)),
            "talk" => StartableTalks,
            "screen" => ScreenNames,
            "hud" => HudNames,
            _ => null,
        };
        string list = action.Kind switch { "navi" => "NaviList", "sound" => "SoundList", "talk" => "TalkList", "screen" => "ScreenList", "hud" => "HudList", _ => "MapList" };
        if (names is not null) FlagSuggest.AttachNames(item.Name, list, () => host.Inputs().Concat(names()), () => Try(host.Commit));
    }

    /// <summary>A new trigger's list: the project's trigger areas, its conversations, its screens, the ocarina's songs, or what the game does.</summary>
    void AttachMore(LineEdit box, string arg, Action commit)
    {
        if (arg == "area") FlagSuggest.AttachNames(box, "AreaList", AreaNames, () => Try(commit));
        if (arg == "talk") AttachTalks(box, () => TalkNames().Prepend(("", "any conversation", false)), commit);
        if (arg == "screen") FlagSuggest.AttachNames(box, "ScreenList", () => PressableScreens().Prepend(("", "any screen", false)), () => Try(commit));
        if (arg == "doing")
            FlagSuggest.AttachNames(box, "DoingList", () => GameDoing.All.Select(item => (item.Name, item.Begins, false)).Prepend(("", "any change", false)), () => Try(commit));
        if (arg == "song") FlagSuggest.AttachNames(box, "SongList", SongNames, () => Try(commit), song => GameBlocks.Songs.FirstOrDefault(entry => entry.Name == song).Note ?? "");
    }

    /// <summary>Gives one box of a list of names (<see cref="NameList"/>) what to offer: names of the list's kind, after <paramref name="first"/>.</summary>
    void SuggestNames(LineEdit box, string kind, Func<IEnumerable<(string Name, string Note, bool Dim)>> first, Action chosen)
    {
        if (kind == "flag") FlagSuggest.Attach(box, () => _data.Catalog, chosen, first);
        else if (kind == "item") AttachItems(box, chosen, first);
        else
            FlagSuggest.AttachNames(box, kind switch { "map" => "MapList", "area" => "AreaList", "quest" => "QuestList", "sound" => "SoundList", "screen" => "ScreenList", "hud" => "HudList", _ => "ActorList" }, () => first().Concat(kind switch
            {
                "map" => _data.Maps.Select(map => (map.Name, map.Note, false)), "area" => AreaNames(), "quest" => QuestNames(), "sound" => SoundNames(),
                "screen" => ScreenNames(), "hud" => HudNames(), _ => ActorNames(),
            }), chosen);
    }

    // ---- the names ----

    /// <summary>The actors a box offers: the mod's own first, then the game's.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> ActorNames() => _data.Own.Concat(_data.Actors).Select(actor => (actor.Name, actor.Note, false));

    /// <summary>Those that can deal a hit or take one: the mod's own first, then the game's enemies.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> Fighters() => _data.Own.Concat(_data.Actors.Where(actor => actor.Name.StartsWith("Enemy_", StringComparison.Ordinal)))
        .Select(actor => (actor.Name, actor.Note, false));

    IEnumerable<(string Name, string Note, bool Dim)> AreaNames()
    {
        // (an area is on each of the maps that have one of its name)
        foreach (var area in Areas().GroupBy(area => area.Name).OrderBy(group => group.Key, StringComparer.Ordinal))
            yield return (area.Key, string.Join(", ", area.Select(one => one.Map).Distinct()), false);
    }

    IReadOnlyList<TriggerArea> Areas()
    {
        try { return [.. TriggerAreas.Read(_project)]; }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { return []; }
    }

    static IEnumerable<(string Name, string Note, bool Dim)> DoingNames() => GameDoing.All.Select(item => (item.Name, item.Words, false));

    static IEnumerable<(string Name, string Note, bool Dim)> HudNames() => GameHud.All.Select(part => (part.Name, part.Note, false));

    static IEnumerable<(string Name, string Note, bool Dim)> SongNames() => GameBlocks.Songs.Select(song => (song.Name, song.Note, false));

    IEnumerable<(string Name, string Note, bool Dim)> SoundNames() => GameBlocks.SoundFiles(_project).Select(file => (file, "this mod's", false));

    static IEnumerable<(string Name, string Note, bool Dim)> StateNames() => BlockProperties.OfferedWorldStates.Select(state => (state.Id, state.Listed, false));

    // ---- the notes ----

    /// <summary>A name with a colon that is none of the mod's own actors or objects. (An item's is told apart by the rule's own check.)</summary>
    string? UnknownOwn(string name) => !Blocks.IsOwn(name, out string id) || _data.Own.Any(own => own.Name == ":" + id) || OwnItems.Ids(_project).Contains(id) ? null
        : $"Note: this mod has no actor of its own called {id}, so this never happens. Pick one from the list.";

    /// <summary>An actor that is waited for to be defeated, and that the game has not got.</summary>
    string? NeverFalls(string name) => UnknownActor(name)?.Replace("so nothing would appear", "so it is never defeated", StringComparison.Ordinal);

    /// <summary>An area no map of the project has: it may still be placed, so this is a warning and not an error.</summary>
    string? UnknownArea(string name) => name.Trim().Length == 0 || Blocks.InputOf(name) is not null || Areas().Any(area => area.Name == name.Trim()) ? null
        : $"Note: no map has a trigger area called {name.Trim()}, so Link is never in it. Place one in a map's Actors scene and save the map, or pick one from the list.";

    string? UnknownSound(string file) => file.Trim().Length == 0 || Blocks.InputOf(file) is not null || !GameBlocks.IsSound(file.Trim())
        || System.IO.File.Exists(System.IO.Path.Combine(ModOverlay.Path(_project), file.Trim())) ? null
        : $"Note: this mod has no file {file.Trim()}. Put it in the project's {ModOverlay.Folder} folder, or pick one from the list.";

    /// <summary>What the names of a row's new blocks, and of the mod's own actors in any of its boxes, have to be told about.</summary>
    IEnumerable<string> MoreNotes(BlockRow row, string arg)
    {
        string kind = BlockEvents.For(row.When.Kind).Arg;
        if (kind == "area" && UnknownArea(arg) is { } area) yield return area;
        // (the triggers that need an actor's file say this themselves)
        if (kind == "actor" && row.When.Kind is not ("actor" or "animation" or "died") && UnknownOwn(arg) is { } own) yield return own;
        foreach (var test in Blocks.Tests(row.And))
        {
            if (test.Subject == "area" && UnknownArea(test.Value) is { } inside) yield return inside;
            if (test.Subject == "defeated")
                foreach (string note in Blocks.NamesOf(test.Arg).Select(NeverFalls).OfType<string>()) yield return note;
            if (test.Subject is "hit:source" or "hit:owner" && UnknownOwn(test.Value) is { } dealer) yield return dealer;
        }
    }

    /// <summary>What an action's own name has to be told about.</summary>
    string? MoreNote(BlockAction action, string name) => action.Kind switch
    {
        "sound" => UnknownSound(name),
        "travel" when name.Length > 0 => UnknownMap(name)?.Replace("so this rule would never run", "so Link would stay where he is", StringComparison.Ordinal),
        "actor" => UnknownOwn(name),
        _ => null,
    };
}
