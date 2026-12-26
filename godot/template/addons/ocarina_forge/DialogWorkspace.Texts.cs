using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Writing over the game's own text in the Dialog tab: the line a character says at a card, or one of Navi's balloon
/// lines. It is kept in the conversation's <c>mod/flows/&lt;flow&gt;.edit.json</c> and exported as a texts patch that
/// sets the game's existing label.
/// </summary>
public partial class DialogWorkspace
{
    readonly VBoxContainer _textGroup = new() { Visible = false };
    readonly OptionButton _balloonPick = new() { FitToLongestItem = false, ClipText = true, Visible = false };
    readonly Label _guessNote = new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(180, 0), Visible = false,
        Modulate = ForgeUi.Role(ForgeRole.If),
    };
    string _guessKey = "";
    readonly Label _textKey = new() { AutowrapMode = TextServer.AutowrapMode.Arbitrary, CustomMinimumSize = new Vector2(180, 0) };
    readonly TextEdit _replace = new()
    {
        CustomMinimumSize = new Vector2(0, 110), WrapMode = TextEdit.LineWrappingMode.None,
        PlaceholderText = "The text to show instead.\nA blank line starts a new box.",
    };
    readonly Label _replaceSize = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(180, 0) };
    readonly Godot.Button _restore = new() { Text = "Use the game's text again" };

    /// <summary>The card whose text the fields hold, and the labels Navi's picker lists (the first item is no line).</summary>
    DialogCard? _textFor;
    List<string> _balloonLabels = [];

    void BuildTexts(VBoxContainer right)
    {
        _textGroup.AddChild(new HSeparator());
        _textGroup.AddChild(new Label { Text = "Change this text" });
        _textGroup.AddChild(_balloonPick);
        _textGroup.AddChild(_guessNote);
        _textGroup.AddChild(_textKey);
        _textGroup.AddChild(_replace);
        _textGroup.AddChild(_replaceSize);
        _textGroup.AddChild(_restore);
        right.AddChild(_textGroup);

        _replace.TextChanged += ShowReplaceSize;
        _replace.FocusExited += () => Try(CommitText);
        _balloonPick.ItemSelected += index => Try(() => PickBalloon((int)index));
        _restore.Pressed += () => Try(RestoreText);
    }

    /// <summary>Shows the fields for the selected card when it has a text a project can write over.</summary>
    void ShowText(DialogCard card)
    {
        _textFor = null;
        bool can = _flow is not null && !_result.ButtonPressed && card.Step >= 0 && card.Kind is CardKind.Say or CardKind.Balloon;
        _textGroup.Visible = can;
        if (!can) return;
        _loading = true;
        _balloonPick.Visible = card.Kind == CardKind.Balloon;
        _guessNote.Visible = false;
        _guessKey = "";
        string key = card.Key;
        if (card.Kind == CardKind.Balloon)
        {
            var labels = Lines().Labels(GameFlow.NaviFile);
            _balloonLabels = [.. labels.Select(item => item.Label)];
            _balloonPick.Clear();
            _balloonPick.AddItem("Which of Navi's lines is this?");
            foreach (var (label, text) in labels)
            {
                string one = text.Replace('\n', ' ');
                _balloonPick.AddItem($"{label}: {(one.Length > 50 ? one[..50] + "…" : one)}");
            }
            // No line chosen yet: offer the best guess, which the list can still override.
            if (key.Length == 0 && GuessFor() is { } pick)
            {
                key = $"{GameFlow.NaviFile}:{pick.Label}";
                _guessKey = key;
                string more = pick.Lines > 1 ? $" It has {pick.Lines} lines in the game; the first is shown." : "";
                _guessNote.Text = $"Best guess, not sure: {pick.Entry} shares the flag {pick.Flags[0]} with this conversation.{more} "
                    + "If it is not the line you heard, choose another in the list.";
                _guessNote.Visible = true;
            }
            _balloonPick.Selected = key.Length == 0 ? 0 : 1 + _balloonLabels.IndexOf(key[(key.IndexOf(':') + 1)..]);
        }
        _textKey.Text = key.Length > 0 ? key : "Choose her line above first.";
        _replace.Editable = key.Length > 0;
        _replace.Text = key.Length == 0 ? "" : card.Key.Length > 0 ? card.Text : Lines().Plain(key) ?? "";
        _restore.Disabled = !card.Replaced;
        _textFor = card;
        _loading = false;
        ShowReplaceSize();
    }

    /// <summary>The best guess for the open conversation's balloon, when it has one balloon step and one link.</summary>
    NaviGuess.Pick? GuessFor()
    {
        if (_flow is null || _flow.Chart.Events.Count(item => item is ActionEvent { Action: GameFlow.NaviBalloon }) != 1) return null;
        var pick = NaviGuess.For(Dump(), _flow.Chart).FirstOrDefault();
        return pick is not null && _balloonLabels.Contains(pick.Label) ? pick : null;
    }

    void ShowReplaceSize()
    {
        var size = DialogEditing.Measure(_replace.Text);
        _replaceSize.Text = size.Boxes == 0 ? ""
            : $"{size.Boxes} box{(size.Boxes > 1 ? "es" : "")}, longest line {size.LongestLine} of {DialogEditing.LineWidth}"
              + (size.Fits ? "" : "\nThe game's boxes hold 3 lines of 73 characters. What does not fit may be cut off.");
        _replaceSize.Modulate = size.Fits ? ForgeUi.Muted : ForgeUi.Role(ForgeRole.If);
    }

    /// <summary>The key of the text the fields are for: the card's, or the one picked for Navi's balloon.</summary>
    string TextKey(DialogCard card) => card.Kind == CardKind.Balloon
        ? _balloonPick.Selected <= 0 ? "" : $"{GameFlow.NaviFile}:{_balloonLabels[_balloonPick.Selected - 1]}"
        : card.Key;

    void PickBalloon(int index)
    {
        if (_loading || _textFor is not { } card || _flow is null) return;
        // Choosing for oneself ends the guess, even when it is the same line.
        _guessNote.Visible = false;
        var held = _edit?.TextAt(card.Name);
        if (index <= 0)
        {
            if (held is not null) Conversations.PutText(_project, _flow.Name, card.Name, null);
            RedrawText(card);
            return;
        }
        string key = TextKey(card);
        // Another line was written over for this balloon: it is no longer the one, so it goes back to the game's.
        if (held is not null && $"{held.File}:{held.Label}" != key)
            Conversations.PutText(_project, _flow.Name, card.Name, null);
        RedrawText(card, key);
    }

    /// <summary>Takes the typed text into the project, or takes a written-over text back when it matches the game's.</summary>
    void CommitText()
    {
        if (_loading || _textFor is not { } card || _flow is null) return;
        string key = TextKey(card);
        if (key.Length == 0) return;
        string typed = _replace.Text.TrimEnd();
        string game = (Lines().Plain(key) ?? "").TrimEnd();
        var held = _edit?.TextAt(card.Name);
        int colon = key.IndexOf(':');
        var change = new TextChange(card.Name, key[..colon], key[(colon + 1)..], typed);
        if (typed == game)
        {
            if (held is null) return;
            Conversations.PutText(_project, _flow.Name, card.Name, null);
            RedrawText(card, key);
            _status.Text = "That is the game's text again, so nothing is changed.";
            return;
        }
        if (held == change) return;
        if (typed.Length == 0)
        {
            _status.Text = "A text needs some words. Use \"Use the game's text again\" to take the change back.";
            return;
        }
        if (ConversationExport.Line(typed, out string problem, out var sizes) is null)
        {
            _status.Text = $"Not saved, because of {problem}.";
            return;
        }
        Conversations.PutText(_project, _flow.Name, card.Name, change);
        RedrawText(card, key);
        KeepStart();
        _status.Text = $"Saved in mod/{Conversations.Folder}/{_flow.Name}{Conversations.Suffix}. Export the mod to try it. "
            + $"It replaces {key} wherever the game uses it, and drops the game's own tags in it."
            + (sizes.Count > 0 ? "\nNotes: " + string.Join("\n", sizes) : "");
    }

    void RestoreText()
    {
        if (_textFor is not { } card || _flow is null) return;
        Conversations.PutText(_project, _flow.Name, card.Name, null);
        RedrawText(card);
        _status.Text = "The game's text is used again.";
    }

    /// <summary>Draws the cards again and selects the card of the step, keeping the status line.</summary>
    void RedrawText(DialogCard card, string pickedKey = "")
    {
        string status = _status.Text;
        int step = card.Step;
        Redraw(card.Name, -1);
        if (_byStep.TryGetValue(step, out var panel)) Select(panel);
        // A balloon the user has picked a line for, without any text written yet, is not in the file: keep the pick.
        if (pickedKey.Length > 0 && _textFor is { Kind: CardKind.Balloon } now && TextKey(now).Length == 0)
        {
            int at = _balloonLabels.IndexOf(pickedKey[(pickedKey.IndexOf(':') + 1)..]);
            if (at >= 0)
            {
                _loading = true;
                _guessNote.Visible = false;
                _balloonPick.Selected = at + 1;
                _textKey.Text = pickedKey;
                _replace.Editable = true;
                _replace.Text = Lines().Plain(pickedKey) ?? "";
                _loading = false;
                ShowReplaceSize();
            }
        }
        _status.Text = status;
    }
}
