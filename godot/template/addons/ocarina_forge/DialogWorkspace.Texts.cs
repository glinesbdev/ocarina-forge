using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What is changed in a step of the game's own, on the right of the Forge tab: its text, for this step alone or wherever the game uses
/// it, with the answers of a question, and its values (<see cref="GameStepValues"/>), each with a way back to the game's. All of it is
/// in the conversation's <c>mod/flows/&lt;flow&gt;.edit.json</c>.
/// </summary>
public partial class DialogWorkspace
{
    readonly ForgeCard _textCard = new("Change this text", editable: false) { Name = "GameText", Visible = false };
    readonly ForgeCard _valueCard = new("Change what it does", editable: false) { Name = "GameValues", Visible = false };
    ForgeError? _textWrong, _valueWrong;
    Label? _textSize;
    /// <summary>What sets the buttons beside the fields as the fields are now.</summary>
    readonly List<Action<GameTalkEdit>> _backs = [];
    /// <summary>What is typed in a field and cannot be taken, such as letters for a number. The step has what it had then.</summary>
    readonly List<string> _typedWrong = [];
    bool _allValues;
    /// <summary>Which of Navi's lines a balloon step is, where the author chose one and wrote nothing yet. Empty: none of them.</summary>
    readonly Dictionary<(string Flow, string Step), string> _naviPicks = [];

    void BuildGameFields(VBoxContainer right)
    {
        right.AddChild(_textCard);
        right.AddChild(_valueCard);
    }

    /// <summary>The fields for the chosen step of the game's.</summary>
    void FillGame(List<Action<OwnTalk>> take)
    {
        if (_flow is null || _result.ButtonPressed || _gameStep < 0 || _gameStep >= _flow.Chart.Events.Count) return;
        FillText(take);
        if (_flow.CannotChange is null) FillValues(take);
    }

    // ---- its text ----

