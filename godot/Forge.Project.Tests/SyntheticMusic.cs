using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>A few long sounds of made-up tones for a made-up dump, with the archives the game knows them from.</summary>
static class SyntheticMusic
{
    public const string Common = "Sound/Resource/Common.bars.zs", Shop = "Sound/Resource/Shop.bars.zs";

    /// <summary>
    /// BGM_Field and BGM_Shop go round, and both archives know BGM_Shop. BGM_Fanfare is played once, and its archive holds its
    /// start. BGM_Wide has four channels, BGM_Lost no archive, and SE_Bell is a short sound with a longer file beside it.
    /// </summary>
    public static void Add(string dump)
    {
        byte[] field = SyntheticSounds.Stream(hertz: 200), shop = SyntheticSounds.Stream(channels: 1, hertz: 330), fanfare = SyntheticSounds.Stream(loops: false, hertz: 440);
        byte[] wide = SyntheticSounds.Stream(channels: 4), bell = SyntheticSounds.Stream(channels: 1, loops: false, hertz: 880);
        foreach (var (name, data) in new[] { ("BGM_Field", field), ("BGM_Shop", shop), ("BGM_Fanfare", fanfare), ("BGM_Wide", wide), ("BGM_Lost", field), ("SE_Bell", fanfare) })
            Put(dump, StreamFile.PathOf(name), data);
        Put(dump, Common, ZstdFrames.Compress(SyntheticSounds.Archive(("BGM_Field", field, 0), ("BGM_Shop", shop, 0), ("BGM_Fanfare", fanfare, 14336), ("BGM_Wide", wide, 0), ("SE_Bell", bell, 14336))));
        Put(dump, Shop, ZstdFrames.Compress(SyntheticSounds.Archive(("BGM_Shop", shop, 14336))));
    }

    public const string Table = "RSDB/GameBancInfo.Product.111.rstbl.byml.zs";

