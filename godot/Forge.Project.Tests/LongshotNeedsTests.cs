using System.Text;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What a mod's manifest asks of Longshot: read from the mod's files, written into Forge's manifest and into a copy of the author's.</summary>
[Trait("Area", "Core")]
public sealed class LongshotNeedsTests
{
    static byte[] Bytes(string text) => new UTF8Encoding(false).GetBytes(text);
    static LongshotNeeds Of(params (string Path, string Text)[] files) => LongshotNeeds.Of(files.Select(file => (file.Path, Bytes(file.Text))));

    static readonly LongshotNeeds Items = new([LongshotNeeds.KeptItems], new(4, 3, 0), 1759);

    [Theory]
    [InlineData("""{ "target": "a", "texts": [{ "op": "set", "label": "a", "text": "from" }] }""", "", null, 0)]
    [InlineData("""{ "target": "a", "rows": [{ "op": "add", "key": "a", "from": "b", "set": {} }] }""", "", null, 0)]
    [InlineData("""{ "target": "a", "ops": [{ "op": "add", "path": "a/-", "value": { "from": 1 } }] }""", "", null, 0)]
    [InlineData("""{ "target": "a", "ops": [{ "op": "add", "path": "a/-", "from": "a/0" }] }""", "", "4.3.0", 1696)]
    [InlineData("""{ "target": "a", "flags": [{ "op": "add", "name": "a", "kind": "bool" }] }""", "", null, 0)]
    [InlineData("""{ "target": "a", "flags": [{ "op": "item", "name": "a", "from": "b" }] }""", "content.patch.flagItem", null, 0)]
    [InlineData("""{ "target": "a", "from": "b", "flow": [] }""", "content.patch.from", null, 0)]
    [InlineData("""{ "target": "a", "flow": [{ "op": "action", "id": "A", "actor": "a", "action": "b", "params": { "GameDataName": "Mine" } }] }""", "", null, 0)]
    [InlineData("""{ "target": "a", "flow": [{ "op": "action", "id": "A", "actor": "a", "action": "b", "params": { "GameDataName": ":Mine", "WorldPos": [1, 2, 3] } }] }""",
        "content.patch.flowCalls content.patch.vector", null, 0)]
    [InlineData("""{ "target": "a", "flow": [{ "op": "action", "id": "A", "actor": "a", "action": "b", "create": false }] }""", "content.patch.flowActor", null, 0)]
    [InlineData("""{ "target": "a", "flow": [{ "op": "entry", "entry": "Talk", "to": "A" }, { "op": "case", "switch": "B", "answer": 1, "like": 0 }] }""",
        "content.patch.flowCalls content.patch.flowCase", null, 0)]
    [InlineData("not json", "", null, 0)]
    [InlineData("[1]", "", null, 0)]
    public void APatchAsksForWhatItsFormsNeed(string patch, string features, string? release, int nightly)
    {
        var needs = Of(("patches/mine/a.json", patch));
        Assert.Equal((features, release, nightly), (string.Join(' ', needs.Features), needs.Release?.ToString(), needs.Nightly));
        // Only a mod's own folder of patches is read by Longshot as patches.
        Assert.Equal(LongshotNeeds.None, Of(("romfs/a.json", patch), ("patches/a.txt", patch)));
    }

    [Fact]
    public void AnAssetPatchAsksForTheReleaseThatAppliesIt()
    {
        byte[] Asset(byte version) => [.. "LSPATCH\0"u8, version, 0, 0, 0];
        var one = LongshotNeeds.Of([("romfs/Model/A.bfres.zs.lspatch", Asset(1))]);
        Assert.Equal(("", "longshot >= 4.2.0", 1444), (string.Join(' ', one.Features), one.Depends, one.Nightly));
        Assert.Equal(["content.patch.assetSources"], LongshotNeeds.Of([("romfs/Model/A.bfres.zs.lspatch", Asset(2))]).Features);
        // (a copy of a game file under another name, which a patch then changes)
        Assert.Equal(1668, LongshotNeeds.Of([("romfs/Model/A.bfres.zs.lspatch", Asset(1)),
            (ModOverlay.ContentModule, Bytes("import { alias } from \"longshot/content\";\n"))]).Nightly);
    }

