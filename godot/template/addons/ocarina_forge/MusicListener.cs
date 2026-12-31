using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The game's music for the editor: read once a session, away from the editor's thread (<see cref="GameMusic"/>), with
/// what the game knows its long sounds by.
/// </summary>
internal static class GameMusicNames
{
    /// <summary>The Inspector's rows that show it. They are read again when it is there.</summary>
    public const string Group = "ocarina_forge_music";

    static string s_for = "", s_problem = "";

    /// <summary>The music of the project's dump, or null while it is read, which begins with the first question.</summary>
    /// <param name="problem">Why there is none, or an empty text while it is read.</param>
    public static GameMusic? Of(DumpFolder dump, out string problem)
    {
        if (s_for != dump.Romfs)
        {
            (s_for, s_problem) = (dump.Romfs, "");
            Task.Run(() =>
            {
                try
                {
                    // (a choice asks both, so neither is waited for then)
                    GameStreams.Archives(dump);
                    GameMusic.Of(dump);
                }
                catch (Exception ex) { s_problem = $"The game's music cannot be read: {ex.Message}"; }
                Callable.From(Told).CallDeferred();
            });
        }
        problem = s_problem;
        return problem.Length > 0 ? null : GameMusic.Known(dump.Romfs);
    }

    static void Told()
    {
        foreach (var panel in EditorInterface.Singleton.GetBaseControl().GetTree().GetNodesInGroup(Group).OfType<FieldsPanel>()) panel.Later();
    }
}

/// <summary>
/// Plays the game's music in the editor, one sound at a time. It is made of the dump's file as it is asked for, and kept
/// nowhere.
/// </summary>
[Tool]
internal partial class MusicListener : AudioStreamPlayer
{
    const string Itself = "ocarina_forge_listener";

    /// <summary>What is heard now, or an empty text.</summary>
    public string Heard { get; private set; } = "";

    string[] _streams = [];
    double[] _until = [];
    int _at, _asked;
    DumpFolder? _dump;

    public static MusicListener Current
    {
        get
        {
            var home = EditorInterface.Singleton.GetBaseControl();
            if (home.GetTree().GetFirstNodeInGroup(Itself) is MusicListener found) return found;
            var made = new MusicListener { Name = "ForgeMusicListener" };
            made.AddToGroup(Itself);
            home.AddChild(made);
            return made;
        }
    }

    /// <summary>What is heard now, without making a player for the question.</summary>
    public static string Now => (EditorInterface.Singleton.GetBaseControl().GetTree()?.GetFirstNodeInGroup(Itself) as MusicListener)?.Heard ?? "";

    /// <summary>Forge is turned off.</summary>
    public static void Leave() => (EditorInterface.Singleton.GetBaseControl().GetTree()?.GetFirstNodeInGroup(Itself) as Node)?.QueueFree();

    public override void _EnterTree() => Finished += Next;
    public override void _ExitTree() => Finished -= Next;

    /// <summary>Plays the sounds one after the other. One alone goes round as it does in the game.</summary>
    /// <param name="until">When each goes over to the next, in seconds: 0 for its end.</param>
    public void Listen(string name, string[] streams, double[] until)
    {
        if (streams.Length == 0 || ModFilePanel.Dump(ProjectSettings.GlobalizePath("res://")) is not { } dump) return;
        (Heard, _streams, _until, _at, _dump) = (name, streams, until, 0, dump);
        Load();
        Told();
    }

    /// <summary>Plays the sounds, or stops them when they are what is heard.</summary>
    public static void Toggle(string[] streams, double[] until)
    {
        string name = string.Join(' ', streams);
        if (Now == name) Current.Silence();
        else Current.Listen(name, streams, until);
    }

    public void Silence()
    {
        _asked++;
        Stop();
        Stream = null;
        Heard = "";
        Told();
    }

    // The samples are made away from the editor's thread: a long one takes a while.
    void Load()
    {
        int asked = ++_asked;
        Stop();
        var (dump, name, loops) = (_dump!, _streams[_at], _streams.Length == 1);
        Task.Run(() =>
        {
            try
            {
                if (EventSounds.Wave(dump, name) is not { CanBeHeard: true } wave) return (null, 0, false, null);
                var (samples, stereo) = wave.Decode();
                return ((byte[]?)samples, wave.Rate, stereo, loops ? GameStreams.Header(dump, name)?.LoopStart : null);
            }
            catch (ImportException) { return (null, 0, false, (int?)null); }
        }).ContinueWith(task => Callable.From(() =>
        {
            if (!IsInstanceValid(this) || asked != _asked) return;
            var (samples, rate, stereo, loop) = task.Result;
            if (samples is null)
            {
                ModFileWatch.Tell($"{name} is of a kind Forge does not play.");
                Silence();
                return;
            }
            Stream = new AudioStreamWav
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = stereo, Data = samples,
                LoopMode = loop is null ? AudioStreamWav.LoopModeEnum.Disabled : AudioStreamWav.LoopModeEnum.Forward,
                LoopBegin = loop ?? 0, LoopEnd = samples.Length / (stereo ? 4 : 2),
            };
            Play();
        }).CallDeferred());
    }

    void Next()
    {
        if (Heard.Length == 0) return;
        if (++_at < _streams.Length) Load();
        else Silence();
    }

    public override void _Process(double delta)
    {
        if (Playing && _streams.Length > 1 && _at < _until.Length && _until[_at] > 0 && GetPlaybackPosition() >= _until[_at]) Next();
    }

    static void Told()
    {
        foreach (var button in EditorInterface.Singleton.GetBaseControl().GetTree().GetNodesInGroup(ListenButton.Group).OfType<ListenButton>()) button.Renew();
    }
}

/// <summary>A small button that plays some of the game's music, and stops it.</summary>
[Tool]
internal partial class ListenButton : Godot.Button
{
    public const string Group = "ocarina_forge_listen_buttons";

    [Export] public string[] Streams { get; set; } = [];
    [Export] public double[] Until { get; set; } = [];
    /// <summary>What it plays, in words.</summary>
    [Export] public string Words { get; set; } = "";

    public static ListenButton Of(string words, IReadOnlyList<MusicSound> parts) => new()
    {
        // (beside a text of many lines it is no higher than beside a row)
        Name = "Listen", SizeFlagsVertical = SizeFlags.ShrinkBegin, Words = words, Streams = [.. parts.Select(part => part.Stream)], Until = [.. parts.Select(part => part.Until ?? 0)], Disabled = parts.Count == 0,
    };

    string Key => string.Join(' ', Streams);

    public override void _EnterTree()
    {
        AddToGroup(Group);
        Pressed += Toggle;
        Renew();
    }

    public override void _ExitTree() => Pressed -= Toggle;

    void Toggle() => MusicListener.Toggle(Streams, Until);

    public void Renew()
    {
        bool heard = Key.Length > 0 && MusicListener.Now == Key;
        Icon = EditorInterface.Singleton.GetEditorTheme().GetIcon(heard ? "Stop" : "Play", "EditorIcons");
        TooltipText = Disabled ? "It is silence." : heard ? "Stop" : $"Listen to the game's {Words}. It is played from your game files, and not put into the project.";
    }
}
