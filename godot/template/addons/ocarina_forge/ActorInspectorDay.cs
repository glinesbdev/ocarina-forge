using System.Text.RegularExpressions;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Day section of a placed character: what it does by the hour, and the other days it has while a flag says so. Kept as the
/// node's metadata (<see cref="KeptDay"/>), and exported by <see cref="DayMaps"/>.
/// </summary>
public partial class ActorSettings
{
    const string Day = "Day", Stands = "Stands";

    /// <summary>The words of what a part does, in the order of <see cref="DayDoes"/>.</summary>
    static readonly string[] s_does = ["Walks a rail", "Goes to a place", "Sleeps at a place", "Goes home"];

    // The parts whose rows are open, over every rebuild of the Inspector: Godot makes it anew when a node gets its first metadata.
    static readonly HashSet<string> s_openParts = new(StringComparer.Ordinal);

    // What was found on the ground, by the places it was looked at for: a refresh of the Inspector asks again.
    static (string For, IReadOnlyList<DayHint> Hints) s_hints = ("", []);

    bool _reading, _readingGround;

    /// <summary>Something the section waits for has been read since it was made.</summary>
    internal bool DayArrived()
    {
        if (!_reading && !_readingGround || _maps is null || _actors.Count != 1 || !IsInstanceValid(First.Node)) return false;
        bool still;
        if (_reading) DayFacts.Of(Project, _maps.Dump, First.Gyaml, out still);
        else if (Banc() is { } banc) DayFacts.Ground(Project, banc, out still);
        else still = false;
        return !still;
    }

    string? Banc() => EditorInterface.Singleton.GetEditedSceneRoot() is { } scene ? ActorMaps.Banc(Project, scene) : null;

