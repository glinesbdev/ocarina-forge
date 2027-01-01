using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What a style box of Godot's draws, in Godot's px. Four values are left, top, right and bottom, or the corners from the top left on.</summary>
/// <param name="Fill">Its colour, or null when its middle is not drawn.</param>
/// <param name="Padding">From its edge to what is in it, the border with it.</param>
/// <param name="Frame">A picture it is made of.</param>
/// <param name="Layers">Others that it is made of, the first at the back.</param>
public sealed record ScreenLook(string? Fill = null, float[]? Border = null, string? BorderColor = null, float[]? Radius = null, float[]? Padding = null,
    string? Shadow = null, float ShadowSize = 0, float ShadowX = 0, float ShadowY = 0, ScreenFrame? Frame = null, List<ScreenLayer>? Layers = null)
{
    /// <summary>It is more than one box of Longshot's draws.</summary>
    [JsonIgnore] public bool Deep => Frame is not null || Layers is { Count: > 0 };
}

/// <summary>One of the looks another is made of, and where it is in it, as a node with anchors is in its parent.</summary>
public sealed record ScreenLayer(ScreenLook Look, float[] Anchors, float[] Offsets);

/// <summary>A picture that fills what it is on: its corners as large as they are, and what is between them as long as there is room.</summary>
/// <param name="Picture">The picture, with its whole size.</param>
/// <param name="Margins">The part of it at each side that keeps its size, in its own dots: left, top, right and bottom.</param>
/// <param name="Cut">The part of the picture that is used: from the left, from the top, how wide and how high. Null for all of it.</param>
/// <param name="Scale">How large a dot of it is drawn.</param>
/// <param name="Tiles">Across and down: what is between the corners is there again and again, and not stretched.</param>
/// <param name="Hollow">Without what is in the middle.</param>
public sealed record ScreenFrame(ScreenPicture Picture, float[] Margins, float[]? Cut = null, float Scale = 1, string? Tint = null, bool[]? Tiles = null, bool Hollow = false);

/// <summary>What a Label or a Button says.</summary>
/// <param name="AlignX">As Godot's: left, centre, right, fill.</param>
/// <param name="AlignY">As Godot's: top, centre, bottom, fill.</param>
/// <param name="Lines">How many of its lines are seen, or 0 for all.</param>
/// <param name="Weight">Which of the game's faces it has (<see cref="GameFonts"/>), or 0 when the author chose none.</param>
/// <param name="Numbers">Which of the game's two for numbers it has (<see cref="GameFonts.Numbers"/>), or null.</param>
/// <param name="Clips">It is no wider than the author made it, and is cut there.</param>
public sealed record ScreenText(string Text, float Size, float LineHeight, string Color, int AlignX = 0, int AlignY = 0, bool Wraps = false, int Lines = 0, int Weight = 0, string? Numbers = null, bool Clips = false);

/// <summary>What a TextureRect shows.</summary>
/// <param name="Path">The picture's file, or the scene and the node (<c>res://ui/A.tscn::Icon</c>) for one that is in no file.</param>
/// <param name="Mode">Its stretch mode, as Godot's.</param>
/// <param name="Item">The game's icon of this item instead, by its name (<c>Item_Bomb</c>).</param>
/// <param name="MapIcon">Another of the game's icons (<see cref="GameIcons"/>) instead, by the name Longshot has for it.</param>
/// <param name="Piece">A piece of the game's frames instead, by its name.</param>
/// <param name="Taken">The picture of what a rule took from Link or gave to him instead (<see cref="OwnScreen.ByTaking"/>, <see cref="OwnScreen.ByGiving"/>).</param>
public sealed record ScreenPicture(string Path = "", float Width = 0, float Height = 0, int Mode = 0, string? Item = null, string? MapIcon = null, string? Piece = null, bool Taken = false)
{
    /// <summary>It is one of the game's icons, which the mod names and has no file of.</summary>
    [JsonIgnore] public bool Icon => Item is { Length: > 0 } || MapIcon is { Length: > 0 };

    /// <summary>It is the game's, an icon or a piece of a frame.</summary>
    [JsonIgnore] public bool OfGame => Icon || Piece is { Length: > 0 };

    /// <summary>It is a picture of the author's, which goes in the mod.</summary>
    [JsonIgnore] public bool Own => !OfGame && Path.Length > 0 && !OwnScreens.IsGames(Path);

    /// <summary>What Longshot knows it by, or null when it has none of it.</summary>
    [JsonIgnore] public string? Source => Item is { Length: > 0 } ? $"item:{Item}" : MapIcon is { Length: > 0 } ? $"mapIcon:{MapIcon}" : Piece is { Length: > 0 } ? $"uiTexture:{Piece}"
        : Own ? OwnScreens.PictureFile(Path) : null;

    /// <summary>The same as one of the game's, by the folder of its file (<see cref="GameIcons"/>) and its name.</summary>
    public ScreenPicture As(string kind, string name) => this with
        { Path = "", Item = kind == GameIcons.Items ? name : null, MapIcon = kind is GameIcons.Map or GameIcons.Menus ? name : null, Piece = kind == GameIcons.Frames ? name : null };
}

/// <summary>A ProgressBar or a TextureProgressBar.</summary>
/// <param name="Direction">As Godot's fill mode: to the right, to the left, down, up.</param>
/// <param name="Shows">The value of the game it follows (<see cref="ScreenValues"/>), or null.</param>
/// <param name="Over">What is in front of it.</param>
/// <param name="Room">The size of what fills it when that is cut off where the bar ends, as a TextureProgressBar's is. Null for one that becomes shorter.</param>
public sealed record ScreenBar(double Least, double Most, double Value, ScreenLook? Fill = null, int Direction = 0, bool Percent = false, string? Shows = null, ScreenLook? Over = null, float[]? Room = null)
{
    /// <summary>Whether the author gave it a range of its own, which is not the 0 to 100 every new bar has.</summary>
    [JsonIgnore] public bool Ranged => Least != 0 || Most != 100;
}

