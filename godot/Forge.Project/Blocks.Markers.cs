namespace OcarinaForge.Project;

public sealed partial record BlockProject
{
    /// <summary>The project's trigger areas, for the markers put at one. Null when the project is not known.</summary>
    public Lazy<List<TriggerArea>>? Areas { get; init; }

    internal static List<TriggerArea> AreasOf(string projectDir)
    {
        try { return TriggerAreas.Read(projectDir); }
        catch (InvalidOperationException) { return []; }
    }
}

/// <summary>The markers rules put on the game's map: what is wrong with one, its words, and its code.</summary>
public static partial class Blocks
{
    static bool Puts(BlockAction action) => action.Kind == MapMarkers.Kind && action.Op != "remove";

    /// <summary>Whether a marker is put at an actor, which <see cref="BlockAction.Text"/> then has the file of.</summary>
    public static bool MarksActor(BlockAction action) => Puts(action) && action.Which is "event" or "dealer" or "nearest";

    static IEnumerable<string> MarkerProblems(BlockAction action, string trigger)
    {
        string name = action.Name.Trim(), text = action.Text.Trim();
        if (name.Length == 0) yield return "give the marker a name, such as Camp: another rule moves it or takes it away by it.";
        else if (!MapMarkers.IsName(name)) yield return $"a marker's name starts with a letter, and has letters, digits, spaces and _ only (at most {MapMarkers.LongestName}).";
        if (action.Op == "remove") yield break;
        if (action.Op.Length > 0) yield return "choose to put the marker or to take it away.";
        if ((action.Caption ?? "").Trim().Length > MapMarkers.LongestCaption) yield return $"the words under a marker are at most {MapMarkers.LongestCaption} letters.";
        if (MapMarkers.IconProblem((action.Icon ?? "").Trim()) is { } picture) yield return picture;
        switch (action.Which)
        {
            case "point":
                var at = action.At ?? new BlockPlace("point");
                if (!MapName.IsMatch(at.Map.Trim())) yield return "pick the point: select a node in a map's Actors scene, then Use the selected.";
                else if (!ValidNumber(at.X, out _) || !ValidNumber(at.Y, out _) || !ValidNumber(at.Z, out _)) yield return "the point is not three numbers.";
                break;
            case "area":
                if (!TriggerAreas.IsName(text)) yield return "name the trigger area the marker is put at: pick one from the list, or make one in a map's Actors scene.";
                break;
            case "link": break;
            case { } which when MapMarkers.PlacesFor(trigger).Contains(which):
                if (text.Length > 0 && !ActorName.IsMatch(text)) yield return "an actor's file has letters, digits and _ only.";
                else if (text.Length == 0 && which == "nearest") yield return "name the actor the marker is put at, such as Enemy_Octorok: pick one from the list.";
                break;
            case { } which when MapMarkers.Places.FirstOrDefault(place => place.Id == which).Words is { } words:
                yield return $"\"{words}\" comes with another trigger: choose where the marker is put.";
                break;
            default:
                yield return "choose where the marker is put.";
                break;
        }
    }

    static string? Caption(BlockAction action) => Puts(action) && (action.Caption ?? "").Trim() is { Length: > 0 } words ? words : null;

    static string MarkerPhrase(BlockAction action)
    {
        string name = action.Name.Trim();
        if (action.Op == "remove") return $"take the marker {name} off the map";
        string where = action.Which switch
        {
            "point" => PlaceWords((action.At ?? new BlockPlace()) with { Kind = (action.At?.Label.Trim() ?? "").Length > 0 ? "placement" : "point", Facing = "none" }),
            "area" => $"at the area {Shown(action.Text)}",
            "link" => "where Link is",
            _ => "at " + SourceName(action),
        };
        return $"put the marker {name} on the map {where}" + (Caption(action) is { } words ? $" with \"{words}\"" : "");
    }

    static string MarkerCode(BlockAction action)
    {
        string name = Quote(action.Name.Trim());
        if (action.Op == "remove") return $"unmark({name});";
        string icon = (action.Icon ?? "").Trim() is { Length: > 0 } chosen ? chosen : MapMarkers.UsualIcon;
        string picture = MapMarkers.OwnPicture(icon) ? $"{{ file: {Quote(MapMarkers.InMod(icon))} }}" : $"{{ game: {Quote(icon)} }}";
        var at = action.At ?? new BlockPlace();
        string places = action.Which switch
        {
            "point" => $"() => [{{ map: {Quote(at.Map.Trim())}, pos: {{ x: {Number(at.X)}, y: {Number(at.Y)}, z: {Number(at.Z)} }} }}]",
            "area" => $"() => areaSpots({NameCode(action.Text)})",
            "link" => "() => spotOf(player.state()?.position)",
            _ => $"() => spotOf(({TargetCode(action with { Name = action.Text })})()[0]?.position)",
        };
        return $"mark({name}, {picture}, {places}{(Caption(action) is { } words ? ", " + Quote(words) : "")});";
    }

