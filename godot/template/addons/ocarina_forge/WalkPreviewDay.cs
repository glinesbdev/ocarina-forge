using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The preview of days: a stand-in of each character where its day has it at an hour, doing what it does there, and the ways
/// between its places. How long a way takes is not shown: in the game a character sets off at the hour, and is there when it is.
/// </summary>
internal sealed partial class WalkPreview
{
    sealed record Daily(Walker Walker, IReadOnlyList<DayPart> Parts, WalkingBody? Body, float RunSpeed, string? Running);

    readonly List<Daily> _daily = [];

    /// <summary>It shows days, at the hour of <see cref="ShowHour"/>.</summary>
    public bool Days { get; private set; }

    /// <summary>What was still being read when it was made: the walking ground, without which ways are straight lines, and the animations of characters.</summary>
    readonly List<Func<bool>> _unread = [];

    /// <summary>All of that has been read, so it can be shown anew.</summary>
    public bool Arrived => _unread.Count > 0 && !_unread.Any(reading => reading());

    /// <summary>A few words of a character's day at an hour, for the Inspector.</summary>
    public string Now { get; private set; } = "";

    /// <param name="selected">The characters to show. With none of them one that has a day, every one of the scene that has.</param>
    /// <param name="other">The day to show: the usual one with -1, or one of the others.</param>
    public static WalkPreview StartDays(string projectDir, Node scene, IReadOnlyList<Node> selected, int other, int minutes)
    {
        var maps = ActorMaps.Open(projectDir);
        var preview = new WalkPreview { Scene = scene, Days = true };
        var with = new PlacedInScene(scene).All.OfType<Node3D>().Where(actor => !KeptDay.Read(actor).Empty).ToList();
        if (with.Any(selected.Contains)) with = [.. with.Where(selected.Contains)];
        MapNavigation? ground = null;
        if (with.Count > 0 && ActorMaps.Banc(projectDir, scene) is { } banc)
        {
            ground = DayFacts.Ground(projectDir, banc, out bool reading);
            if (reading) preview._unread.Add(() => { DayFacts.Ground(projectDir, banc, out bool still); return still; });
        }
        int shown = 0;
        foreach (var actor in with)
        {
            var day = KeptDay.Read(actor).InMap(actor, scene, maps.Rail);
            var parts = other >= 0 && other < day.Others.Count ? day.Others[other].Parts : day.Parts.Count > 0 ? day.Parts : [];
            // One that has only other days keeps the game's until then.
            if (parts.Count == 0) continue;
            preview.AddDay(actor, maps.Placement(actor)?.Gyaml ?? OwnFrom(projectDir, actor), projectDir, maps.Dump, parts, ground, Color.FromHsv(shown++ * 0.61f % 1, 0.85f, 1));
        }
        preview.Report = shown == 0
            ? with.Count > 0 ? "The usual day here is the game's, which this does not show." : "No character of this scene has a day. Select one and add its parts in the Inspector, under Day."
            : $"Where {(shown == 1 ? preview._daily[0].Walker.Body.Name.ToString()["Walking_".Length..] : $"{shown} characters")} would be at each hour. How long the ways take is not shown.";
        scene.AddChild(preview._holder);
        preview.ShowHour(minutes);
        return preview;
    }

    static string OwnFrom(string projectDir, Node actor)
    {
        try { if (OwnActors.IdOf(actor.SceneFilePath) is { } id) return OwnActors.Read(projectDir, id).From; }
        // (its own scene says what is wrong with it)
        catch (InvalidDataException) { }
        return actor.SceneFilePath.GetFile().GetBaseName();
    }