/// <summary>How a node comes or goes. Each pair is from and to, and is added to where the node is; null for what does not move.</summary>
public sealed record ScreenMotion(double Duration, double Delay = 0, string Easing = "linear", float[]? Opacity = null, float[]? X = null, float[]? Y = null, float[]? Scale = null);

/// <summary>A node of a screen: what its scene says of it, in Godot's px and with Godot's numbers.</summary>
public sealed record ScreenNode
{
    public string Name { get; init; } = "";

    /// <summary>Godot's class it is, the nearest one that <see cref="ScreenScript"/> knows, or its own when that knows none.</summary>
    public string Class { get; init; } = "Control";

    /// <summary>Left, top, right and bottom.</summary>
    public float[] Anchors { get; init; } = [0, 0, 0, 0];
    public float[] Offsets { get; init; } = [0, 0, 0, 0];

    /// <summary>How large it is in the editor.</summary>
    public float[] Size { get; init; } = [0, 0];

    /// <summary>The least it can be with all that is in it, and the least the author gave it.</summary>
    public float[] Needs { get; init; } = [0, 0];
    public float[] Least { get; init; } = [0, 0];

    /// <summary>The most it is across and down, which goes before the least, or below nothing for a way that has none. Null when neither has.</summary>
    public float[]? Most { get; init; }

    /// <summary>
    /// How far from its place it is drawn with all that is in it, and how many times as large, about its middle: its offset transform
    /// and its scale. Null for one that is drawn where and as large as it is.
    /// </summary>
    public float[]? Moved { get; init; }
    public float? Zoom { get; init; }

    /// <summary>The way it grows when it needs more than it has, and its size flags in a container: across and down, as Godot's.</summary>
    public int[] Grow { get; init; } = [1, 1];
    public int[] Flags { get; init; } = [1, 1];
    public float Ratio { get; init; } = 1;

    /// <summary>What its colours and those in it are multiplied by, and its own alone.</summary>
    public string? Tint { get; init; }
    public string? OwnTint { get; init; }
    public bool Clips { get; init; }

    public ScreenLook? Look { get; init; }

    /// <summary>A Button's other looks and the colours of its text, by <c>hover</c>, <c>focus</c>, <c>press</c> and <c>disabled</c>.</summary>
    public Dictionary<string, ScreenLook>? Looks { get; init; }
    public Dictionary<string, string>? Inks { get; init; }
    public ScreenText? Text { get; init; }
    public ScreenPicture? Picture { get; init; }

    /// <summary>How its picture is turned, which nothing else of it is. Null for one that is as it was drawn.</summary>
    public ScreenTurn? Turn { get; init; }
    public ScreenBar? Bar { get; init; }

    /// <summary>A separator's line: how thick, and its colour.</summary>
    public float Line { get; init; }
    public string? LineColor { get; init; }

    /// <summary>A container's: between what is in it across and down, its margins, how it is aligned (begin, centre, end), and its columns.</summary>
    public float[]? Gaps { get; init; }
    public float[]? Margins { get; init; }
    public int Align { get; init; }
    public int Columns { get; init; } = 1;

    /// <summary>A ScrollContainer's: it goes sideways alone.</summary>
    public bool Sideways { get; init; }

    /// <summary>The value it is shown while there is any of, and the one it is hidden while there is any of (<see cref="ScreenValues"/>).</summary>
    public string? While { get; init; }
    public string? Unless { get; init; }

    /// <summary>What the player does (<see cref="ScreenScript.Prompts"/>), for a Label that shows their own button for it instead of its text.</summary>
    public string? Prompt { get; init; }

    /// <summary>A Button that closes its screen.</summary>
    public bool Closes { get; init; }
    public bool Disabled { get; init; }
    public ScreenMotion? Enter { get; init; }
    public ScreenMotion? Exit { get; init; }

    /// <summary>What of it is not carried over, as the author knows it: "its rotation".</summary>
    public List<string>? LeftOut { get; init; }
    public List<ScreenNode>? Children { get; init; }

    [JsonIgnore] public IReadOnlyList<ScreenNode> Under => Children ?? [];
}

/// <summary>A screen of the mod's own, as its scene has it.</summary>
/// <param name="Scene">Its scene, <c>res://ui/Name.tscn</c>, which it has its name from.</param>
/// <param name="Kind">One of <see cref="OwnScreens.Kinds"/>.</param>
/// <param name="ByRule">A HUD piece or a label that is there only when a rule shows it.</param>
/// <param name="There">What the game is doing (<see cref="GameDoing"/>) while a HUD piece or a label is there, or null for when Link is in play alone.</param>
/// <param name="Tab">What a page's tab says, or empty for the screen's name.</param>
/// <param name="After">The game's tab a page comes after.</param>
/// <param name="Over">The actor a label is over: its file, or <c>:Name</c> for one of the project's own.</param>
/// <param name="Above">How far above the actor's feet, in metres, and from how far it is seen.</param>
/// <param name="Through">A label that is seen through what is in front of it.</param>
/// <param name="ByTaking">A HUD piece that opens by itself each time a rule takes something from Link and says to show it.</param>
/// <param name="ByGiving">One that opens by itself each time a rule gives him something the game does not show, and says to show it.</param>
/// <param name="Stays">For how many seconds it is there then.</param>
/// <param name="Hides">What it hides of the game's own HUD while it is there: the names of <see cref="GameHud"/>'s parts.</param>
/// <param name="Stands">Which end of a label is over the actor (<see cref="OwnScreens.Ends"/>), or null for its middle.</param>
/// <param name="OverLink">A HUD piece that moves with Link: the middle of its scene is on the top of his head.</param>
public sealed record OwnScreen(string Scene, string Kind, ScreenNode Root, bool ByRule = false, List<string>? There = null, string Tab = "", string After = "items",
    string Over = "", double Above = OwnScreens.UsualHeight, double Within = 20, bool Through = false, bool ByTaking = false, double Stays = OwnScreens.UsualStay, List<string>? Hides = null, string? Stands = null, bool ByGiving = false, bool OverLink = false)
{
    [JsonIgnore] public string Name => OwnScreens.NameOf(Scene) ?? Scene;

    /// <summary>What the game is doing while it is there. A window and a page are there for as long as they are open.</summary>
    [JsonIgnore] public IReadOnlyList<string> ThereWhile => There is null ? [GameDoing.Play] : [.. There.Where(GameDoing.Is)];
    [JsonIgnore] public bool Waits => Kind is OwnScreens.Hud or OwnScreens.Label;

    /// <summary>What it takes the place of. (The game draws none of its HUD in the + menu, so a page hides nothing.)</summary>
    [JsonIgnore] public IReadOnlyList<string> InPlaceOf => Kind == OwnScreens.Page ? [] : [.. GameHud.All.Select(part => part.Name).Where(part => Hides?.Contains(part) == true)];

    /// <summary>The values it has that others have not.</summary>
    [JsonIgnore] public ScreenValues.Has Has => Kind == OwnScreens.Label ? ScreenValues.Has.Actor : ByTaking ? ScreenValues.Has.Taken : ByGiving ? ScreenValues.Has.Given : ScreenValues.Has.None;

    /// <summary>It opens by itself for a thing, which it has the picture and the name of.</summary>
    [JsonIgnore] public bool ForAThing => ByTaking || ByGiving;
}

