using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// "Switches and doors": which flag a switch turns on, and what a gate or a chest waits for. The flag is all that is kept
/// (<see cref="SwitchTies"/>); an actor of the scene that turns one on is shown and chosen in its place.
/// </summary>
public partial class ActorSettings
{
    const string Switches = "Switches and doors", CountTime = "CountTime";

    /// <summary>The scene's switches and doors as the rows were made, or null when the selected actors have none.</summary>
    List<TiedNode>? _tied;

    void AddSwitches(List<InspectorField> fields)
    {
        (_tied, Door) = (null, null);
        if (_maps is null) return;
        if (_actors.Count > 1)
        {
            if (_actors.Any(actor => MapEdits.TurnsOn(actor.Node).Length > 0 || MapEdits.Waits(actor.Node).Count > 0)) _tied = Tied;
            var enemies = _actors.Select(actor => actor.Node).Where(SwitchEdit.IsEnemy).OfType<Node3D>().ToList();
            if (enemies.Count != _actors.Count) return;
            fields.Add(CounterButton("count", "Add enemy counter", enemies));
            AddRefused(fields, Switches);
            return;
        }
        var node = First.Node;
        string turns = MapEdits.TurnsOn(node);
        var waits = MapEdits.Waits(node);
        bool lit = MapEdits.Lit(node), said = turns.Length > 0 || waits.Count > 0 || lit;
        if (!SwitchData.Ready(_maps.Dump, First.New ? [] : First.Ages.Select(age => First.Placement(age)?.Source).OfType<string>()))
        {
            fields.Add(SwitchData.Problem.Length == 0 ? Note(Switches, "reading", "Reading the game's logic...")
                : Note(Switches, "reading", $"The game's logic cannot be read: {SwitchData.Problem}", warning: true));
            return;
        }
        if (AddDoor(fields)) return;
        if (said) _tied = Tied;
        var use = SwitchUses.Of(_maps.Dump, First.Gyaml, out string why);
        string? not = use is null ? why : SwitchEdit.WhyNot(First, _maps);
        if (not is not null && !said) { fields.Add(Note(Switches, "none", not)); return; }

        if (use?.Turns is { } gives) AddTurnsOn(fields, use, gives, turns, lit);
        else if (turns.Length > 0) AddLeft(fields, "turns_left", "Turns on", turns, SwitchTies.TurnsOnMeta);
        if (use?.Reacts is { } takes)
            AddWaits(fields, new Waiting(SwitchTies.WaitsMeta, "waits", takes.Appears ? "Appears when" : "Opens when",
                takes.Appears ? "It is not there until then, and comes while the player is in the map. (Condition is asked as the map loads.)" : "It is shut until then."));
        else if (waits.Count > 0) AddLeft(fields, "waits_left", "Waits for", string.Join(", ", waits), SwitchTies.WaitsMeta);
        AddRefused(fields, Switches);
        if (not is not null) fields.Add(Note(Switches, "none", $"Nothing of this is exported. {not}", warning: true));
        else
        {
            if (!(use!.Turns?.Seen ?? use.Reacts!.Seen))
                fields.Add(Note(Switches, "preview", "Preview. This kind of actor was not seen in the game yet. Its logic is as in the game's own rooms."));
        }
    }

    // ---- Turns on

