using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>An object of the author's own that the game does not have (<see cref="OwnProps"/>).</summary>
/// <param name="Id">Its id: its folder's name, and its id in the mod.</param>
/// <param name="Solid">Whether it has a box to stand on and walk around, the size of its mesh.</param>
/// <param name="Material">What the box is made of, one of <see cref="OwnProps.Materials"/>.</param>
/// <param name="Pictures">Which of <see cref="OwnProps.Slots"/> it has a picture for.</param>
public sealed record OwnProp(string Id, bool Solid, string Material, IReadOnlyList<string> Pictures);

/// <summary>
/// The author's own objects, new to the game: a table, a statue, a crate. Each is a folder <c>res://props/&lt;id&gt;/</c> with its
/// mesh (<see cref="StaticMesh"/>), its pictures and <c>prop.json</c>, and a scene to place in maps like an actor. An export
/// declares each with Longshot's <c>prop()</c>, which makes the actor on the player's PC (feature <c>content.prop</c>, in
/// v4.3.0 and nightly-1759). It does nothing: no prompt, no behavior.
/// </summary>
public static class OwnProps
{
    public const string Folder = "props", MeshFile = "mesh.lsmesh", File = "prop.json";

    /// <summary>The builder's command that makes a glTF a static mesh, its materials on one picture.</summary>
    public const string Command = "mod mesh";

    /// <summary>The longest id Longshot takes.</summary>
    public const int LongestId = 24;

    /// <summary>The pictures a prop may have, by Longshot's names, the colour first.</summary>
    public static readonly IReadOnlyList<string> Slots = ["basecolor", "normal", "roughness", "metallic"];

    /// <summary>What a prop's box may be made of (Longshot's list): what steps and hits sound like.</summary>
    public static readonly IReadOnlyList<string> Materials = ["Wood", "Wood_Thin", "Wood_Thick", "Stone", "Stone_Heavy", "Metal",
        "Metal_Light", "Metal_Heavy", "Glass", "Cloth", "Grass", "Soil", "Sand", "Ice", "Bone"];

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static bool ValidId(string id) => id.Length is > 0 and <= LongestId && char.IsAsciiLetter(id[0]) && id.All(char.IsAsciiLetterOrDigit);

    public static string Scene(string id) => $"res://{Folder}/{id}/{id}.tscn";

    /// <summary>The prop a scene is of, or null.</summary>
    public static string? IdOf(string scene)
    {
        string[] parts = scene.Split('/');
        return parts is ["res:", "", Folder, var id, _] && ValidId(id) && scene == Scene(id) ? id : null;
    }

    /// <summary>The actor's name in the game, as Longshot names what a mod adds.</summary>
    public static string GameName(string modId, string id) => $"Obj_{GroundPickups.Word(modId)}_{id}";

    public static string Disk(string projectDir, string id, string file) => Path.Combine(projectDir, Folder, id, file);

    static string Picture(string slot) => slot + ".png";