    static List<string> MarkerHelper(IReadOnlyList<BlockRow> done, BlockProject project, List<string> warnings)
    {
        var put = done.SelectMany(row => row.Then).Where(Puts).ToList();
        bool words = put.Any(action => Caption(action) is not null);
        var help = new List<string>
        {
            "// The markers of this mod on the map and the minimap, each by its name: a rule that puts one that is there moves it.",
            "// The game keeps them until the title screen; they are not in the save.",
            "type MapSpot = { map: string | null; pos: { x: number; y: number; z: number } };",
            "type Picture = { game: string } | { file: string };",
            "const markers: Record<string, Record<string, { dispose(): void }>> = {};",
        };
        if (put.Any(action => action.Which == "area"))
        {
            var areas = project.Areas?.Value ?? [];
            foreach (string name in put.Where(action => action.Which == "area").Select(action => action.Text.Trim()).Distinct().Where(name => InputOf(name) is null && !areas.Any(area => area.Name == name)))
                warnings.Add($"No map has a trigger area called {name}: the marker there is not put.");
            // (the middle of the first box in each map: a child's and an adult's version of a map have one each)
            help.Add("const areaPlaces: Record<string, MapSpot[]> = {");
            help.AddRange(areas.GroupBy(area => area.Name, StringComparer.Ordinal).Select(group => $"  {Quote(group.Key)}: ["
                + string.Join(", ", group.DistinctBy(area => area.Map).Select(area => $"{{ map: {Quote(area.Map)}, pos: {{ x: {Metres(area.X)}, y: {Metres(area.Y)}, z: {Metres(area.Z)} }} }}")) + "],"));
            help.AddRange(["};", "function areaSpots(name: string): MapSpot[] {", "  return areaPlaces[name] ?? [];", "}"]);
        }
        if (put.Any(action => action.Which == "link" || MarksActor(action)))
            help.AddRange(
            [
                "function spotOf(pos: { x: number; y: number; z: number } | null | undefined): MapSpot[] {",
                "  return pos ? [{ map: state().map, pos }] : [];",
                "}",
            ]);
        if (words)
            help.AddRange(
            [
                "// The words under a marker, on the map of the pause menu: the map itself has pictures only. (the minimap is too small for them)",
                "const captions: Record<string, string> = {};",
                "let captionsRoot: ReturnType<typeof mount> | null = null;",
                "function showCaptions() {",
                "  const under = Object.keys(markers).filter((name) => captions[name]).flatMap((name) => Object.keys(markers[name]).map((id) =>",
                "    jsx(MapAnchor, { marker: { layer: \"rules\", id }, offset: [0, 34], children: jsx(Box, { style: { background: \"#000000b0\", padding: 4, borderRadius: 6 },",
                "      children: jsx(Text, { style: { font: \"game\", fontSize: 18, color: \"#ffffff\" }, children: captions[name] }) }) }, id)));",
                "  if (under.length === 0) { captionsRoot?.unmount(); captionsRoot = null; return; }",
                "  const all = jsx(Box, { children: under });",
                "  if (captionsRoot) captionsRoot.update(all); else captionsRoot = mount(all, { surface: \"map\", map: \"pause\" });",
                "}",
            ]);
        if (put.Count > 0)
            help.AddRange(
            [
                $"function mark(name: string, icon: Picture, find: () => MapSpot[]{(words ? ", caption = \"\"" : "")}) {{",
                "  inPlay(() => {",
                "    const spots = find();",
                "    if (spots.length === 0) { log.info(`The marker ${name} was not put: its place is not here.`); return; }",
                .. (words ? new[] { "    captions[name] = caption;" } : []),
                "    putMarker(name, icon, spots);",
                "    // (the game's file of a map is read as it is first asked for, a frame or so later: only then is the floor known)",
                "    const put = markers[name];",
                "    after(0.5, () => { if (put && markers[name] === put) putMarker(name, icon, spots); });",
                "  });",
                "}",
                "function putMarker(name: string, icon: Picture, spots: MapSpot[]) {",
                "  try {",
                "    const before = markers[name] ?? {}, now: typeof before = {};",
                "    for (const { map, pos } of spots) {",
                "      const on = map === null ? pageAt(pos) : pageAt(pos, { map });",
                "      if (!on) continue;",
                "      const id = `${name}/${on.page}`;",
                "      if (now[id]) continue;",
                "      now[id] = mapLayer(\"rules\").add({ id, at: { page: on.page, pos }, icon, ...(on.floor === null ? {} : { floor: on.floor }) });",
                "    }",
                "    if (Object.keys(now).length === 0) { log.warn(`The marker ${name} was not put: the game has no map of its place.`); return; }",
                "    for (const id of Object.keys(before)) if (!now[id]) before[id].dispose();",
                "    markers[name] = now;",
                .. (words ? new[] { "    showCaptions();" } : []),
                "  } catch (err) {",
                "    log.warn(`Cannot put the marker ${name}: ${err}`);",
                "  }",
                "}",
            ]);
        help.AddRange(
        [
            "function takeMarker(name: string) {",
            "  const there = markers[name];",
            "  delete markers[name];",
            "  for (const one of Object.values(there ?? {})) {",
            "    try { one.dispose(); } catch (err) { log.warn(`Cannot take the marker ${name} away: ${err}`); }",
            "  }",
            .. (words ? new[] { "  if (there) showCaptions();" } : []),
            "}",
        ]);
        if (done.SelectMany(row => row.Then).Any(action => action is { Kind: MapMarkers.Kind, Op: "remove" }))
            help.AddRange(["function unmark(name: string) {", "  inPlay(() => takeMarker(name));", "}"]);
        help.AddRange(
        [
            "update.on(() => {",
            "  if (state().mode === \"title\") for (const name of Object.keys(markers)) takeMarker(name);",
            "});",
            "",
        ]);
        return help;