    void AddDay(List<InspectorField> fields)
    {
        _reading = _readingGround = false;
        if (_actors.Count != 1 || _maps is null || First.Node is not Node3D node || OwnItemGround.IdOf(node.SceneFilePath) is not null
            || OwnProps.IdOf(node.SceneFilePath) is not null) return;
        var kept = KeptDay.Read(node);
        var facts = DayFacts.Of(Project, _maps.Dump, First.Gyaml, out _reading);
        if (facts?.Game is null)
        {
            if (_reading && (!kept.Empty || First.Gyaml.StartsWith("Npc_", StringComparison.Ordinal))) fields.Add(Note(Day, "reading", "Reading what this character can do…"));
            else if (!kept.Empty)
            {
                fields.Add(Note(Day, "none", $"{First.Gyaml} has no schedule in the game, so it cannot be given a day, and the one kept here is not exported.", warning: true));
                fields.Add(Clear());
            }
            return;
        }
        fields.Add(InspectorField.Fixed(Day, "in_the_game", "In the game", Capital(facts.Game.Words), kept.Parts.Count > 0
            ? "What it does by itself. Your usual day takes the place of all of it, also of its days in the story."
            : "What it does by itself. A usual day of yours takes the place of all of it, also of its days in the story. Another day for a flag leaves it as it is while the flag is not so."));
        if (WhyNoDay(node, facts) is { } why)
        {
            fields.Add(Note(Day, "why_not", why, warning: !kept.Empty));
            if (!kept.Empty) fields.Add(Clear());
            return;
        }
        if (First.Own is null && facts.Story)
            fields.Add(Note(Day, "story", "At some steps of the story the game gives it a day of that step's, which goes before yours."));
        if (CharacterDay.WaysOfItsOwn(facts.Brain) is { } ways) fields.Add(Note(Day, "ways", ways, warning: !kept.Empty));
        if (!facts.Body.Walks) fields.Add(Note(Day, "no_walk", "This character cannot walk: the game has no walk for it, and it would slide along. With Skips the walk it can still be at each of its places.", warning: !kept.Empty));
        var scene = EditorInterface.Singleton.GetEditedSceneRoot();
        var day = kept.InMap(node, scene, _maps.Rail);
        var problems = kept.Empty ? [] : day.Problems(facts.Body);
        AddParts(-1);
        for (int other = 0; other < kept.Others.Count; other++) AddOther(other);
        fields.Add(new InspectorField(Day, "add_other", "Add another day for when a flag is on", "A day it has only while a flag of your project is on, or off. The last of them that holds is its day.")
            { Press = _ => { var had = Checked(); ChangeDay("Add another day", had with { Others = [.. had.Others, new KeptOther("", false, [])] }); } });
        foreach (var problem in problems.Where(problem => problem is { Part: < 0, Other: < 0 } && !kept.Empty)) Say(problem.Text, "all");
        if (!kept.Empty)
        {
            if (kept.Parts.Count == 0 && !First.New && First.Placement(First.Ages[0]) is { } game
                && day.Beside(_maps.Linked(game), DayMaps.Follows(game)) is { } beside) Say(beside, "beside");
            if (Another(node) is { } same) Say(DayMaps.Twice(same.Name.ToString()), "twice");
            else if (First.Own is null)
                fields.Add(Note(Day, "everyone", $"Every {First.Gyaml} of the game has this day, in all maps. For this one alone, press \"Make my own from this…\" above first."));
            AddDayPreview(fields, node);
        }
        AddRefused(fields, Day);

        void Say(string text, string name) => fields.Add(Note(Day, $"{name}_{fields.Count}", text, warning: true));

        // A second one is refused where it is made.
        KeptDay Checked() => KeptDay.Read(node) is { Empty: false } now ? now
            : Another(node) is { } same ? throw new InvalidOperationException(DayMaps.Twice(same.Name.ToString())) : KeptDay.None;

        void AddParts(int other)
        {
            var parts = kept.Of(other);
            string at = other < 0 ? "" : $"other{other + 1}_";
            foreach (var (index, _) in CharacterDay.InOrder((other < 0 ? day.Parts : day.Others[other].Parts))) AddPart(other, index, at);
            fields.Add(new InspectorField(Day, at + "add", parts.Count == 0 && other < 0 && kept.Others.Count > 0 ? "Add a part to its usual day" : "Add a part",
                other < 0 ? "Something it does from an hour on: walks a rail, goes to a place, sleeps or goes home."
                    : "Something it does from an hour on while this day is.")
                { Press = _ => Add(other) });
        }

        void Add(int other)
        {
            var had = Checked();
            var parts = had.Of(other);
            if (parts.Count >= CharacterDay.MostParts) throw new InvalidOperationException($"A day has at most {CharacterDay.MostParts} parts.");
            // Three hours after the last one, or the next hour that is free.
            int from = parts.Count == 0 ? 6 * 60 : (parts.Max(part => part.From) + 3 * 60) % (24 * 60);
            while (parts.Any(part => part.From == from)) from = (from + 60) % (24 * 60);
            s_openParts.Add(OpenKey(node, other, parts.Count));
            ChangeDay($"Add part {parts.Count + 1} of the day", had.With(other, [.. parts, new KeptPart(from, DayDoes.Goes, AtOnce: !facts.Body.Walks)]));
        }

        void AddOther(int other)
        {
            string at = $"other{other + 1}_";
            fields.Add(new InspectorField(Day, at + "while", "Another day", "It has the day below while the flag is so. Its usual day, or the game's, is for the rest.")
            {
                Type = Variant.Type.Int, Hint = PropertyHint.Enum, HintText = "While flag is on:0,While flag is off:1",
                Get = () => KeptDay.Read(node).Others.ElementAtOrDefault(other)?.WhileOff == true ? 1 : 0,
                Set = value => ChangeOther(other, had => had with { WhileOff = value.AsInt32() == 1 }),
            });
            fields.Add(new InspectorField(Day, at + "flag", "Flag", "One of your project's flags, or an on/off flag of the game's by its name.")
            {
                Flag = true, Get = () => KeptDay.Read(node).Others.ElementAtOrDefault(other)?.Flag ?? "",
                Set = value =>
                {
                    string flag = value.AsString().Trim();
                    if (flag.Length > 0 && ProjectFlags.NameProblem(flag) is { } wrong) throw new InvalidOperationException(wrong);
                    if (ProjectFlags.Read(Project).Flags.Any(item => item.Name == flag && item.Number))
                        throw new InvalidOperationException($"{flag} holds a number. Only an on/off flag can say when a day is.");
                    ChangeOther(other, had => had with { Flag = flag });
                },
            });
            AddParts(other);
            foreach (var problem in problems.Where(problem => problem.Other == other && problem.Part < 0)) Say(problem.Text, at);
            fields.Add(new InspectorField(Day, at + "remove", "Remove this other day", "Takes this day out. Its places stay in the map.")
                { Press = _ => { var had = KeptDay.Read(node); ChangeDay($"Remove other day {other + 1}", had with { Others = [.. had.Others.Where((_, index) => index != other)] }); } });
        }

        void ChangeOther(int other, Func<KeptOther, KeptOther> change)
        {
            var now = KeptDay.Read(node);
            ChangeDay($"Change other day {other + 1}", now with { Others = [.. now.Others.Select((had, index) => index == other ? change(had) : had)] });
        }

        void AddPart(int other, int index, string at)
        {
            var part = kept.Of(other)[index];
            var shown = (other < 0 ? day.Parts : day.Others[other].Parts)[index];
            string open = OpenKey(node, other, index);
            bool unfolded = s_openParts.Contains(open);
            string name = $"{at}part{index + 1}_";
            fields.Add(new InspectorField(Day, name + "line", CharacterDay.Words(shown), unfolded ? "Click to fold its settings away." : "Click for its settings.")
            {
                Icon = unfolded ? "GuiTreeArrowDown" : "GuiTreeArrowRight",
                Press = _ => { if (!s_openParts.Remove(open)) s_openParts.Add(open); },
            });
            if (unfolded) AddRows(other, index, name, part, shown);
            foreach (var problem in problems.Where(problem => problem.Other == other && problem.Part == index)) Say(problem.Text, name + "problem");
            foreach (var hint in Hints(node, scene, day).Where(hint => hint.Other == other && hint.Part == index))
            {
                fields.Add(Note(Day, $"{name}hint_{fields.Count}", hint.Text, warning: hint.Serious));
                if (hint.Ground is { } ground && node.GetNodeOrNull(part.At) is Marker3D place)
                    fields.Add(new InspectorField(Day, $"{name}ground_{fields.Count}", $"Put {place.Name} on the ground", "Moves the place to the nearest ground that characters walk on.")
                        { Press = _ => PutOnGround(place, scene, ground) });
            }
        }

        void AddRows(int other, int index, string name, KeptPart part, DayPart shown)
        {
            if (kept.Of(other).Count > 1)
                Put(Field("from", "From", "The hour it begins to do this. It does so until the next part's hour, and the last part of a day also until the first of the morning. "
                    + "The game holds its clock still at times (a new game stays at 6:00), and then the part of that hour stays. Longshot's Debug > Cheats > World > Time of day moves the clock.",
                    had => had.From, (had, value) => had with { From = Math.Clamp(value.AsInt32(), 0, 24 * 60 - 1) }) with { Type = Variant.Type.Int, Clock = true });
            var does = facts.Body.Walks || part.Does == DayDoes.Walks ? Enumerable.Range(0, s_does.Length) : Enumerable.Range(1, s_does.Length - 1);
            Put(Field("does", "Does", "What it does from then on. Home is a place to stand, best out of sight: the game does not take it away there. "
                + "A bed is a place too, with an animation that sleeps.",
                had => (int)had.Does, (had, value) => Doing(had, (DayDoes)value.AsInt32(), facts.Body)) with
                { Type = Variant.Type.Int, Hint = PropertyHint.Enum, HintText = string.Join(',', does.Select(number => $"{s_does[number]}:{number}")) });
            bool walks = part.Does == DayDoes.Walks;
            fields.Add(Target(other, index, name, part, walks));
            if (!walks && part.Place.Length == 0)
                fields.Add(new InspectorField(Day, name + "new_place", "New place", $"Puts a place on the ground beside the character, under {KeptDay.PlacesNode}, to move where you want it. Its blue arrow (Z) is the way the character faces.")
                    { Press = _ => NewPlace(node, scene, other, index) });
            if (part.Does is DayDoes.Goes or DayDoes.Sleeps) Put(Animations(part));
            if (!walks)
            {
                if (facts.Body.Walks) Switch("at_once", "Skips the walk", "It is put at the place without walking there. Where Link is near, or would see it appear, it stays where it is until he is away.", had => had.AtOnce, (had, value) => had with { AtOnce = value.AsBool() });
                else fields.Add(InspectorField.Fixed(Day, name + "at_once", "Skips the walk", "Yes", "This character cannot walk, so the game puts it at the place. Where Link is near, or would see it appear, it stays where it is until he is away."));
            }
            if (facts.Body.Walks && !shown.AtOnce)
            {
                if (facts.Body.Runs || part.Runs) Put(Field("gait", "Walks or runs", facts.Body.Runs ? "How it gets there." : CharacterDay.WhyNoRun,
                    had => had.Runs ? 1 : 0, (had, value) => had with { Runs = value.AsInt32() == 1 }) with { Type = Variant.Type.Int, Hint = PropertyHint.Enum, HintText = "Walks:0,Runs:1" });
                else fields.Add(InspectorField.Fixed(Day, name + "gait", "Walks or runs", "Walks. Its body has no run that arrives", CharacterDay.WhyNoRun));
            }
            if (part.Does == DayDoes.Sleeps)
                Switch("in_bed", "In a bed", "For a place on one of the game's beds, as Talon sleeps in Kakariko Village. It stands there for a moment and then lies on top of the blanket.", had => had.InBed, (had, value) => had with { InBed = value.AsBool() });
            fields.Add(new InspectorField(Day, name + "remove", "Remove this part", "Takes this part out of the day. Its place stays in the map.")
                { Press = _ => { Close(node, other, index); ChangeParts(other, $"Remove part {index + 1} of the day", parts => parts.Where((_, number) => number != index)); } });

            void Put(InspectorField field) => fields.Add(field);
            void Switch(string id, string label, string tip, Func<KeptPart, Variant> get, Func<KeptPart, Variant, KeptPart> set) =>
                Put(Field(id, label, tip, get, set) with { Type = Variant.Type.Bool });
            InspectorField Field(string id, string label, string tip, Func<KeptPart, Variant> get, Func<KeptPart, Variant, KeptPart> set) => new(Day, name + id, label, tip)
            {
                Get = () => KeptDay.Read(node) is var now && other < now.Others.Count && now.Of(other).ElementAtOrDefault(index) is { } had ? get(had) : default,
                Set = value => ChangePart(other, index, label, had => set(had, value)),
            };

            InspectorField Animations(KeptPart now)
            {
                bool sleeps = now.Does == DayDoes.Sleeps;
                var held = facts.Body.Animations;
                var named = held.ToDictionary(Shown, item => item.Name, StringComparer.Ordinal);
                string[] first = [.. held.Where(item => item.Sleeps == sleeps).Select(Shown)], rest = [.. held.Where(item => item.Sleeps != sleeps).Select(Shown)];
                string tip = sleeps && first.Length == 0 ? "This character has no animation that sleeps, so it stands by its bed or does another thing there."
                    : "What it does at the place, of what this character's body has. The names are the game's; the day's preview below shows how it looks.";
                return Field("animation", "Animation", tip,
                    had => had.Animation.Length == 0 ? Stands : held.FirstOrDefault(item => item.Name == had.Animation) is { } known ? Shown(known) : had.Animation,
                    (had, value) => had with { Animation = named.GetValueOrDefault(value.AsString(), "") }) with
                {
                    Choices = [("", [Stands]), (sleeps ? "Sleeping" : "This character has", first), (sleeps ? "Other" : "Sleeping", rest)],
                    Revert = () => ChangePart(other, index, "Animation", had => had with { Animation = "" }), Changed = () => part.Animation.Length > 0,
                };
            }
        }

        InspectorField Target(int other, int index, string name, KeptPart part, bool rail)
        {
            var reached = part.At.Length > 0 ? node.GetNodeOrNull(part.At) : null;
            if (rail ? reached is not Path3D : reached is not Marker3D) reached = null;
            // As with links: what is kept of a node that is gone is shown as text, to clear or correct.
            bool broken = part.At.Length > 0 && reached is null;
            KeptPart To(KeptPart had, string path) => rail ? had with { Rail = path } : had with { Place = path };
            if (broken) fields.Add(Note(Day, name + "gone", $"{(rail ? "No rail" : "No place")} is at {part.At}. Choose another, or clear it.", warning: true));
            return new InspectorField(Day, name + (rail ? "rail" : "place"), rail ? "Rail" : "Place", rail
                ? $"The line it walks, there and back or round: a Path3D of this map, such as one under {MapEdits.RailsNode}. It can be dragged here from the scene tree."
                : $"Where it goes: a Marker3D of this map, such as one under {KeptDay.PlacesNode}. Its blue arrow (Z) is the way the character faces. It can be dragged here from the scene tree.")
            {
                Type = broken ? Variant.Type.String : Variant.Type.Object, Hint = broken ? PropertyHint.None : PropertyHint.NodeType,
                HintText = broken ? "" : rail ? nameof(Path3D) : nameof(Marker3D),
                Get = () => broken ? part.At : reached is null ? default : Variant.From(reached),
                Set = value =>
                {
                    var target = value.VariantType != Variant.Type.String ? value.As<Node>() : value.AsString().Length == 0 ? null
                        : node.GetNodeOrNull(value.AsString()) ?? throw new InvalidOperationException($"Nothing is at {value.AsString()}.");
                    ChangePart(other, index, rail ? "Rail" : "Place", had => To(had, target is null ? "" : node.GetPathTo(target).ToString()));
                },
                Revert = () => ChangePart(other, index, rail ? "Rail" : "Place", had => To(had, "")), Changed = () => part.At.Length > 0,
            };
        }

        InspectorField Clear() => new(Day, "clear", "Take the day out", "Removes the day kept here. Its places stay in the map.") { Press = _ => ChangeDay("Remove the day", KeptDay.None) };
    }