    void AddTurnsOn(List<InspectorField> fields, SwitchUse use, TurnsOn gives, string turns, bool lit)
    {
        var node = First.Node;
        if (use.Lights)
            fields.Add(new InspectorField(Switches, "lit", "Lit from the start", "It burns as the map loads. It then turns nothing on, as nobody has to light it.")
            {
                Type = Variant.Type.Bool, Get = () => lit,
                Set = value => Edit(value.AsBool() ? "Light" : "Put out", edit => edit.Set(node, SwitchTies.LitMeta, value.AsBool() ? true : null)),
                Revert = () => Edit("Put out", edit => edit.Set(node, SwitchTies.LitMeta, null)),
                Changed = () => lit,
            });
        if (lit && use.Lights) return;
        if (use.Counts)
        {
            int counted = Paths(node, MapEdits.LinkMeta).Count(path => path.Length > 0 && node.GetNodeOrNull(path) is not null)
                + (First.New ? 0 : (First.Placement(First.Ages[0])?.SourceRecord?.GetValueOrDefault("Links") as List<object?>)?.Count ?? 0);
            fields.Add(counted == 0
                ? Note(Switches, "counts", "It counts the enemies it links to, and it links to none. Add each under Connections, \"Links to\".", warning: true)
                : Note(Switches, "counts", $"It counts {counted} {(counted == 1 ? "enemy" : "enemies")}, those it links to (Connections). They are counted anew each time the map loads."
                    + (counted > 9 ? " The game's own count nine at most, so more is not known to work." : "")));
        }
        fields.Add(new InspectorField(Switches, "turns_on", "Turns on",
            $"The flag of your mod that goes on once {gives.When}. A new name makes the flag. Or leave this empty and choose this actor at the gate or chest it is for: "
            + "its flag is made there. Blocks, conversations and scripts can use the flag too.")
        {
            Names = OwnFlags, Get = () => turns, Set = value => SetTurnsOn(gives, value.AsString().Trim()),
            Revert = () => SetTurnsOn(gives, ""), Changed = () => turns.Length > 0,
        });
        if (gives.Kind == SwitchKind.Timed) AddCountTime(fields);
        if (turns.Length == 0) return;

        var stay = ModFileWatch.Stay(Own(turns));
        if (stay == FlagStay.None)
            fields.Add(Note(Switches, "no_flag", $"The project has no flag {turns} any more. Name it again to make it.", warning: true));
        else if (gives.Kind == SwitchKind.Once)
        {
            if (stay == FlagStay.Session)
            {
                fields.Add(Note(Switches, "session", $"{turns} is neither kept in the save nor reset on load: it stays on until the game quits."));
                fields.Add(StayButton("keep", "Keep it in the save", turns, FlagStay.Kept));
            }
            else
                fields.Add(new InspectorField(Switches, "resets", "Resets on load",
                    $"Each time a save loads {turns} is off again. Unticked, the save keeps it, and what is done stays done. A script Forge writes sees to both, so the game asks the player to let the mod keep data.")
                {
                    Type = Variant.Type.Bool, Get = () => stay == FlagStay.Resets,
                    Set = value => Edit("Change what a load does", edit => edit.Stay(turns, value.AsBool() ? FlagStay.Resets : FlagStay.Kept)),
                    Revert = () => Edit("Change what a load does", edit => edit.Stay(turns, FlagStay.Kept)),
                    Changed = () => stay == FlagStay.Resets,
                });
        }
        else
        {
            fields.Add(Note(Switches, "goes_off", gives.Kind == SwitchKind.Timed ? $"{turns} goes off when its time is up, and is off after a load."
                : $"{turns} is on only while {gives.When}."));
            if (stay != FlagStay.Resets)
            {
                fields.Add(Note(Switches, "stays", $"A save made while {turns} is on may bring it back on, with nothing left to turn it off.", warning: true));
                fields.Add(StayButton("reset", "Reset it on load", turns, FlagStay.Resets));
            }
        }
        var others = Tied.Where(other => other.Node != node && other.TurnsOn == turns).Select(other => other.Node.Name.ToString()).ToList();
        if (others.Count > 0)
        {
            fields.Add(Note(Switches, "shared", $"{Some(others)} {(others.Count == 1 ? "turns" : "turn")} on {turns} too: one of them is enough."));
            fields.Add(new InspectorField(Switches, "own_flag", "Give this one its own flag", "Makes another flag, named after this actor. What waits for the other goes on waiting for that.")
                { Press = _ => Edit("Give a switch its own flag", edit => edit.Set(node, SwitchTies.TurnsOnMeta, edit.NewFlag(node.Name, gives.Kind))) });
        }
        var users = Tied.Where(other => other.Waits.Contains(turns)).Select(other => other.Node.Name.ToString()).ToList();
        if (users.Count > 0)
            fields.Add(InspectorField.Fixed(Switches, "used_by", "Works", string.Join(", ", users), $"What waits for {turns} in this scene. Blocks, scripts and other maps may use it too."));
        if (gives.ComesBack && stay != FlagStay.Resets)
        {
            bool enemy = SwitchEdit.IsEnemy(node);
            fields.Add(Note(Switches, "comes_back", $"It comes back when the map loads again, and {turns} stays on. "
                + (enemy ? "To open something once a room is cleared, count its enemies: a counter starts anew with them." : "")));
            if (enemy && node is Node3D one) fields.Add(CounterButton("count", "Add enemy counter", [one]));
        }
    }

