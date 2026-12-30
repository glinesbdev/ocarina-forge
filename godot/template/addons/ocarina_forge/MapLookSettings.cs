using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The rows of a map's light: whose it is.</summary>
[Tool]
public partial class MapLookSettings : FieldSettings
{
    const string Section = "Light in the game", Itself = "As the game has it";

    internal Node3D? Map { get; set; }

    internal override bool Read()
    {
        if (!IsInstanceValid(Map) || !Map!.IsInsideTree()) return false;
        Show(Rows());
        return true;
    }

    IEnumerable<InspectorField> Rows()
    {
        if (MapLightView.Current is not { GameFiles: { } game } view) return [Note(Section, "why", "The game's light cannot be read.", warning: true)];
        string name = MapLightView.NameOf(Map!), look = MapLightView.LookOf(Map!);
        if (MapLightFiles.Of(game, name) is not { } of) return [Note(Section, "why", "The game's files do not say how this map is lit, so it cannot be given another light.")];
        var own = OwnLights.Ids(Project);
        string? mine = MapLooks.OwnOf(look);
        var fields = new List<InspectorField>
        {
            new(Section, "look", "Looks like", "Gives this map the light of another place, or one of your own: its sun or moon, sky, mist, glow and brightness at each hour.")
            {
                Choices = [("", [Itself]), ("Your own lights", [.. own.Select(Mine)]), ("The game's places", [.. view.Places.Where(place => place != name)])],
                Get = () => look.Length == 0 ? Itself : mine is null ? look : Mine(mine), Changed = () => look.Length > 0,
                Set = value => Choose(value.AsString() == Itself ? "" : own.Find(id => Mine(id) == value.AsString()) is { } id ? MapLooks.Named(id) : value.AsString()), Revert = () => Choose(""),
            },
        };
        if (look.Length > 0 && view.Refused is { Length: > 0 } why) fields.Add(Note(Section, "refused", $"It keeps its own light: {why}.", warning: true));
        else if (look.Length > 0 && mine is null)
        {
            fields.Add(Note(Section, "own", "Only the light is the other place's. Lamps, and light that is kept in this map's models, stay as they are."));
            if (view.World(Map!)?.SunMoves == false && LightWorld.Read(game, of.World)?.SunMoves == true) fields.Add(Note(Section, "sun", "The sun stands still there, so it does here."));
        }
        // (one whose file is gone, or a place that is not there, is nothing to change)
        if (mine is null || !own.Contains(mine)) mine = null;
        string place = OwnLights.Source(game, look.Length > 0 && MapLooks.OwnOf(look) is null && view.Refused.Length == 0 ? look : name);
        if (mine is null && MapLightFiles.Of(game, place) is not { World.Length: > 0 }) fields.Add(Note(Section, "none", "The game does not say how this map is lit. Choose a place first, and then you can change its light."));
        else fields.Add(new InspectorField(Section, "change", mine is null ? "Change this light" : "Change your light",
            mine is null ? $"Makes a light of your own from this one, a file in {OwnLights.Folder}/, gives it to this map and opens it in the Inspector." : $"Opens {OwnLights.Shown(mine)} in the Inspector.")
            { Press = _ => Change(mine, place) });
        AddRefused(fields, Section);
        return fields;
    }

    static string Project => ProjectSettings.GlobalizePath("res://");

    /// <summary>As the list has a light of the author's own: a place of the game's may have the same name.</summary>
    static string Mine(string id) => $"{id} (yours)";

    /// <summary>Opens the map's own light, or makes one of the light it has.</summary>
    void Change(string? id, string place)
    {
        if (id is null)
        {
            id = OwnLights.NewId(Project, MapLightView.NameOf(Map!));
            OwnLights.Save(Project, id, new OwnLight { From = place });
            Choose(MapLooks.Named(id));
        }
        string path = "res://" + OwnLights.Shown(id);
        var files = EditorInterface.Singleton.GetResourceFilesystem();
        // (a folder that is new is found by ModFileWatch)
        if (files.GetFilesystemPath(path.GetBaseDir()) is not null)
        {
            files.UpdateFile(path);
            EditorInterface.Singleton.SelectFile(path);
        }
        // (later: the button that was pressed goes with what the Inspector shows)
        Callable.From(() => EditorInterface.Singleton.EditResource(ResourceLoader.Load(path))).CallDeferred();
    }

    /// <summary>Gives the map a light, as one step to undo of its scene.</summary>
    void Choose(string look)
    {
        string had = MapLightView.LookOf(Map!);
        if (UndoRedo is not { } undo || look == had) return;
        undo.CreateAction($"Choose the light of {Map!.Name}", Godot.UndoRedo.MergeMode.Disable, Map);
        Step(undo.AddDoMethod, undo.AddUndoMethod, look, had);
        undo.CommitAction();
    }

    void Step(Action<GodotObject, StringName, Variant[]> forward, Action<GodotObject, StringName, Variant[]> back, string look, string had)
    {
        Set(forward, look);
        Set(back, had);

        void Set(Action<GodotObject, StringName, Variant[]> to, string value)
        {
            if (value.Length > 0) to(Map!, GodotObject.MethodName.SetMeta, [MapLooks.Meta, value]);
            else to(Map!, GodotObject.MethodName.RemoveMeta, [MapLooks.Meta]);
        }
    }
}