    static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    static string Shown(HeldAnimation held) => held.Looks.Length > 0 ? $"{held.Name} ({held.Looks})" : held.Name;

    static string OpenKey(Node node, int other, int index) => $"{node.GetPath()}|{other}|{index}";

    /// <summary>A part is gone, and those after it move up one.</summary>
    static void Close(Node node, int other, int index)
    {
        for (int at = index; at < CharacterDay.MostParts; at++)
            if (s_openParts.Contains(OpenKey(node, other, at + 1))) s_openParts.Add(OpenKey(node, other, at));
            else s_openParts.Remove(OpenKey(node, other, at));
    }

    /// <summary>A part that does something else, with what that needs: a bed asks for an animation that sleeps.</summary>
    static KeptPart Doing(KeptPart had, DayDoes does, WalkingBody body)
    {
        if (had.Does == does) return had;
        bool slept = new HeldAnimation(had.Animation, "").Sleeps;
        string animation = does == DayDoes.Sleeps && !slept
            // (lying down where it can, else on the ground: most places have no chair)
            ? body.Animations.Where(item => item.Sleeps).OrderBy(item => item.Name switch { "Sleep" => 0, "Rest_Sleep" => 1, _ => 2 }).FirstOrDefault()?.Name ?? ""
            : does != DayDoes.Sleeps && had.Does == DayDoes.Sleeps && slept ? "" : had.Animation;
        return had with { Does = does, Animation = animation };
    }