        static string Metres(double value) => Number(Math.Round(value, 3).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
    }

    // ---- the pictures ----

    /// <summary>The pictures of the project (<c>res://</c>) that rules put on the map, which the export has to put in the mod. None when the rules cannot be read.</summary>
    public static List<string> MarkerPictures(string projectDir)
    {
        if (!File.Exists(Path(projectDir))) return [];
        try
        {
            var file = Read(projectDir);
            return [.. file.Rows.SelectMany(row => row.Then).Concat(file.AllRules.SelectMany(rule => rule.AllThen)).Where(Puts)
                .Select(action => (action.Icon ?? "").Trim()).Where(icon => MapMarkers.OwnPicture(icon) && MapMarkers.IconProblem(icon) is null).Distinct().Order(StringComparer.Ordinal)];
        }
        catch (InvalidOperationException) { return []; }
    }

    /// <summary>Has the rules' markers show the author's pictures by their new names.</summary>
    /// <param name="files">Where each file was and is now, below the project's folder.</param>
    internal static void PicturesMoved(string projectDir, IReadOnlyList<(string From, string To)> files, ModFileOutcome outcome)
    {
        var names = files.Where(file => file.To.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).ToDictionary(file => "res://" + file.From, file => "res://" + file.To, StringComparer.Ordinal);
        if (names.Count == 0 || !MarkerPictures(projectDir).Any(names.ContainsKey)) return;
        List<BlockAction> New(List<BlockAction> then) => [.. then.Select(action => action.Icon is { } icon && names.TryGetValue(icon.Trim(), out string? now) ? action with { Icon = now } : action)];
        var file = Read(projectDir);
        Save(projectDir, [.. file.Rows.Select(row => row with { Then = New(row.Then) })], [.. file.AllRules.Select(rule => rule.Then is null ? rule : rule with { Then = New(rule.Then) })], file.AllTunings);
        outcome.Done.Add("The markers of the rules in Blocks follow the new name of their picture.");
    }
}

/// <summary>The pictures of the project that rules put on the game's map.</summary>
sealed class MarkerPicturesPart : IModPart
{
    public ModTurn Turn => ModTurn.AfterTalk;
    public bool Any(string projectDir) => Blocks.MarkerPictures(projectDir).Count > 0;

    public void Add(ModBuild mod)
    {
        foreach (string picture in Blocks.MarkerPictures(mod.ProjectDir))
        {
            string file = ProjectPaths.Disk(mod.ProjectDir, picture);
            string? why = !File.Exists(file) ? "the project has no such file" : GameIcons.Is(file) ? GameIcons.NotYours + ". Pick it from the list by its name instead" : null;
            if (why is null) mod.Files.Add((MapMarkers.InMod(picture), File.ReadAllBytes(file)));
            else mod.Warnings.Add($"{picture}: not shown as a marker on the map: {why}.");
        }
    }
}
