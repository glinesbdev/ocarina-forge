using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// A rule's conditions and their groups in the Blocks panel.
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    sealed class ConditionView
    {
        /// <summary>Indexes from the top of the rule's conditions, then into groups.</summary>
        public int[] Path = [];
        /// <summary>A group's "any of" / "all of" choice; null for a test.</summary>
        public OptionButton? Group;
        public OptionButton Subject = null!, Op = null!;
        /// <summary>A test's own; a group has none.</summary>
        public LineEdit Arg = null!, Value = null!;
        public ForgeButton Remove = null!;
        /// <summary>Shows again the quest and step its boxes hold; null for a test of another thing.</summary>
        public Action? ShowQuest;
    }

    /// <summary>
    /// Draws a rule's conditions: a row for each test, and for each group a row that says whether any or all of its
    /// conditions are needed, with the group's own conditions indented under it and its own add buttons.
    /// </summary>
    void BuildConditions(RowView view, int at, List<BlockCondition> items, int[] path, int depth)
    {
        for (int k = 0; k < items.Count; k++)
        {
            var item = items[k];
            int[] here = [.. path, k];
            string word = depth == 0 ? "And" : k == 0 ? "" : FindGroupWord(view, at, path);
            var line = new ForgeRow(ForgeRole.If, word) { JoinNext = true };
            var indent = new MarginContainer { Name = "Condition" + string.Join("_", here.Select(index => index + 1)) };
            indent.AddThemeConstantOverride("margin_left", ForgeUi.Px(28 * depth));
            indent.AddChild(line);
            view.Panel.Body.AddChild(indent);
            var remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", item.IsGroup ? "Take this group and its conditions away" : "Take this condition away", "RemoveCondition");
            remove.Pressed += () => Try(() => ChangeRow(at, r => r with { And = Blocks.ChangeAt(Read(at).And, here, _ => null) }));
            var copy = CopyButton(item.IsGroup ? "Duplicate this group with its conditions" : "Duplicate this condition", "CopyCondition");
            copy.Disabled = Blocks.Tests(_rows[at].And).Count() + Blocks.Tests([item]).Count() > Blocks.MostConditions;
            copy.Pressed += () => Try(() => ChangeRow(at, r => r with { And = Blocks.CopyAt(Read(at).And, here) }));
            if (item.IsGroup)
            {
                var group = Choice(["any of these", "all of these"], item.Group == "all" ? 1 : 0,
                    "Any of these: one true is enough (or). All of these: every one must be true (and).");
                group.ItemSelected += _ => Try(() => ChangeRow(at, r => r with { And = Read(at).And }));
                group.FocusEntered += () => Select(at);
                line.First.AddChild(group);
                bool full = Blocks.Tests(_rows[at].And).Count() >= Blocks.MostConditions;
                var addTest = ForgeUi.Button(ForgeButtonKind.Secondary, "Add", "Add", "Add a condition to this group.", "AddToGroup");
                addTest.Disabled = full;
                addTest.Pressed += () => Try(() => ChangeRow(at, r => r with { And = Blocks.AddAt(Read(at).And, here, Blocks.NewTest()) }));
                line.Second.AddChild(addTest);
                if (depth + 1 < Blocks.DeepestGroup)
                {
                    var addGroup = ForgeUi.Button(ForgeButtonKind.Secondary, "Add a group", "Add", "Add a group inside this one: (A and B) or C.", "AddGroupToGroup");
                    addGroup.Disabled = full;
                    addGroup.Pressed += () => Try(() => ChangeRow(at, r => r with
                    {
                        And = Blocks.AddAt(Read(at).And, here, BlockCondition.Of(item.Group == "any" ? "all" : "any", Blocks.NewTest(), Blocks.NewTest())),
                    }));
                    line.Second.AddChild(addGroup);
                }
                line.Tools.AddChild(copy);
                line.Tools.AddChild(remove);
                view.Ands.Add(new ConditionView { Path = here, Group = group, Subject = group, Op = group, Remove = remove });
                BuildConditions(view, at, item.Children, here, depth + 1);
                continue;
            }

            // What a condition tests: what this rule's event brings ("what hit", "the hit's size"), then every value.
            var subjects = Blocks.SubjectsFor(_rows[at].When.Kind);
            // (one another trigger brings is not in the list, and shows as a flag)
            int subjectAt = Array.FindIndex(subjects, entry => entry.Id == item.Subject);
            if (subjectAt < 0) subjectAt = Array.FindIndex(subjects, entry => entry.Id == "flag");
            var subject = subjects[subjectAt];
            var field = BlockEvents.Field(_rows[at].When.Kind, subject.Id) ?? BlockEvents.AnyField(subject.Id);
            string[] ops = Blocks.OpsFor(subject.Id);
            var condition = new ConditionView
            {
                Path = here,
                Subject = Choice(subjects.Select(entry => entry.Words), subjectAt, subject.Block.Api),
                Arg = new LineEdit
                {
                    Text = item.Arg, PlaceholderText = subject.Arg, SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = subject.Arg.Length > 0,
                    TooltipText = subject.Id is "world" or "screen" or "hud" or "map-sound" or "item:total" ? BlockValues.Of(subject.Id)!.ArgTip : subject.Id == "item:count" ? "The game's name for the item, such as Item_Bomb, or an item of yours, such as :MoonDisc." : "A flag to read when the rule runs. A flag the game does not have reads as 0.",
                },
                Op = Choice(ops.Select(op => Blocks.OpWords(subject.Id, op)), Math.Max(0, Array.IndexOf(ops, item.Op)), subject.Block.Api),
                Value = new LineEdit
                {
                    Text = item.Value, SizeFlagsHorizontal = subject.Arg.Length > 0 ? SizeFlags.Fill : SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0),
                    PlaceholderText = field?.Hint ?? subject.Id switch { "map:file" => "map", "cutscene:playing" => "cutscene, or none", "talk:open" => "conversation, or none", "area" => "area", "time:hour" => "hour", "link:age" => "child or adult", "game:doing" => "menu ...", "link:hearts" or "link:maxHearts" => "hearts", _ => BlockValues.SlotOf(subject.Id) is null ? "number" : "name, or none" },
                    TooltipText = field?.Tip ?? subject.Id switch
                    {
                        "map:file" => "The game's name for a map, such as KokiriForest_Child: pick one from the list.",
                        "link:age" => "child or adult.",
                        "game:doing" => $"{GameDoing.Names}: pick one from the list. A conversation and a cutscene are one, since Longshot does not tell them apart: for this mod's own, use \"the conversation open\" and \"the cutscene playing\".",
                        "area" => "One of the trigger areas of your maps: pick one from the list.",
                        "time:hour" => "The hour of the game's day, from 0 to 24: 6 is six in the morning, 18.5 half past six in the evening.",
                        "cutscene:playing" => "One of this mod's cutscenes: pick one from the list. none is no cutscene of this mod playing.",
                        "talk:open" => "One of this mod's conversations: pick one from the list. none is no conversation of this mod open.",
                        "link:hearts" or "link:maxHearts" => "In hearts, by quarters (2.5 is two and a half).",
                        "link:magic" or "link:maxMagic" => "In the game's magic points: a full meter read 480.",
                        "link:tunic" => "The game's name for his tunic, such as Armor_Adult_Goron: pick one from the list. none is his own, the Kokiri Tunic.",
                        "link:mask" or "link:boots" => $"The game's name for the {BlockValues.ShortOf(subject.Id)} he has on, such as {BlockValues.EquipmentFor(subject.Id)![0].Name}: pick one from the list. none is none on.",
                        "link:sword" or "link:shield" => $"The game's name for his {BlockValues.ShortOf(subject.Id)}, such as {BlockValues.EquipmentFor(subject.Id)![0].Name}: pick one from the list. none is no {BlockValues.ShortOf(subject.Id)}.",
                        _ => "A number.",
                    },
                    Visible = Blocks.NeedsNumber(item.Op) || BlockValues.Named(subject.Id) || field is { Number: false },
                },
                Remove = remove,
            };
            Func<IEnumerable<(string Name, string Note, bool Dim)>> inputs = () => InputNames(at);
            var several = subject.Id != "defeated" ? null : new NameList(item.Arg, subject.Arg, BlockValues.Of("defeated")!.ArgTip, (box, chosen) => SuggestNames(box, "actor", inputs, chosen));
            if (several is not null)
            {
                condition.Arg.Free();
                condition.Arg = several.Store;
            }
            line.First.AddChild(condition.Subject);
            line.Second.AddChild(several ?? (Control)condition.Arg);
            line.Second.AddChild(condition.Op);
            line.Second.AddChild(condition.Value);
            line.Tools.AddChild(copy);
            line.Tools.AddChild(condition.Remove);
            if (several is not null) line.KeepAtTop(condition.Subject);
            view.Ands.Add(condition);
            if (subject.Id == "flag") FlagSuggest.Attach(condition.Arg, () => _data.Catalog, () => Try(() => Commit(at)), inputs);
            else if (subject.Id is "item:count" or "item:total") AttachItems(condition.Arg, () => Commit(at), inputs);
            else if (subject.Id == "quest")
            {
                bool asks = QuestBlocks.NeedsStep(ops[condition.Op.Selected]);
                condition.Value.Visible = false;
                condition.ShowQuest = PickQuest(condition.Arg, asks ? condition.Value : null, StepChoice.IsAt, inputs, () => Commit(at), () => Select(at));
            }
            else if (subject.Id == "world") FlagSuggest.AttachNames(condition.Arg, "StateList", () => inputs().Concat(StateNames()), () => Try(() => Commit(at)));
            else if (subject.Id == "screen") FlagSuggest.AttachNames(condition.Arg, "ScreenList", () => inputs().Concat(ScreenNames()), () => Try(() => Commit(at)));
            else if (subject.Id == "hud") FlagSuggest.AttachNames(condition.Arg, "HudList", () => inputs().Concat(HudNames()), () => Try(() => Commit(at)));
            else if (subject.Id == "map-sound") FlagSuggest.AttachNames(condition.Arg, "MapSoundList", () => inputs().Concat(MapSoundNames()), () => Try(() => Commit(at)));
            if (subject.Id == "quest") { }
            else if (subject.Id == "area")
                FlagSuggest.AttachNames(condition.Value, "AreaList", () => inputs().Concat(AreaNames()), () => Try(() => Commit(at)));
            else if (subject.Id == "map:file")
                FlagSuggest.AttachNames(condition.Value, "MapList", () => inputs().Concat(_data.Maps.Select(map => (map.Name, map.Note, false))), () => Try(() => Commit(at)));
            else if (subject.Id == "link:age")
                FlagSuggest.AttachNames(condition.Value, "AgeList", () => [.. inputs(), ("child", "young Link", false), ("adult", "Link seven years later", false)], () => Try(() => Commit(at)));
            else if (subject.Id == "game:doing")
                FlagSuggest.AttachNames(condition.Value, "DoingList", () => inputs().Concat(DoingNames()), () => Try(() => Commit(at)));
            else if (subject.Id == "cutscene:playing")
                FlagSuggest.AttachNames(condition.Value, "CutsceneList", () => [.. inputs(), .. CutsceneNames(), (BlockValues.NoEquipment, "no cutscene of this mod", false)], () => Try(() => Commit(at)));
            else if (subject.Id is "talk:open" or "talk:name")
                AttachTalks(condition.Value, () => [.. inputs(), .. TalkNames(), .. subject.Id == "talk:open" ? [(BlockValues.NoEquipment, "no conversation of this mod", false)] : Array.Empty<(string, string, bool)>()], () => Commit(at));
            else if (BlockValues.EquipmentFor(subject.Id) is not null) AttachEquipment(condition.Value, subject.Id, () => Commit(at), inputs);
            else if (field?.Choices is { } choices)
                FlagSuggest.AttachNames(condition.Value, "ChoiceList", () => (subject.Id == "hit:with" ? GearNames(subject.Id) : []).Concat(choices.Select(choice => (choice.Name, choice.Note, false))), () => Try(() => Commit(at)));
            else if (subject.Id is "hit:source" or "hit:owner")
                FlagSuggest.AttachNames(condition.Value, "DealerList", () => inputs().Concat(Dealers(subject.Id == "hit:source", _rows[at].When.Kind)), () => Try(() => Commit(at)));
            else if (subject.Id == "actor:animation")
                FlagSuggest.AttachNames(condition.Value, "AnimationList", () => inputs().Concat(Blocks.WaitsFor(_rows[at].When).SelectMany(_data.AnimationsOf).Distinct()
                    .Select(name => (name, PlayedAnimations.OfAHit([name]).Count > 0 ? "as it is hit" : "", false))), () => Try(() => Commit(at)));
            else if (subject.Id == "cutscene:moment")
                FlagSuggest.AttachNames(condition.Value, "MomentList", () => inputs().Concat(Cutscenes.Moments(_project, _rows[at].When.Arg).Select(item => (item.Name, item.Note, false))), () => Try(() => Commit(at)));
            else if (subject.Id == "button:name")
                FlagSuggest.AttachNames(condition.Value, "ButtonList", () => ScreenButtons(_rows[at].When.Arg), () => Try(() => Commit(at)));
            else if (subject.Id == "screen:name")
                FlagSuggest.AttachNames(condition.Value, "ScreenList", PressableScreens, () => Try(() => Commit(at)));
            else if (inputs().Any()) FlagSuggest.AttachNames(condition.Value, "InputList", inputs, () => Try(() => Commit(at)));
            // A new subject takes other comparisons and values, and a comparison may or may not take a number: draw again.
            condition.Subject.ItemSelected += chosen => Try(() => ChangeRow(at, r => r with
            {
                And = Blocks.ChangeAt(Read(at).And, here, _ => Blocks.NewTest(subjects[(int)chosen].Id)),
            }));
            condition.Op.ItemSelected += _ => Try(() => ChangeRow(at, r => r with { And = Read(at).And }));
            condition.Subject.FocusEntered += () => Select(at);
            condition.Op.FocusEntered += () => Select(at);
            foreach (var edit in new[] { condition.Arg, condition.Value })
            {
                edit.TextSubmitted += _ => Try(() => Commit(at));
                edit.FocusExited += () => Try(() => Commit(at));
                edit.TextChanged += _ => Try(() => Preview(at));
                edit.FocusEntered += () => Select(at);
            }
        }
    }

    /// <summary>The word before the second and later conditions of a group: "or" for any of them, "and" for all.</summary>
    string FindGroupWord(RowView view, int at, int[] groupPath)
    {
        var items = _rows[at].And;
        BlockCondition? group = null;
        foreach (int index in groupPath)
        {
            if (index >= items.Count) return "";
            group = items[index];
            items = group.Children;
        }
        return group?.Group == "all" ? "and" : "or";
    }
}