    /// <summary>Why this character can have no day at all, or null.</summary>
    string? WhyNoDay(Node node, DayFacts facts)
    {
        if (DayMaps.WhyNot(node) is { } why) return why;
        if (facts.Keeper) return DayMaps.Keeper;
        if (!First.New) return First.Placement(First.Ages[0]) is { } game ? DayMaps.WhyNotHere(_maps!.Dump, game.Source) : null;
        if (MapEdits.Condition(node, "", []).Condition is not null) return DayMaps.NoCondition;
        string? file = _maps!.SourcesOf(EditorInterface.Singleton.GetEditedSceneRoot())?.FirstOrDefault(source => source.Contains("_Static.", StringComparison.Ordinal));
        return file is null || DayContent.MapOf(file) is null ? DayMaps.NoAge : null;
    }

    /// <summary>Another node of the open scene that is the same character and has a day, or null.</summary>
    static Node? Another(Node node) => new PlacedInScene(EditorInterface.Singleton.GetEditedSceneRoot()).All
        .FirstOrDefault(other => other != node && other.SceneFilePath == node.SceneFilePath && !KeptDay.Read(other).Empty);

    /// <summary>What the walking ground says of the day's places, or nothing while it is read.</summary>
    IReadOnlyList<DayHint> Hints(Node3D node, Node scene, CharacterDay day)
    {
        if (Banc() is not { } banc) return [];
        if (DayFacts.Ground(Project, banc, out bool reading) is not { } ground) { _readingGround = reading; return []; }
        var stands = KeptDay.Where(node, scene).Origin;
        string asked = $"{banc}|{stands}|{string.Join('|', day.All.Select(item => $"{item.Other},{item.Part.From},{item.Part.Does},{item.Part.AtOnce},{item.Part.Spot?.Name},{string.Join(' ', item.Part.Spot?.Position ?? [])},"
            + $"{item.Part.Rail?.Name},{string.Join(' ', item.Part.Rail?.Points.SelectMany(point => point.Position) ?? [])}"))}";
        if (s_hints.For == asked) return s_hints.Hints;
        var others = new PlacedInScene(scene).All.Where(other => other != node && Character(other)).OfType<Node3D>()
            .Select(other => (other.Name.ToString(), Floats(KeptDay.Where(other, scene).Origin))).ToList();
        s_hints = (asked, DayGround.Look(ground, day, Floats(stands), others));
        return s_hints.Hints;

        static float[] Floats(Vector3 at) => [at.X, at.Y, at.Z];
    }

    static bool Character(Node node) => node.SceneFilePath.GetFile().StartsWith("Npc_", StringComparison.Ordinal) || OwnActors.IdOf(node.SceneFilePath) is not null;

    /// <summary>The rows that show the day in the map: the dock plays it, so it goes on when another node is selected.</summary>
    void AddDayPreview(List<InspectorField> fields, Node3D node)
    {
        if (MapEditDock.Of(node) is not { } dock) return;
        var others = KeptDay.Read(node).Others;
        if (s_shownDay >= others.Count) s_shownDay = -1;
        bool shown = dock.Shows(node, s_shownDay);
        fields.Add(new InspectorField(Day, "show", shown ? "Stop showing its day" : "Show its day in the map",
            "Shows a stand-in where the character is at an hour, and the ways between its places. How long the ways take is not shown: it sets off at the hour, and is there when it is. Nothing is saved.")
            { Press = _ => { if (shown) dock.StopDays(); else dock.ShowDays([node], s_shownDay); } });
        if (!shown) return;
        fields.Add(new InspectorField(Day, "hour", "At", "The hour that is shown. It changes nothing in the game.")
            { Type = Variant.Type.Int, Clock = true, Slider = true, Get = () => dock.Hour, Set = value => dock.Hour = value.AsInt32() });
        if (others.Count > 0)
            fields.Add(new InspectorField(Day, "shown_day", "Its day", "Which of its days is shown.")
            {
                Type = Variant.Type.Int, Hint = PropertyHint.Enum, HintText = string.Join(',', others.Select((other, at) =>
                    $"While {(other.Flag.Length == 0 ? $"flag {at + 1}" : other.Flag.Replace(',', ' ').Replace(':', ' '))} is {(other.WhileOff ? "off" : "on")}:{at}").Prepend("Its usual day:-1")),
                Get = () => s_shownDay, Set = value => { s_shownDay = value.AsInt32(); dock.ShowDays([node], s_shownDay); },
            });
        if (dock.DayNow is { Length: > 0 } now) fields.Add(InspectorField.Fixed(Day, "now", "Then", now, "What it does at that hour."));
    }

    static int s_shownDay = -1;

    // ---- Changing it

    void ChangeDay(string action, KeptDay day) => Commit(action, [(First.Node, KeptDay.Meta, day.Value)]);

    void ChangePart(int other, int index, string what, Func<KeptPart, KeptPart> change) => ChangeParts(other,
        // (which part and which day, or two changes of two parts right after each other would be one step to undo)
        $"Change {what.Split(" (")[0].ToLowerInvariant()} of {(other < 0 ? "" : $"other day {other + 1}, ")}part {index + 1}",
        parts => parts.Select((had, at) => at == index ? change(had) : had));

    /// <summary>Changes the parts of one day as the node has them now, which an undo may have changed since the rows were made.</summary>
    void ChangeParts(int other, string action, Func<IReadOnlyList<KeptPart>, IEnumerable<KeptPart>> change)
    {
        var now = KeptDay.Read(First.Node);
        if (other < now.Others.Count) ChangeDay(action, now.With(other, [.. change(now.Of(other))]));
    }

    void PutOnGround(Marker3D place, Node scene, float[] ground)
    {
        var parent = place.GetParent() is { } above && !place.TopLevel ? KeptDay.Where(above, scene) : Transform3D.Identity;
        UndoRedo!.CreateAction($"Put {place.Name} on the ground", customContext: place);
        UndoRedo.AddDoProperty(place, Node3D.PropertyName.Position, parent.AffineInverse() * new Vector3(ground[0], ground[1], ground[2]));
        UndoRedo.AddUndoProperty(place, Node3D.PropertyName.Position, place.Position);
        UndoRedo.CommitAction();
    }

    [GeneratedRegex("_[0-9a-f]{8,16}$")]
    private static partial Regex PlacementNumber();

    /// <summary>Makes a place for a part beside the character, on the ground where that is known, in one step to undo.</summary>
    void NewPlace(Node3D node, Node scene, int other, int index)
    {
        var kept = KeptDay.Read(node);
        if (other >= kept.Others.Count || kept.Of(other).ElementAtOrDefault(index) is not { } part) return;
        var stands = KeptDay.Where(node, scene);
        var ground = Banc() is { } banc ? DayFacts.Ground(Project, banc, out _) : null;
        var had = scene.FindChildren("*", nameof(Marker3D), true, false).OfType<Marker3D>().Select(marker => KeptDay.Where(marker, scene).Origin).ToList();
        // In front of it, or beside where another place is there already.
        float turn = MathF.Atan2(stands.Basis.Z.X, stands.Basis.Z.Z);
        var spot = Enumerable.Range(0, 24).Select(at => (Turn: turn + Mathf.Tau / 8 * at, Far: 1.5f + at / 8)).Select(at =>
        {
            var there = stands.Origin + new Vector3(MathF.Sin(at.Turn), 0, MathF.Cos(at.Turn)) * at.Far;
            return ground?.At(new Vec3(there.X, there.Y, there.Z), 1) is { } found ? new Vector3((float)found.Ground.X, (float)found.Ground.Y, (float)found.Ground.Z) : there;
        }).FirstOrDefault(there => had.All(other => other.DistanceTo(there) > 0.5f), stands.Origin);
        string hour = kept.Of(other).Count > 1 ? $" {CharacterDay.Clock(part.From).Replace(':', '-')}" : "";
        string name = PlacementNumber().Replace(node.Name.ToString(), "") + (part.Does == DayDoes.Sleeps ? " bed" : part.Does == DayDoes.GoesHome ? " home" : $" place{hour}");
        var place = new Marker3D { Name = name, GizmoExtents = 0.5f };
        var parent = scene.GetNodeOrNull<Node3D>(KeptDay.PlacesNode);
        bool made = parent is null;
        parent ??= new Node3D { Name = KeptDay.PlacesNode };
        place.Transform = (made ? Transform3D.Identity : KeptDay.Where(parent, scene).AffineInverse()) * new Transform3D(Basis.FromEuler(new Vector3(0, turn, 0)), spot);
        // The name it will have, as the day names it by its path.
        for (int number = 2; parent.HasNode(place.Name.ToString()); number++) place.Name = $"{name} {number}";
        string path = $"{node.GetPathTo(scene)}/{KeptDay.PlacesNode}/{place.Name}";

        UndoRedo!.CreateAction($"New place: {place.Name}", customContext: node);
        if (made) Join(scene, parent);
        Join(parent, place);
        UndoRedo.AddDoMethod(node, GodotObject.MethodName.SetMeta, KeptDay.Meta,
            kept.With(other, [.. kept.Of(other).Select((one, at) => at == index ? one with { Place = path } : one)]).Value!.Value);
        UndoRedo.AddUndoMethod(node, GodotObject.MethodName.SetMeta, KeptDay.Meta, node.GetMeta(KeptDay.Meta));
        UndoRedo.CommitAction();

        void Join(Node to, Node child)
        {
            UndoRedo.AddDoMethod(to, Node.MethodName.AddChild, child, true);
            UndoRedo.AddDoProperty(child, Node.PropertyName.Owner, scene);
            UndoRedo.AddDoReference(child);
            UndoRedo.AddUndoMethod(to, Node.MethodName.RemoveChild, child);
        }
    }
}
