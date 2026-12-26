using System.Text;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The author's own <c>mod.toml</c>: what Forge reads of it, and that what is put in the mod's copy changes nothing else.</summary>
[Trait("Area", "Core")]
public sealed class OwnManifestTests
{
    static byte[] Bytes(string text) => new UTF8Encoding(false).GetBytes(text);

    static string With(string text, ModManifest needs, List<string>? added = null)
    {
        byte[] merged = new OwnManifest(Bytes(text)).With(needs, added);
        // What comes out can be read again, and has all it needs: a second merge changes nothing.
        var again = new OwnManifest(merged);
        Assert.Null(again.Problem);
        Assert.Equal(merged, again.With(needs));
        return Encoding.UTF8.GetString(merged);
    }

    /// <summary>What a content module, a script beside the author's and one switch need.</summary>
    static readonly ModManifest All = new(Content: "src/forge-content.ts", Theirs: "src/mine.ts", ForgePermissions: ["storage", "actors.read"], SaveFlags: ["pickup.Bow"]);
    static readonly ModManifest Module = new(Content: "src/forge-content.ts");

    [Fact]
    public void ForgesPartsGoInAndAllElseStays()
    {
        var added = new List<string>();
        Assert.Equal("""
            #:schema https://longshot.magicbean.dev/schemas/mod.schema.json
            # Added by Ocarina Forge.
            multiplayer = "all"
            saveFlags = [{ id = "pickup.Bow", kind = "switch" }]

            # My mod. content = "not this"
            id = 'local/mine'   # the id
            "name" = "Mine \"quoted\" # no comment"
            api = "0.1"
            runtime = "js"
            # Ocarina Forge's module, which imports yours: src/mine.ts
            content = "src/forge-content.ts" # my things
            permissions = ["content.add", "storage",
              "state.read", # flags
              'actors.read', # who is near
            ]

            [settings.speed]
            content = "a key of the table"
            permissions = []
            """, With("""
            #:schema https://longshot.magicbean.dev/schemas/mod.schema.json
            # My mod. content = "not this"
            id = 'local/mine'   # the id
            "name" = "Mine \"quoted\" # no comment"
            api = "0.1"
            runtime = "js"
            content = "src/mine.ts" # my things
            permissions = [
              "state.read", # flags
              'actors.read', # who is near
            ]

            [settings.speed]
            content = "a key of the table"
            permissions = []
            """, All, added));
        Assert.Equal(["content = \"src/forge-content.ts\", which runs your src/mine.ts first", "the permissions content.add, storage", "multiplayer = \"all\"", "1 save flag"], added);
    }

    [Fact]
    public void WhatIsMissingGoesBeforeTheFirstTable()
    {
        Assert.Equal("""
            # Added by Ocarina Forge.
            content = "src/forge-content.ts"
            api = "0.1"
            runtime = "js"
            permissions = ["content.add"]
            multiplayer = "all"

            id = "local/mine"
            [game]
            builds = ["*"]
            """, With("""
            id = "local/mine"
            [game]
            builds = ["*"]
            """, Module));
        // With no entry of the author's, Forge's script is the one the game starts.
        Assert.Contains("\nentry = \"src/forge-pickups.ts\"\n", With("id = \"a/b\"", Module with { Entry = "src/forge-pickups.ts" }));
        Assert.DoesNotContain("forge-pickups", With("id = \"a/b\"\nentry = \"src/main.ts\"", Module with { Entry = "src/main.ts" }));
    }

