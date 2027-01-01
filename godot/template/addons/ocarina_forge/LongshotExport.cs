using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Generated;

internal static partial class LongshotExport
{
    /// <summary>The hash chosen for an actor added from the asset library. It becomes the placement's hash.</summary>
    internal const string NewHashMeta = "ocarina_new_hash";

    /// <param name="Wrote">
    /// Whether there was anything to put in a mod. The counts do not tell: looks, clips and changes of the game's
    /// cutscenes are in none of them.
    /// </param>
    /// <param name="Files">What was done to the files of the mod's folder, or null for a package, which is always written whole.</param>
    internal sealed record Result(int Changes, int Banks, int TextLines, int Languages, int ModFiles,
        List<string> Warnings, string Output, bool Wrote, FileCount? Files);

    /// <summary>
    /// Exports into Longshot's mods folder <paramref name="output"/>, or into one package file when it ends in .lsmod.
    /// </summary>
    /// <param name="removeActors">Overrides the project's choice to take deleted actors out of the game.</param>
    /// <param name="moveCollision">Overrides the project's choice to move baked collision with its actors.</param>
    /// <param name="gameFiles">
    /// Overrides the project's choice to put changed copies of game files in the mod for what patches cannot say.
    /// </param>
    /// <param name="copyCollision">
    /// Overrides the project's choice to give copied and new actors collision baked into their map.
    /// </param>
    public static Result Export(string projectDir, string output, string id, bool? removeActors = null,
        bool? moveCollision = null, bool? gameFiles = null, bool? copyCollision = null)
    {
        var options = ExportOptions.Of(projectDir) with { Id = id };
        return Export(projectDir, output, options with
        {
            RemoveActors = removeActors ?? options.RemoveActors,
            MoveCollision = moveCollision ?? options.MoveCollision,
            GameFiles = gameFiles ?? options.GameFiles,
            CopyCollision = copyCollision ?? options.CopyCollision,
        });
    }

