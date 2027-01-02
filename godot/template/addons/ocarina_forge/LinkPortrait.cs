using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Link as the file for him has him, drawn by Godot above his rows: the game's model with the author's colours and pictures. The model is
/// read from the dump once a session while the editor goes on, and drawn anew when something changes.
/// </summary>
[Tool]
internal partial class LinkPortrait : Node, ISerializationListener
{
    const int Edge = 384, High = 260;

    /// <summary>A model in a view of its own, and what was drawn of it last.</summary>
    sealed class Figure
    {
        public SubViewport? View;
        /// <summary>The game's picture of each surface's material, by the texture's name.</summary>
        public readonly List<(StandardMaterial3D Material, Texture2D? Game, Color Flat)> Surfaces = [];
        public bool Failed;
    }

    /// <summary>A picture of him in the rows: what is to be seen, and what is.</summary>
    sealed class Picture
    {
        public readonly ImageTexture Texture = new();
        public string Wanted = "", Drawn = "";
        public Func<Task>? Next;
    }

    readonly Dictionary<string, Figure> _figures = new(StringComparer.Ordinal);
    readonly Dictionary<string, Picture> _pictures = new(StringComparer.Ordinal);
    bool _busy;

    static LinkPortrait? Current(Node watch)
    {
        if (watch.GetNodeOrNull("LinkPortrait") is LinkPortrait here && !here.IsQueuedForDeletion()) return here;
        var made = new LinkPortrait { Name = "LinkPortrait" };
        watch.AddChild(made);
        return made;
    }

    /// <summary>What shows a part of the file as it is now. It is drawn soon after, and stays as it is when it is so already.</summary>
    /// <param name="actor">The game's actor whose model he has, or null while that is not known.</param>
    public static Func<Control>? Of(DumpFolder dump, LinkPart part, LinkLook look, string? actor, string project)
    {
        if (ModFileWatch.Current is not { } watch || Current(watch) is not { } all) return null;
        if (!all._pictures.TryGetValue(part.Key, out var picture)) all._pictures[part.Key] = picture = new Picture();
        if (actor is not null)
        {
            string folder = System.IO.Path.Combine(project, LinkLooks.Folder(part));
            var skin = look.Model is null ? look.Skin.ToDictionary(pair => pair.Key, pair => System.IO.Path.Combine(folder, pair.Value)) : [];
            var colours = look.Model is null ? look.Colours : new Dictionary<string, string>();
            string wanted = string.Join('|', [dump.Root, actor, .. colours.Select(pair => $"{pair.Key}={pair.Value}"), .. skin.Select(pair => $"{pair.Key}={pair.Value} {System.IO.File.GetLastWriteTimeUtc(pair.Value).Ticks}")]);
            if (wanted != picture.Wanted)
            {
                picture.Wanted = wanted;
                picture.Next = () => all.Draw(dump, actor, look.Model?.EndsWith("_Dark", StringComparison.Ordinal) == true, colours, skin, picture, wanted);
                all.Go();
            }
        }
        return () => new TextureRect
        {
            Name = "portrait", Texture = picture.Texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(0, ForgeUi.Px(High)), TooltipText = $"{part.Label} as your mod has him, without the game's light.",
        };
    }

    /// <summary>Draws what is wanted, one after the other.</summary>
    async void Go()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            while (_pictures.Values.FirstOrDefault(picture => picture.Next is not null) is { } picture)
            {
                var next = picture.Next!;
                picture.Next = null;
                await next();
                if (!IsInstanceValid(this)) return;
            }
        }
        catch (Exception ex) { GD.PushWarning($"Link could not be drawn: {ex.Message}"); }
        finally { _busy = false; }
    }

    async Task Draw(DumpFolder dump, string actor, bool dark, IReadOnlyDictionary<string, string> colours, IReadOnlyDictionary<string, string> skin, Picture picture, string wanted)
    {
        if (!_figures.TryGetValue(actor, out var figure))
        {
            _figures[actor] = figure = new Figure();
            var (read, hair) = await Task.Run(() => (FieldLoader.LoadActors(dump, [actor], animations: false), ClothPicture.Mean(dump, Hair)));
            if (!IsInstanceValid(this)) return;
            figure.Failed = !Stand(figure, read.Actors.FirstOrDefault(found => found.Placement.Gyaml == actor), hair is { } rgb ? Color.Color8(rgb.R, rgb.G, rgb.B) : null, dark);
        }
        if (figure.Failed || figure.View is not { } view) return;
        var cloth = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        foreach (var (texture, colour) in colours)
            if (ClothPicture.Parse(colour) is { } rgb)
            {
                using var image = Image.CreateFromData(ClothPicture.Side, ClothPicture.Side, false, Image.Format.Rgba8, ClothPicture.Rgba(rgb, 255));
                image.GenerateMipmaps();
                cloth[texture] = ImageTexture.CreateFromImage(image);
            }
        foreach (var (texture, file) in skin)
        {
            using var image = new Image();
            if (!System.IO.File.Exists(file) || image.LoadPngFromBuffer(System.IO.File.ReadAllBytes(file)) != Error.Ok) continue;
            image.GenerateMipmaps();
            cloth[texture] = ImageTexture.CreateFromImage(image);
        }
        foreach (var (material, game, flat) in figure.Surfaces)
            (material.AlbedoTexture, material.AlbedoColor) = cloth.TryGetValue(material.ResourceName, out var mine) ? (mine, Colors.White) : (game, flat);
        view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        if (!IsInstanceValid(this) || !IsInstanceValid(view)) return;
        using var drawn = view.GetTexture().GetImage();
        if (drawn is null || drawn.IsEmpty() || drawn.IsInvisible()) return;
        picture.Texture.SetImage(drawn);
        picture.Drawn = wanted;
    }

    /// <summary>The picture of the grown-up's hair. The dump has none of the young one's, and the game gives the white one of both's eyebrows its colour.</summary>
    const string Hair = "Mt_Hairs_Player_Adult_Alb";

    bool Stand(Figure figure, FieldActor? found, Color? hair, bool dark)
    {
        if (found is null || ProjectEmitter.PreviewModel(found) is not { } model) return false;
        var view = Thumbnails.View(Edge, out var camera);
        view.Msaa3D = Viewport.Msaa.Msaa4X;
        AddChild(view);
        view.AddChild(model);
        if (!Thumbnails.Frame(camera, model))
        {
            view.QueueFree();
            return false;
        }
        foreach (var mesh in model.GetChildren().OfType<MeshInstance3D>())
            if (mesh.MaterialOverride is StandardMaterial3D material)
            {
                bool brow = material.ResourceName.StartsWith("Eyebrow", StringComparison.Ordinal), locks = material.AlbedoTexture is null && material.ResourceName.Contains("Hair", StringComparison.Ordinal);
                var flat = (brow || locks) && hair is { } colour ? colour : material.AlbedoColor;
                // (Dark Link has the pictures of Link, which the game darkens as it draws him)
                if (dark) flat = material.ResourceName.StartsWith("Eye_Player", StringComparison.Ordinal) ? new Color(1, 0.2f, 0.2f) : new Color(0.1f, 0.1f, 0.12f);
                figure.Surfaces.Add((material, material.AlbedoTexture, flat));
            }
        figure.View = view;
        return true;
    }

    /// <summary>A build takes what is known of the views, so they go and are made again when they are asked for.</summary>
    public void OnBeforeSerialize() { }

    public void OnAfterDeserialize() => QueueFree();
}
