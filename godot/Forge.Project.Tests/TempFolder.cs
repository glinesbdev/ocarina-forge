namespace OcarinaForge.Project.Tests;

/// <summary>A folder of a test's own in the system's temporary folder, which goes when the test is over.</summary>
sealed class TempFolder : IDisposable
{
    public string Path { get; }

    public TempFolder(string name)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
