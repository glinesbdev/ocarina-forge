using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The fields of a step of the author's on the right of the Forge tab, in an own conversation and in one of the game's, and those of an
/// own conversation itself (who says it, and where it can start). What is wrong is said beside them while they are typed in.
/// </summary>
public partial class DialogWorkspace
{
    readonly ForgeCard _ownStepCard = new("Chosen step", editable: false) { Name = "OwnStep", Visible = false };
    readonly ForgeCard _ownTalkCard = new("This conversation", editable: false) { Name = "OwnTalk", Visible = false };

    /// <summary>Takes what the fields hold into a conversation, or null while there are none.</summary>
    Action<OwnTalk>? _ownTake;
    /// <summary>The field a new step begins in.</summary>
    Control? _ownFirst;
    ForgeError? _ownWrong;
    Label? _ownNotes, _ownBoxes, _ownTalkNotes, _ownCharacterWords;

    void BuildOwnFields(VBoxContainer right)
    {
        right.AddChild(_ownStepCard);
        right.AddChild(_ownTalkCard);
    }

    void ClearFields(ForgeCard card)
    {
        foreach (var child in card.Body.GetChildren())
        {
            card.Body.RemoveChild(child);
            child.QueueFree();
        }
    }

    void FillOwn()
    {
        // A field that has the keyboard says goodbye as it is taken out, and what it holds is no longer of this step.
        _ownTake = null;
        (_ownFirst, _ownWrong, _ownNotes, _ownBoxes, _ownTalkNotes, _ownCharacterWords, _textWrong, _valueWrong, _textSize) = (null, null, null, null, null, null, null, null, null);
        _backs.Clear();
        _typedWrong.Clear();
        foreach (var card in new[] { _ownStepCard, _ownTalkCard, _textCard, _valueCard }) { ClearFields(card); card.Visible = false; }
        if (_talk is null) return;
        var take = new List<Action<OwnTalk>>();
        var step = _result.ButtonPressed && _own is null ? null : _talk.Find(_ownStep);
        _ownStepCard.Visible = step is not null;
        _ownTalkCard.Visible = _own is not null;
        if (step is not null) FillStep(step, take);
        else FillGame(take);
        if (_own is not null) FillTalk(take);
        _ownTake = talk => { foreach (var one in take) one(talk); };
        SayFields();
    }

    // ---- the fields of a step ----