    void FillText(List<Action<OwnTalk>> take)
    {
        if (_flow!.Chart.Events[_gameStep] is not ActionEvent step) return;
        bool navi = step.Action == GameFlow.NaviBalloon;
        string key = navi ? NaviKey(step) : GameFlow.MessageKey(step) ?? "";
        if (!navi && key.IndexOf(':') <= 0) return;
        int asks = navi ? 0 : GameFlow.Choices(step.Parameters);
        // (what the game says "only here" is a value of the step, and which line a balloon shows is not one)
        bool here = !navi && _flow.CannotChange is null;
        if (asks > 0 && !here) return;
        _textCard.Visible = true;
        var body = _textCard.Body;
        if (navi) FillNavi(body, step, key);
        var over = Game!.Texts.FirstOrDefault(item => item.Step == step.Name);
        var own = Game.Here.FirstOrDefault(item => item.Step == step.Name);
        string plain = key.Length == 0 ? "" : Lines().Plain(key) ?? "";

        OptionButton? where = null;
        if (here && asks == 0)
        {
            where = new OptionButton { Name = "TextWhere", FitToLongestItem = false, ClipText = true };
            where.AddItem("Only here");
            where.AddItem("Wherever the game uses it");
            where.Selected = over is null ? 0 : 1;
            where.ItemSelected += _ => Try(CommitOwn);
            body.AddChild(where);
        }
        var file = Words("TextKey");
        file.Text = key.Length > 0 ? key : "Choose her line above first.";
        file.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
        body.AddChild(file);
        var text = new TextEdit
        {
            Name = "GameWords", Text = own?.Text ?? over?.Text ?? plain, Editable = key.Length > 0, CustomMinimumSize = new Vector2(0, ForgeUi.Px(110)),
            WrapMode = TextEdit.LineWrappingMode.Boundary, PlaceholderText = "The text to show instead.\nAn empty line starts a new box.",
            TooltipText = "The game's colours, pauses and other tags are not in it, and are gone where you change the text. A brace is written twice: {{ or }}.",
        };
        text.TextChanged += SayFields;
        text.FocusExited += () => Try(CommitOwn);
        body.AddChild(text);
        body.AddChild(_textSize = Words("TextSize"));

        var answers = new List<(LineEdit Box, string Game)>();
        if (asks > 0) Heading(body, "What Link can answer");
        for (int i = 0; i < asks; i++)
        {
            string? game = DialogCards.AnswerText(step, i, Lines().Plain);
            var box = Field(body, $"GameAnswer{i + 1}", own?.Answers.ElementAtOrDefault(i) ?? game ?? "", $"Answer {i + 1}", game is null ? "The game's answer was not found, so it cannot be changed." : "");
            box.Editable = game is not null;
            answers.Add((box, game ?? ""));
        }

        take.Add(talk =>
        {
            if (key.Length == 0) return;
            var game = (GameTalkEdit)talk;
            bool everywhere = where is null ? !here : where.Selected == 1;
            string typed = text.Text.TrimEnd();
            string? held = game.Here.FirstOrDefault(item => item.Step == step.Name)?.Text ?? game.Texts.FirstOrDefault(item => item.Step == step.Name)?.Text;
            string? made = typed == plain.TrimEnd() ? null : typed;
            if (made is { Length: 0 })
            {
                _typedWrong.Add("A text needs some words. \"Use the game's text again\" takes the change back.");
                made = held;
            }
            else if (made is not null && everywhere && ConversationExport.Line(made, out string problem, out _) is null)
            {
                _typedWrong.Add($"Not saved, because of {problem}.");
                made = held;
            }
            int colon = key.IndexOf(':');
            game.Over(step.Name, made is null || !everywhere ? null : new TextChange(step.Name, key[..colon], key[(colon + 1)..], made));
            game.Say(step.Name, everywhere ? null : made, [.. answers.Select(answer => answer.Box.Text.Trim() is { Length: > 0 } said && said != answer.Game.Trim() ? said : null)]);
        });

        var back = ForgeUi.Button(ForgeButtonKind.Secondary, "Use the game's text again", "Undo", "", "GameTextAgain");
        back.Pressed += () => Try(() =>
        {
            text.Text = plain;
            foreach (var (box, game) in answers) box.Text = game;
            CommitOwn();
            SayFields();
        });
        body.AddChild(back);
        body.AddChild(_textWrong = new ForgeError { Name = "TextProblems" });
        _backs.Add(game =>
        {
            bool everywhere = where is null ? !here : where.Selected == 1;
            back.Disabled = game.Here.All(item => item.Step != step.Name) && game.Texts.All(item => item.Step != step.Name);
            _textSize!.Text = key.Length == 0 ? "" : TextSize(text.Text, everywhere);
            _textSize.Visible = _textSize.Text.Length > 0;
        });
    }

    static string TextSize(string text, bool everywhere)
    {
        // (a text for this step alone is broken into rows by Forge, one the game uses everywhere stays as it is typed)
        if (!everywhere) return OwnTalkCheck.Boxes(text).Count is > 0 and var count ? $"{count} box{(count > 1 ? "es" : "")} in the game, each of up to {DialogEditing.BoxLines} rows. Only this step says it." : "";
        var size = DialogEditing.Measure(text);
        return size.Boxes == 0 ? "" : $"{size.Boxes} box{(size.Boxes > 1 ? "es" : "")}, longest line {size.LongestLine} of {DialogEditing.LineWidth}. It is changed wherever the game uses it."
            + (size.Fits ? "" : $"\nThe game's boxes hold {DialogEditing.BoxLines} lines of {DialogEditing.LineWidth} characters. What does not fit may be cut off.");
    }

    /// <summary>The line of Navi's a balloon shows: the one written over, the one chosen, else the best guess.</summary>
    string NaviKey(ActionEvent step) => Game!.Texts.FirstOrDefault(item => item.Step == step.Name) is { } held ? $"{held.File}:{held.Label}"
        : _naviPicks.TryGetValue((_flow!.Name, step.Name), out string? chosen) ? chosen : GuessFor() is { } pick ? $"{GameFlow.NaviFile}:{pick.Label}" : "";