    /// <summary>The project's props, by their ids: the folders with a mesh.</summary>
    public static List<string> Ids(string projectDir)
    {
        string folder = Path.Combine(projectDir, Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateDirectories(folder).Select(Path.GetFileName).OfType<string>()
            .Where(id => ValidId(id) && System.IO.File.Exists(Disk(projectDir, id, MeshFile))).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>An id made of a name (<c>picnic table</c>: <c>PicnicTable</c>) that no prop of the project has yet.</summary>
    public static string NewId(string projectDir, string name)
    {
        var id = new StringBuilder();
        bool start = true;
        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c)) { start = true; continue; }
            id.Append(start ? char.ToUpperInvariant(c) : c);
            start = false;
        }
        if (id.Length == 0 || !char.IsAsciiLetter(id[0])) id.Insert(0, "Prop");
        string made = id.ToString();
        if (made.Length > LongestId) made = made[..LongestId];
        string tried = made;
        for (int n = 2; Directory.Exists(Path.Combine(projectDir, Folder, tried)); n++)
        {
            string number = n.ToString();
            tried = made[..Math.Min(made.Length, LongestId - number.Length)] + number;
        }
        return tried;
    }

    public static OwnProp Read(string projectDir, string id)
    {
        string file = Disk(projectDir, id, File);
        JsonNode? root = null;
        if (System.IO.File.Exists(file))
            try { root = JsonNode.Parse(System.IO.File.ReadAllText(file)); }
            catch (JsonException e) { throw new InvalidDataException($"{Folder}/{id}/{File} could not be read: {e.Message}"); }
        string? Text(string key) => (root as JsonObject)?[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        string material = Text("material") ?? Materials[0];
        if (!Materials.Contains(material)) throw new InvalidDataException($"{Folder}/{id}/{File}: \"{material}\" is not one of {string.Join(", ", Materials)}");
        return new OwnProp(id, Text("collision") != "none", material,
            [.. Slots.Where(slot => System.IO.File.Exists(Disk(projectDir, id, Picture(slot))))]);
    }

    /// <summary>Chooses whether the prop is solid, and what it is made of.</summary>
    public static void SetCollision(string projectDir, string id, bool solid, string material)
    {
        if (!Materials.Contains(material)) throw new InvalidOperationException($"{material} is not one of {string.Join(", ", Materials)}.");
        var root = new JsonObject { ["collision"] = solid ? "box" : "none", ["material"] = material };
        System.IO.File.WriteAllText(Disk(projectDir, Known(projectDir, id), File), root.ToJsonString(Indented) + "\n");
    }

    /// <summary>Gives the prop a PNG for one of its <see cref="Slots"/>, copied into its folder; null takes it away.</summary>
    public static void SetPicture(string projectDir, string id, string slot, string? png)
    {
        if (!Slots.Contains(slot)) throw new InvalidOperationException($"{slot} is not one of {string.Join(", ", Slots)}.");
        string target = Disk(projectDir, Known(projectDir, id), Picture(slot));
        if (png is null)
        {
            System.IO.File.Delete(target);
            System.IO.File.Delete(target + ".import");
            return;
        }
        if (ActorLooks.PngProblem(png) is { } problem) throw new InvalidOperationException($"{Path.GetFileName(png)}: {problem}.");
        if (!string.Equals(Path.GetFullPath(png), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            System.IO.File.Copy(png, target, overwrite: true);
    }

    static string Known(string projectDir, string id) => ValidId(id) && System.IO.File.Exists(Disk(projectDir, id, MeshFile)) ? id
        : throw new InvalidOperationException($"The project has no prop {id}.");

    /// <summary>
    /// Makes a prop of a mesh, or gives the prop <paramref name="id"/> another one. Its colour picture, when the mesh came with
    /// one, takes the place of the one it had, and the maps made for the mesh before (bumps and the like) are dropped with it.
    /// </summary>
    public static MeshGeometry Set(string projectDir, string id, byte[] mesh, string? png)
    {
        if (!ValidId(id)) throw new InvalidOperationException($"\"{id}\" cannot be a prop's name: use a letter, then letters and digits, at most {LongestId}.");
        var geometry = StaticMesh.Read(mesh).Mesh;
        if (png is not null && ActorLooks.PngProblem(png) is { } problem) throw new InvalidOperationException($"Its picture cannot be used: {problem}.");
        Directory.CreateDirectory(Path.Combine(projectDir, Folder, id));
        System.IO.File.WriteAllBytes(Disk(projectDir, id, MeshFile), mesh);
        if (!System.IO.File.Exists(Disk(projectDir, id, File))) SetCollision(projectDir, id, true, Materials[0]);
        if (png is null) return geometry;
        foreach (string slot in Slots) SetPicture(projectDir, id, slot, null);
        SetPicture(projectDir, id, Slots[0], png);
        return geometry;
    }

    /// <summary>
    /// A glTF made a static mesh by the builder's <c>mod mesh</c>, which lays several materials out on one picture. Returns the
    /// mesh and the picture's file (in <paramref name="folder"/>), or null with what it said.
    /// </summary>
    public static (byte[] Mesh, string Png)? FromGltf(string builder, string gltf, string folder, out string said)
    {
        if (LongshotBuilder.Refusal(builder) is { } refusal) { said = refusal; return null; }
        string mesh = Path.Combine(folder, MeshFile), png = Path.Combine(folder, Picture(Slots[0]));
        try
        {
            var start = new ProcessStartInfo(builder)
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in new[] { "mod", "mesh", gltf, "--out", mesh, "--image", png }) start.ArgumentList.Add(argument);
            // (as for clips: the builder keeps nothing of this run)
            start.Environment["LONGSHOT_CACHE"] = Path.Combine(folder, "cache");
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The builder did not start.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(120)))
            {
                process.Kill(true);
                said = "The builder did not finish in 2 minutes.";
                return null;
            }
            said = (stdout.Result + "\n" + stderr.Result).Trim();
            if (process.ExitCode != 0 || !System.IO.File.Exists(mesh) || !System.IO.File.Exists(png)) return null;
            return (System.IO.File.ReadAllBytes(mesh), png);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            said = ex.Message;
            return null;
        }
    }

    /// <summary>The mod's files of the props, and the props they are of. One whose files cannot be used is left out, with a warning.</summary>
    public static (List<(string Path, byte[] Data)> Files, List<OwnProp> Props) Collect(string projectDir, List<string> warnings)
    {
        var files = new List<(string Path, byte[] Data)>();
        var props = new List<OwnProp>();
        foreach (string id in Ids(projectDir))
        {
            try
            {
                var prop = Read(projectDir, id);
                byte[] mesh = System.IO.File.ReadAllBytes(Disk(projectDir, id, MeshFile));
                StaticMesh.Read(mesh);
                foreach (string slot in prop.Pictures)
                    if (ActorLooks.PngProblem(Disk(projectDir, id, Picture(slot))) is { } problem) throw new InvalidDataException($"{Picture(slot)}: {problem}");
                files.Add(($"{Folder}/{id}/{MeshFile}", mesh));
                foreach (string slot in prop.Pictures)
                    files.Add(($"{Folder}/{id}/{Picture(slot)}", System.IO.File.ReadAllBytes(Disk(projectDir, id, Picture(slot)))));
                // (Longshot asks for a colour picture: plain grey for a prop with none)
                if (!prop.Pictures.Contains(Slots[0])) files.Add(($"{Folder}/{id}/{Picture(Slots[0])}", PngImage.Plain(188, 188, 188)));
                props.Add(prop);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ImportException)
            {
                warnings.Add($"Your prop {id} is left out, wherever you placed it: {e.Message.TrimEnd('.')}.");
            }
        }
        return (files, props);
    }

    /// <summary>The content module's declarations, for <see cref="ModOverlay.AddContent"/>.</summary>
    public static string Module(IReadOnlyList<OwnProp> props)
    {
        if (props.Count == 0) return "";
        var module = new StringBuilder("\n// The author's own objects, new to the game. The maps' patches place them by the names Longshot gives them.\n")
            .Append("import { prop } from \"longshot/content\";\n\n");
        foreach (var prop in props)
        {
            var pictures = prop.Pictures.Prepend(Slots[0]).Distinct().Select(slot => $"{slot}: \"{Folder}/{prop.Id}/{Picture(slot)}\"");
            module.Append($"prop({{ id: \"{prop.Id}\", mesh: \"{Folder}/{prop.Id}/{MeshFile}\", textures: {{ {string.Join(", ", pictures)} }}, ")
                // (Longshot refuses a material with no collision)
                .Append(prop.Solid ? $"collision: \"box\", material: \"{prop.Material}\"" : "collision: \"none\"").Append(" });\n");
        }
        return module.ToString();
    }
}