    void FillStep(TalkStep step, List<Action<OwnTalk>> take)
    {
        var body = _ownStepCard.Body;
        int id = step.Id;
        void Take(Action<TalkStep> one) => take.Add(talk => { if (talk.Find(id) is { } there) one(there); });
        if (step.Do != TalkDo.Yours) _ownStepCard.NameLabel!.Text = s_kinds.First(kind => kind.Do == step.Do).Text;

        switch (step.Do)
        {
            case TalkDo.Yours: FillPart(step, Take); break;
            case TalkDo.Say or TalkDo.Ask or TalkDo.Balloon:
                Heading(body, step.Do switch { TalkDo.Ask => "What is asked", TalkDo.Balloon => "The short line over the character's head", _ => "What is said" });
                var text = new TextEdit
                {
                    Name = "Text", Text = step.Text ?? "", CustomMinimumSize = new Vector2(0, ForgeUi.Px(110)), WrapMode = TextEdit.LineWrappingMode.Boundary,
                    PlaceholderText = "An empty line starts a new box.",
                    TooltipText = "Rows that are too long go on in the next one by themselves. A brace is written twice: {{ or }}.",
                };
                text.TextChanged += SayFields;
                text.FocusExited += () => Try(CommitOwn);
                body.AddChild(_ownFirst = text);
                Take(there => there.Text = text.Text.TrimEnd());
                body.AddChild(_ownBoxes = Words("Boxes"));
                if (step.Do == TalkDo.Ask) FillAnswers(body, step, Take);
                if (step.Do == TalkDo.Balloon) break;
                Heading(body, "Who says it");
                var who = Field(body, "Speaker", step.Speaker ?? "", Game is null ? "Whoever Link talks to" : SpeaksThere(id) ? "Whoever speaks there now" : "Navi", "A name, or one of the game's characters");
                FlagSuggest.AttachNames(who, "SpeakerList", () => (_names?.Characters ?? []).Select(name => (name, "one of the game's", false)), () => Try(CommitOwn));
                Take(there => there.Speaker = Filled(who.Text));
                break;
            case TalkDo.Once:
                Say(body, "The left way the first time Link comes here, the right one every time after that. It is remembered with the save.");
                break;
            case TalkDo.If or TalkDo.Set:
                bool sets = step.Do == TalkDo.Set;
                if (!sets)
                {
                    Heading(body, "What it goes by");
                    var by = new OptionButton { Name = "GoesBy" };
                    by.AddItem("A flag");
                    by.AddItem("Where one of your quests is");
                    by.AddItem("The hour of the day");
                    by.AddItem("A flag that holds a number");
                    by.AddItem("How many rupees Link has");
                    by.AddItem("An item in his bag");
                    by.AddItem("Whether Link is a child or grown up");
                    by.Selected = Array.IndexOf(s_by, step.By);
                    by.ItemSelected += at => Try(() => ChangeOwn(talk =>
                    {
                        var there = talk.Find(id)!;
                        var now = s_by[at];
                        (there.Flag, there.Quest, there.Step, there.When) = (now is TalkBy.Flag or TalkBy.Number ? "" : null, now == TalkBy.Quest ? OnlyQuest() : null, null, QuestWhen.At);
                        (there.From, there.Until) = now == TalkBy.Hour ? (6, 18) : ((int?)null, (int?)null);
                        (there.Number, there.Than) = (now == TalkBy.Number ? 1 : null, TalkThan.Equal);
                        (there.Rupees, there.Item, there.Young) = (now == TalkBy.Rupees ? 10 : null, now == TalkBy.Item ? "" : null, now == TalkBy.Age);
                        // (which way is which is the same for all of them)
                        there.Off = false;
                        return id;
                    }));
                    body.AddChild(by);
                }
                if (step.Quest is not null)
                {
                    FillQuest(step.Quest);
                    Heading(body, "The left way when the quest is");
                    Choice("When", s_whens.Select(when => (when.Text, when.When.ToString())).ToList(), step.When.ToString(), (there, when) =>
                    {
                        there.When = Enum.Parse<QuestWhen>(when);
                        if (there.When is QuestWhen.NotStarted or QuestWhen.Done) there.Step = null;
                    }, "", anew: true);
                    if (step.When is not (QuestWhen.NotStarted or QuestWhen.Done)) Choice("Step", QuestSteps(step.Quest), step.Step ?? "", PutStep, "Choose the step");
                    break;
                }
                if (!sets && step.By == TalkBy.Rupees)
                {
                    Heading(body, "The left way when he has at least");
                    Number("Rupees", step.Rupees, (there, count) => there.Rupees = count);
                    break;
                }
                if (!sets && step.By == TalkBy.Item)
                {
                    Heading(body, "The left way when he has");
                    ItemField();
                    break;
                }
                if (!sets && step.By == TalkBy.Age)
                {
                    Say(body, "The left way while Link is a child, the right one when he is grown up.");
                    break;
                }
                if (step.By == TalkBy.Hour)
                {
                    Heading(body, "The left way between");
                    HourChoice("From", step.From, (there, hour) => there.From = hour);
                    HourChoice("Until", step.Until, (there, hour) => there.Until = hour);
                    Say(body, "An end before the beginning is the next morning. The game holds its clock still at times: a new game stays at 6:00 for a while.");
                    break;
                }
                bool number = step.Number is not null, anyFlag = Game is not null || !sets;
                Heading(body, number && !sets ? "The number flag, your mod's or the game's" : anyFlag ? "The flag, your mod's or the game's" : "The flag, one of your mod's");
                var flag = Field(body, "Flag", step.Flag ?? "", anyFlag ? "Search your flags and the game's" : "Search your flags", "");
                FlagSuggest.Attach(flag, () => sets ? SetFlagNames(anyFlag) : number ? GameFlagNames.Numbers(_project) : GameFlagNames.Bools(_project), () => Try(CommitOwn));
                _ownFirst = flag;
                Take(there =>
                {
                    there.Flag = flag.Text.Trim();
                    if (!sets || IsNumber(there.Flag) is not { } now || now == there.Number is not null) return;
                    (there.Number, there.Add, there.Off) = (now ? 1 : null, now, false);
                });
                if (number)
                {
                    var how = new OptionButton { Name = sets ? "Value" : "Than" };
                    foreach (string word in sets ? new[] { "Set it to", "Add to it (below 0 takes off)" } : ["Left way when it is exactly", "Left way when it is less than", "Left way when it is more than"]) how.AddItem(word);
                    how.Selected = sets ? step.Add ? 1 : 0 : (int)step.Than;
                    how.ItemSelected += _ => Try(CommitOwn);
                    body.AddChild(how);
                    Take(there => { if (there.Number is null) return; if (sets) there.Add = how.Selected == 1; else there.Than = (TalkThan)how.Selected; });
                    Number("Number", step.Number, (there, count) => { if (there.Number is not null) there.Number = count; });
                }
                if (!sets) break;
                if (!number)
                {
                    var value = new OptionButton { Name = "Value" };
                    value.AddItem("Turn it on");
                    value.AddItem("Turn it off");
                    value.Selected = step.Off ? 1 : 0;
                    value.ItemSelected += _ => Try(CommitOwn);
                    body.AddChild(value);
                    Take(there => there.Off = there.Number is null && value.Selected == 1);
                }
                Say(body, "To have it remembered with the save, tick \"Kept in the save\" for this flag in the Flags dock.");
                break;
            case TalkDo.Quest:
                FillQuest(step.Quest ?? "");
                Heading(body, "It goes on to");
                Choice("Step", [.. QuestSteps(step.Quest), ("Done: the quest is over", OwnQuests.Done)], step.Step ?? OwnQuests.Done, PutStep, "");
                Say(body, "A quest that has not begun begins with it. One that is there already, or further, stays where it is. The game shows it at the edge of the screen.");
                break;
            case TalkDo.Give:
                Heading(body, "What Link gets");
                ItemField();
                break;
            case TalkDo.Rupees:
                Heading(body, "Rupees");
                var gives = new OptionButton { Name = "Gives" };
                gives.AddItem("Link gets");
                gives.AddItem("Link gives");
                gives.Selected = step.Rupees < 0 ? 1 : 0;
                gives.ItemSelected += _ => Try(CommitOwn);
                body.AddChild(gives);
                // (which of the two it is says the list above, so that no sign has to be typed)
                Number("Rupees", step.Rupees is { } has ? Math.Abs(has) : null, (there, count) => there.Rupees = gives.Selected == 1 ? -Math.Abs(count) : Math.Abs(count));
                break;
            case TalkDo.Cutscene:
                Heading(body, "The cutscene, one of your mod's");
                var scenes = (_world?.Scenes.Keys ?? []).Order(StringComparer.Ordinal).ToList();
                Choice("Cutscene", scenes.Select(name => (name, name)).ToList(), step.Cutscene ?? "", (there, name) => there.Cutscene = name,
                    scenes.Count == 0 ? "The mod has none: make one in the Cutscenes tab" : "Choose one");
                Say(body, "The conversation is over then, and the cutscene plays.");
                break;
            case TalkDo.Goto when Game is not null: FillGoesOn(step, Take); break;
            case TalkDo.Goto:
                Heading(body, "The step it goes on at");
                Choice("To", _talk!.All().Where(other => other.Id != id).Select(other => (OwnTalkCards.Name(_talk, other.Id), other.Id.ToString())).ToList(), step.To?.ToString() ?? "",
                    (there, to) => there.To = int.TryParse(to, out int number) ? number : null, "Choose one");
                var go = ForgeUi.Button(ForgeButtonKind.Secondary, "Go to that step", "ArrowRight", "", "GoToStep");
                go.Pressed += () => Try(() => { if (_talk?.Find(id)?.To is { } to) GoToOwn(to); });
                body.AddChild(go);
                break;
        }
        body.AddChild(_ownWrong = new ForgeError { Name = "Problems" });
        body.AddChild(_ownNotes = Words("Notes"));
        var row = new HBoxContainer();
        foreach (var (name, title, action) in new[] { ("Up", "Move up", UpId), ("Down", "Move down", DownId), ("Delete", "Delete", DeleteId) })
        {
            var button = ForgeUi.Button(ForgeButtonKind.Secondary, title, "", "", name);
            button.Pressed += () => Try(() => StepAction(action));
            row.AddChild(button);
        }
        body.AddChild(row);

        // (the list holds a step of the quest that was chosen before, or one that is asked for no more)
        void PutStep(TalkStep there, string to)
        {
            if (there.Quest == step.Quest && there.When is not (QuestWhen.NotStarted or QuestWhen.Done)) there.Step = to == OwnQuests.Done ? null : Filled(to);
        }

        // Which quest it is about. Another one has other steps to choose from.
        void FillQuest(string held)
        {
            var quests = (_world?.Quests ?? new Dictionary<string, TalkQuest>()).OrderBy(quest => quest.Key, StringComparer.Ordinal)
                .Select(quest => ($"{quest.Key}: {quest.Value.Title}", quest.Key)).ToList();
            Heading(body, "The quest, one of your mod's");
            Choice("Quest", quests, held, (there, name) =>
            {
                // (a new one is moved to its first step, not ended)
                if (there.Quest != name) there.Step = there.Do == TalkDo.Quest ? _world?.Quests.GetValueOrDefault(name)?.Steps.FirstOrDefault() : null;
                there.Quest = name;
            }, quests.Count == 0 ? "The mod has none: right click in FileSystem, Create New, Quest..." : "Choose one", anew: true);
        }

        // What Link gets or must have: the mod's own items, then the game's.
        void ItemField()
        {
            bool has = step.Do == TalkDo.If;
            var item = Field(body, "Item", step.Item ?? "", "Search your items and the game's", "");
            FlagSuggest.AttachNames(item, "ItemList", () => ItemChoices.Own(_project).Select(own => (own, $"this mod's · {ItemChoices.Shown(null, _project, own)}", _world is not null && (_world.ItemProblem(own) ?? (has ? null : OwnTalkCheck.CannotHand(own, _world))) is not null))
                .Concat(GameItems(item => has || _world is null || OwnTalkCheck.CannotHand(item.Name, _world) is null)), () => Try(CommitOwn), Blocks.ItemWords);
            _ownFirst = item;
            Take(there => there.Item = item.Text.Trim());
        }

        // A whole number. What is no number is said, and the step keeps the one it had.
        void Number(string name, int? held, Action<TalkStep, int> put)
        {
            var box = Field(body, name, held?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", "A whole number", "");
            _ownFirst ??= box;
            Take(there =>
            {
                if (int.TryParse(box.Text.Trim(), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int typed)) put(there, typed);
                else _typedWrong.Add(box.Text.Trim().Length == 0 ? "Write a whole number." : $"{box.Text.Trim()} is no whole number.");
            });
        }

        void HourChoice(string name, int? held, Action<TalkStep, int?> put) => Choice(name, [.. Enumerable.Range(0, 24).Select(hour => ($"{hour}:00", hour.ToString()))],
            held?.ToString() ?? "", (there, hour) => put(there, int.TryParse(hour, out int number) ? number : null), "Choose the hour");

        // A list to choose from. What is no longer in it stays chosen, so that it is seen and not lost.
        void Choice(string name, List<(string Shown, string Value)> offers, string held, Action<TalkStep, string> put, string none, bool anew = false)
        {
            var pick = new OptionButton { Name = name, FitToLongestItem = false, ClipText = true };
            if (held.Length == 0 || offers.All(offer => offer.Value != held)) offers.Insert(0, (held.Length == 0 ? none : $"{held} (gone)", held));
            foreach (var (shown, _) in offers) pick.AddItem(shown);
            pick.Selected = offers.FindIndex(offer => offer.Value == held);
            // (with "anew", the fields after it depend on it)
            pick.ItemSelected += _ => Try(() => { CommitOwn(); if (anew) FillOwn(); });
            body.AddChild(pick);
            _ownFirst ??= pick;
            Take(there => { if (pick.Selected >= 0) put(there, offers[pick.Selected].Value); });
        }
    }

    /// <summary>What a step can go by, in the order of its list.</summary>
    static readonly TalkBy[] s_by = [TalkBy.Flag, TalkBy.Quest, TalkBy.Hour, TalkBy.Number, TalkBy.Rupees, TalkBy.Item, TalkBy.Age];

    /// <summary>Whether somebody speaks in the game's conversation, who can say a new line. Else Navi does.</summary>
    bool SpeaksThere(int step) => _flow?.Template(Math.Max(0, GameTalkCheck.Target(_flow, Game!.PlaceOf(step)!.Part!.At))) is not null;

    IEnumerable<(string Name, string Note, bool Dim)> GameItems(Func<TalkItem, bool> can) => (_names?.World.Items?.Values ?? []).Where(can)
        .OrderBy(known => known.Name, StringComparer.Ordinal).Select(known => (known.Name, Blocks.ItemWords(known.Name), false));

    /// <summary>Whether a flag holds a number, or null for one that is not known.</summary>
    bool? IsNumber(string flag)
    {
        if (_world is null) return null;
        if (_world.Flags.TryGetValue(flag, out bool number)) return number;
        uint hash = Murmur3.Hash32(flag);
        string? kind = _world.PatchFlags.GetValueOrDefault(hash) ?? _world.GameFlags?.GetValueOrDefault(hash);
        return Game is null || kind is null ? null : kind.Equals("int", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The flags a step can change: the mod's, and in a conversation of the game's the game's too.</summary>
    FlagCatalog SetFlagNames(bool game)
    {
        if (!game) return new([.. ProjectFlags.Read(_project).Flags.Select(flag => new GameFlag(flag.Name, flag.Number ? "int" : "bool", "this mod", true))], new Dictionary<string, int>(), 0, 0);
        var bools = GameFlagNames.Bools(_project, quests: false);
        return bools with { Flags = [.. bools.Flags.Concat(GameFlagNames.Numbers(_project).Flags).OrderBy(flag => flag.Group == "this mod" ? 0 : 1).ThenBy(flag => flag.Name, StringComparer.Ordinal)] };
    }

    static readonly (QuestWhen When, string Text)[] s_whens =
    [
        (QuestWhen.NotStarted, "not begun yet"), (QuestWhen.Before, "before a step"), (QuestWhen.At, "at a step"), (QuestWhen.After, "after a step"), (QuestWhen.Done, "done"),
    ];

    /// <summary>The mod's quest when it has only one, as there is nothing to choose then.</summary>
    string OnlyQuest() => _world?.Quests.Keys.ToList() is [var only] ? only : "";

    List<(string Shown, string Value)> QuestSteps(string? quest) =>
        [.. (quest is not null && _world?.Quests.GetValueOrDefault(quest) is { } known ? known.Steps : []).Select((step, i) => ($"{i + 1}: {step}", step))];

    void FillAnswers(Container body, TalkStep step, Action<Action<TalkStep>> take)
    {
        int id = step.Id;
        var answers = step.Answers ??= [];
        Heading(body, "What Link can answer");
        var boxes = new List<LineEdit>();
        for (int i = 0; i < answers.Count; i++)
        {
            int at = i;
            var row = new HBoxContainer();
            var box = new LineEdit { Name = $"Answer{i + 1}", Text = answers[i].Text, PlaceholderText = $"Answer {i + 1}", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            if (i == answers.Count - 1) box.TooltipText = "The last answer is also the one for the B button.";
            box.TextChanged += _ => SayFields();
            box.FocusExited += () => Try(CommitOwn);
            box.TextSubmitted += _ => Try(CommitOwn);
            boxes.Add(box);
            row.AddChild(box);
            bool least = answers.Count <= OwnTalkCheck.LeastAnswers;
            var remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", least ? $"A question has at least {OwnTalkCheck.LeastAnswers} answers." : "Remove this answer and its steps", "RemoveAnswer");
            remove.Disabled = least;
            remove.Pressed += () => Try(() => ChangeOwn(talk => { talk.Find(id)!.Answers!.RemoveAt(at); return id; }));
            row.AddChild(remove);
            body.AddChild(row);
        }
        take(there => { for (int i = 0; i < boxes.Count && i < there.Answers!.Count; i++) there.Answers[i].Text = boxes[i].Text.Trim(); });
        bool most = answers.Count >= OwnTalkCheck.MostAnswers;
        var add = ForgeUi.Button(ForgeButtonKind.Secondary, "Add an answer", "Add", most ? $"The game's text box takes at most {OwnTalkCheck.MostAnswers} answers." : "", "AddAnswer");
        add.Disabled = most;
        add.Pressed += () => Try(() => ChangeOwn(talk => { talk.Find(id)!.Answers!.Add(new TalkAnswer()); return id; }));
        body.AddChild(add);
    }

    // ---- the fields of the conversation ----

    void FillTalk(List<Action<OwnTalk>> take)
    {
        var body = _ownTalkCard.Body;
        string id = _own!;
        Heading(body, "This character says it");
        Names(body, "Characters", _talk!.Characters ?? [], "Search the game's characters", () => (_names?.Characters ?? []).Select(name => (name, "", false)), AddCharacter,
            (talk, names) => talk.Characters = names);
        body.AddChild(_ownCharacterWords = Words("CharacterWords"));
        Say(body, "A character of your own is given it in the Inspector, in the character's scene.");

        Heading(body, "Can start by itself in");
        Names(body, "Maps", _talk.Maps ?? [], "Search the game's maps", () => (_names?.Maps ?? []).Select(map => (map.Name, map.Note, false)), AddMap,
            (talk, names) => talk.Maps = names);
        if (_talk.Maps is { Count: > 0 })
        {
            Say(body, $"A script or a block starts it there: talks.start(\"{id}\").");
            Heading(body, "Who speaks then");
            var who = Field(body, "TalkSpeaker", _talk.Speaker ?? "", "Nobody: no name over the box", "For the lines that name nobody, when it starts by itself");
            FlagSuggest.AttachNames(who, "SpeakerList", () => (_names?.Characters ?? []).Select(name => (name, "one of the game's", false)), () => Try(CommitOwn));
            take.Add(talk => talk.Speaker = Filled(who.Text));
        }
        else Say(body, "With a map here, a script or a block can start it there with nobody to talk to.");
        body.AddChild(_ownTalkNotes = Words("TalkNotes"));
        var show = ForgeUi.Button(ForgeButtonKind.Secondary, "Show in FileSystem", "Filesystem", "To rename or delete it there", "ShowInFileSystem");
        show.Pressed += () => Try(ShowInFileSystem);
        body.AddChild(show);
        SayOfCharacters();
    }

    /// <summary>A list of names with a box to search and add one, and a button to take the chosen one out.</summary>
    void Names(Container body, string name, List<string> held, string search, Func<IEnumerable<(string, string, bool)>> offers, Action<string> add, Action<OwnTalk, List<string>?> put)
    {
        foreach (string one in held)
        {
            var row = new HBoxContainer { Name = "Row" };
            row.AddChild(new Label { Text = one, TooltipText = one, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, MouseFilter = MouseFilterEnum.Pass });
            var remove = ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", $"Take {one} out", "Remove" + name);
            remove.Pressed += () => Try(() => ChangeOwn(talk =>
            {
                var left = held.Where(other => other != one).ToList();
                put(talk, left.Count == 0 ? null : left);
                return _ownStep;
            }));
            row.AddChild(remove);
            body.AddChild(row);
        }
        var box = new LineEdit { Name = name, PlaceholderText = search };
        void Add() => Try(() => { if (box.Text.Trim() is { Length: > 0 } typed) add(typed); });
        FlagSuggest.AttachNames(box, name + "List", offers, Add);
        box.TextSubmitted += _ => Add();
        body.AddChild(box);
    }

    void AddMap(string map)
    {
        if (_names is { Maps: { Count: > 0 } maps } && maps.All(known => known.Name != map))
        {
            var like = Blocks.MapsLike(map, maps.Select(known => known.Name));
            _status.Text = $"The game has no map called {map}." + (like.Count > 0 ? $" Did you mean {string.Join(" or ", like)}?" : " Choose one from the list.");
            return;
        }
        ChangeOwn(talk => { if (talk.Maps?.Contains(map) != true) (talk.Maps ??= []).Add(map); return _ownStep; });
    }

    /// <summary>Has one of the game's characters say it, unless the game's story needs all that they say.</summary>
    void AddCharacter(string actor)
    {
        if (_talk?.Characters?.Contains(actor) == true) return;
        if (_names is null) { _status.Text = "The game's characters are still being read. Try again in a moment."; return; }
        if (!_names.Characters.Contains(actor)) { _status.Text = $"The game has no character called {actor} that Link can talk to. Choose one from the list."; return; }
        if (OwnTalks.All(_project).FirstOrDefault(other => other.Id != _own && other.Talk.Characters?.Contains(actor) == true).Id is { } other)
        {
            _status.Text = $"{actor} says your conversation {other} already. Take it out there first.";
            return;
        }
        string own = _own!;
        Reads([actor], said =>
        {
            if (_own != own) return;
            var talks = said[actor];
            if (talks.All(talk => talk.Kept is not null)) { _status.Text = $"{actor}: {string.Join(" ", OwnTalkCharacters.Words(talks))}"; return; }
            ChangeOwn(talk => { (talk.Characters ??= []).Add(actor); return _ownStep; });
        });
    }

    readonly Dictionary<string, List<GameTalk>> _said = new(StringComparer.Ordinal);

    /// <summary>Reads what characters say in the game apart from the editor: the first of them takes a moment.</summary>
    void Reads(List<string> actors, Action<Dictionary<string, List<GameTalk>>> then)
    {
        if (actors.All(_said.ContainsKey)) { then(_said); return; }
        if (_names is not { } names) return;
        _status.Text = $"Reading what {string.Join(", ", actors)} {(actors.Count == 1 ? "says" : "say")} in the game...";
        Task.Run(() => actors.Distinct(StringComparer.Ordinal).ToDictionary(actor => actor, actor => OwnTalkCharacters.Of(names.Folder, actor), StringComparer.Ordinal))
            .ContinueWith(done => Callable.From(() =>
            {
                if (!IsInstanceValid(this)) return;
                if (done.IsFaulted) { _status.Text = "What they say could not be read. " + done.Exception?.GetBaseException().Message; return; }
                foreach (var (actor, talks) in done.Result) _said[actor] = talks;
                if (_own is not null) _status.Text = Standing();
                Try(() => then(_said));
            }).CallDeferred());
    }

    /// <summary>Says what each character who says it loses, and keeps, of the game's.</summary>
    void SayOfCharacters()
    {
        if (_ownCharacterWords is null || _talk is null) return;
        var actors = _talk.Characters ?? [];
        _ownCharacterWords.Visible = actors.Count > 0;
        if (actors.Count == 0) return;
        _ownCharacterWords.Text = "Reading what they say in the game...";
        Reads(actors, said =>
        {
            if (_ownCharacterWords is null || !IsInstanceValid(_ownCharacterWords) || _talk?.Characters is not { } now || !now.All(said.ContainsKey)) return;
            _ownCharacterWords.Text = string.Join("\n", now.Select(actor => $"{actor}: {string.Join(" ", OwnTalkCharacters.Words(said[actor]))}"));
        });
    }

    // ---- what is said beside them ----

    /// <summary>Says what is wrong with what the fields hold now, which may not be written yet.</summary>
    void SayFields()
    {
        if (_talk is null || _ownTake is null) return;
        var typed = _talk.Copy();
        TakeTyped(typed);
        var (steps, values) = ProblemsOf(typed);
        SayProblems(steps, values, typed);
    }

    /// <summary>Puts what the fields hold into a conversation.</summary>
    void TakeTyped(OwnTalk talk)
    {
        _typedWrong.Clear();
        _ownTake!(talk);
    }

    void SayOwnProblems() => SayProblems(_ownProblems, _valueProblems, _talk!);

    void SayProblems(List<TalkProblem> problems, List<(string Step, string Text)> values, OwnTalk talk)
    {
        if (talk is GameTalkEdit game) SayValues(values, game);
        if (_ownWrong is not null)
        {
            var mine = problems.Where(problem => problem.Step == _ownStep).ToList();
            _ownWrong.Say(mine.Where(problem => problem.Stops).Select(problem => problem.Text).Concat(_typedWrong));
            Put(_ownNotes!, string.Join("\n", mine.Where(problem => !problem.Stops).Select(problem => problem.Text)));
        }
        if (_ownBoxes is not null && talk.Find(_ownStep) is { } step)
        {
            var boxes = OwnTalkCheck.Boxes(step.Text ?? "");
            Put(_ownBoxes, boxes.Count == 0 || boxes.All(box => box.Length == 0) ? ""
                : $"{boxes.Count} box{(boxes.Count > 1 ? "es" : "")} in the game, each of up to {DialogEditing.BoxLines} rows. The card shows them as they are broken.");
        }
        if (_ownTalkNotes is not null) Put(_ownTalkNotes, string.Join("\n", problems.Where(problem => problem.Step == 0).Select(problem => problem.Text)));

        static void Put(Label label, string text) => (label.Text, label.Visible) = (text, text.Length > 0);
    }

    // ---- small parts ----

    static string? Filled(string text) => text.Trim() is { Length: > 0 } filled ? filled : null;

    static void Heading(Container body, string text) => body.AddChild(new Label { Text = text });

    static void Say(Container body, string text)
    {
        var label = Words("Note");
        label.Text = text;
        body.AddChild(label);
    }

    static Label Words(string name) => new()
    {
        Name = name, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(ForgeUi.Px(180), 0), Modulate = ForgeUi.Muted,
    };

    LineEdit Field(Container body, string name, string text, string empty, string tip)
    {
        var box = new LineEdit { Name = name, Text = text, PlaceholderText = empty, TooltipText = tip };
        box.TextChanged += _ => SayFields();
        box.FocusExited += () => Try(CommitOwn);
        box.TextSubmitted += _ => Try(CommitOwn);
        body.AddChild(box);
        return box;
    }
}