/// <summary>
/// The mod's own screens: scenes of Godot's Control nodes in <c>ui/</c>. What the scenes say is kept in a list, which the editor
/// writes as it saves one, so that Blocks can name a screen without its scene. From the list comes <see cref="Generated"/>, the
/// script that shows them with Longshot's UI.
/// </summary>
public static class OwnScreens
{
    /// <summary>Where the scenes are, and where their pictures go in the mod.</summary>
    public const string Folder = "ui", Pictures = "screens";
    public const string ListFolder = ".screens", FileName = "main.json", Generated = "screens.generated.tsx";
    public const string Marker = "// Written by Ocarina Forge from the scenes in res://ui. Do not edit: change them in Godot's 2D view.";
    public const int Format = 1;

    public const string Hud = "hud", Window = "window", Page = "page", Label = "label";

    /// <summary>What a screen can be, with its words.</summary>
    public static readonly IReadOnlyList<(string Kind, string Words, string Note)> Kinds =
    [
        (Hud, "On the screen while playing", "A piece of the HUD, such as a counter or a clock. It takes no input."),
        (Window, "A window with choices", "It takes the controller and the keys while it is open. A rule in Blocks shows it, and B closes it."),
        (Page, "A page of the + menu", "It has a tab of its own beside the game's."),
        (Label, "A label over someone", "It stands over an actor in the world, such as a name or how much health is left."),
    ];

    /// <summary>The game's tabs a page can come after, with their words. One after the map is in the menu of the - button, whose last page the map is.</summary>
    public static readonly IReadOnlyList<(string Tab, string Words)> Tabs =
        [("equipment", "Equipment"), ("items", "Items"), ("collection", "Collection"), ("system", "System"), ("map", "Map (the - menu's)")];

    /// <summary>Which part of a label can be over its actor, with the words for it. The first is what it is when nothing is said.</summary>
    public static readonly IReadOnlyList<(string End, string Words)> Ends = [("middle", "Its middle"), (LeftEnd, "Its left end"), (RightEnd, "Its right end")];

    public const string LeftEnd = "left", RightEnd = "right";

    /// <summary>How far above its actor's feet a label is, in metres, when its author says nothing.</summary>
    public const double UsualHeight = 1.8;

    /// <summary>How tall Link is with his cap, in metres, as his two models are.</summary>
    public const double ChildLink = 1.2, AdultLink = 1.7;

    /// <summary>How many HUD pieces a mod can have on the screen at once, and labels in the world.</summary>
    public const int MostHud = 8, MostLabels = 64;

    /// <summary>When a screen that shows what was taken is there, as its "Shown" says it.</summary>
    public const string ByTakingWords = "When a rule takes something";

    /// <summary>The same of a screen that shows what was given.</summary>
    public const string ByGivingWords = "When a rule gives something";

    /// <summary>For how many seconds a screen that shows what was taken or given is there, when its author says nothing, and at most.</summary>
    public const double UsualStay = 2.5, LongestStay = 60;

    /// <summary>The most bytes Longshot takes for what a tab says.</summary>
    public const int LongestTab = 48;

