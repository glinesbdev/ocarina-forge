using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What the game has of Link and his tunics, for the rows that change it: the pictures of each model, how its cloth looks in the game,
/// and which other models he can have. It takes seconds to read, so the editor goes on meanwhile: who asks gets null at first, and the
/// rows are read again as soon as there is an answer. Kept for the session.
/// </summary>
internal static class LinkGame
{
    /// <summary>The longest side of a picture in a row.</summary>
    const int Edge = 128;

    /// <param name="Textures">The colour pictures of a part's models, the cloth first.</param>
    /// <param name="Cloth">The mean of each that is cloth.</param>
    internal sealed record Found(IReadOnlyList<string> Textures, IReadOnlyDictionary<string, Color> Cloth)
    {
        /// <summary>The pictures, small. They come a while after the rest. What is not in it is not to be shown, or not yet.</summary>
        public Dictionary<string, Texture2D> Pictures { get; } = new(StringComparer.Ordinal);
    }

    static readonly Dictionary<(string Dump, string Part), Found?> Known = [];
    static readonly Dictionary<string, IReadOnlyList<LinkModel>?> Models = [];
    static CancellationTokenSource s_stop = new();

    /// <summary>What a part of the file for Link has in the game, or null while it is read.</summary>
    public static Found? Of(DumpFolder dump, LinkPart part)
    {
        if (Known.TryGetValue((dump.Root, part.Key), out var found)) return found;
        Known[(dump.Root, part.Key)] = null;
        Read(dump, part);
        return null;
    }

    /// <summary>The game's other models a part can have, or null while they are looked for. The first time it takes half a minute.</summary>
    public static IReadOnlyList<LinkModel>? WearableOf(DumpFolder dump, LinkPart part, string project)
    {
        if (!part.Model) return [];
        if (Models.TryGetValue(dump.Root, out var found)) return found;
        Models[dump.Root] = null;
        Search(dump, part, project);
        return null;
    }

    static async void Read(DumpFolder dump, LinkPart part)
    {
        var stop = s_stop.Token;
        var nothing = new Found([], new Dictionary<string, Color>());
        try
        {
            var found = await Task.Run(() =>
            {
                var textures = LinkLooks.Textures(dump, part);
                var cloth = new Dictionary<string, Color>(StringComparer.Ordinal);
                foreach (string texture in textures.Where(ClothPicture.Is))
                {
                    stop.ThrowIfCancellationRequested();
                    if (ClothPicture.Mean(dump, texture) is { } mean) cloth[texture] = Color.Color8(mean.R, mean.G, mean.B);
                }
                return new Found(textures, cloth);
            }, stop);
            if (stop.IsCancellationRequested) return;
            Known[(dump.Root, part.Key)] = found;
            Again();
            foreach (string texture in found.Textures)
            {
                var small = await Task.Run(() => Small(dump, texture), stop);
                if (stop.IsCancellationRequested) return;
                if (small is null) continue;
                found.Pictures[texture] = Shown(small);
                found.Pictures[texture].ResourceName = texture;
            }
            if (found.Pictures.Count > 0) Again();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            GD.PushWarning($"{part.Label} could not be read from the dump: {ex.Message}");
            Known[(dump.Root, part.Key)] = nothing;
            Again();
        }
    }

    static async void Search(DumpFolder dump, LinkPart part, string project)
    {
        var stop = s_stop.Token;
        IReadOnlyList<LinkModel> found = [];
        try { found = await Task.Run(() => LinkLooks.Wearable(dump, part, project, stop), stop); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The game's other models for {part.Label} could not be looked for: {ex.Message}");
        }
        if (stop.IsCancellationRequested) return;
        Models[dump.Root] = found;
        Again();
    }

    static GameIcon? Small(DumpFolder dump, string texture)
    {
        if (ClothPicture.Game(dump, texture) is not { } picture) return null;
        double by = Math.Min(1, (double)Edge / Math.Max(picture.Width, picture.Height));
        int width = Math.Max((int)(picture.Width * by), 1), height = Math.Max((int)(picture.Height * by), 1);
        byte[] rgba = (byte[])picture.Rgba.Clone();
        // (the game keeps other things in the alpha of cloth and hair, and a picture to choose is to be seen)
        for (int at = 3; at < rgba.Length; at += 4) rgba[at] = 255;
        return new GameIcon(texture, width, height, PngImage.Shrunk(rgba, picture.Width, picture.Height, width, height));
    }

