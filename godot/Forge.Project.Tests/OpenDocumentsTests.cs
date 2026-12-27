using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The list of the Forge tab's open documents, without the editor.</summary>
[Trait("Area", "Core")]
public sealed class OpenDocumentsTests : IDisposable
{
    static readonly ForgeDocument Flow = new(DocumentKind.Flow, "Npc_One"), Talk = new(DocumentKind.Talk, "Wren"),
        Main = new(DocumentKind.File, "src/main.ts"), Texts = new(DocumentKind.Texts), Rows = new(DocumentKind.Blocks);

    readonly TempFolder _root = new("forge-documents");

    public void Dispose() => _root.Dispose();

    static OpenDocuments Open(params ForgeDocument[] all)
    {
        var open = new OpenDocuments();
        foreach (var document in all) Assert.True(open.Show(document));
        return open;
    }

    [Fact]
    public void ADocumentIsOpenOnceAndKeepsItsPlace()
    {
        var open = Open(Flow, Talk, Main);
        Assert.False(open.Show(new(DocumentKind.Flow, "Npc_One")));
        Assert.Equal([Flow, Talk, Main], open.All);
        Assert.Equal(Flow, open.Current);
    }

    [Fact]
    public void ClosingTheOneShownShowsTheOneBelowOrTheLast()
    {
        var open = Open(Flow, Talk, Main);
        open.Show(Talk);
        Assert.True(open.Close(Talk));
        Assert.Equal(Main, open.Current);
        open.Close(Main);
        Assert.Equal(Flow, open.Current);
        open.Close(Flow);
        Assert.Null(open.Current);
        Assert.False(open.Close(Flow));
    }

    [Fact]
    public void ClosingAnotherLeavesTheOneShown()
    {
        var open = Open(Flow, Talk, Main);
        open.Close(Flow);
        Assert.Equal(Main, open.Current);
    }

    [Fact]
    public void ARenamedDocumentStaysInItsPlace()
    {
        var open = Open(Flow, Talk, Main);
        open.Show(Talk);
        var now = new ForgeDocument(DocumentKind.Talk, "Robin");
        Assert.True(open.Rename(Talk, now));
        Assert.Equal([Flow, now, Main], open.All);
        Assert.Equal(now, open.Current);
        // A name that is open already: they are one file now.
        Assert.True(open.Rename(now, Flow));
        Assert.Equal([Flow, Main], open.All);
        Assert.Equal(Flow, open.Current);
    }

    [Fact]
    public void TwoFilesOfOneNameAreToldApart()
    {
        var other = new ForgeDocument(DocumentKind.File, "old/main.ts");
        var open = Open(Main);
        Assert.Equal("main.ts", open.TitleOf(Main));
        open.Show(other);
        Assert.Equal(["src/main.ts", "old/main.ts"], open.All.Select(open.TitleOf));
    }

    [Fact]
    public void WhatWasOpenComesBackWithoutTheFilesThatAreGone()
    {
        var open = Open(Flow, Talk, Main, Texts, Rows);
        open.Show(Texts);
        Directory.CreateDirectory(Path.Combine(_root.Path, "mod", "src"));
        File.WriteAllText(Path.Combine(_root.Path, "mod", "src", "main.ts"), "");

        var again = OpenDocuments.Read(_root.Path, open.Write(), open.Current!.Write());
        // (the own conversation has no file here; one of the game's needs none)
        Assert.Equal([Flow, Main, Texts, Rows], again.All);
        Assert.Equal(Texts, again.Current);

        again = OpenDocuments.Read(_root.Path, [.. open.Write(), "Nonsense x", "Texts what", "Flow", ""], Talk.Write());
        Assert.Equal([Flow, Main, Texts, Rows], again.All);
        Assert.Equal(Flow, again.Current);
    }

    [Theory]
    [InlineData("mod/flows/Npc_One.edit.json", "Flow Npc_One")]
    [InlineData("mod/talks/Wren.json", "Talk Wren")]
    [InlineData("mod/texts.json", "Texts")]
    [InlineData("mod/src/blocks-main.generated.ts", "Blocks")]
    [InlineData("mod/src/main.ts", "File src/main.ts")]
    [InlineData("mod/mod.toml", "File mod.toml")]
    [InlineData("mod/flags.json", null)]
    [InlineData("mod/quests/Hat.json", null)]
    [InlineData("mod/src/cutscenes.generated.ts", null)]
    public void EachFileOfTheForgeTabIsOneDocument(string path, string? document)
    {
        var made = ForgeDocument.Of(ModFiles.Of(path));
        Assert.Equal(document, made?.Write());
        if (made is not null) Assert.Equal(path, made.Path);
        // The Inspector's button names the tab that opens it.
        Assert.Equal(document is not null, ModFiles.EditorOf(ModFiles.Of(path)!.Kind) == "Forge");
    }
}