    void FillNavi(Container body, ActionEvent step, string key)
    {
        var labels = Lines().Labels(GameFlow.NaviFile).ToList();
        var pick = new OptionButton { Name = "NaviLine", FitToLongestItem = false, ClipText = true };
        pick.AddItem("Which of Navi's lines is this?");
        foreach (var (label, text) in labels)
        {
            string one = text.Replace('\n', ' ');
            pick.AddItem($"{label}: {(one.Length > 50 ? one[..50] + "…" : one)}");
        }
        pick.Selected = key.Length == 0 ? 0 : 1 + labels.FindIndex(item => item.Label == key[(key.IndexOf(':') + 1)..]);
        pick.ItemSelected += at => Try(() =>
        {
            CommitOwn();
            _naviPicks[(_flow!.Name, step.Name)] = at == 0 ? "" : $"{GameFlow.NaviFile}:{labels[(int)at - 1].Label}";
            // (another line was written over for this balloon: it is no longer the one, so it is the game's again)
            _ownTake = null;
            ChangeOwn(talk => { ((GameTalkEdit)talk).Over(step.Name, null); return 0; });
            FillOwn();
        });
        body.AddChild(pick);
        if (Game!.Texts.Any(item => item.Step == step.Name) || _naviPicks.ContainsKey((_flow!.Name, step.Name)) || GuessFor() is not { } guess) return;
        string more = guess.Lines > 1 ? $" It has {guess.Lines} lines in the game; the first is shown." : "";
        var note = Words("NaviGuess");
        note.Modulate = ForgeUi.Role(ForgeRole.If);
        note.Text = $"Best guess, not sure: {guess.Entry} shares the flag {guess.Flags[0]} with this conversation.{more} If it is not the line you heard, choose another in the list.";
        body.AddChild(note);
    }

    /// <summary>The best guess for the open conversation's balloon, when it has one balloon step and one link.</summary>
    NaviGuess.Pick? GuessFor()
    {
        if (_flow is null || _flow.Chart.Events.Count(item => item is ActionEvent { Action: GameFlow.NaviBalloon }) != 1) return null;
        var pick = NaviGuess.For(Dump(), _flow.Chart).FirstOrDefault();
        return pick is not null && Lines().Labels(GameFlow.NaviFile).Any(line => line.Label == pick.Label) ? pick : null;
    }

    // ---- its values ----

