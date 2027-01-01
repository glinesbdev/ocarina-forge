using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The actions of a card in the Blocks panel: drawing them, reading their boxes, and where a spawn appears.
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    sealed class ActionView
    {
        /// <summary>The action (log, change, make appear), the value a change changes, a world state's choice, and how it changes.</summary>
        public OptionButton Kind = null!, Property = null!, ArgChoice = null!, Op = null!;
        /// <summary>The changes the Op choice offers, in its order (a flag's follow its kind: a switch true or false, a counter a number).</summary>
        public string[] Ops = [];
        public LineEdit Text = null!, Name = null!, Number = null!;
        /// <summary>A spawn's place: its kind, side of Link and metres, the picked point, and which way it faces; null otherwise.</summary>
        public OptionButton? Place, Side, Facing;
        /// <summary>An actor change's target (which actors it changes, in <see cref="Targets"/>' order) and its metres for "near"; null otherwise.</summary>
        public OptionButton? Which;
        public LineEdit? Within;
        public string[] Targets = [];
        public LineEdit? Distance;
        /// <summary>Whether what it takes from Link or gives to him is shown; null for an action that does neither.</summary>
        public CheckBox? Show;
        /// <summary>What the name box says of itself, for when the game does not show what it names.</summary>
        public string NameTip = "";
        /// <summary>Plays one of an actor's own sounds, and what shows the button for the one the box names; null for another action.</summary>
        public ListenButton? Listen;
        public Action? ShowHeard;
        /// <summary>A marker's picture and the words under it; null for another action.</summary>
        public LineEdit? Icon, Caption;
        public ForgeButton Remove = null!;
        /// <summary>Shows again the quest and step its boxes hold; null for another action.</summary>
        public Action? ShowQuest;
        /// <summary>Under an action that runs a function: a row for each of its inputs, with the box of the value given.</summary>
        public VBoxContainer? Given;
        public List<(string Name, LineEdit Value, string? List)> Inputs = [];
        /// <summary>Whether another action follows, which the thin line goes on to.</summary>
        public bool More;
    }

    /// <summary>
    /// What a list of actions belongs to: a row, or a damage rule's other actions. Its trigger (for the log's holes), and how
    /// its card changes them (read from the boxes, changed, kept with an undo step and drawn again), keeps, previews and is selected.
    /// </summary>
    sealed class ActionHost
    {
        public string Kind = "";
        public Action<Func<List<BlockAction>, List<BlockAction>>> Change = null!;
        public Action Commit = null!, Preview = null!, Focus = null!;
        /// <summary>What a function's boxes can hold in place of a value: its inputs, as <c>{amount}</c>. None for a rule.</summary>
        public Func<IEnumerable<(string Name, string Note, bool Dim)>> Inputs = () => [];
        /// <summary>The actors its trigger waits for by name; none where it waits for any, or for something else.</summary>
        public Func<IReadOnlyList<string>> Actors = () => [];
    }

    /// <summary>The words a field shows for a kind of action: its placeholder and tooltip.</summary>
    static (string Name, string NameTip, string Number, string NumberTip) Fields(string kind) => kind switch
    {
        "spawn" => ("actor type", "The game's name for the actor, such as Enemy_Octorok: pick one from the list (enemies, characters, animals, objects, chests, items, weapons).", "", ""),
        "cutscene" => ("cutscene's name", "One of this mod's cutscenes: pick one from the list, or make one in the Cutscenes tab.", "", ""),
        "run" => ("function's name", "One of this mod's functions: pick one from the list, or make one with Add a function.", "", ""),
        _ => MoreFields(kind),
    };

    /// <summary>
    /// The rows under an action that runs a function, one for each of its inputs. Drawn on their own, so that another function,
    /// or an input that has another name, changes them and not the whole card.
    /// </summary>
    void DrawGiven(ActionView item, BlockAction action, ActionHost host)
    {
        if (item.Given is not { } box) return;
        // (a box that loses the focus by being taken away has nothing to keep)
        bool building = _building;
        _building = true;
        foreach (var child in box.GetChildren())
        {
            box.RemoveChild(child);
            child.QueueFree();
        }
        _building = building;
        item.Inputs.Clear();
        var function = Blocks.FunctionOf(_rows, action.Name);
        box.Visible = function?.AllInputs.Count > 0;
        foreach (var input in function?.AllInputs ?? [])
        {
            string name = input.Name.Trim();
            var line = new ForgeRow(ForgeRole.Then, "with") { JoinNext = true };
            var called = new Label { Text = name, VerticalAlignment = VerticalAlignment.Center };
            line.First.AddChild(called);
            var uses = Blocks.UsesOf(function!, name, _rows);
            var use = uses.FirstOrDefault();
            string given = action.Inputs?.GetValueOrDefault(input.Name) ?? "";
            string? list = input.List is null ? null : Blocks.ListKinds.FirstOrDefault(kind => kind.Kind == input.List).One ?? "a name";
            string hint = input.Value.Trim().Length > 0 ? $"{input.Value.Trim()}, if left empty" : list ?? (use?.Number == true ? "a number" : "a value");
            string tip = $"What {name} is when this runs {function!.When.Arg.Trim()}: {(list is null ? "a value" : "a name in each box, with the + for one more")}, or one read then, such as what the "
                + "rule's event brought. Type { to see those that fit.";
            // (what the function uses it for says what to offer, after the inputs of the function this card is)
            Func<IEnumerable<(string, string, bool)>> names = use?.Kind switch
            {
                "flag" => () => _data.Catalog.Flags.Select(flag => (flag.Name, $"{flag.Kind} · {flag.Group}", !flag.Listenable)),
                "item" => ItemNames,
                "actor" => ActorNames,
                "area" => AreaNames,
                "sound" => SoundNames,
                "map-sound" => MapSoundNames,
                "world" => StateNames,
                "navi" => () => GameBlocks.NaviLines.Select(entry => (entry.Name, entry.Note, false)),
                "map" => () => _data.Maps.Select(entry => (entry.Name, entry.Note, false)),
                "age" => () => [("child", "young Link", false), ("adult", "Link seven years later", false)],
                "doing" => DoingNames,
                "cutscene" => CutsceneNames,
                "talk" => StartableTalks,
                "quest" => QuestNames,
                "screen" => ScreenNames,
                "hud" => HudNames,
                "worn" => () => GearNames("link:" + use.Of).Concat(BlockValues.WearableFor("link:" + use.Of).Select(entry => (entry.Name, entry.Note, false))),
                _ => () => [],
            };
            void Suggest(LineEdit edit, Action chosen) => FlagSuggest.AttachNames(edit, "GivenList",
                () => host.Inputs().Concat(Blocks.LiveFor(host.Kind, uses).Select(live => ("{" + live.Hole + "}", live.Words, false))).Concat(names()), chosen);
            var several = list is null ? null : new NameList(given, hint, tip, Suggest);
            var value = several?.Store ?? new LineEdit { Text = given, Name = "Given", SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = hint, TooltipText = tip };
            if (several is null) Suggest(value, () => Try(host.Commit));
            line.Second.AddChild(several ?? (Control)value);
            if (several is not null) line.KeepAtTop(several.First);
            box.AddChild(line);
            item.Inputs.Add((input.Name, value, input.List));
            line.JoinNext = item.More || item.Inputs.Count < function.AllInputs.Count;
            WireBox(value, host.Commit, host.Preview, host.Focus);
        }
    }

    /// <summary>Draws a list of actions on a card (a row's, or a damage rule's other actions), each wired to what it belongs to.</summary>
    void BuildActions(ForgeCard card, List<ActionView> views, IReadOnlyList<BlockAction> then, ActionHost host, string first)
    {
        for (int k = 0; k < then.Count; k++)
        {
            var action = then[k];
            var line = new ForgeRow(ForgeRole.Then, k == 0 ? first : "Also") { JoinNext = k < then.Count - 1 };
            // A change of a value (Link's hearts, a flag, an item, an actor, a world state) is one action over the catalog.
            var value = BlockValues.ValueOf(action);
            bool change = value is not null, world = value?.Arg == ValueArg.WorldState;
            string arg = change ? BlockValues.ArgOf(action) : "", how = change ? BlockValues.OpOf(action) : "";
            var (nameHint, nameTip, numberHint, numberTip) = value is { } of
                ? (of.Arg is ValueArg.Flag or ValueArg.Item or ValueArg.Actor ? of.ArgHint : "", of.ArgTip, of.NumberHint, of.NumberTip)
                : Fields(action.Kind);
            string[] ops = value?.ChangeOps ?? [];
            if (value?.Arg == ValueArg.Flag)
            {
                // A switch is set true or false, a counter to a number, as the game's list says of the named flag.
                ops = BlockValues.FlagOps(_data.Catalog.Flags.FirstOrDefault(flag => flag.Name == arg)?.Kind);
                if (!ops.Contains(how)) how = ops[0] == "set" ? "set" : how is "set" or "add" or "sub" ? ops[0] : how;
                if (how is "true" or "false") numberHint = "";
            }
            // Link's equipment: put on what is named, or take off, which names nothing.
            bool equips = value is not null && BlockValues.SlotOf(value.Id) is not null;
            if (equips) (nameHint, nameTip) = how == "off" ? ("", "") : (value!.ArgHint, value.ArgTip);
            string api = Blocks.ActionKinds.FirstOrDefault(entry => entry.Kind == action.Kind).Block?.Api ?? "";
            var offered = BlockProperties.OfferedWorldStates;
            var item = new ActionView
            {
                Kind = Choice(Blocks.ActionChoices.Select(entry => entry.Words), Blocks.ChoiceOf(action), api),
                Property = Choice(BlockValues.Changeable.Select(entry => entry.Words), Math.Max(0, Array.IndexOf(BlockValues.Changeable, value)),
                    Blocks.StatusOf(action)?.Note ?? "What to change."),
                // (a state that is not offered, kept by an older rule, shows none chosen and is kept as it is)
                ArgChoice = Choice(offered.Select(entry => entry.Listed), world ? Array.FindIndex(offered, entry => entry.Id == arg) : 0,
                    BlockProperties.World(arg)?.Note ?? Blocks.ChangeWorld.Note),
                Op = Choice(ops.Select(op => BlockValues.ChangeWords(value!, op)), Math.Max(0, Array.IndexOf(ops, how)),
                    equips ? "Put it on only if Link has it, give it to him first if he does not, or take off what he wears there."
                        : "Set it, or change it from what it is when the rule runs."),
                Text = new LineEdit
                {
                    Text = action.Text, PlaceholderText = TextWords(action.Kind).Hint, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    TooltipText = TextWords(action.Kind).Tip + "What stands in braces is filled in: " + string.Join(", ", Blocks.AllHolesOf(host.Kind).Select(hole => "{" + hole + "}"))
                        + ". The trigger's own come from what happened; the others are read when the line is written.",
                    Visible = Blocks.HasText(action),
                },
                Name = new LineEdit
                {
                    Text = change ? arg : action.Name, PlaceholderText = nameHint, TooltipText = nameTip, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    Visible = nameHint.Length > 0,
                },
                Number = new LineEdit
                {
                    Text = action.Number, PlaceholderText = numberHint, TooltipText = numberTip,
                    CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0), Visible = numberHint.Length > 0,
                },
                Remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this away", "RemoveAction"),
                Ops = ops,
            };
            item.Property.Visible = item.Op.Visible = change;
            if (action.Kind == "spawn")
            {
                // How many it makes: as many as asked, or at most a number at a time or in all (the number box then shows).
                var limits = Blocks.SpawnLimits;
                item.Op.Clear();
                foreach (var (_, words) in limits) item.Op.AddItem(words);
                item.Op.Selected = Math.Max(0, Array.FindIndex(limits, entry => entry.Op == action.Op));
                item.Op.TooltipText = "Each time the rule runs it makes one more. At a time: no more while that many this action made are "
                    + "still there (one defeated, or gone with its map, makes room). In all: no more after that many, until the mod starts again.";
                item.Op.Visible = true;
                item.Number.PlaceholderText = "how many";
                item.Number.TooltipText = $"A whole number from 1 to {Blocks.MostSpawned} (a mod has at most {Blocks.MostSpawned} actors it made at once).";
                item.Number.Visible = action.Op.Length > 0;
            }
            SetWays(item, action);
            item.ArgChoice.Visible = world;
            if (value?.Arg == ValueArg.Actor)
            {
                // Which actors: every one of a file, the event's own, who dealt the hit, the nearest to Link, or those near him.
                // Only what this trigger has is offered (one a rule kept from another trigger is shown, and says why it is not complete).
                string target = action.Which is { Length: > 0 } which ? which : "every";
                item.Targets = [.. Blocks.TargetsFor(host.Kind).Union([target])];
                item.Which = Choice(item.Targets.Select(id => Blocks.ActorTargets.FirstOrDefault(entry => entry.Id == id).Words ?? id),
                    Math.Max(0, Array.IndexOf(item.Targets, target)),
                    "Which actors it changes: every one of the file that is there, the actor the event is about, who dealt the hit "
                    + "(never Link), the one of the file nearest Link, or each of the file within some metres of him.");
                item.Within = new LineEdit
                {
                    Text = action.Within ?? "10", PlaceholderText = "metres", CustomMinimumSize = new Vector2(ForgeUi.Px(80), 0),
                    TooltipText = $"How far from Link, in metres (0.5 to {Blocks.FarthestNear.ToString(System.Globalization.CultureInfo.InvariantCulture)}).",
                    Visible = target == "near",
                };
                if (target is "event" or "dealer")
                {
                    item.Name.PlaceholderText = "any actor's file";
                    item.Name.TooltipText = "Empty: whichever it is. A file, such as Enemy_Wolfos: only when it is one of those.";
                }
            }
            if (action.Kind is "sound" or "actor-sound") AddSource(item, action, host);
            if (action.Kind == MapMarkers.Kind) AddMarker(item, action, host);
            if (action.Kind == ButtonPrompts.Kind) AddPrompt(item, action, host);
            if (Blocks.CanShowTaken(action))
            {
                item.Show = new CheckBox { Name = "ShowTaken", Text = "show it", ButtonPressed = action.Show == true, TooltipText = "The player sees what was taken, how many and how many are left, as the game shows what Link gets. "
                    + $"It is a screen of your mod, which this makes if there is none: {OwnScreens.Folder}/{TakenScreen}.tscn, to change as you like." };
                item.Show.FocusEntered += () => host.Focus();
                item.Show.Toggled += on => Try(() =>
                {
                    if (on) MakeTakenScreen();
                    host.Commit();
                });
            }
            else if (Blocks.GivesItem(action)) (item.Show, item.NameTip) = (GiftTick(action, host), item.Name.TooltipText);
            // "change [an actor's health] [of every] [Enemy_Octorok] [decrease by] [1]": the value, which, what it is of, how, how much.
            line.First.AddChild(item.Kind);
            // ("change [Link's shield] [put on, if he has it] [Weapon_Shield_Hylian]": how comes before what.)
            foreach (var control in equips ? new Control?[] { item.Property, item.ArgChoice, item.Op, item.Name, item.Text, item.Number, item.Show }
                : SoundBoxes(item, action.Kind) ?? [item.Property, item.ArgChoice, item.Which, item.Name, item.Within, item.Op, item.Text, item.Number, item.Show])
                if (control is not null) line.Second.AddChild(control);
            var copy = CopyButton("Duplicate this action", "CopyAction");
            copy.Disabled = then.Count >= Blocks.MostActions;
            line.Tools.AddChild(copy);
            line.Tools.AddChild(item.Remove);
            card.Body.AddChild(line);
            views.Add(item);
            int index = k;
            if (action.Kind == "run")
            {
                item.Given = new VBoxContainer { Name = $"Given{k + 1}" };
                card.Body.AddChild(item.Given);
                item.More = k < then.Count - 1;
                DrawGiven(item, action, host);
                if (item.Inputs.Count > 0) line.JoinNext = true;
            }
            if (action.Kind == MapMarkers.Kind) BuildMarker(card, item, action, host, index, k < then.Count - 1);
            if (action.Kind == "spawn") BuildPlace(card, item, host, index, action.At ?? new BlockPlace(), k < then.Count - 1);
            // The name box offers what the value is of: the game's flags, its items, or the actors that have what changes.
            switch (value?.Arg)
            {
                // (a flag picked may be a switch or a counter: the card is drawn again with its changes)
                case ValueArg.Flag: FlagSuggest.Attach(item.Name, () => _data.Catalog, () => Try(() => host.Change(list => list)), host.Inputs); break;
                case ValueArg.Item: AttachItems(item.Name, host.Commit, host.Inputs); break;
                case ValueArg.Actor:
                    string property = action.Text;
                    FlagSuggest.AttachNames(item.Name, "ActorList", () => host.Inputs().Concat(_data.ActorsWith(property, own: true).Select(entry => (entry.Name, entry.Note, false))), () => Try(host.Commit));
                    break;
                default:
                    if (equips) AttachWearable(item.Name, value!.Id, host.Commit, host.Inputs);
                    if (action.Kind == "spawn")
                        FlagSuggest.AttachNames(item.Name, "ActorList", () => host.Inputs().Concat(ActorNames()), () => Try(host.Commit));
                    AttachMore(item, action, host);
                    if (action.Kind == "quest") item.ShowQuest = PickQuest(item.Name, item.Text, StepChoice.MovesTo, host.Inputs, host.Commit, host.Focus);
                    if (action.Kind == "cutscene")
                        FlagSuggest.AttachNames(item.Name, "CutsceneList", () => host.Inputs().Concat(CutsceneNames()), () => Try(host.Commit));
                    if (action.Kind == "run")
                        FlagSuggest.AttachNames(item.Name, "FunctionList", () => Blocks.FunctionsOf(_rows)
                            .Select(row => (row.When.Arg.Trim(), string.Join(", then ", Blocks.PhrasesOf(row)), false)), () => Try(host.Commit));
                    break;
            }
            item.Kind.ItemSelected += chosen => Try(() => host.Change(list =>
                [.. list.Select((entry, idx) => idx == index ? Blocks.NewAction(Blocks.ActionChoices[(int)chosen].Kind, host.Kind) : entry)]));
            // Another value takes other names, changes and amounts: draw the card again. What it is of stays when it is the same kind of thing.
            item.Property.ItemSelected += chosen => Try(() => host.Change(list =>
                [.. list.Select((entry, idx) =>
                    {
                        if (idx != index) return entry;
                        var next = BlockValues.Changeable[(int)chosen];
                        var made = BlockValues.NewChange(next.Id);
                        string had = BlockValues.ArgOf(entry);
                        var kept = value is { } was && was.Arg == next.Arg && next.Arg != ValueArg.None && had.Length > 0
                            ? BlockValues.Change(next.Id, had, next.ChangeOps[0], made.Number)
                            : made;
                        if (Blocks.CanShowTaken(kept)) kept = kept with { Show = entry.Show };
                        return next.Arg == ValueArg.Actor && value?.Arg == ValueArg.Actor ? kept with { Which = entry.Which, Within = entry.Within } : kept;
                    })]));
            item.ArgChoice.ItemSelected += _ => Try(host.Commit);
            // (another target shows or hides the metres and makes the file optional: the card is drawn again)
            if (item.Which is { } whichChoice) { whichChoice.ItemSelected += _ => Try(() => host.Change(list => list)); whichChoice.FocusEntered += () => host.Focus(); }
            // A flag's number box shows not for true and false, a spawn's only with a limit, a sound's not to stop it, a screen's not to hide it, the HUD's not to show it, a marker taken away and a prompt hidden have only their names, and only what is taken can be shown: draw the card again when that changes.
            if (value is { Arg: ValueArg.Flag or ValueArg.Item } or { Id: "link:rupees" } || equips || action.Kind is "spawn" or "sound" or "screen" or "hud" or MapMarkers.Kind or ButtonPrompts.Kind) item.Op.ItemSelected += _ => Try(() => host.Change(list => list));
            else item.Op.ItemSelected += _ => Try(host.Commit);
            item.ArgChoice.FocusEntered += () => host.Focus();
            item.Op.FocusEntered += () => host.Focus();
            item.Property.FocusEntered += () => host.Focus();
            copy.Pressed += () => Try(() => host.Change(list => [.. list.Take(index + 1), .. list.Skip(index)]));
            item.Remove.Pressed += () => Try(() => host.Change(list => [.. list.Where((_, idx) => idx != index)]));
            foreach (var edit in new[] { item.Number, item.Within }.OfType<LineEdit>())
                if (host.Inputs().Any()) FlagSuggest.AttachNames(edit, "InputList", host.Inputs, () => Try(host.Commit));
            foreach (var edit in new[] { item.Text, item.Name, item.Number, item.Within, item.Icon, item.Caption }.OfType<LineEdit>())
            {
                edit.TextSubmitted += _ => Try(host.Commit);
                edit.FocusExited += () => Try(host.Commit);
                edit.TextChanged += _ => Try(host.Preview);
                edit.FocusEntered += () => host.Focus();
            }
        }
    }

    /// <summary>A row's actions: changed, kept and drawn as the row.</summary>
    ActionHost RowHost(int at) => new()
    {
        Kind = _rows[at].When.Kind,
        Change = make => ChangeRow(at, _ => { var now = Read(at); return now with { Then = make(now.Then) }; }),
        Commit = () => Commit(at), Preview = () => Preview(at), Focus = () => Select(at), Inputs = () => InputNames(at),
        Actors = () => at < _rows.Count ? ActorsOf(_rows[at].When) : [],
    };

    /// <summary>The actions as their boxes say now, against the ones kept (what kind each is).</summary>
    List<BlockAction> ReadActions(List<ActionView> views, IReadOnlyList<BlockAction> old)
    {
        var then = new List<BlockAction>();
        for (int k = 0; k < views.Count && k < old.Count; k++)
        {
            var item = views[k];
            if (old[k].Kind == "spawn")
            {
                var was = old[k].At ?? new BlockPlace();
                string limit = Blocks.SpawnLimits[Math.Clamp(item.Op.Selected, 0, Blocks.SpawnLimits.Length - 1)].Op;
                string most = limit.Length == 0 ? "" : item.Number.Text.Trim() is { Length: > 0 } typed ? typed : "1";
                then.Add(new BlockAction("spawn", "", item.Name.Text.Trim(), most, limit, was with
                {
                    Side = item.Side is { } side ? Blocks.Sides[Math.Clamp(side.Selected, 0, Blocks.Sides.Length - 1)].Id : was.Side,
                    Distance = item.Distance?.Text.Trim() ?? was.Distance,
                    Facing = item.Facing is { } facing ? Blocks.Facings[Math.Clamp(facing.Selected, 0, Blocks.Facings.Length - 1)].Id : was.Facing,
                }));
                continue;
            }
            if (BlockValues.ValueOf(old[k]) is { } changed)
            {
                var offered = BlockProperties.OfferedWorldStates;
                string arg = changed.Arg != ValueArg.WorldState ? item.Name.Text.Trim()
                    : item.ArgChoice.Selected < 0 ? BlockValues.ArgOf(old[k]) // (a state not offered, kept as the rule had it)
                    : offered[Math.Clamp(item.ArgChoice.Selected, 0, offered.Length - 1)].Id;
                var made = BlockValues.Change(changed.Id, arg, item.Ops[Math.Clamp(item.Op.Selected, 0, item.Ops.Length - 1)],
                    item.Number.Text.Trim());
                // (a change that gives and one that takes are drawn apart: a tick is kept only for what still takes)
                if (item.Show?.ButtonPressed == true && Blocks.CanShowTaken(made) && !Blocks.GivesItem(old[k])) made = made with { Show = true };
                made = WithTick(made, old[k], item);
                if (changed.Arg == ValueArg.Actor)
                {
                    // (every actor of a file is kept as no target, so a rule that never chose one is the same file it was)
                    string target = item.Which is { } which && item.Targets.Length > 0
                        ? item.Targets[Math.Clamp(which.Selected, 0, item.Targets.Length - 1)] : old[k].Which ?? "every";
                    made = made with
                    {
                        Which = target == "every" ? null : target,
                        Within = target == "near" ? item.Within?.Text.Trim() ?? old[k].Within : null,
                    };
                }
                then.Add(made);
                continue;
            }
            if (old[k].Kind == "run")
            {
                // (a name that is no function's yet has no boxes: what the action gave is kept for when it is one again)
                var given = item.Inputs.Count == 0 ? old[k].Inputs
                    : item.Inputs.Where(input => input.Value.Text.Trim().Length > 0).GroupBy(input => input.Name).ToDictionary(group => group.Key, group => group.First().Value.Text.Trim());
                then.Add(new BlockAction("run", Name: item.Name.Text.Trim(), Inputs: given is { Count: 0 } ? null : given));
                continue;
            }
            if (old[k].Kind is "sound" or "actor-sound")
            {
                then.Add(ReadSound(item, old[k]));
                continue;
            }
            if (old[k].Kind == MapMarkers.Kind)
            {
                then.Add(ReadMarker(item, old[k]));
                continue;
            }
            if (old[k].Kind == ButtonPrompts.Kind)
            {
                then.Add(ReadPrompt(item, old[k]));
                continue;
            }
            then.Add(new BlockAction(old[k].Kind, item.Text.Text, item.Name.Text.Trim(), item.Number.Text.Trim(), WayOf(item, old[k].Kind)));
        }
        return then;
    }

    void ShowAllRuns()
    {
        for (int i = 0; i < _views.Count && i < _rows.Count; i++) ShowRuns(_views[i].Actions, _rows[i].Then, RowHost(i));
        for (int j = 0; j < _ruleViews.Count && j < _rules.Count; j++) ShowRuns(_ruleViews[j].Actions, _rules[j].AllThen, RuleHost(j));
    }

    /// <summary>The actions that run a function, as the function is now: its name, and a row for each of its inputs.</summary>
    void ShowRuns(List<ActionView> views, IReadOnlyList<BlockAction> then, ActionHost host)
    {
        for (int k = 0; k < views.Count && k < then.Count; k++)
        {
            if (then[k].Kind != "run") continue;
            Put(views[k].Name, then[k].Name);
            var inputs = Blocks.FunctionOf(_rows, then[k].Name)?.AllInputs ?? [];
            if (!inputs.Select(input => (input.Name, input.List)).SequenceEqual(views[k].Inputs.Select(input => (input.Name, input.List)))) DrawGiven(views[k], then[k], host);
        }
    }

    static void Put(LineEdit? box, string? text)
    {
        if (box is null || text is null || box.Text.Trim() == text.Trim()) return;
        if (box.GetParent() is NameList names) names.Show(text);
        else box.Text = text;
    }

    /// <summary>
    /// The "at" row under a spawn: where it appears (near Link, a point of a map, a placed actor), the side and metres or the
    /// picked point with its Use the selected button, and which way it faces.
    /// </summary>
    void BuildPlace(ForgeCard card, ActionView item, ActionHost host, int index, BlockPlace place, bool joinNext)
    {
        var line = new ForgeRow(ForgeRole.Then, "at") { JoinNext = joinNext, Name = $"Place{index + 1}" };
        int kindAt = Math.Max(0, Array.FindIndex(Blocks.PlaceKinds, entry => entry.Id == place.Kind));
        item.Place = Choice(Blocks.PlaceKinds.Select(entry => entry.Words), kindAt, Blocks.Spawn.Api);
        line.First.AddChild(item.Place);
        if (place.Kind == "link")
        {
            item.Distance = new LineEdit
            {
                Text = place.Distance, PlaceholderText = "metres", CustomMinimumSize = new Vector2(ForgeUi.Px(80), 0),
                TooltipText = "How many metres from Link.",
            };
            item.Side = Choice(Blocks.Sides.Select(entry => entry.Words), Math.Max(0, Array.FindIndex(Blocks.Sides, entry => entry.Id == place.Side)),
                "Which side of Link: the way he faces is his front.");
            line.Second.AddChild(item.Distance);
            line.Second.AddChild(new Label { Text = "metres" });
            line.Second.AddChild(item.Side);
            if (host.Inputs().Any()) FlagSuggest.AttachNames(item.Distance, "InputList", host.Inputs, () => Try(host.Commit));
            item.Distance.TextSubmitted += _ => Try(host.Commit);
            item.Distance.FocusExited += () => Try(host.Commit);
            item.Distance.TextChanged += _ => Try(host.Preview);
            item.Distance.FocusEntered += () => host.Focus();
            item.Side.ItemSelected += _ => Try(host.Commit);
        }
        else
        {
            var picked = new Label
            {
                Name = "Picked", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true,
                Text = place.Map.Trim().Length == 0 ? "nothing picked yet"
                    : (place.Kind == "placement" && place.Label.Length > 0 ? place.Label + " in " : "") + $"{place.Map} ({place.X}, {place.Y}, {place.Z})",
            };
            var use = ForgeUi.Button(ForgeButtonKind.Secondary, "Use the selected", "", place.Kind == "placement"
                ? "Select an actor in a map's Actors scene (the 3D view or the Scene tree), then press this: its point in the game is used."
                : "Select any node in a map's Actors scene (an actor, or a Marker3D you placed), then press this: its point is used.", "UseSelected");
            use.Pressed += () => Try(() => UseSelected(host, index, place.Kind));
            line.Second.AddChild(picked);
            line.Second.AddChild(use);
        }
        item.Facing = Choice(Blocks.Facings.Select(entry => entry.Words), Math.Max(0, Array.FindIndex(Blocks.Facings, entry => entry.Id == place.Facing)),
            "Which way it faces when it appears.");
        item.Facing.ItemSelected += _ => Try(host.Commit);
        line.Second.AddChild(item.Facing);
        card.Body.AddChild(line);
        item.Place.ItemSelected += chosen => Try(() => host.Change(list =>
            [.. list.Select((entry, idx) => idx == index ? entry with { At = (entry.At ?? new BlockPlace()) with { Kind = Blocks.PlaceKinds[(int)chosen].Id } } : entry)]));
        item.Place.FocusEntered += () => host.Focus();
    }

    /// <summary>
    /// Takes a spawn's point from the editor's selection in a map's Actors scene: a placed actor's own point in the game (from
    /// the dump's placement), or for a point any node's position in the scene (the scene's units are the game's metres).
    /// </summary>
    void UseSelected(ActionHost host, int index, string kind)
    {
        var root = EditorInterface.Singleton.GetEditedSceneRoot();
        string? banc = root is null ? null : ActorMaps.Banc(_project, root);
        var node = EditorInterface.Singleton.GetSelection().GetSelectedNodes().OfType<Node3D>().FirstOrDefault();
        if (root is not Node3D scene || banc is null || node is null)
            throw new InvalidOperationException(kind == "placement"
                ? "Open a map's Actors scene and select an actor in it, then press Use the selected."
                : "Open a map's Actors scene and select a node in it (an actor, or a Marker3D you placed), then press Use the selected.");
        string map = Blocks.GameMapName(banc);
        BlockPlace Picked(BlockPlace was)
        {
            if (kind == "placement")
            {
                if (!MapEditDock.IsActor(node) || ActorMaps.Open(_project).Placement(node) is not { } placed)
                    throw new InvalidOperationException($"{node.Name} is not one of the game's placed actors. Select one, or choose at a point of a map.");
                return was with { Map = map, X = Text(placed.X), Y = Text(placed.Y), Z = Text(placed.Z), Label = placed.Gyaml };
            }
            var point = scene.GlobalTransform.AffineInverse() * node.GlobalPosition;
            return was with { Map = map, X = Text(point.X), Y = Text(point.Y), Z = Text(point.Z), Label = node.Name };
        }
        host.Change(list => [.. list.Select((entry, idx) => idx == index ? entry with { At = Picked(entry.At ?? new BlockPlace()) } : entry)]);

        static string Text(double value) => Math.Round(value, 3).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }
}