    static readonly Regex ValidName = new(@"^[A-Za-z][A-Za-z0-9_ ]{0,47}$", RegexOptions.Compiled);

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <param name="Written">The hash of the script as Forge last wrote it, which tells whether it was changed by hand.</param>
    sealed record Kept(int Format, List<OwnScreen> Screens, string? Written = null);

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), ListFolder, FileName);
    static string ScriptPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), Generated);

    public static bool IsName(string name) => ValidName.IsMatch(name);

    /// <summary>What a screen's name can be, said to the author.</summary>
    public const string NameRule = "a name starts with a letter, and has letters, digits, spaces and _ only (at most 48)";

    /// <summary>The name of the screen a file is, or null for a file that is none. Both ways to name it do: with <c>res://</c> and below the project.</summary>
    public static string? NameOf(string file)
    {
        string path = file.StartsWith("res://", StringComparison.Ordinal) ? file[6..] : file;
        string[] parts = path.Split('/');
        return parts is [Folder, var scene] && scene.EndsWith(".tscn", StringComparison.Ordinal) && IsName(scene[..^5]) ? scene[..^5] : null;
    }

    public static string SceneOf(string name) => $"res://{Folder}/{name}.tscn";

    /// <summary>The scenes of the project's screens, by their files.</summary>
    public static List<string> Scenes(string projectDir)
    {
        string folder = System.IO.Path.Combine(projectDir, Folder);
        return !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*.tscn")
            .Select(file => $"res://{Folder}/{System.IO.Path.GetFileName(file)}").Order(StringComparer.Ordinal)];
    }

    /// <summary>Every screen in the list, by name.</summary>
    /// <exception cref="InvalidOperationException">The list is there and is not one this Forge can read.</exception>
    public static List<OwnScreen> Read(string projectDir) => ReadKept(projectDir).Screens;

    /// <summary>The names of the screens a rule can show, or of those of some kinds: what a list to choose from shows. None when the list cannot be read.</summary>
    public static List<string> Names(string projectDir, Func<OwnScreen, bool>? which = null)
    {
        try { return [.. Read(projectDir).Where(which ?? CanShow).Select(screen => screen.Name).Order(StringComparer.OrdinalIgnoreCase)]; }
        catch (InvalidOperationException) { return []; }
    }

    /// <summary>A rule can show it: not a page, which is in its menu.</summary>
    public static bool CanShow(OwnScreen screen) => screen.Kind != Page;

    /// <summary>The player can get to its buttons.</summary>
    public static bool CanPress(OwnScreen screen) => screen.Kind is Window or Page;

    /// <summary>The screens by their names, or null when the list cannot be read.</summary>
    public static IReadOnlyDictionary<string, OwnScreen>? ByName(string projectDir)
    {
        try { return Read(projectDir).GroupBy(screen => screen.Name, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal); }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>A screen's buttons, by their nodes' names.</summary>
    public static IEnumerable<string> ButtonsOf(OwnScreen screen) => All(screen.Root).Where(node => node.Class == "Button").Select(node => node.Name).Distinct(StringComparer.Ordinal);

    public static IEnumerable<ScreenNode> All(ScreenNode node) => node.Under.SelectMany(All).Prepend(node);

    static Kept ReadKept(string projectDir)
    {
        string file = Path(projectDir);
        if (!File.Exists(file)) return new Kept(Format, []);
        Kept? kept;
        try { kept = JsonSerializer.Deserialize<Kept>(File.ReadAllText(file), Json); }
        catch (JsonException ex) { throw new InvalidOperationException($"mod/{ListFolder}/{FileName} could not be read: {ex.Message}"); }
        if (kept?.Screens is null || kept.Screens.Any(screen => screen?.Scene is null || screen.Kind is null || screen.Root is null))
            throw new InvalidOperationException($"mod/{ListFolder}/{FileName} is not a list of screens.");
        if (kept.Format > Format) throw new InvalidOperationException($"mod/{ListFolder}/{FileName} was written by a newer Forge (format {kept.Format}).");
        return kept;
    }

    /// <summary>Keeps one screen in place of what the list had of its scene, and writes the script. Null for a scene that is gone, or is no screen.</summary>
    /// <returns>What the author is told: what cannot work, and that a script changed by hand is as it was.</returns>
    public static List<string> Put(string projectDir, string scene, OwnScreen? screen)
    {
        var kept = ReadKept(projectDir);
        var said = new List<string>();
        if (screen is not null && NameOf(scene) is null)
        {
            said.Add($"{scene} is left out: its file's name is the screen's, and {NameRule}.");
            screen = null;
        }
        var screens = kept.Screens.Where(item => item.Scene != scene).ToList();
        if (screen is not null) screens.Add(screen);
        screens.Sort((one, other) => string.CompareOrdinal(one.Scene, other.Scene));
        if (screens.Count == 0 && kept.Screens.Count == 0) return said;
        if (!Write(projectDir, kept with { Screens = screens })) said.Add(ByHand);
        return said;
    }

    const string ByHand = $"{ModScripts.Folder}/{Generated} was changed by hand, so it was not overwritten and the game has your screens as they were. Delete it to have Forge write it again.";

    /// <summary>
    /// Writes the script when something imports it and it is not there, since a script that is not there stops the whole mod,
    /// or when what it is made from has changed: a flag that is kept in the save now, or another version of Forge. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir, bool needed = false)
    {
        string script = ScriptPath(projectDir);
        if (!File.Exists(script) && !needed) return false;
        var kept = ReadKept(projectDir);
        return (!File.Exists(script) || File.ReadAllText(script) != Code(projectDir, kept)) && Write(projectDir, kept);
    }

    static string Code(string projectDir, Kept kept) => ScreenScript.Compile(kept.Screens, BlockProject.Of(projectDir));

    static bool Write(string projectDir, Kept kept)
    {
        string script = ScriptPath(projectDir), code = Code(projectDir, kept);
        bool there = File.Exists(script), mine = Blocks.ChangedByHand(script, Marker, kept.Written);
        if (!mine) Put(script, code);
        // (a script it imports that is not there would stop the whole mod)
        if (!mine && code.Contains($"\"./{Cutscenes.Generated}\"", StringComparison.Ordinal)) Cutscenes.Refresh(projectDir, needed: true);
        if (!mine && code.Contains($"\"./{OwnTalks.Generated}\"", StringComparison.Ordinal)) OwnTalkScript.Refresh(projectDir, needed: true);
        Put(Path(projectDir), JsonSerializer.Serialize(kept with { Format = Format, Written = mine ? kept.Written : Blocks.Hash(code) }, Json) + "\n");
        // (who takes the import out of the entry module has done so on purpose, so it is only put there with a new script)
        if (!mine && !there && kept.Screens.Count > 0) ModScripts.AddImported(projectDir, Generated);
        else if (!mine && ModScripts.HasEntry(projectDir)) ModScripts.AddNeeded(projectDir);
        return !mine;
    }

    static void Put(string file, string text)
    {
        if (File.Exists(file) && File.ReadAllText(file) == text) return;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        File.WriteAllText(file, text);
    }

    // ---- names that change ----

    /// <summary>How the names of all the metadata of a screen's nodes begin, and the one that keeps who a label is over.</summary>
    public const string Metas = "_screen", OverMeta = Metas + "_over";

    static string Over(string id) => $"metadata/{OverMeta} = \":{id}\"";

    /// <summary>The scenes of the labels over one of the project's own actors, below its folder.</summary>
    public static List<string> LabelsOver(string projectDir, string id) =>
        [.. Scenes(projectDir).Select(scene => scene["res://".Length..]).Where(scene => File.ReadAllText(System.IO.Path.Combine(projectDir, scene)).Contains(Over(id), StringComparison.Ordinal))];

    /// <summary>Has the labels over an own actor say its new id. Returns the scenes that were changed.</summary>
    /// <param name="not">Scenes left alone (<c>res://</c>): those the editor has open and writes itself.</param>
    public static List<string> FollowActor(string projectDir, string from, string to, IReadOnlySet<string>? not = null)
    {
        var changed = LabelsOver(projectDir, from).Where(scene => not?.Contains("res://" + scene) != true).ToList();
        foreach (string scene in changed)
        {
            string file = System.IO.Path.Combine(projectDir, scene);
            Put(file, File.ReadAllText(file).Replace(Over(from), Over(to), StringComparison.Ordinal));
        }
        Follow(projectDir, kept => kept.Replace($"\"over\": \":{from}\"", $"\"over\": \":{to}\"", StringComparison.Ordinal));
        return changed;
    }

    /// <summary>Changes a name in the list, as its scenes have it now, and writes the script. A list that cannot be read is left alone: the export says so.</summary>
    internal static void Follow(string projectDir, Func<string, string> renamed)
    {
        string file = Path(projectDir);
        if (!File.Exists(file)) return;
        Put(file, renamed(File.ReadAllText(file)));
        try { Refresh(projectDir); }
        catch (InvalidOperationException) { }
    }

    /// <summary>
    /// Has the list and the blocks follow scenes that were renamed or moved: a screen has its name from its file. Returns what to say.
    /// </summary>
    /// <param name="files">Where each was and is, <c>res://</c>.</param>
    /// <param name="wrong">Whether it says what is left for the author to do.</param>
    public static List<string> Moved(string projectDir, IReadOnlyCollection<(string From, string To)> files, out bool wrong)
    {
        var said = new List<string>();
        wrong = false;
        var kept = ReadKept(projectDir);
        var moved = kept.Screens.Select(screen => (Screen: screen, To: files.LastOrDefault(file => file.From == screen.Scene).To)).Where(item => item.To is not null).ToList();
        if (moved.Count == 0) return said;
        foreach (var (screen, to) in moved.Where(item => NameOf(item.To) is null))
        {
            said.Add($"{screen.Name} is no screen of your mod as {to}: its file is in res://{Folder}, and {NameRule}.");
            wrong = true;
        }
        var names = moved.Where(item => NameOf(item.To) is { } name && name != item.Screen.Name).ToDictionary(item => item.Screen.Name, item => NameOf(item.To)!, StringComparer.Ordinal);
        var there = moved.Where(item => NameOf(item.To) is not null).Select(item => item.Screen with { Scene = item.To }).ToList();
        var screens = kept.Screens.Except(moved.Select(item => item.Screen)).Where(screen => there.All(one => one.Scene != screen.Scene)).Concat(there)
            .OrderBy(screen => screen.Scene, StringComparer.Ordinal).ToList();
        if (!Write(projectDir, kept with { Screens = screens })) { said.Add(ByHand); wrong = true; }
        try
        {
            if (names.Count > 0 && Blocks.RenameScreens(projectDir, names) is { } sync)
            {
                said.Add("Your blocks say the screen's new name." + (sync.Written ? "" : " " + sync.Message));
                wrong |= !sync.Written;
            }
        }
        catch (InvalidOperationException ex) { said.Add($"Your blocks may still have the screen's old name: {ex.Message}"); wrong = true; }
        return said;
    }

    /// <summary>Takes screens whose scenes were deleted out of the list. Returns what to say: that a rule still names one.</summary>
    /// <param name="files">The scenes, or folders with a <c>/</c> at their end, <c>res://</c>.</param>
    public static List<string> Deleted(string projectDir, IReadOnlyCollection<string> files)
    {
        var said = new List<string>();
        foreach (var screen in Read(projectDir).Where(screen => files.Any(file => file == screen.Scene || file.EndsWith('/') && screen.Scene.StartsWith(file, StringComparison.Ordinal))))
        {
            if (File.Exists(System.IO.Path.Combine(projectDir, screen.Scene["res://".Length..]))) continue;
            said.AddRange(Put(projectDir, screen.Scene, null));
            if (Blocks.NamesScreen(projectDir, screen.Name)) said.Add($"A rule in Blocks still names the screen {screen.Name}, which is gone.");
        }
        return said;
    }

    // ---- pictures ----

    /// <summary>A picture that Forge made from the player's own game, which no mod may carry.</summary>
    public static bool IsGames(string picture) => new[] { "textures", "models", "materials", "maps", ".ocarina", ".godot" }
        .Any(folder => picture.StartsWith($"res://{folder}/", StringComparison.Ordinal));

    /// <summary>The pictures the screens show, each once.</summary>
    public static List<string> PicturesOf(IEnumerable<OwnScreen> screens) =>
        [.. Shown(screens).Where(shown => shown.Picture.Own).Select(shown => shown.Picture.Path).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>Every place a picture is shown at: how large it is there, and the px a dot of it takes when its corners keep their size.</summary>
    static IEnumerable<(ScreenPicture Picture, float[] Size, float Scale)> Shown(IEnumerable<OwnScreen> screens)
    {
        return screens.SelectMany(screen => All(screen.Root)).SelectMany(node =>
            (node.Picture is { } picture && TurnedPicture.Of(node) is null ? [(picture, node.Size, picture.Mode is 2 or 3 ? 1f : 0)] : Array.Empty<(ScreenPicture, float[], float)>())
            .Concat(LooksOf(node).SelectMany(look => In(look, node.Size))));

        static IEnumerable<(ScreenPicture, float[], float)> In(ScreenLook look, float[] size)
        {
            if (look.Frame is { } frame) yield return (frame.Picture, size, frame.Margins.Any(side => side > 0) || frame.Cut is not null || frame.Tiles?.Any(tiled => tiled) == true ? frame.Scale : 0);
            foreach (var layer in look.Layers ?? [])
                foreach (var one in In(layer.Look, SizeOf(layer, size))) yield return one;
        }
    }

    /// <summary>The pictures that are turned, each with the node it is on and as it is drawn, once for each file in the mod.</summary>
    public static List<(string File, ScreenNode Node, TurnedPicture Drawn)> Turned(IReadOnlyCollection<OwnScreen> screens) => Turned(screens, RoomToTurn(screens));

    static List<(string File, ScreenNode Node, TurnedPicture Drawn)> Turned(IEnumerable<OwnScreen> screens, int room) =>
        [.. screens.SelectMany(screen => All(screen.Root)).Select(node => (Node: node, Drawn: TurnedPicture.Of(node, room))).Where(item => item.Drawn is not null)
            .Select(item => (File: item.Drawn!.File(item.Node), item.Node, item.Drawn)).DistinctBy(item => item.File).OrderBy(item => item.File, StringComparer.Ordinal)];

    /// <summary>
    /// The bytes each picture that is turned may take in the game. As many as Longshot takes for one, but less when it would have no
    /// room for all of the mod's together: it leaves out whichever comes last, and its test game has a black box there.
    /// </summary>
    public static int RoomToTurn(IReadOnlyCollection<OwnScreen> screens)
    {
        // (some are only known in the game, such as the icon of what was taken)
        const int others = 1 << 20, least = PictureBytes / 8;
        int room = PictureBytes;
        if (Turned(screens, room).Count == 0) return room;
        long left = AllPictureBytes - others - PlainRoom(screens).Bytes;
        while (room > least && Turned(screens, room).Sum(item => Bytes(item.Drawn.Size)) > left) room = Math.Max(least, room / 8 * 7);
        return room;
    }

    static long Bytes((int Width, int Height) size) => size.Width * size.Height * 4L;

    /// <summary>How large a layer is on something of a size.</summary>
    internal static float[] SizeOf(ScreenLayer layer, float[] of) =>
        [.. new[] { 0, 1 }.Select(axis => Math.Max(0, (layer.Anchors[axis + 2] - layer.Anchors[axis]) * of[axis] + layer.Offsets[axis + 2] - layer.Offsets[axis]))];

    /// <summary>All the looks a node has at one time or another.</summary>
    static IEnumerable<ScreenLook> LooksOf(ScreenNode node) => new[] { node.Look, node.Bar?.Fill, node.Bar?.Over }.OfType<ScreenLook>().Concat(node.Looks?.Values ?? Enumerable.Empty<ScreenLook>());

    /// <summary>What Longshot has room for: a picture's longest side, its bytes as it is shown (four a dot), and those of all of a mod's at once, and how many.</summary>
    public const int LongestPicture = 2048, PictureBytes = 4 << 20, AllPictureBytes = 16 << 20, MostPictures = 64;

    /// <summary>The dots a picture has for one px of the project's: Longshot's px, twice, for a screen of 4K.</summary>
    const double Sharp = ScreenScript.Scale * 2;

    /// <summary>
    /// How large a picture is in the mod: no larger than the screens show it, since a few that are would take all the room Longshot
    /// has for a mod's, and never larger than Longshot takes one.
    /// </summary>
    public static (int Width, int Height) PictureSize(IEnumerable<OwnScreen> screens, string path, int width, int height)
    {
        double part = 0;
        foreach (var (picture, size, scale) in Shown(screens).Where(shown => shown.Picture.Own && shown.Picture.Path == path))
        {
            double across = size[0] * Sharp / width, down = size[1] * Sharp / height;
            // (2 and 3 show it as large as it is; 4 and 5 all of it, and the others fill what they are on)
            part = Math.Max(part, scale > 0 ? scale * Sharp : across <= 0 || down <= 0 ? 1 : picture.Mode is 4 or 5 ? Math.Min(across, down) : Math.Max(across, down));
        }
        if (part == 0) part = 1;
        part = new[] { part, 1, (double)LongestPicture / Math.Max(width, height), Math.Sqrt(PictureBytes / 4.0 / ((double)width * height)) }.Min();
        return part == 1 ? (width, height) : (Math.Max(1, (int)(width * part)), Math.Max(1, (int)(height * part)));
    }

    /// <summary>How many pictures and icons the screens show, and the bytes they take of what Longshot has for a mod's when all are there at once.</summary>
    public static (int Count, long Bytes) PictureRoom(IReadOnlyCollection<OwnScreen> screens)
    {
        var (count, bytes) = PlainRoom(screens);
        var turned = Turned(screens);
        return (count + turned.Count, bytes + turned.Sum(item => Bytes(item.Drawn.Size)));
    }

    /// <summary>The same of all that is not turned.</summary>
    static (int Count, long Bytes) PlainRoom(IReadOnlyCollection<OwnScreen> screens)
    {
        var pictures = Shown(screens).Select(shown => shown.Picture).ToList();
        // (an icon is shown as the game has it, however large; the size of one that an older Forge kept is not known, and most are 341 a side)
        var icons = pictures.Where(picture => picture.OfGame).GroupBy(picture => picture.Source).Select(group => group.Max(icon => icon.Width > 0 ? (long)icon.Width * (long)icon.Height * 4 : 341 * 341 * 4)).ToList();
        var own = pictures.Where(picture => picture is { Own: true, Width: > 0, Height: > 0 }).DistinctBy(picture => picture.Path)
            .Select(picture => PictureSize(screens, picture.Path, (int)picture.Width, (int)picture.Height)).Select(Bytes).ToList();
        return (icons.Count + own.Count, icons.Sum() + own.Sum());
    }

    /// <summary>Where a picture is in the mod: a PNG with the name of the author's, and what tells two of one name apart.</summary>
    /// <param name="drawn">How it is drawn, for one that is not there as the author made it.</param>
    public static string PictureFile(string picture, string drawn = "")
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(picture[(picture.LastIndexOfAny(['/', ':']) + 1)..]);
        string safe = Regex.Replace(name, "[^A-Za-z0-9_-]+", "-").Trim('-');
        return $"{Pictures}/{(safe.Length == 0 ? "picture" : safe.Length > 40 ? safe[..40] : safe)}-{Blocks.Hash(drawn.Length == 0 ? picture : $"{picture} {drawn}")[..8].ToLowerInvariant()}.png";
    }

    // ---- what a rule takes from Link, and gives to him ----

    /// <summary>Whether a script of the project's other than the screens' own calls <c>screens.gave</c>. One that is not there would stop it.</summary>
    public static bool AsksGave(string projectDir)
    {
        string folder = ModScripts.Path(projectDir);
        return Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.ts*", SearchOption.AllDirectories)
            .Any(file => System.IO.Path.GetFileName(file) != Generated && File.ReadAllText(file).Contains("screens.gave(", StringComparison.Ordinal));
    }

    /// <summary>Whether a screen has the picture of what was taken or given.</summary>
    public static bool PicturesTaken(OwnScreen screen) => screen.ForAThing && All(screen.Root).Any(node => node.Picture is { Taken: true });

    /// <summary>What shows each of the project's own items: the game's item it is made from, and whether it has an icon of its own.</summary>
    public static Dictionary<string, (string From, bool Icon)> ItemFaces(string projectDir) =>
        OwnItems.All(projectDir).ToDictionary(item => item.Id, item => (item.From, IconOf(projectDir, item.Id) is not null), StringComparer.Ordinal);

    /// <summary>An own item's icon in the mod, as a screen shows it.</summary>
    public static string ItemPicture(string id) => $"{Pictures}/item-{id}.png";

    /// <summary>The icons of the project's own items for the screens that show what was taken or given: no larger than one needs them.</summary>
    public static List<(string Path, byte[] Data)> ItemPictures(string projectDir, IEnumerable<OwnScreen> screens)
    {
        const int side = 256;
        return !screens.Any(PicturesTaken) ? [] : [.. OwnItems.Ids(projectDir).Select(id => (Id: id, File: IconOf(projectDir, id))).Where(item => item.File is not null).Select(item => (ItemPicture(item.Id), Small(File.ReadAllBytes(item.File!))))];

        static byte[] Small(byte[] png)
        {
            try
            {
                var (rgba, width, height) = PngImage.Decode(png);
                return width <= side && height <= side ? png : PngImage.Encode(PngImage.Shrunk(rgba, width, height, side, side), side, side);
            }
            // (one Forge does not read may be one Longshot does)
            catch (ImportException) { return png; }
        }
    }

    static string? IconOf(string projectDir, string id)
    {
        string icon = OwnItemEdits.Read(projectDir, id).Icon;
        return icon.Length > 0 && OwnItems.Disk(projectDir, id, icon) is var png && OwnItemEdits.IconProblem(png) is null ? png : null;
    }

    // ---- before an export ----

    /// <summary>What of the screens the game will not have, or not as the author sees it in Godot.</summary>
    public static void ExportWarnings(string projectDir, List<string> warnings)
    {
        List<OwnScreen> screens;
        try { screens = Read(projectDir); }
        catch (InvalidOperationException) { return; } // (the refresh of their script says it)
        foreach (var screen in screens) warnings.AddRange(Problems(screen).Concat(Missing(projectDir, screen)).Select(problem => $"{screen.Scene}: {problem}"));
        int always = screens.Count(screen => screen is { Kind: Hud, ByRule: false });
        if (screens.SelectMany(Unseen).Distinct().ToList() is { Count: > 0 } unseen)
            warnings.Add($"{Preview(unseen)} (yours: {string.Join(", ", screens.Where(screen => Unseen(screen).Count > 0).Select(screen => screen.Name))})");
        var (count, bytes) = PictureRoom(screens);
        if (bytes > AllPictureBytes || count > MostPictures)
            warnings.Add(string.Create(CultureInfo.InvariantCulture, $"The {count} pictures and icons of the screens take {bytes / 1048576.0:0.#} MB when all are shown at once, and Longshot has room for {AllPictureBytes >> 20} MB and {MostPictures} of a mod: some may be missing in the game."));
        if (always > MostHud) warnings.Add($"Longshot shows at most {MostHud} HUD pieces of a mod at once, and {always} of res://{Folder} are always there. Join some in one scene.");
    }

    /// <summary>What a screen has that was not seen in the game yet, in words. (All four kinds, their values, a picture, an item's icon, how one comes, a box made of pictures, one of what was taken, the game's numbers, a node that is moved, a picture that turns as it comes, one of the game's menus and a label by one of its ends were: the owner's runs of 2026-12-29 and 2026-12-30.)</summary>
    public static List<string> Unseen(OwnScreen screen)
    {
        var nodes = All(screen.Root).ToList();
        var pictures = Shown([screen]).Select(shown => shown.Picture).ToList();
        return
        [
            .. new[]
            {
                (screen.InPlaceOf.Count > 0, "hiding the game's HUD"), (screen.Root.Exit is not null, "how a screen goes"), (nodes.Any(node => node.Bar?.Room is not null), "a bar made of pictures"),
                (pictures.Any(picture => picture.Piece is not null), "the pieces of the game's frames"),
                (nodes.Any(node => node.Text?.Weight > 0), "the game's letters"),
                (nodes.Any(node => node.Zoom is not null), "a node with a scale"), (nodes.Any(node => node.Turn is { Duration: 0 }), "a picture that is turned and stays so"), (nodes.Any(node => node.Most is not null), "a maximum size"), (nodes.Any(node => node.Prompt is not null), "the player's own buttons"),
            }.Where(item => item.Item1).Select(item => item.Item2),
        ];
    }

    /// <summary>What is said of that.</summary>
    public static string Preview(IReadOnlyCollection<string> unseen) => $"Preview: not seen in the game yet, only in Longshot's test game: {string.Join(", ", unseen)}.";

    /// <summary>The same of one screen, in sentences.</summary>
    public static List<string> Problems(OwnScreen screen)
    {
        var said = new List<string>();
        if (screen is { Kind: Label, Over.Length: 0 }) said.Add("it is over no one yet. Choose an actor for it on the topmost node.");
        if (screen is { Waits: true, ThereWhile.Count: 0 }) said.Add("it is never there. Choose when on the topmost node, under \"There while\".");
        if (screen.Waits && GameHud.NeverHides(screen.InPlaceOf, screen.ThereWhile) is { } never) said.Add(never);
        var buttons = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in All(screen.Root))
        {
            if (!ScreenScript.Known.Contains(node.Class))
            {
                said.Add($"\"{node.Name}\" is not in the game, with all that is in it: Forge carries no {node.Class} over.");
                continue;
            }
            if (node.LeftOut is { Count: > 0 } left) said.Add($"\"{node.Name}\" is in the game without {string.Join("; ", left)}.");
            if (node.Text is { } text && ScreenValues.UnknownIn(text.Text, screen.Has) is { Count: > 0 } unknown)
                said.Add($"\"{node.Name}\" shows {string.Join(", ", unknown.Select(name => $"{{{name}}}"))} as it is written: that is no value {(screen.Kind == Label ? "a label" : "this screen")} can show.");
            foreach (var (value, waits) in new[] { (node.While?.Trim(), true), (node.Unless?.Trim(), true), (node.Bar?.Shows, false) })
                if (value is { Length: > 0 } && !(waits ? ScreenValues.Waits(value, screen.Has) : ScreenValues.Counts(value, screen.Has)))
                    said.Add($"\"{node.Name}\" follows {value}, which is {(ScreenValues.Find(ScreenValues.Test(value).Name, screen.Has) is null ? "no value" : "no number")} {(screen.Kind == Label ? "a label" : "this screen")} knows.{(waits && ScreenValues.Test(value).Name is var word && !word.Contains(':') ? $" A flag is written {GameValues.FlagStart}{word}." : "")}");
            if (node.Class != "Button") continue;
            if (!CanPress(screen)) said.Add($"\"{node.Name}\" is a button, and the player cannot get to one {(screen.Kind == Hud ? "on the HUD" : "in a label")}. Use a window.");
            else if (!buttons.Add(node.Name)) said.Add($"two buttons are called \"{node.Name}\", so a rule cannot tell them apart. Give each its own name.");
        }
        return said;
    }

    /// <summary>What of the project a screen names that is not there, in sentences.</summary>
    public static List<string> Missing(string projectDir, OwnScreen screen)
    {
        var said = new List<string>();
        if (screen.Kind == Label && Blocks.IsOwn(screen.Over, out string who) && Blocks.OwnNames(projectDir).All(own => own.Id != who))
            said.Add($"it is over {who}, and your mod has no actor of its own with that name.");
        var values = All(screen.Root).SelectMany(node => new[] { node.While, node.Unless, node.Bar?.Shows }.OfType<string>().Select(name => ScreenValues.Test(name).Name)
                .Concat(node.Text is { } text ? ScreenValues.Pieces(text.Text, screen.Has).Where(piece => piece.Value is not null).Select(piece => piece.Text) : []))
            .ToHashSet(StringComparer.Ordinal);
        var items = values.Select(GameValues.ItemOf).OfType<(string Item, string What)>().Select(of => of.Item).Distinct(StringComparer.Ordinal).ToList();
        var own = items.Count > 0 ? OwnItems.All(projectDir).ToDictionary(item => item.Id, item => item.From, StringComparer.Ordinal) : [];
        if (items.Count > 0)
            said.AddRange(items.Where(item => OwnItems.IsOwnId(item) && !own.ContainsKey(item) && !OwnItems.Ids(projectDir).Contains(item)).Select(item => $"it names the item {item}, and your mod has none of its own with that name."));
        said.AddRange(items.Where(item => values.Contains(GameValues.Total(item)) && !CarryLimits.Has(own.GetValueOrDefault(item, item)) && !(own.ContainsKey(item) && OwnItemUse.HasNumber(projectDir, item)) && (!OwnIds.Valid(item) || own.ContainsKey(item)))
            .Select(item => $"it shows how many {item} Link can carry, and nothing limits that: it is always 0."));
        return said;
    }

    // ---- words ----

    /// <summary>What a page's tab says.</summary>
    public static string TabOf(OwnScreen screen)
    {
        string tab = string.Concat((screen.Tab.Trim().Length > 0 ? screen.Tab : screen.Name).ReplaceLineEndings(" ").Select(c => char.IsControl(c) ? ' ' : c)).Trim();
        var shown = new StringBuilder();
        int bytes = 0;
        foreach (var rune in tab.EnumerateRunes())
        {
            if ((bytes += rune.Utf8SequenceLength) > LongestTab) break;
            shown.Append(rune.ToString());
        }
        return shown.ToString().Trim();
    }

    internal static string Number(double value, int places = 2) =>
        Math.Round(value, places).ToString("0." + new string('#', places), CultureInfo.InvariantCulture) is "-0" ? "0"
            : Math.Round(value, places).ToString("0." + new string('#', places), CultureInfo.InvariantCulture);
}
