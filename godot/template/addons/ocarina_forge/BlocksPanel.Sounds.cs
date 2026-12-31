using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Blocks panel's side of sounds: where one comes from, the sounds placed in the maps, those an actor has of its own, and the
/// files that are dragged onto a box from FileSystem.
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    // ---- the names ----

    /// <summary>The sound files a rule can play: the mod's by their paths there, then the project's others.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> SoundNames() =>
        GameBlocks.SoundFiles(_project).Select(file => (file, "in the mod's folder", false)).Concat(_data.SoundFiles().Select(file => (file, "the project's", false)));

    /// <summary>The sounds placed in the maps, each with the maps that have one of its name.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> MapSoundNames() => MapSounds().GroupBy(sound => sound.Name, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
        .Select(group => (group.Key, string.Join(", ", group.Select(sound => sound.Map).Distinct()), false));

    IReadOnlyList<PlacedSound> MapSounds()
    {
        try { return PlacedSounds.Read(_project); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { return []; }
    }

    /// <summary>The mod's own items that do something when Link uses them.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> UsedItemNames()
    {
        var used = OwnItemUse.Ids(_project).Select(id => ":" + id).ToHashSet(StringComparer.Ordinal);
        return ItemNames().Where(item => used.Contains(item.Name));
    }

    /// <summary>The actors whose sounds can be offered: the one named, else those the rule waits for.</summary>
    static IReadOnlyList<string> Makers(string named, IReadOnlyList<string> waited) => named.Trim() is { Length: > 0 } actor ? [actor] : waited;

    static IReadOnlyList<string> ActorsOf(BlockTrigger when) => BlockEvents.For(when.Kind).Arg == "actor" ? Blocks.WaitsFor(when) : [];

    /// <summary>What an actor can be heard making, each once. Null while one of them is still read.</summary>
    IReadOnlyList<ActorKey>? KeysOf(IReadOnlyList<string> actors)
    {
        var all = actors.Select(_data.KeysOf).ToList();
        return all.Contains(null) ? null : [.. all.SelectMany(keys => keys!).DistinctBy(key => key.Key)];
    }

    // ---- the boxes ----

    /// <summary>Makes the boxes for where a sound comes from: everywhere, an actor (and which), or where Link is, and how far it is heard. A sound that is stopped has none.</summary>
    void AddSource(ActionView item, BlockAction action, ActionHost host)
    {
        bool file = action.Kind == "sound";
        item.Text.Visible = false;
        if (file && action.Op == "stop") return;
        string at = action.Which ?? "";
        // Only what this trigger has is offered (one a rule kept from another trigger is shown, and says why it is not complete).
        item.Targets = [.. (file ? SoundBlocks.PlacesFor(host.Kind) : SoundBlocks.ActorsFor(host.Kind)).Union([at])];
        item.Which = Choice(item.Targets.Select(id => SoundBlocks.Places.FirstOrDefault(place => place.Id == id).Words is { } words ? file ? words : words.Replace("from ", "", StringComparison.Ordinal) : id),
            Array.IndexOf(item.Targets, at), file
                ? "Where it is heard from. From an actor, it goes along with it. From where Link is, it stays there as he walks on. One that goes again and again ends as its actor is gone, or as Link leaves the map."
                : "Whose sound it is: the actor the event is about, who dealt the hit, or the one of a file that is nearest to Link.");
        item.Which.Name = "SoundFrom";
        if (Blocks.FromActor(action))
        {
            item.Text.Visible = true;
            item.Text.PlaceholderText = at == "nearest" ? "actor type" : "any actor's file";
            item.Text.TooltipText = at == "nearest" ? "The game's name for the actor, such as Enemy_Octorok, or one of your own, such as :Guide: pick one from the list."
                : "Empty: whichever it is. A file, such as Enemy_Wolfos: only when it is one of those.";
            FlagSuggest.AttachNames(item.Text, "ActorList", () => host.Inputs().Concat(ActorNames()), () => Try(() => { host.Commit(); item.ShowHeard?.Invoke(); }));
        }
        if (file && at.Length > 0)
            item.Within = new LineEdit
            {
                Text = action.Within ?? "", PlaceholderText = $"{SoundBlocks.UsuallyHeard.ToString(Plain)} metres", CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0),
                TooltipText = $"How far away it is still heard, in metres: 1 to {SoundBlocks.FarthestHeard.ToString(Plain)}. Empty means {SoundBlocks.UsuallyHeard.ToString(Plain)}.",
            };
        if (!file) AddKeys(item, action, host);
    }

    /// <summary>The list of an actor's own sounds, and the button to hear the one chosen where the game has a file of it.</summary>
    void AddKeys(ActionView item, BlockAction action, ActionHost host)
    {
        IReadOnlyList<ActorKey>? Keys() => KeysOf(Makers(item.Text.Text, host.Actors()));
        // (asked now, so that they are there when the list is opened)
        Keys();
        var listen = item.Listen = ListenButton.Of("", []);
        void Heard()
        {
            if (!IsInstanceValid(listen)) return;
            var key = Keys()?.FirstOrDefault(key => key.Key == item.Name.Text.Trim());
            listen.Visible = key is { File.Length: > 0 };
            if (key is null || !listen.Visible) return;
            (listen.Words, listen.Streams, listen.Until, listen.Disabled) = (key.Words, [key.File], [0], false);
            if (listen.IsInsideTree()) listen.Renew();
        }
        item.ShowHeard = Heard;
        item.Name.TextChanged += _ => Heard();
        item.Text.TextChanged += _ => Heard();
        FlagSuggest.AttachNames(item.Name, "ActorSoundList", () => (Keys() ?? []).Select(key => (key.Key, key.Words == key.Key ? key.File.Length > 0 ? "can be heard here" : "" : key.Words + (key.File.Length > 0 ? " · can be heard here" : ""), false)),
            () => Try(() => { host.Commit(); Heard(); }), key => Keys()?.FirstOrDefault(one => one.Key == key)?.Words ?? "");
        Heard();
    }

    /// <summary>The boxes of a sound, of a marker on the map or of a prompt, in their order, or null for another action. Those it does not use are there too, hidden: a box in no card is never freed.</summary>
    static Control?[]? SoundBoxes(ActionView item, string kind) => kind switch
    {
        "sound" => [item.Name, item.Op, item.Number, item.Which, item.Text, item.Within, item.Property, item.ArgChoice],
        "actor-sound" => [item.Which, item.Text, item.Name, item.Listen, item.Property, item.ArgChoice, item.Op, item.Number],
        ButtonPrompts.Kind => [item.Op, item.Name, item.Which, item.Text, item.Property, item.ArgChoice, item.Number],
        MapMarkers.Kind => [item.Op, item.Name, item.Which, item.Text, item.Property, item.ArgChoice, item.Number],
        _ => null,
    };

    /// <summary>A sound's action as its boxes say. What a sound that is stopped came from is kept, for when it is played again.</summary>
    static BlockAction ReadSound(ActionView item, BlockAction old)
    {
        string op = WayOf(item, old.Kind);
        var made = old with { Name = item.Name.Text.Trim(), Number = item.Number.Text.Trim(), Op = op };
        if (item.Which is not { } which) return made;
        string at = item.Targets[Math.Clamp(which.Selected, 0, item.Targets.Length - 1)];
        return made with
        {
            Which = at.Length > 0 ? at : null,
            Text = at is "event" or "dealer" or "nearest" ? item.Text.Text.Trim() : "",
            Within = old.Kind != "sound" || at.Length == 0 ? null : item.Within is { } far ? far.Text.Trim() is { Length: > 0 } metres ? metres : null : old.Within,
        };
    }

    // ---- dragging ----

    /// <summary>Has a box take a file that is dragged onto it from FileSystem.</summary>
    /// <param name="take">What the box says for a file (<c>res://</c>), or null for one it does not take.</param>
    static void TakesFile(LineEdit box, Func<string, string?> take, Action chosen)
    {
        string? Taken(Variant data)
        {
            if (data.VariantType != Variant.Type.Dictionary || data.AsGodotDictionary() is not { } dragged || !dragged.GetValueOrDefault("type").AsString().StartsWith("files", StringComparison.Ordinal)) return null;
            return dragged.GetValueOrDefault("files").AsStringArray() is [var file] ? take(file) : null;
        }
        // (text that is dragged is the box's own to take, as ever)
        box.SetDragForwarding(default, Callable.From<Vector2, Variant, bool>((_, data) => Taken(data) is not null), Callable.From<Vector2, Variant>((_, data) =>
        {
            if (Taken(data) is not { } name) return;
            box.Text = name;
            box.CaretColumn = name.Length;
            chosen();
        }));
    }

    static string? SoundOf(string path) => PlacedSounds.NotPlayed(path) is null ? Blocks.SoundBox(path) : null;

    static string? ItemOf(string path) => path.StartsWith($"res://{OwnItems.Folder}/", StringComparison.Ordinal) && path.EndsWith("/" + OwnItems.File, StringComparison.Ordinal)
        && path[$"res://{OwnItems.Folder}/".Length..^(OwnItems.File.Length + 1)] is var id && !id.Contains('/') ? ":" + id : null;

    // ---- the notes ----

    string? UnknownSound(string file)
    {
        file = file.Trim();
        if (file.Length == 0 || Blocks.InputOf(file) is not null) return null;
        if (file.StartsWith("res://", StringComparison.Ordinal))
            return System.IO.File.Exists(OwnMusic.Disk(_project, file)) ? null : $"Note: this project has no file {file}. Pick a sound from the list, or drag one here from FileSystem.";
        return !GameBlocks.IsSound(file) || System.IO.File.Exists(System.IO.Path.Combine(ModOverlay.Path(_project), file)) ? null
            : $"Note: this mod has no file {file}. Pick a sound from the list, or drag one here from FileSystem.";
    }

    /// <summary>A sound no map of the project has: it may still be placed, so this is a warning and not an error.</summary>
    string? UnknownMapSound(string name) => name.Trim().Length == 0 || Blocks.InputOf(name) is not null || MapSounds().Any(sound => sound.Name == name.Trim()) ? null
        : $"Note: no map has a sound called {name.Trim()}, so nothing is heard. Open a map, choose Add sound and save the map, or pick one from the list.";

    /// <summary>What the file and the actor of a sound have to be told about.</summary>
    string? SoundNote(BlockAction action, string name, BlockTrigger? when)
    {
        if (action.Kind == "sound" && UnknownSound(name) is { } file) return file;
        if (!Blocks.FromActor(action)) return null;
        if (action.Text.Trim() is { Length: > 0 } actor && UnknownActor(actor) is { } gone) return gone.Replace("so nothing would appear", "so nothing is heard", StringComparison.Ordinal);
        if (action.Kind != "actor-sound" || name.Length == 0) return null;
        var makers = Makers(action.Text, when is null ? [] : ActorsOf(when));
        return makers.Count == 0 || KeysOf(makers) is not { } keys || keys.Any(key => key.Key == name) ? null
            : keys.Count == 0 ? $"Note: {string.Join(", ", makers)} has no sounds of its own in the game, so nothing is heard."
            : $"Note: {string.Join(", ", makers)} has no sound called {name}, so nothing is heard. Pick one from the list.";
    }
}
