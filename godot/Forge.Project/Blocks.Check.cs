using System.Globalization;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// What is wrong with a rule, a damage rule or a condition, in the words its card shows.
/// </summary>
public static partial class Blocks
{
    // ---- checking ----

    public static bool ValidNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    static bool ValidWhole(string text, long least, long most, out long value)
    {
        value = 0;
        if (!ValidNumber(text, out double number) || number != Math.Floor(number) || number < least || number > most) return false;
        value = (long)number;
        return true;
    }

    static readonly Regex TypeName = new(@"^[A-Za-z0-9_]{1,63}$", RegexOptions.Compiled);
    const string NoOwnWorn = "an item of yours cannot be named here: none can be made from what Link holds or wears.";
    static readonly Regex MapName = new(@"^[A-Za-z0-9_.\-]{1,63}$", RegexOptions.Compiled);

    static void CheckNumber(List<string> problems, string label, string text, double least, double most, bool whole = false, bool quarters = false)
    {
        if (!ValidNumber(text, out double number)) problems.Add($"{label}: the number is not a number.");
        else if (number < least || number > most) problems.Add($"{label}: the number is from {least.ToString(CultureInfo.InvariantCulture)} to {most.ToString(CultureInfo.InvariantCulture)}.");
        else if (whole && number != Math.Floor(number)) problems.Add($"{label}: the number is a whole number.");
        else if (quarters && number * 4 != Math.Floor(number * 4)) problems.Add($"{label}: hearts go by quarters (0.25).");
    }

    /// <summary>What is wrong with one row, in the words the row shows; empty when it is complete.</summary>
    public static List<string> ProblemsOf(BlockRow row) => [.. InputProblems(row), .. CheckRow(WithSamples(row))];

