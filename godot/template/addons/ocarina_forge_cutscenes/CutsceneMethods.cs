using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>What a value of a cutscene's event is, for the box it is typed in and what that box offers.</summary>
public enum CutField { Speaker, Line, Seconds, Meanwhile, Who, Target, Animation, Mood, Flag, On, NumberFlag, Whole, Amount, Place, Faces, Side, Up, Ahead, Turned, White, Length, Power, Pattern, Sound, Music, Moment }

/// <summary>
/// The methods of a cutscene scene's Events node (<c>cutscene_events.gd</c>), whose keys on its method tracks are what
/// happens at a time: their values in order, and what each is in the cutscene Forge reads.
/// </summary>
public static class CutsceneMethods
{
    public sealed record Value(CutField Field, Variant Default);
    public sealed record Method(string Name, string Words, string Icon, params Value[] Values);

    public static readonly IReadOnlyList<Method> All =
    [
        new("say", "Say a line", "RichTextLabel", new(CutField.Speaker, ""), new(CutField.Line, ""), new(CutField.Seconds, 2.5), new(CutField.Meanwhile, false)),
        new("play_animation", "Play an animation", "Animation", new(CutField.Who, ""), new(CutField.Animation, "")),
        new("put_beside", "Put beside someone", "ToolMove", new(CutField.Who, ""), new(CutField.Place, CutLive.LinkPosition), new(CutField.Ahead, 1.5), new(CutField.Side, 0.0),
            new(CutField.Up, 0.0), new(CutField.Faces, CutLive.LinkPosition), new(CutField.Turned, 0.0)),
        new("turn_to", "Turn to", "ToolRotate", new(CutField.Who, ""), new(CutField.Target, "")),
        new("look_towards", "Look at", "GuiVisibilityVisible", new(CutField.Who, ""), new(CutField.Target, "")),
        new("look_ahead", "Look ahead again", "GuiVisibilityHidden", new Value(CutField.Who, "")),
        new("show_mood", "Change a face", "Node", new(CutField.Who, ""), new(CutField.Mood, 0)),
        new("hide_performer", "Go out of sight", "GuiVisibilityHidden", new Value(CutField.Who, "")),
        new("set_flag", "Set a flag", "CheckBox", new(CutField.Flag, ""), new(CutField.On, true)),
        new("set_number", "Set a number flag", "SpinBox", new(CutField.NumberFlag, ""), new(CutField.Amount, 1)),
        new("add_to_number", "Add to a number flag", "Add", new(CutField.NumberFlag, ""), new(CutField.Whole, 1)),
        new("fade_out", "Fade out", "ColorRect", new(CutField.White, false), new(CutField.Length, 1)),
        new("fade_in", "Fade in", "ColorRect", new(CutField.White, false), new(CutField.Length, 1)),
        new("shake_camera", "Shake the camera", "Camera3D", new(CutField.Power, 1.0), new(CutField.Pattern, 1)),
        new("play_sound", "A sound of the game's", "AudioStreamPlayer", new Value(CutField.Sound, "")),
        new("start_music", "Start music of the game's", "AudioStreamPlayer", new Value(CutField.Music, "")),
        new("stop_music", "Stop that music", "AudioStreamPlayer", new Value(CutField.Music, "")),
        new("stop_map_music", "Stop the map's music", "AudioStreamPlayer"),
        new("resume_map_music", "Let the map's music go on", "AudioStreamPlayer"),
        new("reach_moment", "Tell scripts and blocks", "Signals", new Value(CutField.Moment, "")),
    ];

    public static Method? Of(string name) => All.FirstOrDefault(method => method.Name == name);

    /// <summary>A key of a method track with all its values: ones the key lacks are the method's own.</summary>
    public static (Method Method, List<Variant> Values)? Read(Variant key)
    {
        if (key.VariantType != Variant.Type.Dictionary) return null;
        var call = key.AsGodotDictionary();
        if (Of(call.TryGetValue("method", out var name) ? name.AsString() : "") is not { } method) return null;
        var given = call.TryGetValue("args", out var args) ? args.AsGodotArray() : [];
        return (method, [.. method.Values.Select((value, i) => i < given.Count ? given[i] : value.Default)]);
    }

    public static Variant Key(string method, IEnumerable<Variant> values) =>
        new Godot.Collections.Dictionary { ["method"] = new StringName(method), ["args"] = new Godot.Collections.Array(values) };

    /// <summary>What the key does in the cutscene: a line or a cue. A target is a performer, or a place: another node of the scene.</summary>
    /// <param name="place">Where a node of the scene that is no performer is, or null when there is none of that name.</param>
    public static (CutLine? Line, CutCue? Cue) Told(Method method, List<Variant> values, double time, Func<string, CutPoint?> place)
    {
        string Text(int i) => values[i].AsString().Trim();
        int Whole(int i) => (int)Math.Clamp(Math.Round(values[i].AsDouble()), int.MinValue, int.MaxValue);
        double Meters(int i) => Math.Round(values[i].AsDouble(), 3) + 0.0;
        CutCue Toward(string kind) => place(Text(1)) is { } at ? new CutCue(kind, time, Text(0), At: at) : new CutCue(kind, time, Text(0), Text(1));
        return method.Name switch
        {
            "say" => (new CutLine(Text(0), Text(1), time, Math.Round(values[2].AsDouble(), 3), values[3].AsBool()), null),
            "play_animation" => (null, new CutCue("play", time, Text(0), Text(1))),
            "put_beside" => (null, new CutCue("put", time, Text(0), Text(1), At: new CutPoint(Meters(3) * CutsceneScene.RightIs, Meters(4), Meters(2)), Turn: Meters(6), Live: Text(5))),
            "turn_to" => (null, Toward("turn")),
            "look_towards" => (null, Toward("look")),
            "look_ahead" => (null, new CutCue("look-ahead", time, Text(0))),
            "show_mood" => (null, new CutCue("mood", time, Text(0), Value: Whole(1))),
            "hide_performer" => (null, new CutCue("hide", time, Text(0))),
            "set_flag" => (null, new CutCue("flag", time, Name: Text(0), Value: values[1].AsBool() ? 1 : 0)),
            "set_number" => (null, CutLive.Is(Text(1)) ? new CutCue("number", time, Name: Text(0), Live: Text(1)) : new CutCue("number", time, Name: Text(0), Value: Whole(1))),
            "add_to_number" => (null, new CutCue("add", time, Name: Text(0), Value: Whole(1))),
            "fade_out" or "fade_in" => (null, new CutCue(method.Name == "fade_out" ? "fade-out" : "fade-in", time, Value: values[0].AsBool() ? 1 : 0, Amount: Whole(1))),
            "shake_camera" => (null, new CutCue("shake", time, Value: Whole(1), Amount: Math.Round(values[0].AsDouble(), 3))),
            "play_sound" => (null, new CutCue("sound", time, Name: Text(0))),
            "start_music" => (null, new CutCue("music", time, Name: Text(0))),
            "stop_music" => (null, new CutCue("music-stop", time, Name: Text(0))),
            "stop_map_music" => (null, new CutCue("map-music-stop", time)),
            "resume_map_music" => (null, new CutCue("map-music", time)),
            "reach_moment" => (null, new CutCue("moment", time, Name: Text(0))),
            _ => (null, null),
        };
    }
}
