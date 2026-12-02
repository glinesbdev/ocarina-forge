using System.Text.Json;

namespace OcarinaForge.Builder;

/// <summary>The paths last used in the builder, kept in the user's application data folder.</summary>
public sealed class BuilderSettings
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string Dump { get; set; } = "";
    public string Output { get; set; } = "";
    public string Godot { get; set; } = "";

    /// <summary>The folder the files taken out of a .nup are kept in; empty is the user's Games folder.</summary>
    public string Games { get; set; } = "";

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "OcarinaForge", "builder.json");

    /// <summary>The saved paths, or empty ones when there is no file that can be read.</summary>
    public static BuilderSettings Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<BuilderSettings>(File.ReadAllText(path), Json) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    /// <summary>Saves the paths. Failing to is not worth stopping the builder for.</summary>
    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, Json) + "\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
