using System.Text.Json;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Files of the mod in the form Godot writes them in: tabs, and every number with a decimal point.</summary>
[Trait("Area", "Core")]
public sealed class GodotJsonTests : IDisposable
{
    readonly TempFolder _root = new("forge-godot-json");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData("{\"a\": 1.0, \"b\": [-2.0, 3.00]}", "{\"a\": 1, \"b\": [-2, 3]}")]
    [InlineData("{\"a\": 1.5, \"b\": 1.05, \"c\": 10, \"d\": 1.0e5}", "{\"a\": 1.5, \"b\": 1.05, \"c\": 10, \"d\": 1.0e5}")]
    [InlineData("{\"version 1.0\": \"He said \\\"2.0\\\", 3.0\", \"a\": 4.0}", "{\"version 1.0\": \"He said \\\"2.0\\\", 3.0\", \"a\": 4}")]
    public void WholeNumbersAreWholeAgain(string given, string wanted) => Assert.Equal(wanted, GodotJson.Whole(given));

    /// <summary>Writes a file of the project as Godot would.</summary>
    void AsGodot(string file)
    {
        static string Write(JsonElement value, string at) => value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDouble() is var number && number == Math.Floor(number) ? $"{number:0}.0" : value.GetRawText(),
            JsonValueKind.Object => "{\n" + string.Join(",\n", value.EnumerateObject().Select(item => $"{at}\t\"{item.Name}\": {Write(item.Value, at + "\t")}")) + $"\n{at}}}",
            JsonValueKind.Array => "[\n" + string.Join(",\n", value.EnumerateArray().Select(item => $"{at}\t{Write(item, at + "\t")}")) + $"\n{at}]",
            _ => value.GetRawText(),
        };
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        string text = Write(document.RootElement, "");
        Assert.Contains(".0", text);
        File.WriteAllText(file, text);
    }

    [Fact]
    public void AConversationIsRead()
    {
        var talk = OwnTalk.New();
        talk.Steps.Add(talk.Make(TalkDo.Ask));
        talk.Steps.Add(new TalkStep { Id = 9, Do = TalkDo.Goto, To = 1 });
        OwnTalks.Save(Project, "Hello", talk);
        string file = OwnTalks.File(Project, "Hello"), was = File.ReadAllText(file);
        AsGodot(file);

        var read = OwnTalks.Read(Project, "Hello");

        Assert.Equal(was, read.Write());
        Assert.Single(OwnTalks.All(Project));
    }

    [Fact]
    public void FlagsCharactersAndPrefabsAreRead()
    {
        ProjectFlags.Put(Project, new ProjectFlag("Coins", Number: true, Default: 5));
        AsGodot(ProjectFlags.File(Project));
        CharacterEdits.Put(Project, "Obj_Tree", "AI/Test.engine__ai.ainb", new TreeChange(3, "param", "Count", "9.0"), remove: false);
        AsGodot(CharacterEdits.File(Project, "Obj_Tree"));
        PrefabRecipes.Save(Project, new PrefabRecipe { Name = "Shed" });
        string recipe = Directory.GetFiles(Path.Combine(Project, PrefabRecipes.Folder)).Single();
        AsGodot(recipe);

        var flags = ProjectFlags.Read(Project);
        var (edits, problems) = CharacterEdits.Read(Project, "Obj_Tree");

        Assert.Empty(flags.Problems);
        Assert.Equal(5, Assert.Single(flags.Flags).Default);
        Assert.Empty(problems);
        Assert.Equal(new TreeChange(3, "param", "Count", "9.0"), Assert.Single(Assert.Single(edits).Changes));
        Assert.Equal("Shed", PrefabRecipes.Load(recipe).Name);
    }
}