    void AddCountTime(List<InspectorField> fields)
    {
        string age = First.Ages[0];
        object? declared = ActorParameters.Placeable(_maps!.Dump, First.Gyaml).FirstOrDefault(parameter => parameter.Name == CountTime)?.Default;
        if (declared is null && !First.Held(age).ContainsKey(CountTime)) return;
        fields.Add(new InspectorField(Switches, "stays_on", "Stays on for", "How long it stays pressed, and its flag on. The game calls it CountTime.")
        {
            Type = Variant.Type.Float, Hint = PropertyHint.Range, HintText = "0.5,120,0.1,or_greater,suffix:s",
            Get = () => MapEdits.ToVariant(First.Held(age).GetValueOrDefault(CountTime) ?? declared),
            Set = value => Write("Set CountTime", (actor, of) => new Dictionary<string, object?>(actor.Held(of), StringComparer.Ordinal) { [CountTime] = value.AsSingle() }),
            Revert = () => Write("Set CountTime", (actor, of) => WithGame(actor, of, CountTime)),
            Changed = () => Differs(First.Ages, CountTime),
        });
    }

    void SetTurnsOn(TurnsOn gives, string flag)
    {
        var node = First.Node;
        string had = MapEdits.TurnsOn(node);
        if (flag == had && (flag.Length == 0 || Own(flag) is not null)) return;
        Edit("Change what a switch turns on", edit =>
        {
            if (flag.Length > 0)
            {
                if (edit.Problem(flag, set: true) is { } problem) throw new InvalidOperationException(problem);
                if (MapEdits.Waits(node).Contains(flag)) throw new InvalidOperationException($"It waits for {flag} itself.");
                if (Own(flag) is null) edit.Stay(flag, SwitchEdit.Usual(gives.Kind));
                // What was tied to this switch stays tied to it, unless another turns the old flag on too.
                var scene = TiedNode.In(EditorInterface.Singleton.GetEditedSceneRoot());
                if (had.Length > 0 && !scene.Any(other => other.Node != node && other.TurnsOn == had))
                    foreach (var user in scene.Where(other => other.Waits.Contains(had)))
                        foreach (string meta in TiedNode.Waiting)
                            if (MapEdits.Names(user.Node, meta) is var names && names.Contains(had)) edit.SetWaits(user.Node, meta, names.Select(name => name == had ? flag : name));
            }
            edit.Set(node, SwitchTies.TurnsOnMeta, flag.Length > 0 ? flag : null);
        });
    }

    // ---- Opens when, appears when

    /// <summary>What an actor waits for.</summary>
    /// <param name="Meta">Where its flags are kept.</param>
    /// <param name="Name">What its rows' names begin with.</param>
    /// <param name="When">The first row's label.</param>
    /// <param name="Until">What the actor is like until then.</param>
    sealed record Waiting(string Meta, string Name, string When, string Until);

