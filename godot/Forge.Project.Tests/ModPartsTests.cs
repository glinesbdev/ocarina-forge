using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The parts of a mod: their order, and what is said of one the mod cannot hold. What each adds is in the golden exports.</summary>
[Trait("Area", "Core")]
public sealed class ModPartsTests : IDisposable
{
    readonly TempFolder _root = new("forge-parts");

    public void Dispose() => _root.Dispose();

    ModBuild Build(string? noContent = null) => new(null!, _root.Path, "local/test", current: true, [], []) { NoContent = noContent };

    [Fact]
    public void EveryPartHasItsPlace()
    {
        // Which of two files of one path is the mod's, and the order of the warnings, go by this order within a turn.
        Assert.Equal(
        [
            "BeforeOwnFiles: DataEditsPart, BlockTuningsPart",
            "AfterOwnFiles: OwnQuestExport, TextsPart",
            "AfterTalk: BlockSoundsPart, MarkerPicturesPart, OwnTalkExport, BehaviourPart, MusicPart, PlacedSoundsPart",
            "AfterMaps: OwnItemPart, ShopPart, PromptWordsPart, NewGameExport, LooksPart, LinkLookPart, LentWalkPart, OwnActorPart, DaysPart, Part, GameCutscenesPart, MapSounds, ActorSoundsPart, LightPart",
        ], ModParts.All([new Part("Your clips")]).GroupBy(part => part.Turn).OrderBy(turn => turn.Key)
            .Select(turn => $"{turn.Key}: {string.Join(", ", turn.Select(part => part.GetType().Name))}"));
    }

    [Fact]
    public void APartThatNeedsTheContentModuleIsNamedWhenThereIsNone()
    {
        IModPart[] parts = [new Part("Your clips"), new Part(null), new Part("Your shops", any: false), new Part("Your songs", turn: ModTurn.AfterTalk)];
        var with = Build();
        ModParts.Add(with, ModTurn.AfterMaps, parts);
        Assert.Equal(["Your clips added", "a part added"], with.Warnings);

        var without = Build("the mod is a texture pack");
        ModParts.Add(without, ModTurn.AfterMaps, parts);
        Assert.Equal(["Your clips are left out: the mod is a texture pack.", "a part added"], without.Warnings);
    }

    /// <summary>A part that only says that it was added.</summary>
    sealed class Part(string? needsContentAs, bool any = true, ModTurn turn = ModTurn.AfterMaps) : IModPart
    {
        public ModTurn Turn => turn;
        public string? NeedsContentAs => needsContentAs;
        public bool Any(string projectDir) => any;
        public void Add(ModBuild mod) => mod.Warnings.Add($"{needsContentAs ?? "a part"} added");
    }
}