    /// <summary>What is wrong with a row whose boxes hold values and no inputs (a log line may have the row's own).</summary>
    static List<string> CheckRow(BlockRow row)
    {
        var problems = new List<string>();
        string arg = row.When.Arg.Trim();
        switch (row.When.Kind)
        {
            case "flag":
                if (arg.Length == 0) problems.Add("Name the flag.");
                else if (!FlagHooks.ValidFlag(arg))
                    problems.Add("A flag's name has letters, digits, _ and . only (a struct path such as PlayerStatus.Life is fine).");
                if (row.If.Op != "any")
                {
                    if (!Ops.Any(item => item.Op == row.If.Op)) problems.Add("Choose how the new value is compared.");
                    else if (NeedsNumber(row.If.Op) && !ValidNumber(row.If.Value, out _)) problems.Add("The number to compare with is not a number.");
                }
                break;
            case "map":
                if (ListProblem(arg, MapName.IsMatch, "A map's name has letters, digits, _, . and - only (or leave it empty for any map).") is { } noMap) problems.Add(noMap);
                break;
            case "item":
                if (ListProblem(arg, ActorName.IsMatch, "An item's name has letters, digits and _ only, such as Item_Bomb (or leave it empty for any item).") is { } noItem) problems.Add(noItem);
                break;
            case "item-used":
                if (ListProblem(arg, name => IsOwn(name, out _) && ActorName.IsMatch(name), "Name an item of your own, such as :StarBomb: pick one from the list (or leave it empty for any item of yours).") is { } notOwn) problems.Add(notOwn);
                break;
            case "equipment":
                if (IsOwn(arg, out _)) problems.Add(char.ToUpperInvariant(NoOwnWorn[0]) + NoOwnWorn[1..]);
                else if (arg.Length > 0 && !TypeName.IsMatch(arg)) problems.Add("What he puts on has letters, digits and _ only, such as Weapon_Shield_Hylian (or leave it empty for any change).");
                break;
            case "enter" or "leave" or "after" or "every" or "time" or "song" or "doing" or "saved" or "loaded" or "hearts" or "magic" or "rupees":
                if (ArgProblem(row.When.Kind, arg) is { } wrong) problems.Add(wrong);
                break;
            case "actor" or "animation":
                // Every actor of the game would be hundreds a map: the rule names one actor file.
                const string nameIt = "Name the actor's file, such as Enemy_Octorok (letters, digits and _).";
                if ((NamesOf(arg).Count == 0 ? nameIt : ListProblem(arg, ActorName.IsMatch, nameIt)) is { } noActor) problems.Add(noActor);
                break;
            case "hit" or "link-hit" or "blocks" or "link-blocks" or "died" or "lifted" or "thrown":
                if (WaitsForAll(row.When) && NamesOf(arg).Count == 0) problems.Add("Name the actors that all have to be defeated, or choose any of these.");
                else if (ListProblem(arg, ActorName.IsMatch, "An actor's file has letters, digits and _ only, such as Enemy_Octorok (or leave it empty for every actor).") is { } noFile) problems.Add(noFile);
                break;
            case "cutscene" or "moment":
                if (arg.Length > 0 && !Cutscenes.IsName(arg)) problems.Add("A cutscene's name has letters, digits, _ and spaces only (or leave it empty for any cutscene).");
                break;
            case "talk-begins" or "talk-ends":
                if (arg.Length > 0 && TalkNameProblem(arg) is { } unnamed) problems.Add($"{char.ToUpperInvariant(unnamed[0])}{unnamed[1..].TrimEnd('.')} (or leave it empty for any conversation).");
                break;
            case "quest":
                if (QuestProblem(row.When) is { } lacks) problems.Add(char.ToUpperInvariant(lacks[0]) + lacks[1..]);
                break;
            case ButtonPrompts.Pressed:
                if (arg.Length > 0 && ButtonPrompts.WordProblem(arg) is { } noWord) problems.Add(char.ToUpperInvariant(noWord[0]) + noWord[1..]);
                break;
            case "screen-button":
                if (arg.Length > 0 && ScreenNameProblem(arg) is { } unlike) problems.Add($"{char.ToUpperInvariant(unlike[0])}{unlike[1..].TrimEnd('.')} (or leave it empty for any screen).");
                break;
            case "function":
                if (arg.Length == 0) problems.Add("Name the function.");
                else if (!FunctionName.IsMatch(arg)) problems.Add("A function's name starts with a letter and has letters, digits, _ and spaces only, such as heal Link.");
                break;
            default:
                problems.Add("Choose what the rule waits for.");
                break;
        }
        int tests = Tests(row.And).Count();
        if (tests > MostConditions) problems.Add($"At most {MostConditions} conditions.");
        int number = 0;
        void CheckAll(List<BlockCondition> items, int depth)
        {
            foreach (var item in items)
            {
                if (item.IsGroup)
                {
                    if (item.Group is not ("any" or "all")) problems.Add("Choose whether a group needs any or all of its conditions.");
                    if (item.Children.Count == 0) problems.Add("A group has no conditions: add one, or take the group away.");
                    if (depth >= DeepestGroup) problems.Add($"Groups go at most {DeepestGroup} deep.");
                    CheckAll(item.Children, depth + 1);
                    continue;
                }
                number++;
                string label = $"Condition {number}";
                problems.AddRange(ProblemsOf(item, row.When.Kind).Select(text => $"{label}: {text}"));
            }
        }
        CheckAll(row.And, 1);
        if (row.Then.Count == 0) problems.Add("Add something to do.");
        if (row.Then.Count > MostActions) problems.Add($"At most {MostActions} things to do.");
        for (int i = 0; i < row.Then.Count; i++)
        {
            var action = row.Then[i];
            string label = row.Then.Count > 1 ? $"Action {i + 1}" : "";
            void Say(string text) => problems.Add(label.Length == 0 ? char.ToUpperInvariant(text[0]) + text[1..] : $"{label}: {text}");
            void CheckHoles(BlockAction action)
            {
                foreach (string hole in GameValues.NamesIn(action.Text).Where(hole => !Knows(row.When.Kind, hole) && FindInput(row, hole) is null))
                    problems.Add((label.Length == 0 ? "" : label + ": ") + $"{{{hole}}} is not known here: use {KnownWords(row)}.");
                if (OwnItemHoleProblem(action.Text) is { } colon) Say(colon);
            }
            switch (action.Kind)
            {
                case "log":
                    if (action.Text.Trim().Length == 0) Say($"write what the log line says.");
                    CheckHoles(action);
                    break;
                case "wait" or "navi" or "sound" or "message" or "travel":
                    CheckHoles(action);
                    foreach (string text in MoreProblems(action, row.When.Kind, last: i == row.Then.Count - 1)) Say(text);
                    break;
                case "set-flag":
                    if (action.Name.Trim().Length == 0) Say($"name the flag to set.");
                    else if (!FlagHooks.ValidFlag(action.Name.Trim())) Say($"a flag's name has letters, digits, _ and . only.");
                    if (action.Op is "add" or "sub") { if (!ValidWhole(action.Number, 1, int.MaxValue, out _)) Say("how much is a whole number of 1 or more."); }
                    else if (action.Op.Length > 0) Say("choose how the flag changes.");
                    else if (!ValidWhole(action.Number, int.MinValue, int.MaxValue, out _)) Say($"the value is a whole number (1 turns a switch on, 0 off).");
                    break;
                case "give-item" or "take-item":
                    if (!ActorName.IsMatch(action.Name.Trim())) Say($"name the item, such as Item_Bomb (letters, digits and _).");
                    if (!ValidWhole(action.Number, 1, 999, out _)) Say($"how many is a whole number from 1 to 999.");
                    break;
                case "equip":
                    if (BlockValues.ValueOf(action) is not { } slot || BlockValues.SlotOf(slot.Id) is null) { Say("choose what Link changes: his sword, shield, tunic, mask or boots."); break; }
                    if (!slot.ChangeOps.Contains(action.Op)) { Say($"choose to put on or take off {slot.Words}."); break; }
                    if (action.Op == "off") break;
                    string wear = action.Name.Trim();
                    if (wear is BlockValues.NoEquipment or "Armor_Adult_Normal") Say("to wear nothing there (for the tunic: the Kokiri Tunic), choose take off.");
                    else if (IsOwn(wear, out _)) Say(NoOwnWorn);
                    else if (!TypeName.IsMatch(wear)) Say($"name what he puts on, such as {BlockValues.EquipmentFor(slot.Id)![0].Name} (letters, digits and _).");
                    else if (BlockValues.Equipment.FirstOrDefault(item => item.Name == wear) is { Name: not null } other && other.Slot != BlockValues.SlotOf(slot.Id))
                        Say($"{wear} is {other.Note}, which does not go there ({slot.Words}).");
                    break;
                case "spawn":
                    if (!ActorName.IsMatch(action.Name.Trim())) Say($"name the actor's type, such as Enemy_Octorok (letters, digits and _).");
                    var at = action.At ?? new BlockPlace();
                    if (!Facings.Any(item => item.Id == at.Facing)) Say("choose which way it faces.");
                    if (at.Kind == "link")
                    {
                        if (!Sides.Any(item => item.Id == at.Side)) Say("choose which side of Link.");
                        CheckNumber(problems, label.Length == 0 ? "Metres" : label + " (metres)", at.Distance, at.Side == "x" ? -1000 : 0, 1000);
                    }
                    else if (at.Kind is "point" or "placement")
                    {
                        if (!MapName.IsMatch(at.Map.Trim()))
                            Say(at.Kind == "point" ? "pick the point: select a node in a map's Actors scene, then Use the selected."
                                : "pick the actor: select one in a map's Actors scene, then Use the selected.");
                        else if (!ValidNumber(at.X, out _) || !ValidNumber(at.Y, out _) || !ValidNumber(at.Z, out _)) Say("the point is not three numbers.");
                    }
                    else Say("choose where it appears.");
                    if (action.Op is "alive" or "total")
                    {
                        if (!ValidWhole(action.Number, 1, MostSpawned, out _)) Say($"how many at most is a whole number from 1 to {MostSpawned}.");
                    }
                    else if (action.Op.Length > 0) Say("choose how many it makes.");
                    break;
                case "actor":
                    string target = TargetOf(action);
                    if (!ActorTargets.Any(item => item.Id == target)) Say("choose which actors it changes.");
                    else if (!TargetsFor(row.When.Kind).Contains(target))
                        Say($"\"{ActorTargets.First(item => item.Id == target).Words.Replace(" of", "", StringComparison.Ordinal)}\" comes with another trigger: choose which actors it changes.");
                    if (target is "event" or "dealer")
                    {
                        if (action.Name.Trim().Length > 0 && !ActorName.IsMatch(action.Name.Trim())) Say("an actor's file has letters, digits and _ only (or leave it empty for any).");
                    }
                    else if (!ActorName.IsMatch(action.Name.Trim())) Say("name the actor's file, such as Enemy_Octorok (letters, digits and _).");
                    if (target == "near") CheckNumber(problems, label.Length == 0 ? "Metres" : $"{label} (metres)", action.Within ?? "", 0.5, FarthestNear, whole: false);
                    var changed = BlockProperties.LiveProperties.FirstOrDefault(item => item.Id == action.Text);
                    if (changed is null) { Say("choose what of the actor to change."); break; }
                    if (!changed.Ops.Contains(action.Op)) { Say($"choose how its {changed.Words} changes."); break; }
                    // Set to 0 defeats the actor; a change is at least 1.
                    if (changed.Id == "health")
                        CheckNumber(problems, label.Length == 0 ? "Health" : $"{label} (health)", action.Number, action.Op == "set" ? 0 : 1, changed.Most, whole: true);
                    break;
                case "run":
                    if (action.Name.Trim().Length == 0) Say("name the function to run.");
                    break;
                case "cutscene":
                    if (action.Name.Trim().Length == 0) Say("name the cutscene to play.");
                    else if (!Cutscenes.IsName(action.Name.Trim())) Say("a cutscene's name has letters, digits, _ and spaces only.");
                    break;
                case "talk":
                    if (TalkNameProblem(action.Name.Trim()) is { } unnamed) Say(unnamed);
                    break;
                case "quest":
                    if (QuestProblem(action) is { } lacks) Say(lacks);
                    break;
                case "screen":
                    foreach (string text in ScreenProblems(action)) Say(text);
                    break;
                case "hud":
                    foreach (string text in HudProblems(action)) Say(text);
                    break;
                case "map-sound" or "actor-sound":
                    foreach (string text in SoundProblems(action, row.When.Kind)) Say(text);
                    break;
                case ButtonPrompts.Kind:
                    foreach (string text in PromptProblems(action)) Say(text);
                    break;
                case MapMarkers.Kind:
                    foreach (string text in MarkerProblems(action, row.When.Kind)) Say(text);
                    break;
                case "world":
                    if (BlockProperties.World(action.Name) is not { } state) Say("choose the world's state.");
                    else if (state.Status == BlockStatus.LeftOut) Say($"\"{state.Words}\" is left out: {state.Note}");
                    if (action.Op is not ("on" or "off")) Say("choose on or off.");
                    break;
                case "link":
                    var property = LinkProperties.FirstOrDefault(item => item.Id == action.Name);
                    if (property.Id is null) { Say("choose what of Link to change."); break; }
                    if (!ChangeOps.Any(item => item.Op == action.Op)) { Say("choose to set, increase or decrease."); break; }
                    string what = char.ToUpperInvariant(property.Words[0]) + property.Words[1..];
                    // A set can be any value Link can have; a change is at least the smallest step.
                    double least = action.Op == "set" ? property.Least : property.Id == "hearts" ? 0.25 : 1;
                    CheckNumber(problems, label.Length == 0 ? what : $"{label} ({property.Words})", action.Number, least, property.Most,
                        whole: property.Id != "hearts", quarters: property.Id == "hearts");
                    break;
                default:
                    Say($"choose what to do.");
                    break;
            }
        }
        return problems;
    }