    void AddWaits(List<InspectorField> fields, Waiting row)
    {
        var node = First.Node;
        var (when, all, key) = (row.When, row.Until, row.Name);
        // (a door has these rows twice)
        string remark = key == "waits" ? "" : key + "_";
        var waits = MapEdits.Names(node, row.Meta);
        var from = waits.Select(flag => Tied.Find(other => other.Node != node && other.TurnsOn == flag)?.Node).ToList();
        for (int i = 0; i < waits.Count; i++)
        {
            int at = i;
            string flag = waits[i], tip = $"It waits for the flag {flag}. All of these have to be on at once.";
            if (from[i] is { } source)
                fields.Add(Picker($"{key}_{i + 1}", i == 0 ? when : "and when", $"What turns on {flag}. All of these have to be done.", source, at));
            else fields.Add(Flag($"{key}_{i + 1}_flag", i == 0 ? $"{when} flag" : "and flag", tip, flag, at));
        }
        fields.Add(Picker($"{key}_on_{waits.Count}", waits.Count == 0 ? when : "and when",
            $"The switch, torch, chest, enemy or counter of this scene that it waits for. One that has no flag yet gets one. {all}", null, waits.Count));
        fields.Add(Flag($"{key}_flag_{waits.Count}", waits.Count == 0 ? "or flag" : "and flag",
            $"A flag it waits for: one of your project's, also of a switch in another map, or an on/off flag of the game. {all}", "", waits.Count));

        for (int i = 0; i < waits.Count; i++)
        {
            string flag = waits[i];
            if (from[i] is not null) continue;
            bool own = Own(flag) is not null;
            if (new SwitchEdit(_maps!, node).Problem(flag, set: false) is { } problem)
                fields.Add(Note(Switches, $"{remark}problem_{i + 1}", own ? problem : $"There is no flag {flag} any more. Choose another, or clear it.", warning: true));
            else if (own) fields.Add(Note(Switches, $"{remark}elsewhere_{i + 1}", $"Nothing in this scene turns on {flag}. Another map, a script, a conversation or Blocks may."));
        }
        var enemies = from.OfType<Node3D>().Where(SwitchEdit.IsEnemy).Distinct().ToList();
        if (enemies.Count > 1)
        {
            fields.Add(Note(Switches, $"{remark}cleared", "Enemies come back when the map loads again, while their flags stay on. A counter of these starts anew with them."));
            fields.Add(new InspectorField(Switches, $"{remark}count_together", "Count them together", "Adds an enemy counter linked to them, and waits for that in their place.")
            {
                Press = _ => Edit("Count enemies together", edit =>
                {
                    var counter = edit.AddCounter(enemies);
                    string flag = edit.NewFlag(counter.Name, SwitchKind.Once);
                    counter.SetMeta(SwitchTies.TurnsOnMeta, flag);
                    var theirs = enemies.Select(MapEdits.TurnsOn).ToHashSet(StringComparer.Ordinal);
                    edit.SetWaits(node, row.Meta, waits.Where(name => !theirs.Contains(name)).Append(flag));
                }),
            });
        }

        InspectorField Picker(string name, string label, string tip, Node3D? held, int at) => new(Switches, name, label, tip)
        {
            Type = Variant.Type.Object, Hint = PropertyHint.NodeType, HintText = nameof(Node3D),
            Get = () => held is not null && IsInstanceValid(held) ? held : default(Variant),
            Set = value =>
            {
                if (value.As<Node>() is not { } chosen) { Put(at, null); return; }
                if (chosen == node) throw new InvalidOperationException("It cannot wait for itself.");
                Edit(Said, edit => edit.SetWaits(node, row.Meta, With(at, edit.FlagOf(chosen))));
            },
            Revert = () => Put(at, null), Changed = () => held is not null,
        };

        InspectorField Flag(string name, string label, string tip, string held, int at) => new(Switches, name, label, tip)
        {
            Flag = true, Get = () => held,
            Set = value =>
            {
                string flag = value.AsString().Trim();
                if (flag.Length > 0 && new SwitchEdit(_maps!, node).Problem(flag, set: false) is { } problem) throw new InvalidOperationException(problem);
                if (flag.Length > 0 && flag == MapEdits.TurnsOn(node)) throw new InvalidOperationException("It turns that flag on itself.");
                Put(at, flag);
            },
            Revert = () => Put(at, null), Changed = () => held.Length > 0,
        };

        void Put(int at, string? flag)
        {
            var list = With(at, flag);
            if (!list.SequenceEqual(MapEdits.Names(node, row.Meta))) Edit(Said, edit => edit.SetWaits(node, row.Meta, list));
        }

        List<string> With(int at, string? flag)
        {
            var list = MapEdits.Names(node, row.Meta);
            if (at < list.Count) list.RemoveAt(at);
            if (!string.IsNullOrEmpty(flag)) list.Insert(Math.Min(at, list.Count), flag);
            return list;
        }
    }

