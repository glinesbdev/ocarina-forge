using System.Buffers.Binary;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class ActorAnimationsTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-anims-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public void BonesAreNamedAsTheGeneratorNamesThemInTheirOrder()
    {
        // The export maps a clip's bones back to the game's by their place, so a repeated or unsafe name must come out
        // the same way the generator's skeleton has it.
        Assert.Equal(["Root", "Arm_L", "Arm_L_2", "Hand_R", "Arm_L_3"],
            ActorAnimations.GodotBoneNames(["Root", "Arm_L", "Arm_L", "Hand R", "Arm L"]));
    }

    [Fact]
    public void LoopingClipsAreAFileOfTheirOwn()
    {
        // Longshot's --loop marks every clip of a file.
        Assert.Equal("anims/Animal_Cucco.anim.bfres", ActorAnimations.ModFile("Animal_Cucco", loop: false));
        Assert.Equal("anims/Animal_Cucco.loop.anim.bfres", ActorAnimations.ModFile("Animal_Cucco", loop: true));
    }

    [Fact]
    public void TheModuleGivesEachActorItsFilesWithChangeActor()
    {
        string module = ActorAnimations.Module([
            ("Npc_Zz", ["anims/Npc_Zz.anim.bfres"]),
            ("Animal_Cucco", ["anims/Animal_Cucco.anim.bfres", "anims/Animal_Cucco.loop.anim.bfres"]),
            ("Enemy_None", []),
        ]);
        Assert.Contains("import { changeActor } from \"longshot/content\";", module);
        // After the game's files: the game plays the last clip of a name.
        Assert.Contains("changeActor({ actor: \"Animal_Cucco\", animations: [{ file: \"anims/Animal_Cucco.anim.bfres\", "
            + "order: \"last\" }, { file: \"anims/Animal_Cucco.loop.anim.bfres\", order: \"last\" }] });", module);
        Assert.DoesNotContain("Enemy_None", module);
        // In the order of the actors' names, the same at every export.
        Assert.True(module.IndexOf("Animal_Cucco", StringComparison.Ordinal) < module.IndexOf("Npc_Zz", StringComparison.Ordinal));
        Assert.Equal("", ActorAnimations.Module([("Enemy_None", [])]));
    }

    [Fact]
    public void TheActorsAreTheLibrariesWithAnActorsName()
    {
        string folder = Path.Combine(_root, "animations");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Animal_Cucco.tres"), "");
        File.WriteAllText(Path.Combine(folder, "Npc_Kokiri_002_Child.tres"), "");
        File.WriteAllText(Path.Combine(folder, "not an actor.tres"), "");
        File.WriteAllText(Path.Combine(folder, "Animal_Cucco.glb"), "");
        Assert.Equal(["Animal_Cucco", "Npc_Kokiri_002_Child"], ActorAnimations.Actors(_root));
        Assert.Empty(ActorAnimations.Actors(Path.Combine(_root, "none")));
    }

    [Fact]
    public void TheCheckNamesTheClipsAndBonesTheFileLacks()
    {
        var file = WalkOfRoot();
        Assert.Empty(ActorAnimations.Check(file, new Dictionary<string, IReadOnlySet<string>> { ["Walk"] = new HashSet<string> { "Root" } }));
        var problems = ActorAnimations.Check(file, new Dictionary<string, IReadOnlySet<string>>
        {
            ["Walk"] = new HashSet<string> { "Root", "Head" },
            ["Run"] = new HashSet<string> { "Root" },
        });
        Assert.Equal(["it has no clip Run", "its Walk does not move Head"], problems);
        Assert.StartsWith("the file Longshot wrote cannot be read back", Assert.Single(ActorAnimations.Check([1, 2, 3],
            new Dictionary<string, IReadOnlySet<string>>())));
    }

    /// <summary>An animation file of one clip, Walk, that moves Root (Forge.Import.Tests' LinearClip, with a header).</summary>
    static byte[] WalkOfRoot()
    {
        var data = new byte[0x400];
        void U64(int at, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), value);
        void U32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        void U16(int at, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), value);
        void F32(int at, float value) => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
        int StringAt(int at, string text)
        {
            var raw = System.Text.Encoding.UTF8.GetBytes(text);
            U16(at, (ushort)raw.Length);
            raw.CopyTo(data.AsSpan(at + 2));
            return at;
        }
        "FRES    "u8.CopyTo(data);
        U16(0x0A, 10);
        U16(0x0C, 0xFEFF);
        int walk = StringAt(0x360, "Walk");
        int root = StringAt(0x370, "Root");
        U64(0x58, 0x100);
        U64(0x60, 0x180);
        U32(0x184, 1);
        U64(0x1A0, (ulong)walk);
        "FSKA"u8.CopyTo(data.AsSpan(0x100));
        U64(0x108, (ulong)walk);
        U64(0x120, 0x340);
        U64(0x128, 0x200);
        U32(0x140, 10);
        U32(0x144, 1);
        U16(0x14C, 1);
        U64(0x200, (ulong)root);
        U64(0x208, 0x280);
        data[0x200 + 46] = 1;
        U16(0x340, 0);
        U64(0x280, 0x300);
        U64(0x288, 0x320);
        U16(0x290, 1 << 4);
        U16(0x292, 2);
        U32(0x294, 0x10);
        F32(0x2A0, 1);
        F32(0x2A8, 10);
        F32(0x300, 0);
        F32(0x304, 10);
        F32(0x320, 0);
        F32(0x324, 10);
        F32(0x328, 10);
        F32(0x32C, 0);
        return data;
    }
}