    [Theory]
    [InlineData("src/forge-content.ts", "import { sound } from \"longshot/content\";", 0)]
    [InlineData("src/forge-content.ts", "import { sound } from \"longshot/content\";\nimport { patch as keep, prop as own } from \"longshot/content\";", 1759)]
    [InlineData("src/forge-content-lines.ts", "import { actor } from \"longshot/content\";", 1759)]
    [InlineData("src/forge-content.ts", "import { schedule as daySchedule, path as dayPath } from \"longshot/content\";", 1696)]
    [InlineData("src/mine.ts", "import { actor } from \"longshot/content\";", 0)]
    [InlineData("src/blocks-main.generated.ts", "", 1759)]
    [InlineData("src/forge-pickups.ts", "", 1759)]
    [InlineData("src/main.ts", "", 0)]
    public void WhatForgeWritesInCodeAsksForTheLongshotItWasCheckedWith(string path, string text, int nightly) => Assert.Equal(nightly, Of((path, text)).Nightly);

    [Fact]
    public void TheMostOfAllCounts()
    {
        var needs = LongshotNeeds.Of([("romfs/A.lspatch", []), ("src/talks.generated.ts", []),
            ("patches/a.json", Bytes("""{ "target": "a", "ops": [{ "op": "add", "path": "a/-", "from": "a/0" }] }"""))], [LongshotNeeds.KeptItems]);
        Assert.Equal(("longshot >= 4.3.0", 1759), (needs.Depends, needs.Nightly));
        Assert.Equal([LongshotNeeds.KeptItems], needs.Features);
        Assert.Equal("Longshot 4.3.0 or later (of the nightlies, nightly-1759 or later), and one that has content.patch.flagItem", needs.Words);
        Assert.Equal("", LongshotNeeds.None.Words);
    }

    [Fact]
    public void ForgesManifestSaysIt()
    {
        string New(string format, LongshotNeeds needs) => Encoding.UTF8.GetString(LongshotManifest.New(format, "local/mine", "Mine", new(Longshot: needs)));
        Assert.EndsWith("version = \"0.1.0\"\nrequires = [\"content.patch.flagItem\"]\ndependencies = [\"longshot >= 4.3.0\"]\nminNightly = 1759\n", New(LongshotManifest.Toml, Items));
        Assert.EndsWith("version = \"0.1.0\"\n", New(LongshotManifest.Toml, LongshotNeeds.None));
        // (one from before profiles)
        Assert.DoesNotContain("longshot >=", New(LongshotManifest.Json, Items));
    }

    [Fact]
    public void TheAuthorsOwnManifestGetsWhatItHasNot()
    {
        (string Text, string Added) With(string text)
        {
            var added = new List<string>();
            byte[] merged = new OwnManifest(Bytes(text)).With(new(Longshot: Items), added);
            Assert.Null(new OwnManifest(merged).Problem);
            Assert.Equal(merged, new OwnManifest(merged).With(new(Longshot: Items)));
            return (Encoding.UTF8.GetString(merged), string.Join("; ", added));
        }

        Assert.Equal(("# Added by Ocarina Forge.\nrequires = [\"content.patch.flagItem\"]\ndependencies = [\"longshot >= 4.3.0\"]\nminNightly = 1759\n\nid = \"a/b\"\n",
            "requires with content.patch.flagItem; longshot >= 4.3.0 in dependencies; minNightly = 1759"), With("id = \"a/b\"\n"));
        Assert.Equal(("requires = [\"content.patch.flagItem\", \"game.holdMap\"]\ndependencies = [\"longshot >= 4.3.0\", \"? ana/map >= 1.1\"]\nminNightly = 1_800 # mine\n",
            "requires with content.patch.flagItem; longshot >= 4.3.0 in dependencies"),
            With("requires = [\"game.holdMap\"]\ndependencies = [\"? ana/map >= 1.1\"]\nminNightly = 1_800 # mine\n"));
        // What the author says of Longshot stays, whatever it is.
        string theirs = "requires = [\"content.patch.flagItem\"]\ndependencies = [\"longshot>=4.2\"]\nminNightly = 1500\n";
        Assert.Equal((theirs, ""), With(theirs));
    }

