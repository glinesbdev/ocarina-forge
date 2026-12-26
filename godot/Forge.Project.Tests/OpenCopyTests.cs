using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A file open in one of Forge's editors that something else changes.</summary>
[Trait("Area", "Core")]
public sealed class OpenCopyTests : IDisposable
{
    readonly TempFolder _root = new("forge-open");
    string Project => _root.Path;
    string FileOf(string path) => Path.Combine(Project, path);

    public void Dispose() => _root.Dispose();

    void Put(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileOf(path))!);
        File.WriteAllText(FileOf(path), text);
    }

    /// <summary>The texts in the backups, by their place in the project.</summary>
    List<(string Path, string Text)> Kept()
    {
        string folder = FileOf(Backups.Folder);
        return !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(file => (Path.GetRelativePath(folder, file).Replace('\\', '/').Split('/', 2)[1], File.ReadAllText(file)))];
    }

    [Fact]
    public void TheTextThatLosesIsKept()
    {
        Put("mod/src/a.ts", "\uFEFFone");
        var copy = new OpenCopy();
        Assert.False(copy.Changed);
        Assert.Equal("one", copy.Read(FileOf("mod/src/a.ts")));
        Assert.False(copy.Changed);
        Assert.Null(copy.Write(Project, () => Put("mod/src/a.ts", "two")));
        Assert.False(copy.Changed);
        Assert.Empty(Kept());

        Put("mod/src/a.ts", "theirs");
        Assert.True(copy.Changed);
        Assert.Contains("mod/src/a.ts was changed outside this tab", copy.Write(Project, () => Put("mod/src/a.ts", "mine")));
        Put("mod/src/a.ts", "theirs again");
        Assert.NotNull(copy.Write(Project, () => Put("mod/src/a.ts", "mine")));

        Assert.Equal([("mod/src/a.ts", "theirs"), ("mod/src/a.ts", "theirs again")], Kept().OrderBy(kept => kept.Text));
        Assert.False(copy.Changed);
        Assert.Equal("mine", File.ReadAllText(FileOf("mod/src/a.ts")));

        File.Delete(FileOf("mod/src/a.ts"));
        Assert.True(copy.Changed);
        Assert.Contains("was deleted outside this tab", copy.Write(Project, () => Put("mod/src/a.ts", "mine")));
        Assert.Equal(2, Kept().Count);
    }

    [Fact]
    public void AFileThatIsNotThereYetIsNoticedAsItComes()
    {
        var copy = new OpenCopy();
        copy.Took(FileOf("mod/texts.json"));
        Assert.False(copy.Changed);
        Put("mod/texts.json", "{}");
        Assert.True(copy.Changed);
        copy.Took();
        Assert.False(copy.Changed);
        copy.Close();
        Put("mod/texts.json", "[]");
        Assert.False(copy.Changed);
    }

    static Dictionary<string, OwnText> Texts(params (string Label, string Text)[] texts) =>
        texts.ToDictionary(text => $"A/B:{text.Label}", text => new OwnText("A/B", text.Label, text.Text));

    static Dictionary<string, OwnText?> Typed(params (string Label, string? Text)[] texts) =>
        texts.ToDictionary(text => $"A/B:{text.Label}", text => text.Text is null ? null : new OwnText("A/B", text.Label, text.Text));

    [Fact]
    public void TypedTextsGoAmongThoseTheFileHasNow()
    {
        var read = Texts(("One", "1"), ("Two", "2"), ("Three", "3"));
        TextEdits.Write(Project, read.Values);
        // Git brings another text, a change and a removal while one is typed and one taken out here.
        TextEdits.Write(Project, Texts(("One", "1 theirs"), ("Two", "2"), ("Four", "4")).Values);

        var (edits, said) = TextEdits.Merge(Project, Typed(("Two", null), ("Five", "5")), read);

        Assert.Null(said);
        Assert.Empty(Kept());
        Assert.Equal(["A/B:Five=5", "A/B:Four=4", "A/B:One=1 theirs"], TextEdits.Read(Project).Edits.Select(edit => $"{edit.Key}={edit.Text}"));
        Assert.Equal(["A/B:Five", "A/B:Four", "A/B:One"], edits.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ATextTypedOverAnotherIsSaidAndTheOtherKept()
    {
        var read = Texts(("One", "1"));
        TextEdits.Write(Project, Texts(("One", "theirs"), ("Two", "2")).Values);

        // The same words are no quarrel.
        Assert.Null(TextEdits.Merge(Project, Typed(("One", "theirs")), read).Said);
        string? said = TextEdits.Merge(Project, Typed(("One", "mine")), read).Said;

        Assert.Contains("A/B:One of mod/texts.json was changed outside this tab", said);
        Assert.Equal(["A/B:One=mine", "A/B:Two=2"], TextEdits.Read(Project).Edits.Select(edit => $"{edit.Key}={edit.Text}"));
        var (path, text) = Assert.Single(Kept());
        Assert.Equal("mod/texts.json", path);
        Assert.Contains("theirs", text);

        // One taken out there and changed here is there again.
        File.Delete(FileOf("mod/texts.json"));
        Assert.Contains("deleted outside", TextEdits.Merge(Project, Typed(("One", "again")), Texts(("One", "mine"), ("Two", "2"))).Said);
        Assert.Equal(["A/B:One=again"], TextEdits.Read(Project).Edits.Select(edit => $"{edit.Key}={edit.Text}"));
    }

    [Fact]
    public void AFileThatCannotBeReadIsNotWrittenOver()
    {
        const string broken = "{ \"texts\": [\n<<<<<<< ours\n";
        Put("mod/texts.json", broken);

        Assert.Contains("Correct the file first", Assert.Throws<InvalidOperationException>(() => TextEdits.Merge(Project, Typed(("One", "1")), Texts())).Message);

        Assert.Equal(broken, File.ReadAllText(FileOf("mod/texts.json")));
    }
}