    [Theory]
    [InlineData("[]", "[\"content.add\"]")]
    [InlineData("[ ]", "[\"content.add\" ]")]
    [InlineData("[ # none yet\n]", "[\"content.add\" # none yet\n]")]
    [InlineData("[\"a\"]", "[\"content.add\", \"a\"]")]
    [InlineData("[\"a\",]", "[\"content.add\", \"a\",]")]
    [InlineData("[\n  \"a\",\n  \"b\"\n]", "[\"content.add\",\n  \"a\",\n  \"b\"\n]")]
    [InlineData("[\n  # ] first\n  \"a\", # \"content.add\"\n  \"b\",\n]", "[\"content.add\",\n  # ] first\n  \"a\", # \"content.add\"\n  \"b\",\n]")]
    [InlineData("[\"a]\", '\"', \"\"\"b\"\"\", '''c''']", "[\"content.add\", \"a]\", '\"', \"\"\"b\"\"\", '''c''']")]
    [InlineData("[\"content.add\"]", "[\"content.add\"]")]
    [InlineData("['content.add']", "['content.add']")]
    [InlineData("[\"content\\u002Eadd\"]", "[\"content\\u002Eadd\"]")]
    public void AListGetsWhatItHasNot(string list, string expected)
    {
        string text = "content = \"src/forge-content.ts\"\napi = \"0.1\"\nruntime = \"js\"\nmultiplayer = \"host\"\n{0}permissions = {1} # mine\nname = \"x\"\n";
        foreach (string key in new[] { "", "description = '''\npermissions = [\n'''\n", "links = { permissions = [\"b\"], x.y = 1 }\n" })
            Assert.Equal(string.Format(null, text.Replace("{ ", "{{ "), key, expected), With(string.Format(null, text, key, list), Module));
    }

    [Fact]
    public void SaveFlagsGoInTheWayTheAuthorWritesThem()
    {
        var needs = new ModManifest(SaveFlags: ["mine", "pickup.Bow", "pickup.Key"]);
        Assert.Equal("saveFlags = [{ id = \"pickup.Bow\", kind = \"switch\" }, { id = \"pickup.Key\", kind = \"switch\" }, { id = \"mine\", kind = \"counter\", max = 9 }]\n",
            With("saveFlags = [{ id = \"mine\", kind = \"counter\", max = 9 }]\n", needs));
        Assert.Equal("[[saveFlags]]\nid = \"mine\"\nkind = \"switch\"\n[game]\nid = \"pickup.Bow\"\n\n# Added by Ocarina Forge.\n"
            + "[[saveFlags]]\nid = \"pickup.Bow\"\nkind = \"switch\"\n[[saveFlags]]\nid = \"pickup.Key\"\nkind = \"switch\"\n",
            With("[[saveFlags]]\nid = \"mine\"\nkind = \"switch\"\n[game]\nid = \"pickup.Bow\"", needs));
        var many = new OwnManifest(Bytes("saveFlagsMax = 1_000\n[[saveFlags]]\nid = \"a\"\n[[\"saveFlags\"]]\nid = \"b\"\n"));
        Assert.Equal((null, 1000, "a b"), (many.Problem, many.MostSaveFlags, string.Join(' ', many.SaveFlags)));
        Assert.Equal(256, new OwnManifest([]).MostSaveFlags);
    }

    [Fact]
    public void LineEndsAndAMarkStay()
    {
        string merged = With("\uFEFF#:schema x\r\nid = \"a/b\"\r\npermissions = [\r\n  \"a\"\r\n]\r\n[[saveFlags]]\r\nid = \"x\"\r\n", All);
        Assert.StartsWith("\uFEFF#:schema x\r\n# Added by Ocarina Forge.\r\n", merged);
        Assert.Contains("permissions = [\"actors.read\", \"content.add\", \"storage\",\r\n  \"a\"\r\n]\r\n", merged);
        Assert.DoesNotContain('\n', merged.Replace("\r\n", ""));
        Assert.StartsWith("\uFEFF# Added by Ocarina Forge.\n", With("\uFEFFid = \"a/b\"\n", Module));
        Assert.StartsWith("#:schema x\n# Added", With("#:schema x", Module));
    }

    [Fact]
    public void AFileWithAllOfItIsNotTouched()
    {
        byte[] data = Bytes("content = \"src/forge-content.ts\"\napi = \"9.9\"\nruntime = \"js\"\nmultiplayer = \"host\"\npermissions = [\"content.add\"]\n");
        Assert.Same(data, new OwnManifest(data).With(Module));
        // Nothing of Forge's needs anything: the author's own module and permissions are their own matter.
        data = Bytes("content = \"src/mine.ts\"");
        Assert.Same(data, new OwnManifest(data).With(new ModManifest(Theirs: "src/mine.ts", Entry: null)));
    }