    /// <summary>What is wrong with one damage rule; empty when it is complete.</summary>
    public static List<string> ProblemsOf(DamageBlock rule)
    {
        var problems = new List<string>();
        if (rule.Side is not ("taken" or "dealt")) problems.Add("Choose whose hits the rule changes.");
        if (rule.From.Trim().Length > 0 && !ActorName.IsMatch(rule.From.Trim())) problems.Add("Who dealt it: a type name has letters, digits and _ only (or leave it empty for every hit).");
        if (rule.Target.Trim().Length > 0 && !ActorName.IsMatch(rule.Target.Trim())) problems.Add("Who is hit: a type name has letters, digits and _ only (or leave it empty).");
        // (a rule is of one kind of damage, which a mod's own sword does not say)
        if (rule.With.Trim().Length > 0 && !BlockEvents.HitThings.Any(item => item.Name == rule.With.Trim()))
            problems.Add($"Hit with: an item or a kind of damage from the list, such as Weapon_Sword_Master or smallWeapon, not {rule.With.Trim()} (or leave it empty for every hit).");
        else if (BlockEvents.HitItemOf(rule.With.Trim()) is { } item && rule.From.Trim() is { Length: > 0 } and not "Player")
            problems.Add($"Hit with {item.Name}: that is Link's, so no hit from {rule.From.Trim()} is dealt with it. Choose a kind of damage, such as body.");
        var used = new[] { rule.Scale, rule.Add, rule.Min, rule.Max }.Count(text => text.Trim().Length > 0);
        if (used == 0) problems.Add("Say what the rule does to a hit: multiply it, add to it, or keep it above or below a number.");
        if (rule.Scale.Trim().Length > 0) CheckNumber(problems, "Multiply by", rule.Scale, 0, 1000);
        if (rule.Add.Trim().Length > 0) CheckNumber(problems, "Add (quarter hearts)", rule.Add, -1000, 1000, whole: true);
        if (rule.Min.Trim().Length > 0) CheckNumber(problems, "At least (quarter hearts)", rule.Min, 0, 1000, whole: true);
        if (rule.Max.Trim().Length > 0) CheckNumber(problems, "At most (quarter hearts)", rule.Max, 0, 1000, whole: true);
        if (ValidNumber(rule.Min, out double least) && ValidNumber(rule.Max, out double most) && least > most) problems.Add("The least a hit does cannot be more than the most.");
        if (ActionsOf(rule) is { } then) problems.AddRange(ProblemsOf(then));
        return problems;
    }