    /// <summary>
    /// Where that music is heard. HyruleField_Child and Hills_Child have BGM_Field's piece: a day of two parts, the first cut
    /// after 2 seconds, and a night, which is BGM_Shop. Town_Child has none of its own, and an area with BGM_Shop.
    /// </summary>
    public static void AddMaps(string dump)
    {
        foreach (string name in new[] { "BGM_Plain_Daytime_01", "BGM_Plain_Daytime_02" }) Put(dump, StreamFile.PathOf(name), SyntheticSounds.Stream(loops: false));
        // A sound of a creature, one nobody plays, a voice, and music that no piece names.
        foreach (string name in new[] { "SE_Enemy_Bat_Cry_01", "SE_Odd_01", "NV_Hylia_01", "BGM_Lost" }) Put(dump, StreamFile.PathOf(name), SyntheticSounds.Stream(loops: false));
        Put(dump, "Pack/Actor/Enemy_Bat.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(new Dictionary<string, byte[]> { ["Nothing.txt"] = [1] })));
        byte[] held = SyntheticSounds.Stream(loops: false);
        Put(dump, "Sound/Resource/Plain.bars.zs", ZstdFrames.Compress(SyntheticSounds.Archive(("BGM_Plain_Daytime_01", held, 0), ("BGM_Plain_Daytime_02", held, 0))));
        Put(dump, "SLink2/slink2.Product.110.bslnk", CutsceneTimelineTests.SoundLinks(("BGM_Plain", ["B=BGM_Plain_Daytime_02", "A=BGM_Plain_Daytime_01", "N=BGM_Shop"]),
            ("BGM_ShopActor", ["Play=BGM_Shop"]), ("Enemy_Bat", ["Cry=SE_Enemy_Bat_Cry_01"]), ("Event_Chest_Opened", ["Cry=SE_Enemy_Bat_Cry_01"]), ("BGM_Got", ["G=BGM_Fanfare"])));
        static Dictionary<string, object?> Node(string key, float? until = null) => new()
        {
            ["Key"] = key, ["IsDurationAuto"] = until is null, ["Duration"] = new Dictionary<string, object?> { ["Type"] = "Second", ["Value"] = until ?? 0f },
        };
        Put(dump, "Sound/Bgm/bgm.Product.111.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["BGM"] = new Dictionary<string, object?>
            {
                ["BGM_Plain"] = new Dictionary<string, object?> { ["SLinkUserName"] = "BGM_Plain", ["Node"] = new List<object?> { Node("N"), Node("B"), Node("A", 2f), Node("Gone") } },
                ["BGM_Got"] = new Dictionary<string, object?> { ["SLinkUserName"] = "BGM_Got", ["Node"] = new List<object?> { Node("G") } },
                ["BGM_Silence"] = new Dictionary<string, object?> { ["SLinkUserName"] = "BGM_Silence", ["Node"] = new List<object?>() },
            },
        }));
        const string kind = ".game__sound__SceneryParam";
        byte[] Scenery(string label, string? piece, string? parent = null)
        {
            var scenery = new Dictionary<string, object?> { ["Label"] = label };
            if (piece is not null) scenery["BgmName"] = piece;
            if (parent is not null) scenery["$parent"] = $"Work/Sound/Scenery/{parent}{kind}.gyml";
            return BymlWriter.Dump(scenery);
        }
        Put(dump, "Pack/Bootup.Music.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [$"Sound/Scenery/Plain{kind}.bgyml"] = Scenery("open land", "BGM_Plain"),
            [$"Sound/Scenery/Hills{kind}.bgyml"] = Scenery("high land", null, "Plain"),
            [$"Sound/Scenery/Town{kind}.bgyml"] = Scenery("houses", null),
        })));
        Put(dump, Table, ZstdFrames.Compress(BymlWriter.Dump(new[] { ("Hills_Child", "high land"), ("HyruleField_Child", "open land"), ("Town_Child", "houses") }
            .Select(row => (object?)new Dictionary<string, object?>
            {
                ["__RowId"] = row.Item1, ["SoundSceneryName"] = row.Item2, ["BancMain"] = $"Work/Banc/{row.Item1[..^6]}/{row.Item1}.bcett.json",
            }).ToList())));
        static object Zone(string actor, ulong hash, ulong to) => new Dictionary<string, object?>
        {
            ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash),
            ["Links"] = new List<object?> { new Dictionary<string, object?> { ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Name"] = "Reference", ["Src"] = new BymlU64(hash) } },
        };
        foreach (string zone in new[] { "BGM_ShopActor", "BGM_DoorActor" }) Put(dump, $"Pack/Actor/{zone}.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [$"Actor/{zone}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Components"] = new Dictionary<string, object?> { ["GameParameterTableRef"] = "Work/T/Shop.table.gyml", ["SLinkRef"] = "Work/T/Shop.link.gyml" },
            }),
            ["T/Shop.table.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["Components"] = new Dictionary<string, object?> { ["AreaBgmParam"] = "Work/T/Shop.area.gyml" } }),
            ["T/Shop.area.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["AreaBgmName"] = "Play" }),
            ["T/Shop.link.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["UserName"] = "BGM_ShopActor" }),
        })));
        Put(dump, "Banc/Town/Town_Child_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Zone("BGM_ShopActor", 0xb01, 0xb02), new Dictionary<string, object?> { ["Gyaml"] = "Area", ["Hash"] = new BymlU64(0xb02) },
                Zone("BGM_DoorActor", 0xb03, 0xb04), new Dictionary<string, object?> { ["Gyaml"] = "Obj_Door", ["Hash"] = new BymlU64(0xb04) },
            },
        }));
        Put(dump, "RSDB/GameAnalyzedEventInfo.Product.110.rstbl.byml", BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = "Chest_Opened", ["BgmNameList"] = new List<object?> { "BGM_Got" } },
            new Dictionary<string, object?> { ["__RowId"] = "0123", ["BgmNameList"] = new List<object?> { "BGM_Got", "BGM_Plain" } },
        }));
    }

    public static void Put(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    /// <summary>A .wav file of 16 bits, with a tone a channel.</summary>
    public static byte[] Wav(int rate, int samples, params double[] hertz)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        int size = 2 * hertz.Length * samples;
        writer.Write("RIFF"u8); writer.Write(36 + size); writer.Write("WAVEfmt "u8); writer.Write(16);
        writer.Write((short)1); writer.Write((short)hertz.Length); writer.Write(rate); writer.Write(rate * 2 * hertz.Length);
        writer.Write((short)(2 * hertz.Length)); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(size);
        for (int i = 0; i < samples; i++)
            foreach (double tone in hertz) writer.Write((short)(32767 * SyntheticSounds.Wave(i, tone, rate: rate)));
        return data.ToArray();
    }
}