    /// <summary>Exports with these options, whatever the project's preset has.</summary>
    public static Result Export(string projectDir, string output, ExportOptions options)
    {
        string id = options.Id;
        if (!ValidId(id)) throw new InvalidOperationException("Use a Longshot mod ID such as local/my-map-mod.");
        var request = ManifestStore.LoadRequest(projectDir);
        options.Into(request);
        // What the Longshot that reads the mod can be told depends on its build. A package is for current ones.
        bool package = Path.GetExtension(output).Equals(".lsmod", StringComparison.OrdinalIgnoreCase);
        string format = package ? LongshotManifest.Toml : LongshotManifest.For(output);
        var manifest = ManifestStore.Load(projectDir);
        string[] maps = manifest?.Files.Where(pair => pair.Value.Kind == "map").Select(pair => pair.Key)
            .Order(StringComparer.Ordinal).ToArray() ?? [];
        if (request.ModelsOnly || maps.Length == 0)
            throw new InvalidOperationException("Generate a map before exporting a placement mod.");

        // The project's new maps are served under their own names, so their scenes export like any map's.
        var dump = NewMaps.Open(request);
        using var reads = dump.KeepReads();
        // A new map is copies of the game's files: only a mod folder for a current build that may hold them takes it.
        bool newMaps = request.RomFsFiles && !package && format == LongshotManifest.Toml;
        var edits = new Dictionary<string, List<PlacementEdit>>(StringComparer.Ordinal);
        var additions = new Dictionary<string, List<PlacementAddition>>(StringComparer.Ordinal);
        var warnings = new List<string>();
        var known = new List<Original>();
        var used = new HashSet<ulong>();
        var foreign = new List<ForeignCopy>();
        var prefabs = new PrefabNodes([], []);
        // A long rail is patches for a current build (LongRails), and a copy of its map's file for one before profiles.
        var changes = new MapEdits(dump, request.RemoveActors, request.RomFsFiles || format == LongshotManifest.Toml, id,
            new ProjectSchedules(dump, projectDir), warnings);
        using var parts = new PartCheck();
        // A build from before profiles is not known to make room for a file larger than the game's own.
        var collision = new Collision(dump, request.MoveCollision, request.CopyCollision,
            format == LongshotManifest.Toml, warnings);
        var starts = new StartTable();
        var exits = new NewExitNodes(dump, request, id, starts, warnings);
        var lights = new List<MapLightNodes>();
        // Before the mod's own files are read, as the scripts of the areas and the screens are of them.
        TriggerAreaMaps.Refresh(projectDir, warnings);
        ScreenReader.Refresh(projectDir, warnings);
        GearShapes.Refresh(projectDir, dump, warnings);
        MusicMaker.Prepare(dump, projectDir);
        PlacedSoundMaps.Refresh(projectDir, warnings);
        // Whether the mod can declare anything has to be known before the maps' own props are placed.
        var overlay = ModOverlay.Collect(dump, projectDir, format, id, request.RomFsFiles);
        string? noContent = format != LongshotManifest.Toml
            ? "the Longshot that reads this mods folder takes no content module" : ModOverlay.WhyNoAliases(overlay);
        var props = noContent is null ? OwnProps.Collect(projectDir, warnings) : ([], []);
        var ownActors = noContent is null ? OwnActorExport.Usable(dump, projectDir, warnings) : [];
        // The new placements that are own actors, which get their names in the game at the end (OwnActorExport.Rename).
        var ownPlaced = new Dictionary<ulong, OwnActor>();
        string named = overlay.Manifest.IdOr(id);
        var days = changes.Days = new DayMaps(dump, named, ownActors, warnings);
        var items = noContent is null ? OwnItemExport.Usable(dump, projectDir, warnings) : [];
        var ownItems = new OwnItemDrops(dump, projectDir, named, items, ownActors.Values);
        foreach (string path in maps)
        {
            // Read the just-saved shared and age-specific scenes even when the editor has older instances open.
            // Models stand in as empty nodes unless the map changes something inside one.
            using var packed = ModelStubLoader.Load(path);
            if (packed is null) throw new InvalidOperationException($"Could not load generated map {path}.");
            var map = packed.Instantiate<Node3D>();
            try
            {
                string banc = map.GetMeta("ocarina_banc", "").AsString();
                if (!IsBankPath(banc) || (path != MapPaths.ForBanc(banc).Scene && path != ProjectPaths.LegacyMapScene)
                    || !dump.Exists(banc))
                    // (a copy of a dungeon made before 2027-01-01 was kept in a folder where the game finds nothing: NewMapLayer.AreaFolders)
                    throw new InvalidOperationException(dump.NewMaps.FirstOrDefault(own => banc.StartsWith($"Banc/{own.Name}/", StringComparison.Ordinal)) is { } old
                        ? $"{path} was made by an earlier Forge, in a folder where the game does not look: Link would fall for ever behind a black screen. "
                            + $"Make a new map from {old.From} again, move what you made there, and delete this one."
                        : $"Could not find the original placement bank for {path}.");
                Collect(dump, banc, map, manifest!, id, edits, additions, known, used, foreign, prefabs, parts,
                    changes, collision, starts, exits, warnings);
                ZoneMusicMaps.Add(dump, banc, map, id, used, additions, warnings);
                if (newMaps || dump.NewMapOf(banc) is null) lights.Add(MapLampNodes.Read(map, banc, path));
            }
            finally
            {
                map.Free();
            }
        }
        // A copy can come from a map that is read later, so match these after every bank is known.
        AddForeignCopies(dump, request, id, known, used, foreign, additions, changes, collision, warnings,
            props.Props.ToDictionary(prop => OwnProps.Scene(prop.Id), prop => OwnProps.GameName(named, prop.Id)), ownActors, ownPlaced, ownItems, noContent);
        var placed = AddPrefabs(dump, id, prefabs, used, additions, changes, collision, warnings);
        changes.Finish();
        exits.Finish(changes);
        if (!newMaps)
        {
            // A new map left out of the mod leaves its changes out too: their file would not be there.
            foreach (var bank in request.NewMaps.SelectMany(entry => dump.NewMapBanks(entry.Source())))
            {
                edits.Remove(bank);
                additions.Remove(bank);
                changes.Banks.Remove(bank);
                collision.Leave(bank);
            }
        }
        var switches = changes.TieSwitches(projectDir, additions, overlay.Flags, format == LongshotManifest.Toml, bank => !newMaps && dump.NewMapOf(bank) is not null);
        switches.AddRange(changes.BuildDoors(projectDir, additions, overlay.Flags, format == LongshotManifest.Toml, bank => !newMaps && dump.NewMapOf(bank) is not null,
            [.. known.Select(original => original.Bank).Distinct(StringComparer.Ordinal)], collision.Piece));
        // Once every new placement has the links it is going to have.
        NewPlacements.Check(dump, additions, changes.Banks, warnings);
        // With every start point and exit in its place: what the maps have for Link to arrive at.
        exits.Receive(changes, edits, additions, used, newMaps);
        // A new map that belongs to a dungeon has no rooms, so what it is given waits for none.
        NewMapExport.DropRooms(dump, additions, warnings);
        warnings.AddRange(ModelEdits.Check(projectDir, manifest!));
        var text = GameTextEdits.Collect(dump, manifest!, projectDir, request.RomFsFiles,
            tags: format == LongshotManifest.Toml);
        warnings.AddRange(text.Warnings);
        // Changed lines of the .po files are texts patches too: the game shows them after its next start.
        if (text.Files.Count > 0) warnings.Add(TextEdits.RestartNote);
        if (text.Tagged > 0)
            warnings.Add($"{text.Tagged} changed lines hold control tags or braces. A Longshot build from before "
                + "text tag support shows them as written.");
        warnings.AddRange(overlay.Warnings);
        ProjectFlags.CheckConditions(dump, overlay.Flags, changes.Conditions, warnings);
        // What only chests hold in the game, dropped by another actor, is dropped as a pickup of it.
        string? noScript = noContent ?? ModOverlay.WhyNoScript(overlay, GroundPickups.ScriptPermissions);
        var pickups = GroundPickups.Replace(dump, id, additions, changes.Banks, noScript is null, noScript ?? "",
            warnings, overlay.Manifest.OwnRead is not { } own ? null : (own.MostSaveFlags - own.SaveFlags.Count,
                $"your own {OwnManifest.Shown} has {own.SaveFlags.Count} of the {own.MostSaveFlags} it can have"), ownItems);
        // The author's own objects, those the maps hold: the rest would only make the mod larger.
        var standing = additions.Values.SelectMany(list => list).Select(added => added.Gyaml).ToHashSet(StringComparer.Ordinal);
        var placedProps = props.Props.Where(prop => standing.Contains(OwnProps.GameName(named, prop.Id))).ToList();
        // Counted before any of them moves into a copy of a map's file.
        int count = edits.Values.Sum(list => list.Count) + additions.Values.Sum(list => list.Count)
            + changes.Banks.Values.Sum(bank => bank.Count);
        int banks = edits.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key).Union(additions.Keys)
            .Union(changes.Banks.Where(pair => pair.Value.Any).Select(pair => pair.Key)).Count();
        // A build from before profiles is not known to leave out the collision of a hidden actor.
        if (request.RomFsFiles && format == LongshotManifest.Json) collision.Sink(changes);
        var files = text.Files.Concat(overlay.Files).Concat(switches).ToList();
        string? folder = package ? null : ModFolder(output, id);
        // The game's files changed whole become patches of them at the end, where the build takes one.
        var whole = new GameFileChanges(dump, format == LongshotManifest.Toml, folder, warnings);
        var grown = collision.Files(files.Select(file => file.Path), changes, additions)
            .Where(file => newMaps || dump.NewMapOf(file.Path["romfs/".Length..]) is null).ToList();
        files.AddRange(grown);
        whole.Add(grown.Select(file => file.Path), GameFileChanges.Collision);
        // Once baked collision has given rows to what it could: the rest cannot be in a static layer.
        NewPlacements.ToDynamicLayer(dump, additions, changes.Banks, warnings, days.New);
        // Then the named anchors a bare character's events find by name, in the file it ended up in.
        NewPlacements.NamedAnchors(dump, additions, changes.Banks, warnings, exits.Hashes, days.New);
        // An own actor was one of the game's until here, for all that is done for its kind.
        OwnActorExport.Rename(additions, ownPlaced, named);
        ownItems.Rename(additions, changes.Banks, noContent, warnings);
        // A shopkeeper added to a map keeps a shop of its own, as an actor of the mod's own.
        var ownShops = OwnShops.Take(dump, projectDir, named, ownActors.Values, additions, OwnShops.WhyNot(dump, overlay.Manifest.OwnRead, noContent), warnings);
        if (noContent is null) ShopExport.Place(dump, ShopExport.Plan(dump, projectDir, named, items, null, ownShops), named, additions);
        // A new character with a day is placed by the content module that gives it the day.
        var placedDays = days.Take(additions, noContent is null);
        if (format == LongshotManifest.Toml) files.AddRange(LongRails.Take(changes.Banks, request.RomFsFiles, warnings));
        if (request.RomFsFiles)
        {
            var copies = MapCopies.Take(dump, format, changes.Banks, additions, edits);
            copies.AddRange(text.Copies);
            copies.AddRange(overlay.Copies);
            if (format == LongshotManifest.Toml && IceSteps.Take(dump, newMaps, grown, warnings) is { } steps) copies.Add(steps);
            files.AddRange(whole.Take(copies, files.Select(file => file.Path)));
        }
        // Last, so that a collision file grown for a new map replaces its plain copy.
        var waters = newMaps ? PrefabWaters.Of(dump, placed, warnings) : [];
        // New maps to be shared name the game's files for Longshot to copy, in Forge's content module.
        bool share = newMaps && request.ShareNewMaps && request.NewMaps.Count > 0;
        if (share && ModOverlay.WhyNoAliases(overlay) is { } why)
        {
            warnings.Add($"New maps are written as copies of the game's files, not to be shared: {why}.");
            share = false;
        }
        var mapFiles = NewMapExport.Collect(dump, request, newMaps, files.Select(file => file.Path), warnings, starts,
            share, projectDir, overlay.Manifest.Module, format == LongshotManifest.Toml, whole.Made);
        files.AddRange(mapFiles.Files);
        var theirs = OwnContent.Of(files, overlay.Manifest);
        if (theirs is not null && mapFiles.Aliases.Where(alias => theirs.Says("alias", alias.To)).Select(alias => alias.To).ToList() is { Count: > 0 } both)
            warnings.Add($"Your own {theirs.Path} names files of the new maps, and what it gives them is what the mod has: {string.Join(", ", both)}.");
        var modManifest = ModOverlay.AddAliases(files, overlay.Manifest, mapFiles.Aliases);
        modManifest = ModOverlay.AddContent(files, modManifest, GroundPickups.Module(GearCloth.With(files, GearBody.With(files, pickups, pickups.Select(pickup => pickup.Shape)), pickups.Select(pickup => pickup.Painted?.Cloth))));
        modManifest = KeptPlacements.Add(files, modManifest, dump, DayMaps.Whole(additions, placedDays),
            OwnActors.All(projectDir).Select(actor => KeyValuePair.Create(OwnActors.GameName(named, actor), actor.From)).Concat(ownItems.LyingKinds).ToDictionary(),
            changes.ComesBack, noContent, warnings);
        files.AddRange(props.Files.Where(file => placedProps.Any(prop => file.Path.StartsWith($"{OwnProps.Folder}/{prop.Id}/", StringComparison.Ordinal))));
        modManifest = ModOverlay.AddContent(files, modManifest, OwnProps.Module(placedProps));
        // What else the project puts in the mod, a part a feature (ModParts): looks, clips, the game's cutscenes.
        var mod = new ModBuild(dump, projectDir, id, format == LongshotManifest.Toml, files, warnings)
        {
            Name = overlay.Manifest.OwnRead?.Name ?? options.ShownName, Manifest = modManifest, NoContent = noContent, Talks = overlay.Talks, HeldUp = [.. overlay.HeldUp, .. ownItems.HeldUp], Banks = changes.Banks, OwnShops = ownShops, Lights = lights, Days = placedDays,
        };
        ModParts.Add(mod, ModTurn.AfterMaps, GodotModParts.All);
        // Characters placed away from their own map whose talk and targeting wait on a flag only that map's logic sets.
        // Named too where the mod cannot have the checks, as nothing else says why nobody can talk to them.
        var waiting = AttentionFlags.Find(dump, DayMaps.Whole(additions, placedDays));
        if (noContent is null) mod.Actors.AddRange(waiting.Select(item => item.Change));
        // An actor the author's own content module changes is theirs.
        var given = ActorFamily.GiveWay(dump, mod.Actors, files, theirs, warnings);
        AttentionFlags.Say([.. waiting.Where(item => !given.Contains(item.Change.Actor))], noContent, warnings);
        if (mod.Actors.Count > 0)
        {
            // (once every change is known: an actor's files are in other actors' packs too, and every copy has to agree)
            var family = ActorFamily.Settle(dump, mod.Actors, warnings, files, id, LinkLooks.Changed(dump, projectDir));
            files.AddRange(family.Files);
            mod.Manifest = ModOverlay.AddContent(files, mod.Manifest, ActorChanges.Module(family.Changes));
        }
        // Each copy, once picked up, is not dropped again.
        modManifest = ModOverlay.AddScript(files, mod.Manifest, GroundPickups.ScriptPath, GroundPickups.Script(pickups),
            GroundPickups.ScriptPermissions, [.. pickups.Where(pickup => pickup.Once).Select(GroundPickups.Flag)]);
        modManifest = ModOverlay.Finish(modManifest, warnings);
        // Once the new maps' collision files are among the mod's, grown or plain.
        // The water the placement groups carried with the prefabs move stays in its moving body.
        PrefabWaters.AddBoxes(dump, waters, files, warnings, changes.Banks.SelectMany(pair =>
            pair.Value.PlacementGroups.Select(group => (pair.Key, group))));
        // Once nothing changes them any more: what is made from the game's files goes in as patches of them.
        whole.Finish(files, mapFiles);
        string name = options.ShownName;
        var written = package ? null : new FileCount();
        bool wrote = package ? Write(output, id, name, edits, additions, files, warnings, changes.Banks, modManifest, options.Version)
            : WriteFolder(output, id, name, edits, additions, files, warnings, changes.Banks, modManifest, options.Version, written);
        // A shared actor scene is read once for each map that holds it.
        return new Result(count, banks, text.Lines, text.Languages,
            overlay.Files.Count + overlay.Copies.Count + (overlay.Manifest.Own is null ? 0 : 1) + mapFiles.Files.Count,
            [.. warnings.Distinct()],
            package ? Path.GetFullPath(output) : ModFolder(output, id), wrote, wrote ? written : null);
    }

    sealed record Instance(Node3D Node, Transform3D Transform, string Path, string Key);

    /// <summary>
    /// The moved and added actors whose collision is baked into their map, and the changed map files for them.
    /// </summary>
    /// <param name="grows">The target build makes room for a collision file larger than the game's.</param>
    sealed class Collision(DumpFolder dump, bool move, bool copy, bool grows, List<string> warnings)
    {
        readonly Dictionary<ulong, (CollisionCopy Copy, string Path)> _copies = [];
        readonly Dictionary<string, HashSet<ulong>> _solid = new(StringComparer.Ordinal);
        readonly BakedActors _elsewhere = new(dump);
        readonly Dictionary<(string Bank, ulong Hash), CollisionMove> _moves = [];
        readonly HashSet<(string Bank, ulong Hash)> _sunk = [];

        /// <summary>How far below its map a removed actor's collision goes, where nothing can reach it.</summary>
        const double Depth = 10000;

        /// <summary>
        /// Moves the collision of removed actors out of reach, for a build that is not known to leave out the
        /// collision of a hidden one.
        /// </summary>
        public void Sink(MapEdits changes)
        {
            foreach (var (bank, change) in changes.Banks)
                foreach (var item in change.Hidden)
                {
                    var actor = changes.Removed(bank, item.Hash);
                    var stood = CollisionPose.Of(actor);
                    double[] below = [stood.Translate[0], stood.Translate[1] - Depth, stood.Translate[2]];
                    _moves[(bank, item.Hash)] = new CollisionMove(bank, item.Hash, actor.Gyaml, stood,
                        stood with { Translate = below });
                    _sunk.Add((bank, item.Hash));
                }
        }

        /// <summary>Forgets the actors of a map that is not exported.</summary>
        public void Leave(string bank)
        {
            foreach (var key in _moves.Keys.Where(key => key.Bank == bank).ToList()) _moves.Remove(key);
            foreach (ulong hash in _copies.Where(pair => pair.Value.Copy.Bank == bank).Select(pair => pair.Key).ToList())
                _copies.Remove(hash);
        }

        /// <param name="changed">The placement's changed position, rotation, and scale.</param>
        public void Moved(string bank, string name, ActorPlacement actor, IReadOnlyList<PlacementEdit> changed)
        {
            // Most actors make their own collision, which goes where they do.
            if (changed.Count == 0) return;
            if (!_solid.TryGetValue(bank, out var solid))
                _solid.Add(bank, solid = BakedCollision.Placements(dump, bank));
            if (!solid.Contains(actor.Hash)) return;
            if (!move)
            {
                warnings.Add($"{name}: its collision is baked into the map and stays where it was. Turn on "
                    + "Move Baked Collision in Project > Export to take it along.");
                return;
            }
            var from = CollisionPose.Of(actor);
            double[] Now(string field, double[] had) => changed.FirstOrDefault(edit => edit.Field == field) is { } found
                ? [found.Value[0], found.Value[1], found.Value[2]] : had;
            _moves[(bank, actor.Hash)] = new CollisionMove(bank, actor.Hash, name, from, new CollisionPose(
                Now("Translate", from.Translate), Now("Rotate", from.Rotate), Now("Scale", from.Scale)));
        }

        /// <summary>Takes note of a new placement, which may need collision like what it copies.</summary>
        /// <param name="source">What the new actor was copied from, or null for one placed anew.</param>
        /// <param name="path">The actor's node, to name it by.</param>
        public void Added(string bank, PlacementAddition placed, CollisionSource? source, string path)
        {
            if (!copy || !grows)
            {
                // Only an actor the game bakes collision for is known to go without.
                string without;
                if (source is null)
                {
                    if (!_elsewhere.Has(placed.Gyaml, bank)) return;
                    without = "the game bakes this actor's collision into its maps, so the new one has none.";
                }
                else
                {
                    if (!_solid.TryGetValue(source.Bank, out var solid))
                        _solid.Add(source.Bank, solid = BakedCollision.Placements(dump, source.Bank));
                    if (!solid.Contains(source.Hash)) return;
                    without = "the actor it copies has collision baked into its map, so the copy has none.";
                }
                warnings.Add($"{path}: {without} "
                    + (grows ? "Turn on Copy Baked Collision in Project > Export to give it the same."
                        : "Forge adds collision only to a mod for a current Longshot build."));
                return;
            }
            static double[] Numbers(float[] values) => [values[0], values[1], values[2]];
            _copies[placed.Hash] = (new CollisionCopy(bank, placed.Hash, placed.Gyaml, unchecked((uint)placed.Hash),
                new CollisionPose(Numbers(placed.Translate), Numbers(placed.Rotate), Numbers(placed.Scale)), source),
                path);
        }

        /// <summary>The same for a piece Forge adds beside a door, and for a door it turned, which keeps what it was copied from.</summary>
        public void Piece(string bank, PlacementAddition placed, string path)
        {
            if (!_copies.TryGetValue(placed.Hash, out var known)) Added(bank, placed, null, path);
            else _copies[placed.Hash] = (known.Copy with { To = known.Copy.To with { Rotate = [placed.Rotate[0], placed.Rotate[1], placed.Rotate[2]] } }, known.Path);
        }

        /// <summary>The changed collision files, as files of the mod.</summary>
        /// <param name="taken">The mod's other files. One of the user's own wins over Forge's.</param>
        /// <param name="changes">An actor whose collision is out of reach is then simply removed.</param>
        /// <param name="additions">An actor given collision gets the <c>SRTHash</c> its row holds.</param>
        public IReadOnlyList<(string Path, byte[] Data)> Files(IEnumerable<string> taken, MapEdits changes,
            Dictionary<string, List<PlacementAddition>> additions)
        {
            if (_moves.Count == 0 && _copies.Count == 0) return [];
            var result = BakedCollisionCopy.Build(dump, _moves.Values, _copies.Values.Select(item => item.Copy));
            foreach (var (item, why) in result.MoveFailed)
                warnings.Add($"{item.Name}: its collision stays where it was, because Forge cannot move it ({why}).");
            foreach (string warning in CollisionWarnings.CopyFailed(result.CopyFailed
                .Select(failed => (_copies[failed.Copy.Hash].Path, failed.Copy.Name, failed.Why))))
                warnings.Add(warning);
            foreach (var item in result.Copied)
            {
                var list = additions[item.Bank];
                int at = list.FindIndex(placed => placed.Hash == item.Hash);
                list[at] = list[at] with { SrtHash = item.SrtHash };
            }
            var own = GameFileChanges.Taken(taken);
            var files = new List<(string Path, byte[] Data)>();
            bool kept = false;
            foreach (var (path, data) in result.Files)
            {
                string inside = "romfs/" + path;
                if (own.Contains(inside))
                {
                    warnings.Add($"{inside}: your mod folder has this file, so the collision changes in it are not "
                        + "exported.");
                    kept = true;
                    continue;
                }
                files.Add((inside, data));
            }
            int moved = 0, sunk = 0;
            foreach (var item in result.Moved)
            {
                if (!_sunk.Contains((item.Bank, item.Hash))) moved++;
                // With a file of the user's in place of one of these, the wall may still be there.
                else if (!kept)
                {
                    var change = changes.Banks[item.Bank];
                    change.Hidden.RemoveAll(hidden => hidden.Hash == item.Hash);
                    change.Removals.Add(item.Hash);
                    sunk++;
                }
            }
            int copied = result.Copied.Count;
            if (files.Count > 0)
                warnings.Add(string.Join(" ", new[]
                    {
                        moved == 0 ? null
                            : $"Moved the baked collision of {moved} actor{(moved == 1 ? "" : "s")}.",
                        sunk == 0 ? null : $"Removed the baked collision of {sunk} removed "
                            + $"actor{(sunk == 1 ? "" : "s")} by moving it far below the map.",
                        copied == 0 ? null : $"Added baked collision for {copied} new actor{(copied == 1 ? "" : "s")}"
                            + (result.Brought.Count == 0 ? "."
                                : $", {result.Brought.Count} with shapes from another map or part of one."
                                    + (grows ? " Those shapes are the game's, and the mod holds them." : "")),
                    }.Where(part => part is not null))
                    + (grows ? "" : " The mod now holds a changed copy of "
                    + $"{string.Join(", ", files.Select(file => file.Path[(file.Path.LastIndexOf('/') + 1)..]))}, made "
                    + "from your game's files, so do not share this mod. Longshot uses one mod's copy of a file: "
                    + "another mod with the same file would replace this one, or be replaced."));
            return files;
        }
    }

    sealed record Original(ActorPlacement Actor, string Bank, string Age);

    /// <summary>An instance whose placement is not in its map's banks, and the banks that map can add to.</summary>
    /// <param name="Recorded">The instance carries a placement hash, rather than at most one guessed from its name.</param>
    /// <param name="Chosen">The hash a new actor was given, or zero. A duplicated instance carries it too.</param>
    /// <param name="Named">The instance is the one named after <paramref name="Chosen"/>.</param>
    sealed record ForeignCopy(ulong Hash, bool Recorded, string Scene, Transform3D Transform, string Path, string Age,
        (string Path, string Kind)[] Targets, ulong Chosen, bool Named, string Key,
        IReadOnlyDictionary<string, object?>? Parameters, bool Follows, PlacementCondition? Condition);

    static ForeignCopy Foreign(ulong hash, Node node, Transform3D transform, string path, string age,
        (string Path, string Kind)[] targets, string key, List<string> warnings)
    {
        ulong chosen = ChosenHash(node);
        return new ForeignCopy(hash, HasRecordedHash(node), node.SceneFilePath, transform, path, age, targets, chosen,
            node.Name.ToString().EndsWith($"_{chosen:x}", StringComparison.Ordinal), key,
            MapEdits.Parameters(node, age, path, warnings), node.HasMeta(MapEdits.RailMeta),
            MapEdits.Condition(node, path, warnings).Condition);
    }

    static ulong ChosenHash(Node node) => ulong.TryParse(node.GetMeta(NewHashMeta, "").AsString(),
        NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong hash) ? hash : 0;

    /// <summary>A prefab's part as a map has it.</summary>
    /// <param name="Prefab">The node of the prefab it is under, or empty.</param>
    /// <param name="Scene">The model it is an instance of, or empty for a marker.</param>
    sealed record PrefabNode(string Map, string Prefab, string Source, string Actor, string Scene,
        Transform3D Transform, string Path, string Key, ulong Chosen, (string Path, string Kind)[] Targets,
        IReadOnlyDictionary<string, object?>? Parameters, PlacementCondition? Condition, bool Follows);

    sealed record PrefabNodes(List<PrefabNode> Parts, List<StampedGroup> Groups);

    /// <summary>
    /// Adds the parts of the prefabs placed in the maps, read from the dump, then ties them together as what they are
    /// made from is tied: their links, and the logic groups their prefabs ask for.
    /// </summary>
    /// <returns>The parts added.</returns>
    static List<StampedPart> AddPrefabs(DumpFolder dump, string modId, PrefabNodes prefabs, HashSet<ulong> used,
        Dictionary<string, List<PlacementAddition>> additions, MapEdits changes, Collision collision,
        List<string> warnings)
    {
        if (prefabs.Parts.Count == 0) return [];
        var placements = new PrefabPlacements(dump);
        var placed = new List<StampedPart>();
        var conditions = new Dictionary<ulong, PlacementCondition>();
        // Of two copies of a prefab, the one that comes first by name keeps the hashes both carry.
        foreach (var node in prefabs.Parts.OrderBy(node => node.Path, StringComparer.Ordinal))
        {
            if (!PrefabStamps.TryParseSource(node.Source, out string bank, out ulong from))
            {
                warnings.Add($"{node.Path}: {node.Source} does not name a placement, so it is not exported.");
                continue;
            }
            if (placements.Find(bank, from, node.Actor, out string? why) is not { } source)
            {
                warnings.Add($"{node.Path}: it is not exported, because the dump differs from where it was placed "
                    + $"({why}).");
                continue;
            }
            if (node.Scene.StartsWith("res://models/", StringComparison.Ordinal)
                && node.Scene != ProjectPaths.ModelScene(source.Gyaml))
            {
                warnings.Add($"{node.Path}: replacing a prefab part with a different model is not exported.");
                continue;
            }
            // The game's links stay within a file, so a part goes in the kind its placement is in.
            string kind = node.Follows || !bank.Contains("_Dynamic.", StringComparison.Ordinal) ? "static" : "dynamic";
            string target = node.Targets.OrderBy(item => item.Kind == kind ? 0 : 1).First().Path;
            ulong hash = AddCopy(modId, target, source, node.Transform, node.Path, node.Key, node.Parameters, used,
                additions, changes, collision, new CollisionSource(bank, source.Hash), warnings, node.Chosen,
                PrefabStamps.HighBits);
            if (hash == 0) continue;
            // A part set to follow a rail in the editor keeps that one, and gets no copy of its game's.
            placed.Add(new StampedPart(node.Map, node.Prefab, node.Path, bank, source, target, hash,
                Vector(node.Transform.Origin), node.Follows ? null : Matrix(node.Transform)));
            if (node.Condition is not { } condition) continue;
            conditions[hash] = condition;
            changes.Conditions.Add((node.Path, condition.Flag));
        }

        var links = PrefabExport.Links(placed, warnings);
        var rails = PrefabExport.Rails(dump.ReadByml, modId, placed, warnings);
        foreach (var (bank, rail) in rails.Rails) changes.Bank(bank).Rails.Add(rail);
        foreach (var part in placed)
        {
            var extra = links.Extra.TryGetValue(part.Hash, out var found)
                ? new Dictionary<string, object?>(found, StringComparer.Ordinal)
                : new Dictionary<string, object?>(StringComparer.Ordinal);
            if (rails.References.TryGetValue(part.Hash, out var followed)) extra["Rails"] = followed;
            if (conditions.TryGetValue(part.Hash, out var condition))
                extra[PlacementCondition.Key] = condition.Value;
            if (extra.Count == 0) continue;
            var list = additions[part.Target];
            int at = list.FindIndex(item => item.Hash == part.Hash);
            list[at] = list[at] with { Extra = extra };
        }
        var groups = PrefabExport.Groups(dump, modId, prefabs.Groups.Distinct(), placed, warnings);
        PrefabExport.GroupsLeftOff(dump, prefabs.Groups, placed, warnings);
        foreach (var (bank, group) in groups) changes.Bank(bank).Groups.Add(group);
        foreach (var (bank, list) in PrefabExport.Lists(dump, placed, groups)) changes.Bank(bank).Lists.Add(list);
        // Placement groups (the Well's water that lowers): each member's Phive/Placement names its new group.
        var moving = PrefabExport.PlacementGroups(dump, modId, placed, warnings);
        foreach (var (bank, group) in moving.Groups) changes.Bank(bank).PlacementGroups.Add(group);
        foreach (var part in placed)
        {
            if (!moving.Members.TryGetValue(part.Hash, out var placement)) continue;
            var list = additions[part.Target];
            int at = list.FindIndex(item => item.Hash == part.Hash);
            var extra = new Dictionary<string, object?>(list[at].Extra ?? new Dictionary<string, object?>(),
                StringComparer.Ordinal)
            {
                ["Phive"] = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["Placement"] = new Dictionary<string, object?>(placement, StringComparer.Ordinal),
                },
            };
            list[at] = list[at] with { Extra = extra };
        }
        var roots = groups.Where(item => item.Group.Group.GetValueOrDefault("Logic") is string logic
            && logic.Contains(".logic.root.", StringComparison.Ordinal)).Select(item => item.Group.Module)
            .Distinct().ToList();
        if (roots.Count > 0)
            warnings.Add($"{string.Join(", ", roots)} is the main logic of the map it comes from. Whether it works in "
                + "another map is not known.");
        if (placed.Count == 0) return placed;
        string banks = string.Join(", ", placed.Select(part => part.Target).Distinct().Order(StringComparer.Ordinal));
        string modules = string.Join(", ", groups.Select(item => item.Group.Module).Distinct());
        string flags = string.Join(", ", conditions.Values.Select(item => item.Flag).Distinct());
        warnings.Add($"Added {placed.Count} prefab parts to {banks}, with {links.Links} of the game's links"
            + (modules.Length == 0 ? "." : $" and the logic groups {modules}.")
            + (flags.Length == 0 ? "" : $" Parts that depend on story flags: {conditions.Count} ({flags}).")
            + " Whether they work in this map is not checked.");
        return placed;
    }

    static void Collect(DumpFolder dump, string banc, Node3D map, ManifestDocument manifest, string modId,
        Dictionary<string, List<PlacementEdit>> edits, Dictionary<string, List<PlacementAddition>> additions,
        List<Original> known, HashSet<ulong> used, List<ForeignCopy> foreign, PrefabNodes prefabs, PartCheck parts,
        MapEdits changes, Collision collision, StartTable starts, NewExitNodes exits, List<string> warnings)
    {
        if (map.GetNodeOrNull<Node3D>("Actors") is null)
            throw new InvalidOperationException($"{map.SceneFilePath} has no Actors node.");
        string age = MapPaths.ForBanc(banc).Age;
        var sources = FieldLoader.PlacementSources(dump, banc).ToArray();
        var originals = sources
            .SelectMany(source => ActorList.Read(dump.ReadByml(source.Path), source.Kind)
                .Where(actor => actor.Draw && actor.Hash != 0).Select(actor => (actor, source.Path)))
            .ToLookup(item => item.actor.Hash);
        // Exits, their anchors and start points have no model: the map shows them as markers.
        var placements = sources
            .SelectMany(source => ActorList.Read(dump.ReadByml(source.Path), source.Kind)
                .Where(actor => actor.Hash != 0).Select(actor => (actor, source.Path)))
            .ToLookup(item => item.actor.Hash);
        var markers = new List<Marker>();
        foreach (var (actor, bank) in originals.SelectMany(group => group))
        {
            known.Add(new Original(actor, bank, age));
            used.Add(actor.Hash);
        }
        var edited = new Dictionary<ulong, List<Instance>>();
        // Actors still in the map in a form that is not exported.
        var local = new HashSet<ulong>();
        // Walk the whole map. An actor pasted onto the map root is as much a placement as one under Actors.
        foreach (var child in map.GetChildren()) Visit(child, Transform3D.Identity, child.Name.ToString(), "");

        foreach (var (hash, instances) in edited.OrderBy(pair => pair.Key))
        {
            var matched = originals[hash];
            if (!matched.Any())
            {
                // A map written before Forge hid these still holds the game's own: not an addition.
                if (placements[hash].Any(item => ActorList.IsHiddenScenery(item.actor.Gyaml))) continue;
                foreign.AddRange(instances.Select(instance => Foreign(hash, instance.Node, instance.Transform,
                    instance.Path, age, sources, instance.Key, warnings)));
                continue;
            }
            if (matched.Count() != 1)
            {
                warnings.Add($"{age}: placement 0x{hash:x16} has ambiguous identity in the dump.");
                continue;
            }
            var (actor, target) = matched.Single();
            var valid = instances.Where(instance => instance.Node.SceneFilePath == ProjectPaths.ModelScene(actor.Gyaml)).ToArray();
            if (valid.Length != instances.Count)
                warnings.Add($"{age}: replacing placement 0x{hash:x16} with a different model is not exported.");
            if (valid.Length == 0) continue;
            Instance original;
            if (valid.Length == 1) original = valid[0];
            else
            {
                var named = valid.Where(instance => instance.Node.Name == OriginalName(instance.Node, actor)).ToArray();
                if (named.Length != 1)
                {
                    warnings.Add($"{age}: keep the original name when duplicating placement 0x{hash:x16}.");
                    continue;
                }
                original = named[0];
                foreach (var copy in valid.Where(instance => instance != original).OrderBy(instance => instance.Path, StringComparer.Ordinal))
                {
                    if (AddCopy(modId, changes.Fixed(copy.Key, actor.Gyaml) ? sources.OrderBy(item => item.Kind == "static" ? 0 : 1).First().Path : target, actor, copy.Transform, copy.Path, copy.Key,
                            MapEdits.Parameters(copy.Node, age, copy.Path, warnings), used, additions, changes,
                            collision, new CollisionSource(target, actor.Hash), warnings,
                            condition: MapEdits.Condition(copy.Node, copy.Path, warnings).Condition) == 0)
                        continue;
                    if (actor.SourceRecord?.ContainsKey("Phive") == true)
                        warnings.Add($"{copy.Path}: duplicate exported with its parameters. Links are not copied.");
                }
            }
            if (!edits.TryGetValue(target, out var list)) edits.Add(target, list = []);
            int before = list.Count;
            AddPoseChanges(original.Path, actor, original.Transform, list, warnings, original.Node);
            collision.Moved(target, original.Node.Name.ToString(), actor, list.Skip(before).ToArray());
            changes.Place(original.Key, target, actor.Hash, actor);
            changes.ChangeParameters(original.Node, actor, target, age, original.Path);
            changes.ChangeCondition(original.Node, actor, target, original.Path);
        }
        Effects(dump, modId, map, sources, placements, markers, edits, additions, used, changes, collision, warnings);
        Markers(dump, modId, age, sources, placements, markers, edits, additions, used, changes, collision, starts, exits, warnings);
        // Only an actor the map shows can have been deleted from it.
        foreach (var group in originals)
        {
            bool shown = group.Any(item => manifest.Files.ContainsKey(ProjectPaths.ModelScene(item.actor.Gyaml)));
            foreach (var (actor, bank) in group)
            {
                if (edited.ContainsKey(group.Key) || local.Contains(group.Key)) changes.Present(bank, actor.Hash);
                else if (shown && group.Count() == 1) changes.Absent(bank, actor);
            }
        }

        void Visit(Node node, Transform3D parent, string path, string prefab)
        {
            var transform = node is Node3D spatial ? spatial.TopLevel ? spatial.Transform : parent * spatial.Transform : parent;
            if (node.HasMeta(PrefabPlacer.NameMeta))
            {
                prefab = path;
                foreach (string source in node.GetMeta(PrefabPlacer.GroupsMeta, System.Array.Empty<string>())
                    .AsStringArray())
                {
                    if (PrefabStamps.TryParseSource(source, out string bank, out ulong group))
                        prefabs.Groups.Add(new StampedGroup(map.SceneFilePath, prefab, bank, group));
                    else warnings.Add($"{path}: {source} does not name a logic group.");
                }
            }
            // A prefab's part names the placement it is made from, so it needs no model to be exported.
            if (node is Node3D part && node.HasMeta(PrefabPlacer.SourceMeta))
            {
                prefabs.Parts.Add(new PrefabNode(map.SceneFilePath, prefab, part.GetMeta(PrefabPlacer.SourceMeta)
                        .AsString(), part.GetMeta(PrefabPlacer.ActorMeta, "").AsString(), part.SceneFilePath,
                    transform, path, MapEdits.Key(map, part), ChosenHash(part), sources,
                    MapEdits.Parameters(part, age, path, warnings), MapEdits.Condition(part, path, warnings).Condition,
                    part.HasMeta(MapEdits.RailMeta)));
                changes.Links(map, part, path, age);
                if (part.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal))
                    parts.Check(part, path, warnings);
                return;
            }
            if (node is Node3D actorNode && MapEditDock.IsActor(node))
            {
                ulong hash = PlacementHash(actorNode, age);
                if (hash == 0 && HasRecordedHash(actorNode))
                    warnings.Add($"{path}: its placement identity cannot be read, so it is not exported.");
                else if (hash == 0)
                    foreign.Add(Foreign(0, node, transform, path, age, sources, MapEdits.Key(map, node), warnings));
                else
                {
                    if (!edited.TryGetValue(hash, out var instances)) edited.Add(hash, instances = []);
                    instances.Add(new Instance(actorNode, transform, path, MapEdits.Key(map, node)));
                }
                changes.Links(map, actorNode, path, age);
                parts.Check(actorNode, path, warnings);
                return;
            }
            if (node is Node3D marker && node.HasMeta(MapGroups.MarkerMeta))
            {
                markers.Add(new Marker(marker.GetMeta(MapGroups.MarkerMeta).AsString(), marker, transform, path,
                    MapEdits.Key(map, node), PlacementHash(marker, age)));
                // An exit's anchors and triggers are under it, and move with it.
                foreach (var child in node.GetChildren()) Visit(child, transform, $"{path}/{child.Name}", prefab);
                return;
            }
            // A placed actor keeps its metadata after Make Local, but no longer says which model it is.
            if (node.HasMeta("ocarina_source") || node.HasMeta("ocarina_hash"))
            {
                if (node is Node3D kept && PlacementHash(kept, age) is var held && held != 0) local.Add(held);
                warnings.Add($"{path}: not an instance of its model scene, so it is not exported. "
                    + "Undo Make Local, or paste an instance of the actor again.");
                return;
            }
            // A part of a model pasted among the actors, or anywhere else in the map, places nothing in the game.
            if (node is MeshInstance3D loose && (path.StartsWith("Actors/", StringComparison.Ordinal)
                || loose.Mesh?.ResourcePath.StartsWith("res://models/", StringComparison.Ordinal) == true))
                warnings.Add($"{path}: a mesh on its own is not an actor and is not exported. "
                    + "Copy the whole actor that has it.");
            if (node is Path3D line) changes.Path(map, line, transform, path, sources);
            foreach (var child in node.GetChildren()) Visit(child, transform, $"{path}/{child.Name}", prefab);
        }
    }

    /// <summary>
    /// A marker of a placement with no model: an exit, one of its anchors or triggers, a start point, or a place zone.
    /// </summary>
    internal sealed record Marker(string Kind, Node3D Node, Transform3D Transform, string Path, string Key, ulong Hash);

    /// <summary>
    /// Exports the markers of a map: a moved one moves its placement; an exit's changed settings change it; a start
    /// point moved or copied changes the start point table too, where the player arrives. A copy of a start point is a
    /// new one named for its node (<c>Start_Name</c>), and so is one that was added. In a blank map it takes the place of
    /// one that stands where the map it was made from had it. A copy of an exit is a new exit with parts of its own
    /// (<see cref="NewExitNodes"/>).
    /// </summary>
    static void Markers(DumpFolder dump, string modId, string age, IReadOnlyList<(string Path, string Kind)> sources,
        ILookup<ulong, (ActorPlacement actor, string Path)> placements, List<Marker> markers,
        Dictionary<string, List<PlacementEdit>> edits, Dictionary<string, List<PlacementAddition>> additions,
        HashSet<ulong> used, MapEdits changes, Collision collision, StartTable starts, NewExitNodes exits, List<string> warnings)
    {
        // Where a new marker goes: the game has its exits in the static file and most start points in the other.
        string fixedFile = sources.OrderBy(source => source.Kind == "static" ? 0 : 1).First().Path;
        string looseFile = sources.OrderBy(source => source.Kind == "dynamic" ? 0 : 1).First().Path;
        // The map's own start points whose place an added one takes.
        var replaced = new HashSet<ulong>();
        foreach (var group in markers.GroupBy(marker => marker.Hash).OrderBy(group => group.Key))
        {
            var found = placements[group.Key].ToList();
            if (group.Key == 0 || found.Count != 1)
            {
                // Added, or pasted from another map.
                foreach (var marker in group)
                    if (found.Count > 1) warnings.Add($"{marker.Path}: not one placement of this map, so it is not exported.");
                    else if (marker.Kind == MapGroups.Exit) NewExit(marker, null, fixedFile);
                    else if (marker.Kind == MapGroups.Start) NewStart(marker, new ActorPlacement { Gyaml = "StartPos" }, looseFile);
                    else if (marker.Kind == MapGroups.Zone) NewZone(marker, new ActorPlacement { Gyaml = MapGroups.ZoneActor }, fixedFile);
                    else Part(marker);
                continue;
            }
            var (actor, target) = found[0];
            var instances = group.ToList();
            string kind = instances[0].Kind;
            // The one the import wrote keeps its name; a duplicate gets another.
            string expected = kind == MapGroups.Start ? MapGroups.StartName(actor)
                : kind == MapGroups.Exit ? MapGroups.ExitName(actor)
                : kind == MapGroups.Zone ? MapGroups.ZoneName(actor) : "";
            var original = instances.Count == 1 ? instances[0]
                : MapGroups.UnderExit(kind)
                    // The anchor or trigger under the exit the import wrote.
                    ? instances.FirstOrDefault(item => item.Node.GetParent() is Node3D exit
                        && placements[PlacementHash(exit, age)].ToList() is [var owner]
                        && exit.Name == MapGroups.ExitName(owner.actor))
                    : instances.FirstOrDefault(item => item.Node.Name == expected);
            if (original is null)
            {
                warnings.Add($"{instances[0].Path}: keep the original name ({expected}) on one of its copies, so it "
                    + "is known which one is the game's.");
                continue;
            }
            if (!edits.TryGetValue(target, out var list)) edits.Add(target, list = []);
            int before = list.Count;
            if (!replaced.Contains(actor.Hash)) AddPoseChanges(original.Path, actor, original.Transform, list, warnings, original.Node);
            bool moved = list.Count > before;
            if (kind is MapGroups.Exit or MapGroups.Zone)
            {
                int had = changes.Banks.GetValueOrDefault(target)?.Values.Count ?? 0;
                changes.ChangeParameters(original.Node, actor, target, age, original.Path);
                if (kind == MapGroups.Exit && (changes.Banks.GetValueOrDefault(target)?.Values.Count ?? 0) > had)
                    exits.Changed(original.Node, actor, target, age, original.Path);
            }
            string map = StartTable.MapOf(target);
            if (moved && kind is MapGroups.Exit or MapGroups.Start) exits.Moved(map);
            if (kind == MapGroups.Start && moved && Entry(original.Transform, actor) is { } entry)
                starts.Moved(map, [actor.X, actor.Y, actor.Z], entry, actor.Name);
            foreach (var copy in instances.Where(item => item != original))
                if (kind == MapGroups.Start) NewStart(copy, actor, target);
                else if (kind == MapGroups.Exit) NewExit(copy, actor, target);
                else if (kind == MapGroups.Zone) NewZone(copy, actor, target);
                else Part(copy);
        }

        void NewExit(Marker marker, ActorPlacement? copied, string target) =>
            exits.Add(target, marker, markers, copied, placements, age, used, additions);

        // An anchor or a box is exported with the new exit it is under.
        void Part(Marker marker)
        {
            if (marker.Node.GetParent() is Node3D exit && exit.GetMeta(MapGroups.MarkerMeta, "").AsString() == MapGroups.Exit
                && markers.First(item => item.Node == exit) is var above
                && (placements[above.Hash].Count() != 1 || exit.Name != MapGroups.ExitName(placements[above.Hash].First().actor))) return;
            warnings.Add($"{marker.Path}: this is a part of an exit, and an exit has one of each, so it is not exported. "
                + "Copy the whole exit instead.");
        }

        void NewZone(Marker copy, ActorPlacement actor, string target) =>
            AddCopy(modId, target, actor, copy.Transform, copy.Path, copy.Key,
                MapEdits.Parameters(copy.Node, age, copy.Path, warnings), used, additions, changes, collision, null, warnings);

        void NewStart(Marker copy, ActorPlacement actor, string target)
        {
            string map = StartTable.MapOf(target);
            string name = copy.Node.Name.ToString();
            if (name.StartsWith(MapGroups.StartPrefix, StringComparison.Ordinal))
                name = name[MapGroups.StartPrefix.Length..];
            void Refuse(string why) => warnings.Add($"{copy.Path}: this new start point is not exported: {why}.");
            string rename = $"Name its node {MapGroups.StartPrefix}<name>, with a name of its own, and choose that name in the exits that lead here";
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_]{0,63}\z"))
            {
                Refuse($"{name} is no name for one. {rename}. A name has letters, digits and underscores, a letter first");
                return;
            }
            if (starts.Adds(map, name))
            {
                Refuse($"another one you added is named {name} too. {rename}");
                return;
            }
            var made = dump.NewMapOf(target);
            if (StartTable.Names(dump, made?.From ?? map).Contains(name))
            {
                // Those of the map a blank one was made from stand over nothing. (One that an exit of the same name receives
                // Link at stays as it is: the exit has its box and its links where that map has them.)
                var own = placements.SelectMany(group => group).Where(item => item.actor.Name == name).ToList();
                if (made?.Blank != true || own.Any(item => MapGroups.IsExit(item.actor)) || Entry(copy.Transform, new ActorPlacement()) is not { } here)
                {
                    Refuse($"the map has a start point named {name} already. {rename}");
                    return;
                }
                foreach (var (held, bank) in own.Where(item => MapGroups.IsStart(item.actor)))
                {
                    if (!edits.TryGetValue(bank, out var moves)) edits.Add(bank, moves = []);
                    AddPoseChanges(copy.Path, held, copy.Transform, moves, warnings, copy.Node);
                    replaced.Add(held.Hash);
                }
                starts.Added(map, name, here);
                exits.Arrival(map, name);
                return;
            }
            if (Entry(copy.Transform, actor) is not { } added) return;
            ulong hash = AddCopy(modId, target, actor, copy.Transform, copy.Path, copy.Key, null, used, additions,
                changes, collision, null, warnings);
            if (hash == 0) return;
            var placed = additions[target];
            int at = placed.FindIndex(item => item.Hash == hash);
            var extra = new Dictionary<string, object?>(placed[at].Extra ?? new Dictionary<string, object?>())
                { ["Name"] = name };
            placed[at] = placed[at] with { Extra = extra };
            starts.Added(map, name, added);
        }

        static StartTable.Entry? Entry(Transform3D transform, ActorPlacement actor) =>
            TryPose(transform, actor, out var angles, out _)
                ? new StartTable.Entry([angles.X, angles.Y, angles.Z],
                    [transform.Origin.X, transform.Origin.Y, transform.Origin.Z])
                : null;
    }

    /// <summary>
    /// Warns about changes a map makes inside an actor: nodes added under it, and meshes changed through editable
    /// children. Changes to a model scene itself are found by <see cref="ModelEdits"/>.
    /// </summary>
    sealed class PartCheck : IDisposable
    {
        readonly Dictionary<string, Node> _models = new(StringComparer.Ordinal);

        public void Check(Node3D actor, string path, List<string> warnings)
        {
            // Nothing inside it, either untouched or standing in for a model the map leaves alone.
            if (actor.GetChildCount() == 0) return;
            if (!_models.TryGetValue(actor.SceneFilePath, out var model))
            {
                var packed = ResourceLoader.Load<PackedScene>(actor.SceneFilePath);
                if (packed is null) return;
                _models.Add(actor.SceneFilePath, model = packed.Instantiate());
            }
            Walk(actor);

            void Walk(Node node)
            {
                foreach (var child in node.GetChildren())
                {
                    string inside = actor.GetPathTo(child).ToString();
                    // A model's own nodes belong to the instance. A map owns the ones it added.
                    var owner = child.Owner;
                    if (owner is not null && owner != actor && !actor.IsAncestorOf(owner))
                    {
                        warnings.Add($"{path}/{inside}: added inside an actor. A mod cannot add parts to an actor.");
                        continue;
                    }
                    if (child is MeshInstance3D mesh && model.GetNodeOrNull(inside) is MeshInstance3D original
                        && Changed(mesh, original))
                        warnings.Add($"{path}/{inside}: this part of the actor was changed. "
                            + "A mod cannot change what an actor looks like.");
                    Walk(child);
                }
            }
        }

        static bool Changed(MeshInstance3D mesh, MeshInstance3D original) =>
            !mesh.Transform.IsEqualApprox(original.Transform) || mesh.Visible != original.Visible
            || (mesh.Mesh?.ResourcePath ?? "") != (original.Mesh?.ResourcePath ?? "")
            || (mesh.MaterialOverride?.ResourcePath ?? "") != (original.MaterialOverride?.ResourcePath ?? "");

        public void Dispose()
        {
            foreach (var model in _models.Values) model.Free();
        }
    }

    /// <summary>The name the import gave the node of a placement. A duplicate gets another.</summary>
    internal static string OriginalName(Node node, ActorPlacement actor)
    {
        string canonical = node.GetMeta("ocarina_child_hash", "").AsString().TrimStart('0');
        if (canonical.Length == 0) canonical = $"{actor.Hash:x}";
        return $"{ProjectPaths.Safe(actor.Gyaml)}_{canonical}";
    }

    /// <summary>Whether Forge wrote a placement identity on this instance. A pasted or duplicated actor keeps it.</summary>
    internal static bool HasRecordedHash(Node node) => node.HasMeta("ocarina_hash") || node.HasMeta("ocarina_child_hash")
        || node.HasMeta("ocarina_adult_hash");

    /// <summary>
    /// Adds the actors that are not their map's own: those copied from another generated map, and new instances of an
    /// asset library or generated model.
    /// </summary>
    static void AddForeignCopies(DumpFolder dump, ProjectRequest request, string modId, List<Original> known,
        HashSet<ulong> used, List<ForeignCopy> copies, Dictionary<string, List<PlacementAddition>> additions,
        MapEdits changes, Collision collision, List<string> warnings, IReadOnlyDictionary<string, string> props,
        IReadOnlyDictionary<string, OwnActor> ownActors, Dictionary<ulong, OwnActor> ownPlaced, OwnItemDrops ownItems, string? noContent)
    {
        var byHash = known.ToLookup(original => original.Actor.Hash);
        var created = new List<(ForeignCopy Instance, string Gyaml)>();
        var ownProps = new List<(ForeignCopy Instance, string Name)>();
        var actors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string gyaml in known.Select(original => original.Actor.Gyaml).Concat(request.LibraryActors))
            actors[ProjectPaths.ModelScene(gyaml)] = gyaml;
        foreach (var copy in copies)
        {
            var matched = byHash[copy.Hash].ToArray();
            if (matched.Length == 0 && !copy.Recorded)
            {
                if (props.TryGetValue(copy.Scene, out var own)) ownProps.Add((copy, own));
                else if (OwnActors.IdOf(copy.Scene) is { } made && ownActors.TryGetValue(made, out var from)) created.Add((copy, from.From));
                // (a pickup of the game's until it gets its own name: OwnItemDrops.Rename)
                else if (OwnItemGround.IdOf(copy.Scene) is { } lies && ownItems.Has(lies)) created.Add((copy, GroundPickups.Template));
                else if ((OwnProps.IdOf(copy.Scene) ?? OwnActors.IdOf(copy.Scene) ?? OwnItemGround.IdOf(copy.Scene)) is { } left)
                    warnings.Add($"{copy.Path}: your {(OwnProps.IdOf(copy.Scene) is not null ? "prop" : OwnActors.IdOf(copy.Scene) is not null ? "actor" : "item")} {left} is not in the mod"
                        + (noContent is null ? ", so it is not placed." : $": {noContent}."));
                else if (actors.TryGetValue(copy.Scene, out var gyaml)) created.Add((copy, gyaml));
                else warnings.Add($"{copy.Path}: not an actor from the asset library or a generated map, "
                    + "so it is not exported.");
                continue;
            }
            if (matched.Length == 0)
            {
                warnings.Add($"{copy.Age}: placement 0x{copy.Hash:x16} is not in any generated map's banks.");
                continue;
            }
            // A hash can appear in both ages of the source map. Take the destination's age when there is a choice.
            var source = matched.Where(original => ProjectPaths.ModelScene(original.Actor.Gyaml) == copy.Scene)
                .OrderBy(original => original.Age == copy.Age ? 0 : 1)
                .ThenBy(original => original.Bank, StringComparer.Ordinal)
                .FirstOrDefault();
            if (source is null)
            {
                warnings.Add($"{copy.Age}: replacing placement 0x{copy.Hash:x16} with a different model is not exported.");
                continue;
            }
            // Keep the static or dynamic kind the actor had. A map with one bank takes either.
            string kept = copy.Follows || changes.Fixed(copy.Key, source.Actor.Gyaml) ? "static" : source.Actor.Source;
            string target = copy.Targets.OrderBy(item => item.Kind == kept ? 0 : 1).First().Path;
            if (AddCopy(modId, target, source.Actor, copy.Transform, copy.Path, copy.Key, copy.Parameters, used,
                    additions, changes, collision, new CollisionSource(source.Bank, source.Actor.Hash), warnings,
                    condition: copy.Condition) == 0)
                continue;
            warnings.Add($"{copy.Path}: copied from {StartTable.MapOf(source.Bank)} into {StartTable.MapOf(target)} with its parameters. "
                + "The game's links and rails are not copied.");
        }

        // A new actor goes in the kind of bank the game usually places it in.
        var kinds = known.GroupBy(original => original.Actor.Gyaml, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Actor.Source, StringComparer.Ordinal);
        var unknown = created.Select(item => item.Gyaml).Where(gyaml => !kinds.ContainsKey(gyaml))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var (gyaml, kind) in ActorLibrary.Placed(dump, [], unknown)) kinds[gyaml] = kind;
        // The instance that is named after a chosen hash takes it before any duplicate of it.
        foreach (var (instance, gyaml) in created.OrderBy(item => item.Instance.Named ? 0 : 1))
        {
            // Only an actor of the static file can follow a rail, or have logic.
            string? kind = instance.Follows || changes.Fixed(instance.Key, gyaml) ? "static" : kinds.GetValueOrDefault(gyaml);
            string target = instance.Targets.OrderBy(item => item.Kind == kind ? 0 : 1).First().Path;
            ulong hash = AddCopy(modId, target, new ActorPlacement { Gyaml = gyaml }, instance.Transform, instance.Path,
                instance.Key, instance.Parameters, used, additions, changes, collision, null, warnings,
                instance.Chosen, condition: instance.Condition);
            if (hash == 0) continue;
            string? own = OwnActors.IdOf(instance.Scene);
            if (own is not null) ownPlaced[hash] = ownActors[own];
            string? lying = OwnItemGround.IdOf(instance.Scene);
            if (lying is not null) ownItems.Lying[hash] = lying;
            // (the map, not its file: which of the two it ends up in is known only later, ToDynamicLayer)
            warnings.Add($"{instance.Path}: added {(own is not null ? $"your actor {own}" : lying is not null ? $"your item {lying}" : gyaml)} to {StartTable.MapOf(target)} as a new actor with "
                + (instance.Parameters is { Count: > 0 } ? "your parameters. " : "default settings. ")
                + (!kinds.ContainsKey(gyaml)
                    ? "No map in the dump places this actor, so it may not work."
                    : "Whether it works in this map is not checked."));
        }

        foreach (var (instance, name) in ownProps.OrderBy(item => item.Instance.Named ? 0 : 1)) AddProp(instance, name);

        // One of the author's own objects: Longshot makes its actor, which the game loads with the dynamic ones.
        void AddProp(ForeignCopy instance, string name)
        {
            var scale = instance.Transform.Basis.Scale.Abs();
            if (Math.Max(scale.X, Math.Max(scale.Y, scale.Z)) - Math.Min(scale.X, Math.Min(scale.Y, scale.Z)) > 1e-3f)
                warnings.Add($"{instance.Path}: it is scaled unevenly ({Rounded(scale)}). Its box may not fit it in the "
                    + "game: scale the mesh itself, or every axis the same.");
            if (instance.Follows)
                warnings.Add($"{instance.Path}: your own props do not follow rails.");
            string target = instance.Targets.OrderBy(item => item.Kind == "dynamic" ? 0 : 1).First().Path;
            AddCopy(modId, target, new ActorPlacement { Gyaml = name }, instance.Transform, instance.Path, instance.Key,
                instance.Parameters, used, additions, changes, collision, null, warnings, instance.Chosen,
                condition: instance.Condition);
        }
    }

    /// <param name="chosen">The hash to use if no other placement has it, or zero.</param>
    /// <param name="bits">Bits a hash made here has besides those every one has.</param>
    /// <returns>The new placement's hash, or zero when it cannot be added.</returns>
    static ulong AddCopy(string modId, string target, ActorPlacement actor, Transform3D transform, string path,
        string key, IReadOnlyDictionary<string, object?>? edited, HashSet<ulong> used,
        Dictionary<string, List<PlacementAddition>> additions, MapEdits changes, Collision collision,
        CollisionSource? source, List<string> warnings, ulong chosen = 0, ulong bits = 0,
        PlacementCondition? condition = null)
    {
        if (!TryPose(transform, actor, out var angles, out var scale))
        {
            warnings.Add($"{path}: the actor has an unsupported transform, such as a skew, and is not exported.");
            return 0;
        }
        if (changes.Days is { } days) (target, chosen) = days.Place(key, target, chosen, condition is not null);
        ulong hash = chosen;
        int retry = 0;
        while (hash == 0 || !used.Add(hash))
        {
            byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes($"{modId}\n{target}\n{path}\n{retry++}"));
            hash = (BinaryPrimitives.ReadUInt64LittleEndian(digest) & ((1UL << 62) - 1)) | (1UL << 62) | bits;
        }
        if (!additions.TryGetValue(target, out var list)) additions.Add(target, list = []);
        var original = PlacementParameters.Of(actor);
        var parameters = edited is null ? original : PlacementParameters.Typed(original, edited, path, warnings);
        var placed = new PlacementAddition(hash, actor.Gyaml, Vector(transform.Origin), Vector(angles),
            Vector(scale), parameters);
        if (condition is not null)
        {
            placed = placed with
            {
                Extra = new Dictionary<string, object?> { [PlacementCondition.Key] = condition.Value },
            };
            changes.Conditions.Add((path, condition.Flag));
        }
        list.Add(placed);
        collision.Added(target, placed, source, path);
        // A new placement has none of the game's links yet.
        changes.Place(key, target, hash, null);
        return hash;
    }

    internal static ulong PlacementHash(Node3D node, string age)
    {
        string text = node.GetMeta($"ocarina_{age}_hash", "").AsString();
        if (text.Length == 0) text = node.GetMeta("ocarina_hash", "").AsString();
        if (text.Length == 0)
        {
            // Generated scenes before placement metadata included the hash in the instance name.
            string name = node.Name.ToString();
            string prefix = Path.GetFileNameWithoutExtension(node.SceneFilePath) + "_";
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                string suffix = name[prefix.Length..];
                int separator = suffix.IndexOf('_');
                text = separator >= 0 ? suffix[..separator] : suffix;
                // Godot can append a decimal duplicate suffix to a 16-digit bank hash.
                if (text.Length > 16 && text[16..].All(char.IsAsciiDigit)) text = text[..16];
            }
        }
        return ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hash) ? hash : 0;
    }

    static void AddPoseChanges(string name, ActorPlacement actor, Transform3D edited, List<PlacementEdit> edits,
        List<string> warnings, Node3D? node = null)
    {
        var original = ProjectEmitter.ToTransform(actor.Matrix());
        if (!edited.IsFinite())
        {
            warnings.Add($"{name}: a non-finite transform cannot be exported.");
            return;
        }
        int start = edits.Count;
        Add("Translate", edited.Origin, original.Origin);
        if (!Same(edited.Basis, original.Basis))
        {
            if (!TryPose(edited, actor, out var angles, out var scale))
            {
                // Its own scale is usually even: the skew comes from a parent, which the user has to be shown.
                string cause = UnevenParent(node) is { } parent
                    ? $"{parent.Name}, above it, is scaled unevenly ({Rounded(parent.Scale)}) and it is turned inside it, "
                        + $"which skews it. Set {parent.Name}'s scale to (1, 1, 1), or scale only what needs it (an "
                        + "exit's trigger, not the exit)"
                    : "it is skewed. Scale it evenly, or turn and scale it on its own rather than through its parent";
                warnings.Add($"{name}: its turn and scale cannot be written as a placement's, so none of its changes, the "
                    + $"move included, are exported: {cause}.");
                edits.RemoveRange(start, edits.Count - start);
                return;
            }
            var sourceScale = new Vector3((float)actor.Sx, (float)actor.Sy, (float)actor.Sz);
            var sourceRotation = new Vector3((float)actor.Rx, (float)actor.Ry, (float)actor.Rz);
            Add("Rotate", angles, sourceRotation);
            Add("Scale", scale, sourceScale);
        }

        void Add(string field, Vector3 current, Vector3 previous)
        {
            bool same = field == "Translate"
                ? current.DistanceTo(previous) <= 0.00005f + 0.0000002f * previous.Length()
                : Close(current, previous);
            if (same) return;
            bool addsField = actor.SourceRecord?.ContainsKey(field) == false;
            edits.Add(new PlacementEdit(actor.Hash, field, [current.X, current.Y, current.Z], addsField, actor.Index));
        }
    }

    static float[] Vector(Vector3 value) => [value.X, value.Y, value.Z];

    /// <summary>A transform as the row-major matrix <see cref="ActorPlacement.Matrix"/> gives, the inverse of
    /// <see cref="ProjectEmitter.ToTransform"/>.</summary>
    static double[] Matrix(Transform3D transform)
    {
        var b = transform.Basis;
        var o = transform.Origin;
        return [b.X.X, b.Y.X, b.Z.X, o.X, b.X.Y, b.Y.Y, b.Z.Y, o.Y, b.X.Z, b.Y.Z, b.Z.Z, o.Z, 0, 0, 0, 1];
    }

    /// <summary>The nearest node above <paramref name="node"/> whose scale is not the same on every axis.</summary>
    static Node3D? UnevenParent(Node3D? node)
    {
        for (var parent = node?.GetParent(); parent is not null; parent = parent.GetParent())
        {
            if (parent is not Node3D spatial) continue;
            var scale = spatial.Scale.Abs();
            if (Math.Max(scale.X, Math.Max(scale.Y, scale.Z)) - Math.Min(scale.X, Math.Min(scale.Y, scale.Z)) > 1e-4f)
                return spatial;
            if (spatial.TopLevel) break;
        }
        return null;
    }

    static string Rounded(Vector3 value) => string.Join(", ", new[] { value.X, value.Y, value.Z }
        .Select(item => item.ToString("0.###", CultureInfo.InvariantCulture)));

    internal static bool TryPose(Transform3D transform, ActorPlacement actor, out Vector3 angles, out Vector3 scale)
    {
        var b = transform.Basis;
        scale = new Vector3(
            MathF.CopySign(b.X.Length(), (float)actor.Sx),
            MathF.CopySign(b.Y.Length(), (float)actor.Sy),
            MathF.CopySign(b.Z.Length(), (float)actor.Sz));
        angles = default;
        float determinant = b.Determinant();
        if (!transform.IsFinite() || !float.IsFinite(determinant) || !scale.IsFinite() || determinant == 0
            || Math.Min(Math.Abs(scale.X), Math.Min(Math.Abs(scale.Y), Math.Abs(scale.Z))) < 1e-6f)
            return false;
        if ((determinant < 0) != ((scale.X < 0) ^ (scale.Y < 0) ^ (scale.Z < 0))) scale.X = -scale.X;
        var rotation = new Basis(b.X / scale.X, b.Y / scale.Y, b.Z / scale.Z);
        var unscaled = ProjectEmitter.ToTransform(BindPose.Matrix(0, 0, 0, actor.Rx, actor.Ry, actor.Rz, 1, 1, 1));
        if (Same(rotation, unscaled.Basis)) angles = new Vector3((float)actor.Rx, (float)actor.Ry, (float)actor.Rz);
        else
        {
            // Godot's own angles are too coarse next to a quarter turn about Y.
            var (x, y, z) = BindPose.Angles(rotation.X.X, rotation.X.Y, rotation.X.Z, rotation.Y.X, rotation.Y.Y,
                rotation.Z.X, rotation.Z.Y);
            angles = new Vector3((float)x, (float)y, (float)z);
        }
        var rebuilt = ProjectEmitter.ToTransform(BindPose.Matrix(0, 0, 0, angles.X, angles.Y, angles.Z, scale.X, scale.Y, scale.Z));
        return Same(rebuilt.Basis, b);
    }

    static bool Same(Basis a, Basis b) => Close(a.X, b.X) && Close(a.Y, b.Y) && Close(a.Z, b.Z);
    static bool Close(Vector3 a, Vector3 b) => a.DistanceTo(b) <= 0.00001f * Math.Max(1, Math.Max(a.Length(), b.Length()));
}