    /// <summary>The values a text can have here, for the note on one it cannot: what is there by name, and some of what the game always has.</summary>
    static string KnownWords(BlockRow row)
    {
        const string any = "one of the game's values from the list, such as {link:hearts}, {map:name} or {flag:Name}";
        string own = string.Join(", ", row.AllInputs.Select(input => input.Name.Trim()).Concat(HolesOf(row.When.Kind)).Select(item => $"{{{item}}}"));
        return own.Length == 0 ? any : $"{own}, or {any}";
    }

    /// <summary>What is wrong with one test of a condition, in the words the row shows; empty when it is complete.</summary>
    public static List<string> ProblemsOf(BlockCondition test, string kind = "flag")
    {
        var problems = new List<string>();
        string arg = test.Arg.Trim(), value = test.Value.Trim();
        if (BlockEvents.AnyField(test.Subject) is { } any)
        {
            if (BlockEvents.Field(kind, test.Subject) is not { } field)
                problems.Add($"{any.Words} comes with another trigger: choose what to test.");
            else if (field.Status == BlockStatus.LeftOut) problems.Add($"{field.Words} is left out: {field.Note}");
            else if (!OpsFor(test.Subject).Contains(test.Op)) problems.Add("choose how it is compared.");
            else if (field.Number && !ValidNumber(value, out _)) problems.Add("the number to compare with is not a number.");
            else if (!field.Number && value.Length == 0) problems.Add($"name what {field.Words} is.");
            else if (!field.Allows(value) && field.Name == "hit:with")
                problems.Add($"{field.Words} is an item or a kind of damage from the list, such as Weapon_Sword_Master or smallWeapon, not {value}.");
            else if (!field.Number && !field.Allows(value))
                problems.Add($"{field.Words} is one of {string.Join(", ", field.Choices!.Select(choice => choice.Name))}, not {value}.");
            else if (test.Subject is "equipment:now" or "equipment:was" or "hit:blocker" && IsOwn(value, out _)) problems.Add(NoOwnWorn);
            else if (test.Subject == "hit:blocker" && BlockValues.Equipment.FirstOrDefault(item => item.Name == value) is { Name: not null, Slot: not "shield" } other)
                problems.Add($"{value} is {other.Note}, which is no shield.");
            return problems;
        }
        if (!Subjects.Any(item => item.Id == test.Subject)) { problems.Add("choose what to test."); return problems; }
        if (!OpsFor(test.Subject).Contains(test.Op)) { problems.Add("choose how it is compared."); return problems; }
        switch (test.Subject)
        {
            case "flag":
                if (arg.Length == 0) problems.Add("name the flag.");
                else if (!FlagHooks.ValidFlag(arg)) problems.Add("a flag's name has letters, digits, _ and . only.");
                break;
            case "item:count" or "item:total":
                if (!ActorName.IsMatch(arg)) problems.Add("name the item, such as Item_Bomb (letters, digits and _).");
                break;
            case "map:file":
                if (!MapName.IsMatch(value)) problems.Add("name the map, such as KokiriForest_Child.");
                return problems;
            case "cutscene:playing":
                if (value != BlockValues.NoEquipment && !Cutscenes.IsName(value)) problems.Add("name the cutscene, or none.");
                return problems;
            case "talk:open":
                if (TalkNameProblem(value) is not null) problems.Add("name the conversation, or none.");
                return problems;
            case "quest":
                if (QuestProblem(test) is { } lacks) problems.Add(lacks);
                return problems;
            case "screen":
                if (ScreenNameProblem(arg) is { } unshown) problems.Add(unshown);
                return problems;
            case "hud":
                if (HudNameProblem(arg) is { } unhidden) problems.Add(unhidden);
                return problems;
            case "map-sound":
                if (MapSoundProblem(arg) is { } unheard) problems.Add(unheard);
                return problems;
            case "area":
                if (!TriggerAreas.IsName(value)) problems.Add("name the trigger area: pick one from the list.");
                return problems;
            case "defeated":
                if (NamesOf(arg).Count == 0) problems.Add("name the actors.");
                else if (ListProblem(arg, ActorName.IsMatch, "an actor's file has letters, digits and _ only, such as Enemy_Octorok.") is { } unlike) problems.Add(unlike);
                return problems;
            case "world":
                if (BlockProperties.World(arg) is null) problems.Add("choose the world's state.");
                return problems;
            case "time:hour":
                CheckHour(problems, value);
                return problems;
            case "link:age":
                if (value is not ("child" or "adult")) problems.Add("Link's age is child or adult.");
                return problems;
            case "game:doing":
                if (!GameDoing.Is(value)) problems.Add($"what the game is doing is {GameDoing.Names}.");
                return problems;
            case var _ when BlockValues.SlotOf(test.Subject) is { } slot:
                string worn = BlockValues.ShortOf(test.Subject), example = BlockValues.EquipmentFor(test.Subject)![0].Name;
                if (IsOwn(value, out _)) problems.Add(NoOwnWorn);
                else if (!TypeName.IsMatch(value)) problems.Add($"name the {worn}, such as {example}, or none.");
                else if (BlockValues.Equipment.FirstOrDefault(item => item.Name == value) is { Name: not null } known && known.Slot != slot)
                    problems.Add($"{value} is {known.Note}, which is never Link's {worn}.");
                return problems;
        }
        if (NeedsNumber(test.Op))
        {
            if (!ValidNumber(value, out double number)) problems.Add("the number to compare with is not a number.");
            else if (test.Subject is "link:hearts" or "link:maxHearts" && number * 4 != Math.Floor(number * 4)) problems.Add("hearts go by quarters (0.25).");
            else if (test.Subject is "link:rupees" or "link:maxRupees" or "link:magic" or "link:maxMagic" or "item:count" or "item:total" && number != Math.Floor(number)) problems.Add("the number is a whole number.");
        }
        return problems;
    }
}
