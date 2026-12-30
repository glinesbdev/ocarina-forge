using System.Globalization;
using System.Text.RegularExpressions;

namespace OcarinaForge.Import;

/// <summary>The placement of the game's that a new one was copied from.</summary>
/// <param name="Bank">Its placement file.</param>
public sealed record CollisionSource(string Bank, ulong Hash);

/// <summary>A new placement that may need collision baked for it.</summary>
/// <param name="Bank">The placement file it is added to.</param>
/// <param name="Name">The actor it places.</param>
/// <param name="SrtHash">The <c>SRTHash</c> the placement is added with, which its row of the actor table gets.</param>
/// <param name="Source">What it was copied from, or null for an actor placed anew.</param>
public sealed record CollisionCopy(string Bank, ulong Hash, string Name, uint SrtHash, CollisionPose To,
    CollisionSource? Source);

/// <param name="Files">Changed collision files, by their path in the game's RomFS.</param>
/// <param name="Moved">The moves that are in <paramref name="Files"/>.</param>
/// <param name="MoveFailed">The moves left out, each with the reason.</param>
/// <param name="Copied">The new placements given bodies in <paramref name="Files"/>.</param>
/// <param name="CopyFailed">The new placements that should have had bodies and do not, each with the reason.</param>
public sealed record BakedChanges(IReadOnlyList<(string Path, byte[] Data)> Files, IReadOnlyList<CollisionMove> Moved,
    IReadOnlyList<(CollisionMove Move, string Why)> MoveFailed, IReadOnlyList<CollisionCopy> Copied,
    IReadOnlyList<(CollisionCopy Copy, string Why)> CopyFailed)
{
    /// <summary>The ones of <see cref="Copied"/> whose shapes came from another map, or another part of one.</summary>
    public IReadOnlyList<CollisionCopy> Brought { get; init; } = [];
}

/// <summary>
/// Gives new placements baked static collision, in a map's <c>.bphsc</c> files. Forge makes no shapes: a new body
/// places a shape its file already has, as the body of a placement of the same actor does, or one brought from the
/// file where the game places that actor. The file grows. <c>docs/formats/collision.md</c>, "Static compound bakes", has the
/// layout and the limits.
/// </summary>
public static class BakedCollisionCopy
{
    /// <summary>How wide the square is that one file of a map with several covers, in metres.</summary>
    const double TileWidth = 250;

    /// <summary>
    /// The map files changed so that each moved actor's collision stands where the actor does, and each new placement
    /// that needs collision has it. A new placement with nothing to copy is in neither list of the result.
    /// </summary>
    public static BakedChanges Build(DumpFolder dump, IEnumerable<CollisionMove> moves,
        IEnumerable<CollisionCopy> copies)
    {
        var (files, moved, moveFailed) = BakedCollisionMove.Apply(dump, moves);
        var maps = new Maps(dump);
        var elsewhere = new BakedActors(dump);
        var brought = new List<CollisionCopy>();
        // Shapes and boxes are copied from the game's file, whatever the export has done to the placement copied.
        var originals = new Dictionary<string, CompoundFile>(StringComparer.Ordinal);
        var growing = new SortedDictionary<string, (CompoundFile File, List<CollisionCopy> Copies)>(StringComparer.Ordinal);
        var failed = new List<(CollisionCopy Copy, string Why)>();
        foreach (var copy in copies.OrderBy(copy => copy.Bank, StringComparer.Ordinal).ThenBy(copy => copy.Hash))
        {
            string path = "";
            try
            {
                var actors = maps.Actors(copy.Bank);
                if (copy.Source is { } source)
                {
                    // Most actors make their own collision, which a copy of one does too.
                    if (!maps.Solid(source.Bank).Contains(source.Hash)) continue;
                }
                else
                {
                    var same = actors.Values.Where(actor => actor.Gyaml == copy.Name).ToList();
                    int solid = same.Count(actor => maps.Solid(copy.Bank).Contains(actor.Hash));
                    // A map that never places the actor says nothing, and the rest of the game does.
                    if (same.Count == 0 ? !elsewhere.Has(copy.Name, copy.Bank) : solid == 0) continue;
                    if (same.Count > 0 && solid != same.Count)
                        throw new ImportException($"only some of the map's placements of {copy.Name} have baked "
                            + "collision, so whether a new one needs it cannot be told");
                }
                path = Covering(BakedCollision.Files(dump, copy.Bank).ToList(), copy.To.Translate);
                if (!originals.TryGetValue(path, out var original))
                    originals.Add(path, original = CompoundFile.Parse(dump.Read(path)));
                var bodies = Copied(original, actors, copy,
                    copy.Source is { } from ? maps.Actors(from.Bank) : null);
                if (!growing.TryGetValue(path, out var target))
                    growing.Add(path, target = (CompoundFile.Parse(files.GetValueOrDefault(path) ?? dump.Read(path)), []));
                bool taken = bodies is null;
                target.File.Add(copy.Hash, copy.SrtHash, bodies ?? Bring(target.File, elsewhere, maps, copy));
                target.Copies.Add(copy);
                if (taken) brought.Add(copy);
            }
            catch (Exception exc) when (exc is ImportException or ArgumentException or IndexOutOfRangeException
                or OverflowException)
            {
                failed.Add((copy, path.Length == 0 ? exc.Message : $"{path}: {exc.Message}"));
            }
        }
        var done = new List<CollisionCopy>();
        foreach (var (path, (file, added)) in growing)
        {
            if (added.Count == 0) continue;
            try
            {
                var written = file.Write();
                // What was written has to read back as strictly as the game's own file did.
                CompoundFile.Parse(written);
                files[path] = written;
                done.AddRange(added);
            }
            catch (Exception exc) when (exc is ImportException or ArgumentException or IndexOutOfRangeException
                or OverflowException)
            {
                failed.AddRange(added.Select(copy => (copy, $"{path}: {exc.Message}")));
            }
        }
        return new BakedChanges([.. files.Select(file => (file.Key, dump.Pack(file.Key, file.Value)))], moved,
            moveFailed, done, failed)
        { Brought = [.. brought.Where(done.Contains)] };
    }

