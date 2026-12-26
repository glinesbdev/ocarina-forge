using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The imports between the mod's scripts, when a script is renamed, moved or deleted in Godot's FileSystem dock.</summary>
[Trait("Area", "Core")]
public sealed class ScriptImportsTests : IDisposable
{
    readonly TempFolder _root = new("forge-imports");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    string Disk(string name) => Path.Combine(ModOverlay.Path(Project), name);
    string Text(string name) => File.ReadAllText(Disk(name));

    void Put(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Disk(name))!);
        File.WriteAllText(Disk(name), text);
    }

    /// <summary>Moves files as the dock does, then has the imports follow.</summary>
    List<string> Move(params (string From, string To)[] files)
    {
        foreach (var (from, to) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Disk(to))!);
            File.Move(Disk(from), Disk(to));
        }
        return ScriptImports.Follow(Project, files.ToDictionary(file => file.From, file => file.To));
    }

    [Fact]
    public void ARenamedScriptIsImportedByItsNewName()
    {
        const string text = "// import \"./door.ts\" was here\r\nimport \"./door.ts\";\r\nimport { open } from './door';\r\nimport type { Key } from \"./door.js\";\r\n"
            + "const later = await import(\"./door.ts\");\r\nlog.info(\"from './door.ts'\");\r\nimport { mapLoaded } from \"longshot/game\";\r\n";
        Put("src/main.ts", text);
        Put("src/door.ts", "export const open = 1;\n");
        Put("src/other.ts", "import \"./doors.ts\";\n");
        Put("src/doors.ts", "");

        Assert.Equal(["src/main.ts"], Move(("src/door.ts", "src/gate.ts")));

        Assert.Equal(text.Replace("import \"./door.ts\";", "import \"./gate.ts\";").Replace("from './door';", "from './gate';")
            .Replace("from \"./door.js\"", "from \"./gate.js\"").Replace("import(\"./door.ts\")", "import(\"./gate.ts\")"), Text("src/main.ts"));
        Assert.Equal(["src/main.ts"], ScriptImports.ImportersOf(Project, "src/gate.ts"));
        Assert.Contains("src/gate.ts", ScriptImports.Running(Project));
    }

    [Fact]
    public void AMovedScriptAndWhatItImportsFindEachOther()
    {
        Put("src/main.ts", "import \"./door.ts\";\nimport \"./key.ts\";\n");
        Put("src/door.ts", "import { key } from \"./key.ts\";\nimport words from \"./words.json\";\n");
        Put("src/key.ts", "import \"./door.ts\";\nexport const key = 1;\n");
        Put("src/words.json", "{}");

        Assert.Equal(["src/key.ts", "src/main.ts", "src/parts/door.ts"], Move(("src/door.ts", "src/parts/door.ts")));
        Assert.Equal("import { key } from \"../key.ts\";\nimport words from \"../words.json\";\n", Text("src/parts/door.ts"));
        Assert.Equal("import \"./parts/door.ts\";\nimport \"./key.ts\";\n", Text("src/main.ts"));

        // A whole folder, both in one go: what is in it stays as it is to each other.
        Move(("src/key.ts", "src/parts/key.ts"), ("src/words.json", "src/parts/words.json"));
        Assert.Equal("import { key } from \"./key.ts\";\nimport words from \"./words.json\";\n", Text("src/parts/door.ts"));
        Assert.Equal("import \"./door.ts\";\nexport const key = 1;\n", Text("src/parts/key.ts"));
        Assert.Equal("import \"./parts/door.ts\";\nimport \"./parts/key.ts\";\n", Text("src/main.ts"));

        // And back: the text is as it was.
        Move(("src/parts/key.ts", "src/key.ts"), ("src/parts/words.json", "src/words.json"), ("src/parts/door.ts", "src/door.ts"));
        Assert.Equal("import \"./door.ts\";\nimport \"./key.ts\";\n", Text("src/main.ts"));
        Assert.Equal("import { key } from \"./key.ts\";\nimport words from \"./words.json\";\n", Text("src/door.ts"));
    }

    [Fact]
    public void ADeletedScriptIsNoLongerImportedAndWhoUsesItIsNamed()
    {
        Put("src/main.ts", "import \"./door.ts\";\r\nimport \"./key.ts\";\r\nlog.info(\"hi\");\r\n");
        Put("src/key.ts", "import { open } from \"./door.ts\";\n");
        Put("src/door.ts", "");
        File.Delete(Disk("src/door.ts"));

        var (changed, broken) = ScriptImports.Forget(Project, ["src/door.ts"]);

        Assert.Equal(["src/main.ts"], changed);
        Assert.Equal(["src/key.ts"], broken);
        Assert.Equal("import \"./key.ts\";\r\nlog.info(\"hi\");\r\n", Text("src/main.ts"));
        Assert.Equal("import { open } from \"./door.ts\";\n", Text("src/key.ts"));
        Assert.Equal(["src/key.ts"], ScriptImports.ImportersOf(Project, "src/door.ts"));
    }

    /// <summary>One changed by Forge here would be taken for one the author changed, which Forge no longer writes.</summary>
    [Fact]
    public void AScriptForgeWritesIsNotChanged()
    {
        string blocks = $"src/{Blocks.Generated}", code = $"import {{ play }} from \"./helper.ts\";\n";
        Put(blocks, code);
        Put("src/helper.ts", "");

        Assert.Empty(Move(("src/helper.ts", "src/helpers.ts")));

        Assert.Equal(code, Text(blocks));
        Assert.True(ScriptImports.IsGenerated(blocks));
    }

    /// <summary>What the game runs starts at the entry the author's own manifest names, and at its content module.</summary>
    [Fact]
    public void WhatRunsFollowsTheManifest()
    {
        Assert.Empty(ScriptImports.Running(Project));
        Put("src/main.ts", "import \"./a.ts\";\n");
        Put("src/a.ts", "");
        Put("src/start.ts", "import \"./b.js\";\n");
        Put("src/b.ts", "");
        Put("src/items.ts", "");
        Put("textures/x.ts", "");
        Assert.Equal(["src/a.ts", "src/main.ts"], ScriptImports.Running(Project).Order());

        Put("mod.toml", "id = \"a/b\"\nentry = \"src/start.ts\"\ncontent = \"src/items.ts\"\n");
        Assert.Equal(["src/b.ts", "src/items.ts", "src/start.ts"], ScriptImports.Running(Project).Order());
        Put("mod.toml", "id = \"a/b\"\n");
        Assert.Null(ModScripts.EntryOf(Project));
        Assert.Empty(ScriptImports.Running(Project));
    }
}