    [Theory]
    [InlineData("dependencies = [\"longshot >= 4.3.0\"]\nminNightly = 1759", null)]
    [InlineData("dependencies = [\"longshot>=5\"]\nminNightly = 2083", null)]
    [InlineData("id = \"a/b\"", null)]
    [InlineData("dependencies = [\"longshot >= 4.2\"]", "longshot >= 4.2 in dependencies, and")]
    [InlineData("dependencies = [\"longshot\"]\nminNightly = 1758", "longshot in dependencies and minNightly = 1758, and")]
    [InlineData("dependencies = [\"longshot < 5.0.0\"]", "longshot < 5.0.0 in dependencies, and")]
    [InlineData("dependencies = [\"longshot/tools >= 1.0.0\"]", null)]
    public void OneThatLetsInAnOlderLongshotIsNamed(string text, string? said)
    {
        string? older = new OwnManifest(Bytes(text)).Older(Items);
        if (said is null) Assert.Null(older);
        else Assert.Equal($"{said} the mod needs {Items.Words}", older);
        Assert.Null(new OwnManifest(Bytes(text)).Older(LongshotNeeds.None));
    }

    [Fact]
    public void AnExportWritesItAndTellsTheAuthor()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"forge-needs-{Guid.NewGuid():N}"), mods = Path.Combine(folder, "mods");
        var none = new Dictionary<string, List<LongshotPackage.PlacementEdit>>();
        (string Path, byte[] Data)[] files = [("src/talks.generated.ts", [])];
        try
        {
            Assert.True(LongshotPackage.WriteFolder(mods, "local/first", "First", none, patches: files));
            Assert.Contains("\nminNightly = 1759\n", File.ReadAllText(Path.Combine(mods, "first", "mod.toml")));

            byte[] own = Bytes("id = \"local/second\"\nname = \"Second\"\ndependencies = [\"longshot >= 4.0.0\"]\n");
            var notes = new List<string>();
            Assert.True(LongshotPackage.WriteFolder(mods, "local/second", "Second", none, patches: files, notes: notes, manifest: new(Own: own, OwnRead: new(own), Requires: [LongshotNeeds.KeptItems])));
            string written = File.ReadAllText(Path.Combine(mods, "second", "mod.toml"));
            Assert.Contains("requires = [\"content.patch.flagItem\"]\nminNightly = 1759\n", written);
            Assert.Contains("dependencies = [\"longshot >= 4.0.0\"]\n", written);
            Assert.Contains("mod/mod.toml: the mod's copy also says which Longshot it needs: requires with content.patch.flagItem; minNightly = 1759. Your own file is not changed.", notes);
            Assert.Contains(notes, note => note.StartsWith("mod/mod.toml says longshot >= 4.0.0 in dependencies, and the mod needs Longshot 4.3.0 or later", StringComparison.Ordinal));

            // One the author changed in the mod's folder is told what it lacks.
            string file = Path.Combine(mods, "first", "mod.toml");
            File.WriteAllText(file, "id = \"local/first\"\nname = \"First\"\n");
            notes.Clear();
            Assert.True(LongshotPackage.WriteFolder(mods, "local/first", "First", none, patches: files, notes: notes, manifest: new()));
            Assert.Contains(notes, note => note.EndsWith("was edited, so Forge left it. It needs Longshot 4.3.0 or later (of the nightlies, nightly-1759 or later).", StringComparison.Ordinal));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
