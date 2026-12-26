namespace OcarinaForge.Project;

/// <summary>
/// A file that one of Forge's editors has open, as it was when that editor last read or wrote it. Git, another program or
/// another of Forge's tabs can change it meanwhile, and then the disk is right: the editor reads it again. Only where the
/// author has typed something that is not written yet does what they typed win, and the other text is kept
/// (<see cref="Keep"/>).
/// </summary>
public sealed class OpenCopy
{
    string? _file;
    byte[]? _held;

    /// <summary>Remembers the file as it is on disk now: it was just read, or just written.</summary>
    public void Took(string file) => (_file, _held) = (file, Bytes(file));

    /// <summary>The file open here was just written.</summary>
    public void Took()
    {
        if (_file is not null) Took(_file);
    }

    /// <summary>Reads a text file, and remembers it as it was read.</summary>
    public string Read(string file)
    {
        (_file, _held) = (file, File.ReadAllBytes(file));
        return new StreamReader(new MemoryStream(_held)).ReadToEnd();
    }

    public void Close() => (_file, _held) = (null, null);

    /// <summary>Whether a file is open here. (None is after a rebuild of the project's scripts, which makes this anew.)</summary>
    public bool Known => _file is not null;

    /// <summary>Whether the file is another than was last read or written here. One that is gone, or is there again, is too.</summary>
    public bool Changed => _file is not null && !(Bytes(_file) is { } now ? _held is not null && now.AsSpan().SequenceEqual(_held) : _held is null);

    static byte[]? Bytes(string file)
    {
        try { return File.Exists(file) ? File.ReadAllBytes(file) : null; }
        // (gone between the two)
        catch (FileNotFoundException) { return null; }
    }

    /// <summary>
    /// Before the file is written with what the author typed: when something else changed it, a copy of that goes to the
    /// backups first.
    /// </summary>
    /// <returns>What to tell the author, or null when nothing else changed it.</returns>
    public string? BeforeWriting(string projectDir)
    {
        if (!Changed) return null;
        string shown = Shown(projectDir, _file!);
        return File.Exists(_file) ? $"{shown} was changed outside this tab while you typed. What you typed was kept, and the other text is in {Keep(projectDir, _file!, File.ReadAllBytes(_file!))}."
            : $"{shown} was deleted outside this tab while you typed, so it was written again with what you typed.";
    }

    /// <summary>Writes the file, with what else changed it meanwhile put in the backups first (<see cref="BeforeWriting"/>).</summary>
    /// <returns>What to tell the author, or null when nothing else changed it.</returns>
    public string? Write(string projectDir, Action write)
    {
        string? said = BeforeWriting(projectDir);
        write();
        Took();
        return said;
    }

    static string Shown(string projectDir, string file) => Path.GetRelativePath(projectDir, file).Replace('\\', '/');

    /// <summary>Puts a text that is about to be lost under <see cref="Backups.Folder"/>, at its file's path there.</summary>
    /// <returns>Where, below the project's folder.</returns>
    public static string Keep(string projectDir, string file, byte[] text)
    {
        string relative = Shown(projectDir, file), run = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string copy = $"{Backups.Folder}/{run}/{relative}";
        for (int i = 2; File.Exists(Path.Combine(projectDir, copy)); i++) copy = $"{Backups.Folder}/{run}-{i}/{relative}";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(projectDir, copy))!);
        File.WriteAllBytes(Path.Combine(projectDir, copy), text);
        return copy;
    }
}