    void FillValues(List<Action<OwnTalk>> take)
    {
        var chart = _flow!.Chart;
        int at = _gameStep;
        string step = chart.Events[at].Name;
        var values = GameStepValues.Of(chart, at);
        if (values.Count == 0) return;
        _valueCard.Visible = true;
        var body = _valueCard.Body;
        foreach (var value in values.Where(value => value.Main)) FillValue(body, value);
        var rest = values.Where(value => !value.Main).ToList();
        if (rest.Count > 0)
        {
            var all = new VBoxContainer { Name = "AllValues" };
            // (what the author changed there is not hidden)
            bool open = _allValues || Game!.Values.FirstOrDefault(item => item.Step == step)?.Values.Any(one => rest.Any(value => value.Name == one.Name)) == true;
            var toggle = new Godot.Button { Name = "AllValuesToggle", Flat = true, Alignment = HorizontalAlignment.Left };
            void Show(bool shown) { all.Visible = shown; toggle.Text = $"{(shown ? "▾" : "▸")} All its values ({rest.Count})"; }
            Show(open);
            toggle.Pressed += () => Show(_allValues = !all.Visible);
            body.AddChild(toggle);
            body.AddChild(all);
            foreach (var value in rest) FillValue(all, value);
        }
        body.AddChild(_valueWrong = new ForgeError { Name = "ValueProblems" });

        void FillValue(Container into, StepValue value)
        {
            object held = Game!.Values.FirstOrDefault(item => item.Step == step)?.Values.FirstOrDefault(one => one.Name == value.Name)?.Value ?? value.Game;
            string tip = $"{value.Name}, {TypeWords(value.Game)}. The game has {(ValueText(value, value.Game) is { Length: > 0 } game ? game : "nothing")}.";
            into.AddChild(new Label { Text = value.Words, TooltipText = tip, MouseFilter = MouseFilterEnum.Pass, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(ForgeUi.Px(150), 0) });
            var row = new HBoxContainer();
            into.AddChild(row);
            Func<object?> typed;
            string name = "Value" + value.Name;
            if (value.Kind is StepValueKind.OnOff or StepValueKind.YesNo)
            {
                var pick = new OptionButton { Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = tip };
                foreach (string word in value.Kind == StepValueKind.OnOff ? new[] { "on", "off" } : ["yes", "no"]) pick.AddItem(word);
                pick.Selected = held is true ? 0 : 1;
                pick.ItemSelected += _ => Try(CommitOwn);
                row.AddChild(pick);
                typed = () => pick.Selected == 0;
            }
            else
            {
                string shown = ValueText(value, held);
                var box = Field(row, name, shown, value.Kind == StepValueKind.Seconds ? "The game decides" : "", value.Why ?? tip);
                box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                if (value.Kind == StepValueKind.Fixed) { box.Editable = false; return; }
                Suggest(box, value);
                typed = () =>
                {
                    string now = box.Text.Trim();
                    // (what is not touched stays as it is, whatever is lost of a number as it is shown)
                    if (now == shown) return held;
                    if (now == ValueText(value, value.Game) || now.Length == 0 && value.Kind is not (StepValueKind.Text or StepValueKind.Animation)) return value.Game;
                    var made = GameStepValues.Typed(value, now, out string problem);
                    if (made is null) _typedWrong.Add(problem);
                    return made;
                };
            }
            var back = ForgeUi.Button(ForgeButtonKind.Icon, "", "Reload", $"Back to the game's: {(ValueText(value, value.Game) is { Length: > 0 } was ? was : "nothing")}", "Back" + value.Name);
            back.Pressed += () => Try(() => { ChangeOwn(talk => { ((GameTalkEdit)talk).Change(step, value.Name, null); return 0; }); FillOwn(); });
            row.AddChild(back);
            take.Add(talk => { if (typed() is { } made) ((GameTalkEdit)talk).Change(step, value.Name, made.Equals(value.Game) ? null : made); });
            _backs.Add(game => back.Disabled = game.Values.All(item => item.Step != step || item.Values.All(one => one.Name != value.Name)));
        }

        void Suggest(LineEdit box, StepValue value)
        {
            Action chosen = () => Try(CommitOwn);
            switch (value.Kind)
            {
                case StepValueKind.Flag: FlagSuggest.Attach(box, () => GameFlagNames.Bools(_project), chosen); break;
                case StepValueKind.NumberFlag: FlagSuggest.Attach(box, () => GameFlagNames.Numbers(_project), chosen); break;
                case StepValueKind.Item: FlagSuggest.AttachNames(box, "ItemList", () => GameItems(item => !value.Handed || item.Held is not null), chosen, Blocks.ItemWords); break;
                case StepValueKind.Animation:
                    var names = new Lazy<List<string>>(() => GameStepValues.Animations(chart, at));
                    FlagSuggest.AttachNames(box, "AnimationList", () => names.Value.Select(one => (one, "in this conversation", false)), chosen);
                    break;
            }
        }
    }

    /// <summary>A value as its field shows it. A time below 0 means that the game decides, and is shown as none.</summary>
    static string ValueText(StepValue value, object held) => value.Kind == StepValueKind.Seconds && held is int frames ? frames < 0 ? "" : GameStepValues.Seconds(frames)
        : value.Kind == StepValueKind.OnOff ? held is true ? "on" : "off" : GameStepValues.Say(held);

    static string TypeWords(object held) => held switch { bool => "yes or no", int => "a whole number", float => "a number", string => "a text", _ => "not to be changed" };

    /// <summary>Says what is wrong with the chosen step's own text and values.</summary>
    void SayValues(List<(string Step, string Text)> problems, GameTalkEdit game)
    {
        foreach (var back in _backs) back(game);
        if (_gameStep < 0 || _flow is null) return;
        string step = _flow.Chart.Events[_gameStep].Name;
        var wrong = problems.Where(problem => problem.Step == step).Select(problem => char.ToUpperInvariant(problem.Text[0]) + problem.Text[1..].TrimEnd('.') + ".").Concat(_typedWrong).ToList();
        bool words = game.Here.Any(item => item.Step == step);
        // (both cards have a place for it, and what is typed in one is said there)
        _textWrong?.Say(words || _valueWrong is null ? wrong : []);
        _valueWrong?.Say(words && _textWrong is not null ? [] : wrong);
    }
}