    static ImageTexture Shown(GameIcon picture)
    {
        using var image = Image.CreateFromData(picture.Width, picture.Height, false, Image.Format.Rgba8, picture.Rgba);
        return ImageTexture.CreateFromImage(image);
    }

    static readonly Dictionary<string, (ImageTexture Texture, string Of)> Thumbs = new(StringComparer.Ordinal);

    /// <summary>A small picture for the end of a row, which changes where it is when <paramref name="of"/> does. (Godot draws none for a picture it edits.)</summary>
    /// <param name="key">The row.</param>
    /// <param name="of">What it is a picture of.</param>
    public static ImageTexture Thumb(string key, string of, Func<Image?> image)
    {
        if (!Thumbs.TryGetValue(key, out var thumb)) thumb = (new ImageTexture(), "");
        if (thumb.Of != of && image() is { } shown)
        {
            using (shown)
            {
                if (shown.GetWidth() > Edge || shown.GetHeight() > Edge) shown.Resize(Edge, Edge);
                thumb.Texture.SetImage(shown);
            }
            thumb.Of = of;
        }
        return (Thumbs[key] = thumb).Texture;
    }

    /// <summary>Saves the game's own picture as a PNG outside the project, to paint over. Returns its path.</summary>
    public static string Save(DumpFolder dump, string texture)
    {
        if (ClothPicture.Game(dump, texture) is not { } picture) throw new InvalidOperationException($"The game's picture {texture} cannot be read from the dump.");
        string file = Path.Combine(Path.GetTempPath(), $"forge-link-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(file, PngImage.Encode(picture.Rgba, picture.Width, picture.Height));
        return file;
    }

    /// <summary>The rows that are open show what is known now.</summary>
    static void Again()
    {
        if (ModFileWatch.Current is not { } watch) return;
        foreach (var rows in ModFileWatch.Users(watch).OfType<FieldsPanel>()) rows.Later();
    }

    /// <summary>The add-on goes, or its code is built anew: nothing is read on.</summary>
    public static void Stop()
    {
        s_stop.Cancel();
        s_stop = new CancellationTokenSource();
        foreach (var open in Known.Where(part => part.Value is null).Select(part => part.Key).ToList()) Known.Remove(open);
        foreach (string open in Models.Where(dump => dump.Value is null).Select(dump => dump.Key).ToList()) Models.Remove(open);
    }
}

/// <summary>The rows for the colour and the pictures of what Link wears, in the file for him and in a tunic of the author's own.</summary>
/// <param name="Folder">Where the pictures are, below the project's folder.</param>
/// <param name="Colours">The colours the author chose.</param>
/// <param name="Skin">The author's pictures: a texture's name, and the file's in the folder.</param>
/// <param name="SetColour">Gives a texture a colour, or the game's picture again.</param>
/// <param name="SetPicture">Takes a PNG in place of a texture, and whether it is the game's own to paint over.</param>
/// <param name="DropPicture">Has the game's picture again.</param>
internal sealed record ClothRows(DumpFolder Dump, LinkPart Part, string Folder, IReadOnlyDictionary<string, string> Colours, IReadOnlyDictionary<string, string> Skin,
    Action<string, string?> SetColour, Action<string, string, bool> SetPicture, Action<string> DropPicture)
{
    /// <summary>What a plain colour takes away of the game's picture.</summary>
    string Loses => Part == LinkLooks.Goron ? " The game's picture has golden borders shaped like flames and a tan lining. A plain colour has neither."
        : Part == LinkLooks.Zora ? " The game's picture has scales, with a dark wavy hem. A plain colour has neither." : "";

    public IEnumerable<InspectorField> Colour(string section, LinkGame.Found game)
    {
        bool tunic = Part == LinkLooks.Goron || Part == LinkLooks.Zora;
        foreach (string texture in game.Textures.Where(ClothPicture.Is))
        {
            bool shorts = ClothPicture.IsShorts(texture);
            string label = shorts ? "Shorts" : tunic ? "Colour" : "Clothes";
            string tip = shorts ? "The colour of the shorts under his tunic, which are seen from below only, and of the cap that hangs beside him as Navi wakes him." : tunic ? "The colour of its cloth." + Loses : "The colour of his tunic and his cap.";
            var was = game.Cloth.GetValueOrDefault(texture, Colors.Gray);
            var mine = Colours.TryGetValue(texture, out string? set) && ClothPicture.Parse(set) is { } rgb ? Color.Color8(rgb.R, rgb.G, rgb.B) : (Color?)null;
            yield return new InspectorField(section, "colour_" + ProjectPaths.Safe(texture), label, $"{tip} Until you choose one it is as in the game, and what is shown is the mean of the game's picture. It is the texture {texture}.")
            {
                Type = Variant.Type.Color, Hint = PropertyHint.ColorNoAlpha,
                Get = () => mine ?? was,
                Set = value => { var to = value.AsColor(); SetColour(texture, ClothPicture.Text((byte)to.R8, (byte)to.G8, (byte)to.B8)); },
                Revert = () => SetColour(texture, null),
                Changed = () => mine is not null,
            };
            if (Skin.ContainsKey(texture))
                yield return new InspectorField(section, "painted_" + ProjectPaths.Safe(texture), "", "") { Note = $"{label}: it has a picture of yours, below. A colour chosen here takes the picture's place." };
        }
    }

    public IEnumerable<InspectorField> Pictures(string section, LinkGame.Found game)
    {
        foreach (string texture in game.Textures)
            yield return new InspectorField(section, ProjectPaths.Safe(texture), PictureWords.Row(texture), $"The picture {texture} of the model. Give it a PNG of yours: it is copied into {Folder}."
                + (ClothPicture.Is(texture) ? " It takes the place of a colour chosen above." : ""))
            {
                Type = Variant.Type.Object, Hint = PropertyHint.ResourceType, HintText = nameof(Texture2D),
                Get = () => (Skin.TryGetValue(texture, out string? file) ? OwnActorMaker.Picture($"res://{Folder}/{file}") : game.Pictures.GetValueOrDefault(texture)) is { } picture ? Variant.From(picture) : default,
                Set = value => Take(texture, Png(value), false),
                Revert = () => DropPicture(texture),
                Changed = () => Skin.ContainsKey(texture),
                Beside = Small(texture, game),
            };
        if (game.Textures.Where(name => !Skin.ContainsKey(name) && game.Pictures.ContainsKey(name)).ToList() is { Count: > 0 } left)
            yield return new InspectorField(section, "paint_over", "Paint over the game's picture", $"Saves the game's picture as a PNG in {Folder}, to paint over in a program of yours. "
                + "It is your game's: a mod with it, even painted over, is not to share, and left unchanged it is left out.")
            {
                Menu = [.. left.Select(PictureWords.Row)],
                Press = row =>
                {
                    string texture = left.First(name => PictureWords.Row(name) == row), png = LinkGame.Save(Dump, texture);
                    try { Take(texture, png, true); }
                    finally { System.IO.File.Delete(png); }
                },
            };
    }

    Func<Control>? Small(string texture, LinkGame.Found game)
    {
        string key = $"{Folder}/{texture}";
        ImageTexture? small = null;
        if (Skin.TryGetValue(texture, out string? name))
        {
            string file = ProjectSettings.GlobalizePath($"res://{Folder}/{name}");
            if (System.IO.File.Exists(file))
                small = LinkGame.Thumb(key, $"{file} {System.IO.File.GetLastWriteTimeUtc(file).Ticks}", () =>
                {
                    var image = new Image();
                    return image.LoadPngFromBuffer(System.IO.File.ReadAllBytes(file)) == Error.Ok ? image : null;
                });
        }
        else if (game.Pictures.TryGetValue(texture, out var picture)) small = LinkGame.Thumb(key, texture, picture.GetImage);
        return small is null ? null : () => new TextureRect
        {
            Name = "Small", Texture = small, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(ForgeUi.Px(28), ForgeUi.Px(28)),
        };
    }

    void Take(string texture, string png, bool fromGame)
    {
        SetPicture(texture, png, fromGame);
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
    }

    static string Png(Variant value) => value.As<Texture2D>()?.ResourcePath is { } path && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        ? ProjectSettings.GlobalizePath(path) : throw new InvalidOperationException("Give it a PNG file of your project.");
}