    const string Said = "Change what it waits for";

    // ---- what both have

    List<TiedNode> Tied => _tied ??= TiedNode.In(EditorInterface.Singleton.GetEditedSceneRoot());

    static ProjectFlag? Own(string flag) => ProjectFlags.Read(ProjectSettings.GlobalizePath("res://")).Flags.Find(item => item.Name == flag);

    static IEnumerable<(string Name, string Note, bool Dim)> OwnFlags() => ProjectFlags.Read(ProjectSettings.GlobalizePath("res://")).Flags.Where(flag => !flag.Number)
        .OrderBy(flag => flag.Name, StringComparer.Ordinal).Select(flag => (flag.Name, flag.Kept ? "kept in the save" : flag.Resets ? "resets on load" : "until the game quits", false));

    static string Some(List<string> names) => names.Count <= 3 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more";

    /// <summary>What it was given under this heading though its kind can do nothing with it: shown, to be taken away.</summary>
    void AddLeft(List<InspectorField> fields, string name, string label, string text, string meta) =>
        fields.Add(InspectorField.Fixed(Switches, name, label, text, "This kind of actor can do nothing with it. The arrow takes it away.") with
        { Set = _ => { }, Revert = () => Edit("Clear a switch", edit => edit.Set(First.Node, meta, null)), Changed = () => true });

    InspectorField StayButton(string name, string label, string flag, FlagStay stay) => new(Switches, name, label, "Changes the flag itself, for everything that uses it.")
        { Press = _ => Edit("Change what a load does", edit => edit.Stay(flag, stay)) };

    InspectorField CounterButton(string name, string label, IReadOnlyList<Node3D> enemies) => new(Switches, name, label,
        "Adds an Obj_EnemyCounter_A_01 linked to the selected enemies. Choose it at a gate's \"Opens when\": the gate opens once all of them are beaten.")
        { Press = _ => SwitchEdit.Count(UndoRedo, enemies) };

    void Edit(string action, Action<SwitchEdit> change)
    {
        if (_maps is null || EditorInterface.Singleton.GetEditedSceneRoot() is not { } scene) return;
        var edit = new SwitchEdit(_maps, scene);
        change(edit);
        edit.Commit(UndoRedo, $"{action}: {First.Node.Name}");
        foreach (var actor in _actors) actor.Forget();
    }

    /// <summary>From each switch of the selected actors to what waits for it, and from what turns it on to each door.</summary>
    IEnumerable<(Node3D From, Node3D To)> SwitchLines()
    {
        if (_tied is null) yield break;
        var selected = _actors.Select(actor => actor.Node).ToHashSet();
        foreach (var from in _tied.Where(from => from.TurnsOn.Length > 0))
            foreach (var to in _tied.Where(to => to.Node != from.Node && to.Waits.Contains(from.TurnsOn)))
                if (selected.Contains(from.Node) || selected.Contains(to.Node)) yield return (from.Node, to.Node);
    }
}