    void AddDay(Node3D actor, string gyaml, string projectDir, DumpFolder dump, IReadOnlyList<DayPart> parts, MapNavigation? ground, Color color)
    {
        var walker = Stand(actor, "", out _);
        float speed = 0;
        string? running = walker.Player is { } player && Find(player, ["Def_Move_Run", "Move_Run"]) is { } run ? Copy(player, run, "run", out speed) : null;
        _daily.Add(new Daily(walker, parts, DayFacts.Of(projectDir, dump, gyaml, out bool reading)?.Body, speed * walker.Scale.Z, running));
        if (reading) _unread.Add(() => { DayFacts.Of(projectDir, dump, gyaml, out bool still); return still; });
        var order = CharacterDay.InOrder(parts);
        var drawn = new HashSet<string>(StringComparer.Ordinal);
        for (int at = 0; at < order.Count; at++)
        {
            var part = order[at].Part;
            if (part.Rail is { } rail && drawn.Add(rail.Name)) Draw(new Line(rail.Name, null, rail.Points, rail.Closed, "Guide"), color);
            if (part.Spot is { } spot)
                _holder.AddChild(Sign(part.From is { } from ? $"{CharacterDay.Clock(from)} {spot.Name}" : spot.Name, Vector(spot.Position), color));
            if (order.Count < 2 || part.AtOnce || Start(order[(at + order.Count - 1) % order.Count].Part) is not { } before || Start(part) is not { } there) continue;
            Way(before, there, ground, color);
        }

        static float[]? Start(DayPart part) => part.Spot?.Position ?? part.Rail?.Points[0].Position;
    }

    /// <summary>The way from one place to another over the walking ground, or a straight line where there is none.</summary>
    void Way(float[] from, float[] to, MapNavigation? ground, Color color)
    {
        IReadOnlyList<Vector3> corners = ground?.At(Spot(from)) is { } first && ground.At(Spot(to)) is { } last && ground.Between(first, last) is { } way
            ? [Vector(from), .. way.Points.Select(point => new Vector3((float)point.X, (float)point.Y, (float)point.Z)), Vector(to)] : [Vector(from), Vector(to)];
        var mesh = new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip, new StandardMaterial3D
            { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = color.Lerp(Colors.White, 0.4f), NoDepthTest = true });
        foreach (var corner in corners) mesh.SurfaceAddVertex(corner + Vector3.Up * 0.08f);
        mesh.SurfaceEnd();
        _holder.AddChild(new MeshInstance3D { Name = "Way", Mesh = mesh });

        static Vec3 Spot(float[] at) => new(at[0], at[1], at[2]);
    }

    static Label3D Sign(string text, Vector3 at, Color color) => new()
    {
        Text = text, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, Position = at + Vector3.Up * 0.4f, PixelSize = 0.003f,
        Modulate = color, OutlineSize = 8,
    };

    static Vector3 Vector(float[] at) => new(at[0], at[1], at[2]);

    /// <summary>Puts each stand-in where its day has it at an hour. One on its rail sets off from its first point.</summary>
    public void ShowHour(int minutes)
    {
        _seconds = 0;
        var said = new List<string>();
        string absent = _unread.Count > 0 ? "" : " (this project has no such animation of it, so it stands)";
        foreach (var (walker, parts, body, runs, running) in _daily)
        {
            var part = parts[CharacterDay.At(parts, minutes)];
            walker.Doing = null;
            walker.Body.Visible = part.Spot is not null || part.Rail is not null;
            if (part.Rail is { } rail)
            {
                bool fast = part.Runs && running is not null;
                float speed = fast ? runs : walker.Speed;
                (walker.Walk, walker.Points) = (new RailWalk(rail.Points, rail.Closed, speed > 0.01f ? speed : UnknownSpeed), rail.Points);
                walker.Walking = fast ? running : walker.Player is not null && walker.Player.HasAnimation("forge_preview/walk") ? "forge_preview/walk" : null;
            }
            else if (part.Spot is { } spot)
            {
                walker.Walk = null;
                walker.Place = new Transform3D(Basis.FromEuler(new Vector3(0, Mathf.DegToRad(spot.Face), 0)).ScaledLocal(walker.Scale), Vector(spot.Position));
                walker.Doing = Held(walker, part.Animation, body);
            }
            said.Add(CharacterDay.Words(part) + (part.Animation.Length > 0 && walker.Doing is null && part.Spot is not null ? absent : ""));
        }
        Now = said.Count == 1 ? said[0] : "";
        Advance(0);
    }

    /// <summary>What a character does at a place, of the animations its model has here, or null.</summary>
    static string? Held(Walker walker, string name, WalkingBody? body)
    {
        if (name.Length == 0 || walker.Player is null) return null;
        string clip = body?.Animations.FirstOrDefault(item => item.Name == name)?.Clip ?? name;
        string added = $"forge_preview/{clip}";
        if (walker.Player.HasAnimation(added)) return added;
        return Find(walker.Player, [clip, name]) is { } found ? Copy(walker.Player, found, clip, out _) : null;
    }
}
