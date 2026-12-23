using System.Globalization;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Shows in the editor which rails the actors of a scene follow, and walks a stand-in along each: for every actor
/// linked to a rail in the editor, and for those the game's own schedules walk. The stand-ins and lines have no owner,
/// so they are never saved or exported, and the actors themselves are not moved.
/// </summary>
internal sealed class WalkPreview
{
    /// <summary>The speed shown when an actor's walk animation does not move it.</summary>
    const float UnknownSpeed = 1;

    sealed class Walker
    {
        public required Node3D Body;
        public required RailWalk Walk;
        public required IReadOnlyList<RailPoint> Points;
        public AnimationPlayer? Player;
        public string? Walking, Standing, Playing;
        public Vector3 Scale;
    }

    sealed record Line(string Name, Node3D? Node, IReadOnlyList<RailPoint> Points, bool Closed, string Kind);

    readonly Node3D _holder = new() { Name = "ForgeWalkPreview" };
    readonly List<Walker> _walkers = [];
    float _seconds;

    public Node Scene { get; private set; } = null!;
    public string Report { get; private set; } = "";
    public int Walkers => _walkers.Count;

    public bool Alive => GodotObject.IsInstanceValid(_holder) && GodotObject.IsInstanceValid(Scene)
        && _holder.GetParent() == Scene;

