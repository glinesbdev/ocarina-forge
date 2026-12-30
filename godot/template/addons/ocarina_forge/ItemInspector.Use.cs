using System.Text.Json.Nodes;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>What happens when Link uses an item of the author's own (<see cref="OwnItemUse"/>), and the item on the ground of a map.</summary>
public partial class ItemSettings
{
    const string Use = "When Link uses it", Itself = "Itself",
        Throws = "He takes it out and throws it", Ahead = "He throws it ahead at once (Preview)", Yours = "Something of yours happens";

    static bool s_looking;

    void AddUse(List<InspectorField> fields, OwnItem own, OwnItemEdits edits, OwnItemFacts facts, DumpFolder dump)
    {
        // (a thing he only has is never in his hand)
        if (!facts.OwnSquare) return;
        var use = OwnItemUse.Read(Project, own.Id);
        string usual = $"What {own.From} does";
        fields.Add(new InspectorField(Use, "when_used", "What happens", $"What Link does with it once it is chosen in Quick Select Items and he presses ZR. {usual}: the game does it, "
            + "which works for what he does not use up. The others are done by a script Forge writes into your mod.")
        {
            Choices = [("", [usual, Throws, Ahead, Yours])],
            Get = () => use.Kind switch { OwnItemUse.Throws => Throws, OwnItemUse.Ahead => Ahead, OwnItemUse.Yours => Yours, _ => usual },
            Set = value => Choose(value.AsString() switch { Throws => OwnItemUse.Throws, Ahead => OwnItemUse.Ahead, Yours => OwnItemUse.Yours, _ => "" }),
            Revert = () => Choose(""),
            Changed = () => use.Any,
        });
        if (!use.Any)
        {
            if (facts.CannotBeUsed is { } unused) fields.Add(Note(Use, "used_up", unused, warning: true));
            AddRefused(fields, Use);
            return;
        }
        if (OwnItemUse.WhyNot(dump, own.From, edits.Bag) is { } not) fields.Add(Note(Use, "no_use", $"Nothing happens: {not}.", warning: true));

        string missing = "";
        var thing = use.Kind == OwnItemUse.Yours ? null : use.Thing(dump, Project, own, out missing);
        if (use.Kind != OwnItemUse.Yours)
        {
            fields.Add(new InspectorField(Use, "takes_out", "Takes out", "What Link takes out: the item itself, another item or an actor of yours, or a thing of the game's. "
                + (use.Kind == OwnItemUse.Ahead ? "Only bombs are here: nothing else goes off when a script throws it." : "Only what he can lift over his head is here."))
            {
                Choices = Things(own, use.Kind, dump),
                Get = () => use.Takes.Length == 0 ? Itself : use.Takes.TrimStart(':'),
                Set = value => Take(value.AsString()),
                Revert = () => Take(Itself),
                Changed = () => use.Takes.Length > 0,
            });
            if (LiftableThings.List(dump, out var ready) is null)
            {
                fields.Add(Note(Use, "looking", "Looking for all that Link can lift in the game. The list is longer in a moment."));
                Await(ready);
            }
            if (thing is null) fields.Add(Note(Use, "no_thing", $"Nothing happens: {missing}. Choose what he takes out.", warning: true));
        }
        if (use.Kind == OwnItemUse.Throws && thing is { } lifted)
        {
            const string tip = "What Link needs to lift it over his head. For a thing of the game's, the game says it.";
            if (lifted.Own)
                fields.Add(new InspectorField(Use, "lift", "Who can lift it", tip)
                {
                    Choices = [("", Enum.GetValues<LiftGrade>().Select(LiftableThings.Who).ToList())],
                    Get = () => LiftableThings.Who(use.Lift),
                    Set = value => Change("Change who can lift it", OwnItemUse.LiftKey, OwnItemUse.Word(Enum.GetValues<LiftGrade>().First(grade => LiftableThings.Who(grade) == value.AsString()))),
                    Revert = () => Change("Change who can lift it", OwnItemUse.LiftKey, null),
                    Changed = () => use.Lift != LiftGrade.Anyone,
                });
            else fields.Add(InspectorField.Fixed(Use, "lift", "Who can lift it", LiftableThings.Who(lifted.Facts.Grade), tip));
            if (lifted.Own && lifted.Facts.Grade != use.Lift)
                fields.Add(Note(Use, "easier", $"Another item of yours takes it out too, and says that {LiftableThings.Who(lifted.Facts.Grade).ToLowerInvariant()} can lift it. That holds for both.", warning: true));
            if (lifted.Facts.CanSetDown)
                Tick("puts_back", "B puts it back", "Preview. While he holds it, B sets it down and puts it back in his bag. Off: he sets it down with A or throws it, and it is used.", OwnItemUse.PutsBackKey, use.PutsBack);
            else fields.Add(Note(Use, "throw_only", "The game lets Link only throw it, not set it down, so he cannot put it back either."));
        }
        Tick("uses_up", "Uses one up", "Using it takes one away. Off: he has it, and uses it as often as he likes.", OwnItemUse.UsesUpKey, use.UsesUp);
        if (use.UsesUp)
        {
            Number("most", "How many he can carry", $"The number of its own that it has in the bag, whatever he has of {own.From}.", OwnItemUse.MostKey, use.Most, OwnItemUse.Usual, OwnItemUse.Largest);
            Number("at_once", "How many he gets at once", "Preview. What one that lies on the ground gives, or one that a pot or an enemy drops. A chest, a shop and a conversation give one.",
                OwnItemUse.AtOnceKey, Math.Min(use.AtOnce, use.Most), 1, use.Most);
        }
        fields.Add(Note(Use, "how", use.Kind switch
        {
            OwnItemUse.Throws => "Link chooses it in Quick Select Items and presses ZR. Once the thing is over his head, the item puts itself away and the item of the game's he had before is chosen: "
                + "only then does the game let him throw. He chooses yours again for the next one, and needs one of the game's items for it. Nothing is taken out while someone to talk to, a chest or a door is right before him. "
                + "Preview: seen in the game with a bomb of a mod made by hand, and with nothing else yet.",
            OwnItemUse.Ahead => "Link chooses it in Quick Select Items and presses ZR. It flies from before him, lit, and the item stays chosen. He does not move his arms for it. Preview: not seen in the game yet.",
            _ => "Link chooses it in Quick Select Items and presses ZR. Nothing happens by itself: a script of yours says what does. Preview: not seen in the game yet as Forge writes it.\n"
                + $"import {{ items }} from \"./{OwnItemEvents.Generated}\";\nitems.{own.Id}.used.on((e) => {{ }});",
        }));
        if (use.Kind == OwnItemUse.Yours)
            fields.Add(new InspectorField(Use, "copy", "Copy these lines for a script", "Copies them, to paste into a script of your mod.")
                { Press = _ => DisplayServer.ClipboardSet($"import {{ items }} from \"./{OwnItemEvents.Generated}\";\n\nitems.{own.Id}.used.on((e) => {{\n  \n}});\n") });
        AddRefused(fields, Use);

        void Choose(string kind)
        {
            var values = new List<(string, JsonNode?)> { (OwnItemUse.Key, kind.Length > 0 ? kind : null) };
            // (a boomerang that is gone after one throw is not what anyone means)
            if (kind.Length > 0 && !use.Any && !facts.UsedUp && OwnItems.Root(Project, own.Id)[OwnItemUse.UsesUpKey] is null) values.Add((OwnItemUse.UsesUpKey, false));
            // Bombs and other things are lists apart: one that is not in the new one is not kept.
            if (kind == OwnItemUse.Ahead && (use with { Kind = kind }).Thing(dump, Project, own, out _) is null) values.Add((OwnItemUse.TakesKey, Bomb(dump)));
            // (each choice a step of its own: Godot makes one of two that are named alike, and only some of them change what the scripts hear)
            Several($"Change what happens when Link uses it ({(kind.Length > 0 ? kind : "as the game's")})", [.. values]);
        }
        void Take(string value) => Change("Change what he takes out", OwnItemUse.TakesKey, value == Itself ? null
            : OwnItems.Ids(Project).Contains(value) || OwnActors.Ids(Project).Contains(value) ? OwnItems.Named(value) : value);
        void Tick(string name, string label, string tip, string key, bool now) => fields.Add(new InspectorField(Use, name, label, tip)
        {
            Type = Variant.Type.Bool, Get = () => now, Set = value => Change($"Change {label.ToLowerInvariant()}", key, value.AsBool() ? null : false),
            Revert = () => Change($"Change {label.ToLowerInvariant()}", key, null), Changed = () => !now,
        });
        void Number(string name, string label, string tip, string key, int now, int plain, int most) => fields.Add(new InspectorField(Use, name, label, tip)
        {
            Type = Variant.Type.Int, Hint = PropertyHint.Range, HintText = $"1,{most}",
            Get = () => now, Set = value => Change($"Change {label.ToLowerInvariant()}", key, value.AsInt32() is var given && given != plain ? given : null),
            Revert = () => Change($"Change {label.ToLowerInvariant()}", key, null), Changed = () => now != plain,
        });
        void Change(string action, string key, JsonNode? value) => Several(action, (key, value));
    }

    /// <summary>Changes what the item does, and has the author's scripts hear of it by its name, as one step to undo.</summary>
    void Several(string action, params (string Key, JsonNode? Value)[] values) =>
        ModFileWatch.Step(UndoRedo, $"{action}: {File.Name}", [File.Path, $"{ModOverlay.Folder}/{ModScripts.Folder}/{OwnItemEvents.Generated}"], () =>
        {
            foreach (var (key, value) in values) OwnItems.Set(Project, File.Name, key, value);
            OwnItemEvents.Refresh(Project);
        });

    /// <summary>The game's bomb that Link has, for an item that is none itself.</summary>
    static string? Bomb(DumpFolder dump) => LiftableThings.Of(dump, "Item_Bomb") is { Fuse: true } ? "Item_Bomb"
        : LiftableThings.List(dump, out _)?.FirstOrDefault(thing => thing.Facts.Fuse).Actor;

    /// <summary>What an item can take out, in groups.</summary>
    static List<(string Heading, IReadOnlyList<string> Values)> Things(OwnItem own, string kind, DumpFolder dump)
    {
        bool Fits(LiftFacts? facts) => facts is not null && (kind != OwnItemUse.Ahead || facts.Fuse);
        var mine = OwnItems.All(Project).Where(item => item.Id != own.Id).Select(item => (item.Id, item.From)).Concat(OwnActors.All(Project).Select(actor => (actor.Id, actor.From)))
            .Where(item => Fits(LiftableThings.Of(dump, item.From))).Select(item => item.Id).ToList();
        var groups = new List<(string, IReadOnlyList<string>)> { ("", Fits(LiftableThings.Of(dump, own.From)) ? [Itself] : []), ("Your own", mine) };
        groups.AddRange((LiftableThings.List(dump, out _) ?? []).Where(thing => Fits(thing.Facts)).GroupBy(thing => thing.Facts.Kind)
            .OrderBy(group => group.Key == "Other things").ThenBy(group => group.Key, StringComparer.Ordinal).Select(group => (group.Key, (IReadOnlyList<string>)[.. group.Select(thing => thing.Actor)])));
        return groups;
    }

    /// <summary>Shows the rows again once the game's things are known.</summary>
    static void Await(Task ready)
    {
        if (s_looking) return;
        s_looking = true;
        ready.ContinueWith(_ => Callable.From(Known).CallDeferred(), TaskScheduler.Default);
    }

    static void Known()
    {
        s_looking = false;
        if (ModFileWatch.Current is not { } watch) return;
        foreach (var rows in ModFileWatch.Users(watch).OfType<FieldsPanel>()) rows.Later();
    }

    // ---- On the ground

    void AddGround(List<InspectorField> fields, OwnItem own) =>
        fields.Add(new InspectorField(Item, "put_one", "Put one on the ground", $"Puts one in the open map, before the camera, for Link to pick up. {own.Id}.tscn in its folder can be dragged from FileSystem into a map too. "
            + "He takes it once: tick \"Comes back after a load\" on the placed one to have it there again.")
        {
            Press = _ => EditorInterface.Singleton.GetEditorToaster().PushToast(OwnItemGroundMaker.Place(Project, own.Id, UndoRedo)),
        });

    /// <summary>Has the item look like another, and those that lie in maps with it.</summary>
    void Shape(OwnItem own, ActorLook look) => ModFileWatch.Step(UndoRedo, $"Change look: {File.Name}", [File.Path, $"{OwnItems.Folder}/{own.Id}/{own.Id}.tscn"], () =>
    {
        OwnItems.Set(Project, own.Id, OwnItemEdits.LookKey, OwnItemEdits.LookNode(look));
        if (System.IO.File.Exists(OwnItems.Disk(Project, own.Id, own.Id + ".tscn"))) OwnItemGroundMaker.Make(Project, own.Id);
    });

    /// <summary>What the Inspector says of a placed one: whose it is, and the way to its settings.</summary>
    internal static void AddPlaced(List<InspectorField> fields, string section, string project, string id)
    {
        if (!System.IO.File.Exists(OwnItems.Disk(project, id, OwnItems.File)))
        {
            fields.Add(Note(section, "own_problem", $"{id} is not in your mod, so it is not placed.", warning: true));
            return;
        }
        fields.Add(Note(section, "own_item", $"Link gets your item {id} when he walks over it. Preview: not seen in the game yet."));
        fields.Add(new InspectorField(section, "open_own", $"Open {id}", "Its file, where its name, look and what it does are set.")
            { Press = _ => EditorInterface.Singleton.EditResource(ResourceLoader.Load("res://" + OwnItems.Shown(id))) });
    }
}