    /// <summary>
    /// The bodies a new placement gets from a placement like it in the file, at its own place. Null when the file has
    /// none to copy.
    /// </summary>
    /// <param name="sources">The placements of the copied placement's own file, when it names one.</param>
    static List<CompoundFile.NewBody>? Copied(CompoundFile file, IReadOnlyDictionary<ulong, ActorPlacement> actors,
        CollisionCopy copy, IReadOnlyDictionary<ulong, ActorPlacement>? sources = null)
    {
        ActorPlacement like;
        // The placement copied, when this file holds its collision.
        if (copy.Source is { } source && actors.TryGetValue(source.Hash, out var own) && own.Gyaml == copy.Name
            && file.BodiesOf(source.Hash).Count > 0)
        {
            like = own;
        }
        else if (copy.Source is { } gone && !actors.ContainsKey(gone.Hash)
            && sources?.GetValueOrDefault(gone.Hash) is { } game && game.Gyaml == copy.Name
            && file.BodiesOf(gone.Hash) is { Count: > 0 } held)
        {
            // A blank map's file is its source's, with the bodies of the placements it took out sunk below the map
            // (NewMapSource.Depth): a piece of that source map placed in it again takes those bodies, from where they
            // were sunk. A nested compound cannot be brought from another map's file (docs/formats/collision-edits.md).
            var at = CollisionPose.Of(game);
            var sunk = at with { Translate = [at.Translate[0], at.Translate[1] - NewMapSource.Depth, at.Translate[2]] };
            var pose = AtPose(held, at) ? at : AtPose(held, sunk) ? sunk : null;
            if (pose is null)
                throw new ImportException($"the collision of 0x{gone.Hash.ToString("x16", CultureInfo.InvariantCulture)} "
                    + "in this file is not where its placement is, so it cannot be copied");
            if (file.Grouped(gone.Hash))
                throw new ImportException($"the collision to copy, of 0x{gone.Hash.ToString("x16", CultureInfo.InvariantCulture)}, "
                    + "belongs to a group of placements");
            return Placed(held, pose, copy.To);
        }
        else
        {
            // Else one of the same actor, as long as they all have the same collision.
            var same = actors.Values.Where(actor => actor.Gyaml == copy.Name && file.BodiesOf(actor.Hash).Count > 0)
                .OrderBy(actor => actor.Hash).ToList();
            if (same.Count == 0) return null;
            var kinds = same.Select(actor => string.Join('|', file.BodiesOf(actor.Hash).Select(body => body.Kind)))
                .Distinct().Count();
            if (kinds != 1 || same.Any(actor => !AtPose(file.BodiesOf(actor.Hash), CollisionPose.Of(actor))))
                throw new ImportException($"the placements of {copy.Name} here do not all have the same collision");
            like = same[0];
        }
        if (file.Grouped(like.Hash))
            throw new ImportException($"the collision to copy, of 0x{like.Hash.ToString("x16", CultureInfo.InvariantCulture)}, "
                + "belongs to a group of placements");
        return Placed(file.BodiesOf(like.Hash), CollisionPose.Of(like), copy.To);
    }

    /// <summary>
    /// The bodies brought into <paramref name="target"/> from where the game places the actor: from the placement
    /// copied, or else from the first of the game's placements of it whose collision can be brought.
    /// </summary>
    static List<CompoundFile.NewBody> Bring(CompoundFile target, BakedActors elsewhere, Maps maps, CollisionCopy copy)
    {
        string why = "no placement of it with collision was found to take it from";
        var donors = copy.Source is { } source
            ? maps.Actors(source.Bank).TryGetValue(source.Hash, out var copied) && copied.Gyaml == copy.Name
                ? [(source.Bank, copied)] : []
            : elsewhere.Places(copy.Name, copy.Bank);
        foreach (var (bank, actor) in donors)
        {
            try
            {
                if (elsewhere.FileOf(bank, actor, all: copy.Source is not null) is not { } file) continue;
                var bodies = file.BodiesOf(actor.Hash);
                if (file.Grouped(actor.Hash))
                    throw new ImportException("its collision belongs to a group of placements");
                var from = CollisionPose.Of(actor);
                // For an actor placed anew, only collision that stands where its actor does is known to be its own.
                if (copy.Source is null && !AtPose(bodies, from))
                    throw new ImportException("the collision of the game's placements does not stand where they do");
                return Placed(target.Import(file, bodies), from, copy.To);
            }
            catch (ImportException ex)
            {
                why = ex.Message;
            }
        }
        throw new ImportException($"{copy.Name} has no collision in this file to copy, and bringing it from another "
            + $"map failed: {why}");
    }