    /// <param name="selected">
    /// The actors to show, or the rails whose followers to show. With neither selected, every actor that follows one.
    /// </param>
    public static WalkPreview Start(string projectDir, Node scene, Node[] selected)
    {
        var maps = ActorMaps.Open(projectDir);
        var preview = new WalkPreview { Scene = scene };
        var actors = new List<Node3D>();
        var paths = new List<Path3D>();
        Collect(scene);
        var chosen = selected.OfType<Node3D>().Where(MapEditDock.IsActor).ToHashSet();
        var rails = selected.OfType<Path3D>().ToHashSet();

        var lines = new List<string>();
        var drawn = new HashSet<string>(StringComparer.Ordinal);
        int quiet = 0;
        foreach (var actor in actors)
        {
            if (chosen.Count > 0 && !chosen.Contains(actor)) continue;
            bool linked = actor.HasMeta(MapEdits.RailMeta);
            if (Rail(actor) is not { } line)
            {
                if (linked && rails.Count == 0)
                    lines.Add($"{actor.Name}: its {MapEdits.RailMeta} does not lead to a rail with two or more "
                        + "points. Select it and the rail, then press \"Follow the selected rail\" again.");
                continue;
            }
            if (rails.Count > 0 && (line.Node is not Path3D shown || !rails.Contains(shown))
                && !rails.Any(rail => Same(rail, line))) continue;
            var placement = maps.Placement(actor);
            string gyaml = placement?.Gyaml ?? actor.SceneFilePath.GetFile().GetBaseName();
            var schedule = maps.Schedules.Read(gyaml);
            if (line.Points.Count < 2) continue;
            var color = Color.FromHsv(drawn.Count * 0.61f % 1, 0.85f, 1);
            // Two rails can share a name, so a rail of the scene is told apart by its node.
            if (drawn.Add(line.Node?.GetInstanceId().ToString(CultureInfo.InvariantCulture) ?? line.Name))
                preview.Draw(line, color);
            // A link made here is walked whatever the game would do with it, and the report says what that is.
            if (linked || schedule.Walking is RailWalking.Usually or RailWalking.Sometimes)
            {
                string note = schedule.Walking switch
                {
                    RailWalking.Sometimes => " Only at some hours or in some story states.",
                    RailWalking.Never => " Preview only: in the game it stays where it is, because its schedule never "
                        + "walks a rail. " + maps.Schedules.HowToWalk(gyaml),
                    RailWalking.NoSchedule => " It has no schedule, so whether it moves in the game is up to its own "
                        + "behaviour, which is not read.",
                    _ => "",
                };
                if (linked && placement?.Source is { } bank && !bank.Contains("_Static", StringComparison.Ordinal))
                    note += " The link is not exported: only actors of the map's static file can follow a rail.";
                lines.Add(preview.Add(actor, line, schedule) + note);
            }
            else if (schedule.Walking == RailWalking.Never)
                lines.Add($"{actor.Name} names {line.Name}, but its schedule never walks a rail. The line is shown.");
            else quiet++;
        }
        if (quiet > 0)
            lines.Add($"{quiet} more follow a rail with no schedule, such as moving objects and enemies. Their "
                + "movement is not read, so only their lines are shown.");
        if (lines.Count == 0)
            lines.Add(chosen.Count > 0 ? "The selected actors follow no rail."
                : rails.Count > 0 ? "No actor of this scene follows the selected rail." : "No actor of this scene "
                    + "follows a rail.");
        const int most = 14;
        preview.Report = string.Join("\n", lines.Take(most))
            + (lines.Count > most ? $"\nAnd {lines.Count - most} more. Select actors or a rail to see theirs." : "");
        scene.AddChild(preview._holder);
        preview.Advance(0);
        return preview;

        void Collect(Node node)
        {
            if (node != scene && node is Node3D spatial && MapEditDock.IsActor(node)) actors.Add(spatial);
            else
            {
                if (node is Path3D path) paths.Add(path);
                foreach (var child in node.GetChildren()) Collect(child);
            }
        }

        // The rail an actor follows: the one chosen here, or else the game's, as edited here when it is shown.
        Line? Rail(Node3D actor)
        {
            if (actor.HasMeta(MapEdits.RailMeta))
            {
                var value = actor.GetMeta(MapEdits.RailMeta);
                string to = value.VariantType == Variant.Type.Array && value.AsGodotArray().Count > 0
                    ? value.AsGodotArray()[0].AsString() : value.AsString();
                return to.Length > 0 && actor.GetNodeOrNull(new NodePath(to)) is Path3D own ? Shown(own) : null;
            }
            if (maps.Placement(actor) is not { } placement) return null;
            var named = (placement.SourceRecord?.GetValueOrDefault("Rails") as List<object?>)
                ?.OfType<Dictionary<string, object?>>().Select(item => item.GetValueOrDefault("Dst"))
                .OfType<BymlU64>().Select(hash => hash.Value).ToHashSet();
            if (named is not { Count: > 0 }) return null;
            var found = maps.Rails(placement.Source).Where(rail => named.Contains(rail.Hash))
                .OrderBy(rail => rail.Rail.GetValueOrDefault("Gyaml") as string == "Guide" ? 0 : 1)
                .FirstOrDefault();
            if (found.Rail is null) return null;
            var edited = paths.FirstOrDefault(path => Imported(path, placement.Source, found.Hash));
            if (edited is not null) return Shown(edited);
            string kind = found.Rail.GetValueOrDefault("Gyaml") as string ?? "Rail";
            return new Line($"{ProjectPaths.Safe(kind)}_{found.Hash:x}", null, MapRails.Points(found.Rail),
                found.Rail.GetValueOrDefault("IsClosed") is true, kind);
        }

        // A rail node's curve, with the waits of the game's rail it shows.
        Line? Shown(Path3D path)
        {
            if (path.Curve is not { PointCount: >= 2 } curve) return null;
            var transform = Transform3D.Identity;
            for (Node? node = path; node is Node3D spatial && node != scene; node = node.GetParent())
                transform = spatial.Transform * transform;
            var points = new List<RailPoint>();
            for (int i = 0; i < curve.PointCount; i++)
            {
                var at = curve.GetPointPosition(i);
                Vector3 toward = curve.GetPointIn(i), away = curve.GetPointOut(i);
                points.Add(new RailPoint(0, Floats(transform * at),
                    toward.IsZeroApprox() ? null : Floats(transform * (at + toward)),
                    away.IsZeroApprox() ? null : Floats(transform * (at + away))));
            }
            string kind = path.GetMeta(MapEdits.RailKindMeta, "Guide").AsString();
            string bank = path.GetMeta(MapEdits.RailBankMeta, "").AsString();
            if (bank.Length > 0 && ulong.TryParse(path.GetMeta(MapEdits.RailHashMeta, "").AsString(),
                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong hash)
                && maps.Rails(bank).FirstOrDefault(rail => rail.Hash == hash).Rail is { } original)
            {
                points = MapRails.Merge(original, points);
                kind = original.GetValueOrDefault("Gyaml") as string ?? "Rail";
            }
            return new Line(path.Name.ToString(), path, points, curve.Closed, kind);

            static float[] Floats(Vector3 value) => [value.X, value.Y, value.Z];
        }

        static bool Imported(Path3D path, string bank, ulong hash) =>
            path.GetMeta(MapEdits.RailBankMeta, "").AsString() == bank
            && path.GetMeta(MapEdits.RailHashMeta, "").AsString() == $"{hash:x16}";

        // A selected rail also picks out the game's own line of that name, which no node shows.
        static bool Same(Path3D rail, Line line) => line.Node is null && rail.Name.ToString() == line.Name;
    }