    [Theory]
    [InlineData("a = 1\n[[b]]\nc = 1\n[b.d]\ne = 1\n[[b]]\nc = 2\n[b.d]\ne = 2\n")]
    [InlineData("a.b.c = 1\na.b.d = 2\n\"a b\" = 3\n'a.b' = 4\n1 = 5\n")]
    [InlineData("a = 1979-05-27 07:32:00Z\nb = 1979-05-27\nc = 07:32:00.5\nd = -1_000.5e+3\ne = 0xFF\nf = -inf\ng = 1979-05-27 # x\nh = true")]
    [InlineData("a = \"\"\"\ncontent = 1\n\\\n  b \"\"quoted\"\" \\\"\"\"\"\"\"\nb = '''\nit's '' \\'''\nc = \"\\\\\"\nd = '\\'\n")]
    [InlineData("a = {}\nb = { c = 1, d.e = [1, [2, 3,], { f = \"}\" }] }\nc = {\n  d = 1, # x\n  e = 2,\n}\n")]
    [InlineData("\n\t \n# only a comment")]
    public void WhatTomlCanSayIsRead(string text) => Assert.Null(new OwnManifest(Bytes(text)).Problem);

    [Theory]
    [InlineData("id = \"a/b\"\nname = \"open\ncontent = \"x\"", "line 2: a text has no end on its line")]
    [InlineData("id = \"a/b\"\n\npermissions = [\"a\" \"b\"]", "line 3: a list has no end, or no comma between two items")]
    [InlineData("permissions = [\"a\",\n", "line 1: a list has no end")]
    [InlineData("a = '''\n\n", "line 1: a text has no end")]
    [InlineData("a = { b = 1 c = 2 }", "line 1: a table in { } has no end")]
    [InlineData("a = 1\r\na = 2", "line 2: a is there twice")]
    [InlineData("[a]\nb = 1\n[a]", "line 3: the table a is there twice")]
    [InlineData("a = 1 b = 2", "line 1: something stands after the end")]
    [InlineData("a =\nb = 2", "line 1: a value is missing")]
    [InlineData("a = yes", "line 1: a value is missing, or is not one")]
    [InlineData("a = \"\\q\"", "line 1: a text has an unknown \\")]
    [InlineData("{ \"id\": \"a/b\" }", "line 1: this is neither a key")]
    [InlineData("[a", "line 1: a table's name does not end")]
    [InlineData("permissions = \"content.add\"", "line 1: permissions is not a list")]
    [InlineData("permissions = [1]", "line 1: permissions has something that is not a text")]
    [InlineData("x = 1\ncontent = [\"a\"]", "line 2: content is not a text")]
    [InlineData("content.path = \"a\"", "line 1: content is not a text")]
    [InlineData("\n[permissions]\na = 1", "line 2: permissions is a table")]
    [InlineData("[saveFlags]\nid = \"a\"", "line 1: saveFlags is a table")]
    [InlineData("saveFlags = [{ kind = \"switch\" }]", "line 1: one of the saveFlags has no id")]
    [InlineData("saveFlagsMax = \"many\"", "line 1: saveFlagsMax is not a number")]
    [InlineData("a = 1\rb = 2", "line 1: something stands after the end")]
    public void AFileForgeDoesNotUnderstandIsLeftAsItIs(string text, string why)
    {
        byte[] data = Bytes(text);
        var own = new OwnManifest(data);
        Assert.StartsWith(why, own.Problem);
        Assert.Same(data, own.With(All));
        Assert.Contains($"cannot read your own mod/mod.toml ({why}", own.WhyNoContent);
        Assert.Null(own.Content);
        Assert.Empty(own.Permissions);
    }

    [Fact]
    public void WhatIsNotTextIsLeftAsItIs() => Assert.Equal("it is not UTF-8 text", new OwnManifest([0x61, 0xFF, 0x0A]).Problem);

    [Fact]
    public void WhatTheAuthorSaysAgainstForgesModuleStands()
    {
        Assert.Contains("multiplayer = \"local\"", new OwnManifest(Bytes("multiplayer = \"local\"")).WhyNoContent);
        Assert.Contains("optionalPermissions", new OwnManifest(Bytes("optionalPermissions = [\"content.add\"]")).WhyNoContent);
        Assert.Null(new OwnManifest(Bytes("multiplayer = \"host\"\noptionalPermissions = [\"audio\"]")).WhyNoContent);
        // (a permission twice, in both lists, is one Longshot refuses)
        Assert.Equal("optionalPermissions = [\"audio\"]\n", With("optionalPermissions = [\"audio\"]\n", new ModManifest(ForgePermissions: ["audio"])));
    }
}