    /// <summary>Bodies carried from where one placement stands to where another does.</summary>
    static List<CompoundFile.NewBody> Placed(IReadOnlyList<CompoundFile.Body> bodies, CollisionPose from,
        CollisionPose to)
    {
        return bodies.Select(body =>
        {
            var instance = new BakedCollisionMove.Instance(0, 0, body.Quat, body.Position, body.Scale, 0, null, false);
            var (position, quat, scale) = BakedCollisionMove.Moved(instance, from, to);
            var delta = BindPose.Multiply(BakedCollisionMove.Matrix(position, quat, scale),
                BindPose.Invert(BakedCollisionMove.Matrix(body.Position, body.Quat, body.Scale)));
            // The box around the old box's corners, where the new transform puts them.
            var corners = (from x in new[] { body.Min[0], body.Max[0] }
                           from y in new[] { body.Min[1], body.Max[1] }
                           from z in new[] { body.Min[2], body.Max[2] }
                           select BindPose.Apply(delta, x, y, z)).ToArray();
            float[] min = [(float)corners.Min(c => c.X), (float)corners.Min(c => c.Y), (float)corners.Min(c => c.Z)];
            float[] max = [(float)corners.Max(c => c.X), (float)corners.Max(c => c.Y), (float)corners.Max(c => c.Z)];
            return new CompoundFile.NewBody(body, quat, position, scale, min, max);
        }).ToList();
    }

    /// <summary>Whether every instance stands where its actor does.</summary>
    static bool AtPose(IReadOnlyList<CompoundFile.Body> bodies, CollisionPose pose)
    {
        var turn = BindPose.Euler(pose.Rotate[0], pose.Rotate[1], pose.Rotate[2]);
        return bodies.All(body => BakedCollisionMove.Close(body.Position, pose.Translate, 1e-3)
            && BakedCollisionMove.Close(body.Scale, pose.Scale, 1e-3)
            && BakedCollisionMove.SameTurn(body.Quat, [turn.X, turn.Y, turn.Z, turn.W]));
    }

    /// <summary>
    /// The file whose part of the map a position is in. A map with several has a square grid of them, centred on the
    /// origin; a position past its edge belongs to the file at the edge.
    /// </summary>
    internal static string Covering(IReadOnlyList<string> files, double[] position)
    {
        if (files.Count == 0) throw new ImportException("its map has no baked collision file");
        var tiles = new Dictionary<(int X, int Z), string>();
        foreach (string path in files)
        {
            var match = Regex.Match(path[(path.LastIndexOf('/') + 1)..], @"_X(\d{1,3})_Z(\d{1,3})\.");
            if (match.Success)
                tiles.TryAdd((int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                    int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)), path);
        }
        if (tiles.Count == 0 && files.Count == 1) return files[0];
        int width = tiles.Count == 0 ? 0 : tiles.Keys.Max(key => key.X) + 1;
        int depth = tiles.Count == 0 ? 0 : tiles.Keys.Max(key => key.Z) + 1;
        if (tiles.Count != files.Count || tiles.Count != width * depth)
            throw new ImportException("which of the map's collision files covers a place is not known here");
        if (!position.All(double.IsFinite)) throw new ImportException("a position is not a number");
        int Part(double at, int count) => (int)Math.Clamp(Math.Floor(at / TileWidth + count / 2.0), 0, count - 1);
        return tiles[(Part(position[0], width), Part(position[2], depth))];
    }

    /// <summary>The placements of maps, and which have collision, each read once.</summary>
    internal sealed class Maps(DumpFolder dump)
    {
        readonly Dictionary<string, Dictionary<ulong, ActorPlacement>> _actors = new(StringComparer.Ordinal);
        readonly Dictionary<string, HashSet<ulong>> _solid = new(StringComparer.Ordinal);

        /// <summary>The placements of a placement file's map and age, by hash: its static and dynamic files.</summary>
        public Dictionary<ulong, ActorPlacement> Actors(string bank)
        {
            if (_actors.TryGetValue(bank, out var found)) return found;
            found = [];
            foreach (var (path, kind) in FieldLoader.PlacementSources(dump, bank))
                foreach (var actor in ActorList.Read(dump.ReadByml(path), kind))
                    if (actor.Hash != 0) found.TryAdd(actor.Hash, actor);
            _actors.Add(bank, found);
            return found;
        }

        public HashSet<ulong> Solid(string bank)
        {
            if (!_solid.TryGetValue(bank, out var found))
                _solid.Add(bank, found = BakedCollision.Placements(dump, bank));
            return found;
        }
    }
}