    public void Advance(double delta)
    {
        _seconds += (float)delta;
        foreach (var walker in _walkers)
        {
            var state = walker.Walk.At(_seconds);
            var facing = Basis.FromEuler(new Vector3(0, MathF.Atan2(state.DirectionX, state.DirectionZ), 0));
            walker.Body.Transform = new Transform3D(facing.ScaledLocal(walker.Scale),
                new Vector3(state.X, state.Y, state.Z));
            if (walker.Player is null) continue;
            string? clip = state.Waiting
                ? Wait(walker, RailWalk.WaitAnimation(walker.Points[state.WaitingAt])) ?? walker.Standing
                : walker.Walking;
            if (clip != walker.Playing)
            {
                walker.Playing = clip;
                if (clip is null) walker.Player.Stop(keepState: true);
                else walker.Player.Play(clip);
            }
            if (clip is not null) walker.Player.Advance(delta);
        }
    }

    public void Stop()
    {
        _walkers.Clear();
        if (!GodotObject.IsInstanceValid(_holder)) return;
        _holder.GetParent()?.RemoveChild(_holder);
        _holder.QueueFree();
    }

    string Add(Node3D actor, Line line, ActorSchedule schedule)
    {
        var body = ResourceLoader.Load<PackedScene>(actor.SceneFilePath)?.Instantiate<Node3D>()
            ?? throw new InvalidOperationException($"{actor.SceneFilePath} could not be opened.");
        body.Name = $"Walking_{actor.Name}";
        _holder.AddChild(body);
        var scale = actor.Transform.Basis.Scale.Abs();
        var player = body.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>()
            .FirstOrDefault();
        GameClips.Attach(player, actor.SceneFilePath);
        float speed = 0;
        string? walking = null, standing = null, used = null;
        if (player is not null)
        {
            // Time moves only when the preview says so.
            player.Stop();
            player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            string gait = schedule.Gait;
            used = Find(player, gait.Length > 0
                ? [$"Def_Move_{gait}", $"Move_{gait}", $"Def_{gait}", gait, "Def_Move_Walk", "Move_Walk"]
                : ["Def_Move_Walk", "Move_Walk"]);
            if (used is not null)
            {
                walking = Copy(player, used, "walk", out float moved);
                speed = moved * scale.Z;
            }
            if (Find(player, ["Def_Wait", "Wait", "Def_Stand_Wait"]) is { } idle)
                standing = Copy(player, idle, "wait", out _);
        }
        bool known = speed > 0.01f;
        var walk = new RailWalk(line.Points, line.Closed, known ? speed : UnknownSpeed);
        _walkers.Add(new Walker
        {
            Body = body, Walk = walk, Points = line.Points, Player = player, Walking = walking, Standing = standing,
            Scale = scale,
        });
        body.AddChild(new Label3D
        {
            Text = actor.Name, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
            Position = new Vector3(0, 2.2f, 0), PixelSize = 0.004f, OutlineSize = 8,
        });
        int waits = line.Points.Count(point => RailWalk.WaitSeconds(point) > 0);
        return $"{actor.Name} walks {line.Name} ({line.Points.Count} points, {(line.Closed ? "round" : "there and back")}"
            + (waits > 0 ? $", stops at {waits}" : "") + "), "
            + (known ? $"at {speed.ToString("0.##", CultureInfo.InvariantCulture)} m/s from {used}"
                : "at a stand-in speed: its walk animation was not found")
            + "." + (line.Kind != "Guide" ? $" This is a {line.Kind} rail; walkers use Guide rails." : "");
    }

