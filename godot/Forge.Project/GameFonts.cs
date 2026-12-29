using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's letters in the project: the three faces Longshot writes a mod's texts with, and the two the game has for numbers, read
/// from the player's own dump, so that a screen looks in Godot as it does in the game. A mod never has the files. It says the weight,
/// by which Longshot takes the face from the player's game, and what it has no name for is drawn (<see cref="GameNumbers"/>).
/// </summary>
public static class GameFonts
{
    /// <summary>(Beside what else is of the game's, which a project's <c>.gitignore</c> leaves out.)</summary>
    public const string Folder = "textures/fonts";

    /// <summary>What most texts have, the same but heavier, and what the names of places and the headings have.</summary>
    public const string Text = "ClarimoUDPE-Regular", Strong = "ClarimoUDPE-DemiBold", Title = "CetraDisplayPro-Medium";

    /// <summary>What the game's numbers have, such as those of the rupees and the timers, and the ones that count things, whose digits go below the line.</summary>
    public const string Number = "NinDev-Number", NumberDeco = "NinDev-NumberDeco";

    /// <summary>The two that have nothing but digits and what goes between them.</summary>
    public static readonly IReadOnlyList<string> Numbers = [Number, NumberDeco];

    /// <summary>The faces with their weights, by which Longshot tells them apart (<c>vk_ui.cpp</c>). Those for numbers have the one of the face that is there instead.</summary>
    public static readonly IReadOnlyList<(string Name, int Weight)> Faces = [(Text, 400), (Strong, 600), (Title, 500), (Number, 600), (NumberDeco, 600)];

    public static string FileOf(string name) => $"res://{Folder}/{name}.otf";

    /// <summary>Writes the fonts that are not there. Returns how many it wrote.</summary>
    /// <exception cref="ImportException">The dump's cannot be read.</exception>
    /// <exception cref="IOException">The project's cannot be written.</exception>
    public static int Write(string projectDir, DumpFolder dump)
    {
        int wrote = 0;
        foreach (var (name, _) in Faces)
        {
            string file = ProjectPaths.Disk(projectDir, FileOf(name));
            if (File.Exists(file) || GameFontReader.FileOf(dump, name) is not { } from) continue;
            byte[] font = GameFontReader.Open(dump.Read(from));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string part = $"{file}.{Guid.NewGuid():N}.part";
            File.WriteAllBytes(part, font);
            File.Move(part, file, overwrite: true);
            wrote++;
        }
        return wrote;
    }

    /// <summary>The weight that says one of the faces, or null for any other font.</summary>
    /// <param name="path"><c>res://</c>.</param>
    public static int? WeightOf(string path) => Faces.Where(face => FileOf(face.Name) == path).Select(face => (int?)face.Weight).FirstOrDefault();

    /// <summary>Which of the two for numbers a font is, or null for any other.</summary>
    /// <param name="path"><c>res://</c>.</param>
    public static string? NumbersOf(string path) => Numbers.FirstOrDefault(name => FileOf(name) == path);

    /// <summary>Whether this is one of the project's copies of the game's fonts, which no mod may have.</summary>
    public static bool Is(string projectDir, byte[] data) => Faces.Select(face => ProjectPaths.Disk(projectDir, FileOf(face.Name)))
        .Any(file => File.Exists(file) && new FileInfo(file).Length == data.Length && File.ReadAllBytes(file).AsSpan().SequenceEqual(data));
}