    /// <summary>The stop animation a rail point names, added the first time it is needed.</summary>
    static string? Wait(Walker walker, string? name)
    {
        if (name is null || walker.Player is null) return null;
        string added = $"forge_preview/{name}";
        if (walker.Player.HasAnimation(added)) return added;
        return Find(walker.Player, [name]) is { } found ? Copy(walker.Player, found, name, out _) : null;
    }

    static string? Find(AnimationPlayer player, string[] names)
    {
        var all = player.GetAnimationList().Where(name => !name.StartsWith("forge_preview/", StringComparison.Ordinal))
            .ToArray();
        foreach (string name in names)
            if (all.FirstOrDefault(found => found == name
                    || found.EndsWith("/" + name, StringComparison.Ordinal)) is { } match)
                return match;
        return null;
    }

    /// <summary>
    /// A looping copy of an animation for the stand-in, with the forward movement of its root taken out: the rail
    /// moves the stand-in. <paramref name="speed"/> is that movement a second. The model's animation is not changed.
    /// </summary>
    static string Copy(AnimationPlayer player, string animation, string name, out float speed)
    {
        speed = 0;
        var copy = (Animation)player.GetAnimation(animation).Duplicate(true);
        copy.LoopMode = Animation.LoopModeEnum.Linear;
        for (int track = copy.GetTrackCount() - 1; track >= 0; track--)
        {
            if (copy.TrackGetType(track) != Animation.TrackType.Position3D
                || !copy.TrackGetPath(track).ToString().EndsWith(":Root", StringComparison.Ordinal)) continue;
            int keys = copy.TrackGetKeyCount(track);
            if (keys > 1 && copy.Length > 0)
            {
                var moved = copy.TrackGetKeyValue(track, keys - 1).AsVector3()
                    - copy.TrackGetKeyValue(track, 0).AsVector3();
                speed = new Vector2(moved.X, moved.Z).Length() / (float)copy.Length;
            }
            copy.RemoveTrack(track);
        }
        if (!player.HasAnimationLibrary("forge_preview"))
            player.AddAnimationLibrary("forge_preview", new AnimationLibrary());
        player.GetAnimationLibrary("forge_preview").AddAnimation(name, copy);
        return $"forge_preview/{name}";
    }

    void Draw(Line line, Color color)
    {
        var curve = new Curve3D();
        foreach (var point in line.Points)
        {
            var at = Vector(point.Position);
            curve.AddPoint(at, point.In is null ? Vector3.Zero : Vector(point.In) - at,
                point.Out is null ? Vector3.Zero : Vector(point.Out) - at);
        }
        curve.Closed = line.Closed;
        var mesh = new ImmediateMesh();
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = color, NoDepthTest = true,
        };
        var baked = curve.GetBakedPoints();
        mesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip, material);
        foreach (var point in baked) mesh.SurfaceAddVertex(point + Vector3.Up * 0.05f);
        mesh.SurfaceEnd();
        _holder.AddChild(new MeshInstance3D { Name = $"Line_{line.Name}", Mesh = mesh });
        _holder.AddChild(new Label3D
        {
            Text = line.Name, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
            Position = Vector(line.Points[0].Position) + Vector3.Up * 0.4f, PixelSize = 0.003f, Modulate = color,
            OutlineSize = 8,
        });

        static Vector3 Vector(float[] values) => new(values[0], values[1], values[2]);
    }
}
